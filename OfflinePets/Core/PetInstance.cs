using System;
using System.Windows;
using System.Windows.Media.Imaging;
using OfflinePets.UI;

namespace OfflinePets.Core;

internal enum Behavior { Rest, Roam, Wave, Jump, Fall, Play, Wait, Review, Failed }
internal sealed class PetInstance
{
    public PetConfig Config { get; }
    public PetPackage Package { get; }
    public PetWindow Window { get; }
    public double X,Y,W,H;
    private double _physicsAt, _throwVx;
    private bool _throwing, _sliding;
    private double _vy,_until,_poseStart,_greetAfter;
    private int _direction=1,_lastX=int.MinValue,_lastY=int.MinValue;
    private SpriteClip? _clip;
    internal string? CurrentAction => _clip?.Action;
    private string? _scheduleAction;
    private ScheduleMode _scheduleMode;
    private double _manualUntil;
    internal void SetScheduleBehavior(string? action,ScheduleMode mode)
    {
        if(Config.Paused || Package.Library is not { } lib || action==null || !lib.Actions.Contains(action))
        { _scheduleAction=null;_scheduleMode=ScheduleMode.General;return; }
        _scheduleAction=action;_scheduleMode=mode;
    }
    internal bool TryScheduleAlert(string action)
    {
        if(Clock.Now<_manualUntil || _drag || _throwing || _crossing!=null || Config.Paused || _behavior is Behavior.Fall or Behavior.Jump ||
            Package.Library is not { } lib)return false;
        PlayAction(lib.Actions.Contains(action)?action:"neutral",Clock.Now,automatic:true);return true;
    }
    internal static readonly string[] IdleEmotions = { "cry", "dance", "fury", "happy", "love", "health", "house", "laugh", "sorry", "eat", "work", "shock" };
    private readonly DesktopWorld _world;
    private BitmapSource[]? _clipFrames;
    private Pose _pose=Pose.Idle;
    private Behavior _behavior=Behavior.Rest;
    private bool _drag,_ignorePlatforms,_initializing=true;
    private (DesktopMonitor From, DesktopMonitor To)? _crossing;
    private bool _aligned;
    public void CancelCrossing()
    {
        if (_crossing == null) return;
        _crossing=null;
        Clamp(_world);
        ApplyPosition();
    }

    private bool AdvanceCrossing(double now, double dt, int speed)
    {
        if (_crossing is not { } route) return false;
        var a=route.From.Bounds;
        var b=route.To.Bounds;
        if (!DesktopWorld.SharedPassage(a,b,W,H)) { CancelCrossing(); return false; }
        bool horizontal=a.Right==b.Left || b.Right==a.Left;
        // Align inside the shared edge before crossing. Recompute clearance after DPI changes.
        double targetX=X,targetY=Y;
        if (horizontal)
        {
            targetY=Math.Clamp(Y,Math.Max(a.Top,b.Top),Math.Min(a.Bottom,b.Bottom)-H);
            if (_aligned) targetX=b.Left==a.Right ? route.To.Work.Left : route.To.Work.Right-W;
        }
        else
        {
            targetX=Math.Clamp(X,Math.Max(a.Left,b.Left),Math.Min(a.Right,b.Right)-W);
            if (_aligned) targetY=b.Top==a.Bottom ? route.To.Work.Top : route.To.Work.Bottom-H;
        }
        var delta=new Vector(targetX-X,targetY-Y);
        double step=W*.85*(speed/100.0)*MovementSeconds(now,dt);
        bool arrived=delta.Length<=step;
        if (!arrived) { delta.Normalize(); delta*=step; }
        if (Math.Abs(delta.X)>.001) _direction=Math.Sign(delta.X);
        X+=delta.X; Y+=delta.Y;
        if (arrived && _aligned)
        {
            _crossing=null;
            Clamp(_world);
            Perform(Supported() ? Behavior.Rest : Behavior.Fall,now);
        }
        else if (arrived) _aligned=true;
        ApplyPosition();Render(now);
        return true;
    }

    private double _ignoredTop;
    private DesktopWorld.Platform? _platform;
    internal bool OnPlatform => _platform.HasValue;
    internal IntPtr ContactWindow { get; private set; }
    private double DpiScale => W / Config.Size;
    internal static double FallDistance(ref double velocity, double dt, double dpiScale)
    {
        double acceleration = 1500 * dpiScale;
        double distance = velocity * dt + 0.5 * acceleration * dt * dt;
        velocity += acceleration * dt;
        return distance;
    }
    public bool Moving => !_drag && !Config.Paused && (_behavior is Behavior.Roam or Behavior.Jump or Behavior.Fall);
    public bool CanGreet(double now) => _scheduleMode!=ScheduleMode.Fixed && !_drag && !Config.Paused && now>=_manualUntil && now>=_greetAfter && (_behavior is Behavior.Rest or Behavior.Roam or Behavior.Wait);
    public PetInstance(PetConfig config,PetPackage package,DesktopWorld world,bool topmost,double now,int index,Action<PetInstance> onMenu,Action changed,Action wake)
    {
        _world=world;Config=config;Package=package;Window=new(config.Size,topmost,package.Aspect);
        Window.Closing += KeepManagedWindowOpen;
        W=config.Size;H=config.Size*package.Aspect;
        Window.SetFrame(package.Preview);
        Window.MetricsChanged=()=>{RefreshMetrics();if(!_initializing){if(!_drag && !_throwing && _crossing==null){Clamp(world);ApplyPosition();}wake();}};
        Window.Clicked=()=>{if(!Config.Paused){Perform(Behavior.Wave,now:Clock.Now,manual:true);wake();}};
        Window.DragStarted=()=>{_crossing=null;_platform=null;ContactWindow=IntPtr.Zero;_drag=true;_vy=0;if(!Config.Paused){SetPose(Pose.Idle,Clock.Now);if(Package.Library is { } library) StartClip(library.Pick("drag"),Clock.Now);Render(Clock.Now);}wake();};
        Window.DragMoved=(x,y)=>{X=x;Y=y;ApplyPosition();};
        Window.DragEnded=velocity=>
        {
            _drag=false;
            Clamp(world);
            if(!Config.Paused)
            {
                double released=Clock.Now;
                if(velocity.LengthSquared==0) Perform(Supported() ? Behavior.Rest : Behavior.Fall,released);
                else
                {
                    Perform(Behavior.Fall,released);
                    _throwing=true;
                    _throwVx=velocity.X;
                    _vy=velocity.Y;
                    _sliding=_vy==0 && Supported();
                }
            }
            ApplyPosition();changed();wake();
        };
        Window.MenuRequested=()=>onMenu(this);
        // Create HWND without displaying the pet at the default origin first.
        var helper=new System.Windows.Interop.WindowInteropHelper(Window); helper.EnsureHandle();
        RefreshMetrics();
        var m=world.Monitor(config.X??0,config.Y??0).Work;
        if(config.X==null && config.Y==null && Native.GetCursorPos(out var cursor)) m=world.Monitor(cursor.X,cursor.Y).Work;
        X=config.X??(m.Left+Math.Max(0,m.Width-W)*.52+index*30); Y=config.Y??(m.Bottom-H);
        Clamp(world);ApplyPosition();_initializing=false;
        Perform(Behavior.Rest,now); if(config.Paused) SetPose(Pose.Idle,now);
    }
    public void RefreshMetrics()
    {
        if(Window.Handle!=IntPtr.Zero && Native.GetWindowRect(Window.Handle,out var r) && r.Right>r.Left && r.Bottom>r.Top){W=r.Right-r.Left;H=r.Bottom-r.Top;}
    }
    public void Clamp(DesktopWorld world)
    {
        var m=world.Monitor(X+W/2,Y+H/2).Work;
        X=Math.Clamp(X,m.Left,Math.Max(m.Left,m.Right-W));Y=Math.Clamp(Y,m.Top,Math.Max(m.Top,m.Bottom-H));
    }
    public void Show(){if(!Window.IsVisible){Window.Show();RefreshMetrics();_lastX=int.MinValue;ApplyPosition();}}
    public void Hide(){if(Window.IsVisible)Window.Hide();}
    public void SavePosition(){Config.X=(int)Math.Round(X);Config.Y=(int)Math.Round(Y);}
    public void ApplyPosition()
    {
        int x=(int)Math.Round(X),y=(int)Math.Round(Y);
        // WPF/Windows may reposition the HWND independently (e.g. during DPI changes).
        if(x==_lastX && y==_lastY && Native.GetWindowRect(Window.Handle,out var actual) &&
            actual.Left==x && actual.Top==y)return;
        if(Window.MovePixels(x,y)){_lastX=x;_lastY=y;}
    }
    private void SetPose(Pose pose,double now){if(_pose!=pose){_pose=pose;if(_clip==null)_poseStart=now;}}
    public void Perform(Behavior b,double now,bool manual=false)
    {
        if(_drag)return;
        CancelCrossing();
        if (b is Behavior.Jump or Behavior.Fall) _platform=null;
        _throwing=false;_sliding=false;_behavior=b;_physicsAt=now;_poseStart=now;_vy=0;_ignorePlatforms=false;
        var r=Random.Shared;
        switch(b)
        {
            case Behavior.Rest: SetPose(Pose.Idle,now);_until=now+r.Next(1800,5700);break;
            case Behavior.Roam: _direction=r.Next(2)==0?-1:1; SetPose(_direction<0?Pose.Left:Pose.Right,now);_until=now+r.Next(1800,5600);break;
            case Behavior.Wave: SetPose(Pose.Wave,now);_until=now+1400;break;
            case Behavior.Jump: SetPose(Pose.Jump,now);_vy=-Math.Sqrt(2 * 1500 * DpiScale * H * .55);_direction=r.Next(2)==0?-1:1;_until=now+1100;break;
            case Behavior.Fall: SetPose(Pose.Jump,now);_until=double.PositiveInfinity;break;
            case Behavior.Play: SetPose(Pose.Busy,now);_until=now+1640;break;
            case Behavior.Wait: SetPose(Pose.Waiting,now);_until=now+r.Next(2500,6000);break;
            case Behavior.Review: SetPose(Pose.Review,now);_until=now+2060;break;
            case Behavior.Failed: SetPose(Pose.Failed,now);_until=now+2440;break;
        }
        if (b==Behavior.Roam && _world.CrossDisplayRoaming && !OnPlatform &&
            Math.Abs(Y+H-_world.Monitor(X+W/2,Y+H/2).Work.Bottom)<=1 && Random.Shared.Next(3)==0)
        {
            var from=_world.Monitor(X+W/2,Y+H/2);
            if (_world.Neighbor(from,W,H) is { } to)
            {
                _crossing=(from,to);_aligned=false;_platform=null;
            }
        }
        if (Package.Library is { } library)
        {
            var clip = b switch {
                Behavior.Rest => library.Pick("neutral"),
                Behavior.Roam => library.Pick("run","walk_heart"),
                Behavior.Wave => library.Pick("hi"),
                Behavior.Jump => library.Pick("neutral"),
                Behavior.Fall => library.Pick("fall"),
                Behavior.Play => library.Pick("dance","health"),
                Behavior.Wait => library.Pick("neutral","house"),
                Behavior.Review => library.Pick("love"),
                _ => library.Pick("cry","fury") };
            StartClip(clip,now);
            // After a release the pet is already airborne. Skip the grounded anticipation drawings.
            if (b == Behavior.Fall) _poseStart -= clip.AirborneOffsetMs;
            _until = b == Behavior.Wave ? now + clip.Duration : Math.Max(_until, now + clip.Duration);
        }
        if(manual)_manualUntil=_until;
        Render(now);
    }
    private void StartClip(SpriteClip clip, double now)
    {
        _clip = clip;
        _clipFrames = clip.Frames();
        _poseStart = now;
    }
    internal static double ActionDuration(SpriteClip clip) => clip.Action == "work"
        ? (double)clip.Duration * Math.Max(1, Math.Round(2000.0 / clip.Duration, MidpointRounding.AwayFromZero))
        : clip.Duration;
    public void PlayAction(string action, double now,bool automatic=false)
    {
        if (_drag || _throwing || Config.Paused || Package.Library is not { } library) return;
        if (action != "neutral" && Array.IndexOf(IdleEmotions, action) < 0) return;
        CancelCrossing();
        var clip = library.Pick(action);
        _behavior = action == "neutral" ? Behavior.Rest : Behavior.Play;
        StartClip(clip, now);
        _until = now + ActionDuration(clip);
        if(!automatic)_manualUntil=_until;
        Render(now);
    }
    private void Fall(double now){Perform(Behavior.Fall,now);}
    private bool Supported()
    {
        var work = _world.Monitor(X+W/2,Y+H/2).Work;
        return _world.Support(X,Y+H,W,work).HasValue;
    }
    public void DropThrough(double now)
    {
        var work = _world.Monitor(X+W/2,Y+H/2).Work;
        if (Y+H >= work.Bottom-1) return;
        Fall(now);
        _ignorePlatforms=true;
        _ignoredTop=Y+H;
    }
    public void Greet(double now){_greetAfter=now+12000;Perform(Behavior.Wave,now);}
    private void Choose(double now)
    {
        int n=Random.Shared.Next(100);
        if (_scheduleAction!=null && (_scheduleMode==ScheduleMode.Fixed || (_scheduleMode==ScheduleMode.Priority && n<65)))
        { PlayAction(_scheduleAction,now,automatic:true);return; }
        if (Package.Library != null)
        {
            if (_behavior != Behavior.Rest) Perform(Behavior.Rest,now);
            else if (n < 25) PlayAction(IdleEmotions[Random.Shared.Next(IdleEmotions.Length)],now,automatic:true);
            else Perform(n < 55 ? Behavior.Roam : Behavior.Rest,now);
            return;
        }
        Perform(n<40?Behavior.Roam:n<57?Behavior.Rest:n<68?Behavior.Wait:n<80?Behavior.Jump:n<88?Behavior.Play:n<94?Behavior.Wave:n<98?Behavior.Review:Behavior.Failed,now);
    }
    public void SetPaused(bool paused,double now){Config.Paused=paused;_vy=0;_drag=false;Perform(Behavior.Rest,now);if(paused)Window.SetFrame(Package.Preview);}
    
    private double MovementSeconds(double now,double dt)
        => _clip==null?dt:_clip.MovingMilliseconds(now-_poseStart-dt*1000,now-_poseStart)/1000;
    public double Tick(double now,double dt,DesktopWorld world,int speed)
    {
        if(Config.Paused) return 500;
        if(_drag) return Math.Clamp(Render(now),16,500);
        if (AdvanceCrossing(now,dt,speed)) return 16;
        if (_platform is { } previous)
        {
            _platform=world.Contact(previous,X,Y+H,W,DpiScale,dt);
            if (_platform is { } support) Y=support.Edge.Top-H;
            else Fall(now);
        }
        var work=world.Monitor(X+W/2,Y+H/2).Work;
        if (_throwing)
        {
            double elapsed = Math.Clamp((now-_physicsAt)/1000,0,.05);
            _physicsAt=now;
            while (_throwing && elapsed > 0)
            {
                double step=Math.Min(elapsed,1.0/120);
                StepThrow(now,step);
                elapsed-=step;
            }
            ApplyPosition();
            Render(now);
            return 16;
        }
        X=Math.Clamp(X,work.Left,Math.Max(work.Left,work.Right-W));
        Y=Math.Clamp(Y,work.Top,Math.Max(work.Top,work.Bottom-H));
        if(_behavior is not (Behavior.Jump or Behavior.Fall))
        {
            var support=world.Support(X,Y+H,W,work);
            if(support.HasValue)Y=support.Value-H;else Fall(now);
        }
        if(_behavior==Behavior.Roam)
        {
            X+=_direction*W*.65*(speed/100.0)*MovementSeconds(now,dt);
            if(X<=work.Left || X>=work.Right-W){X=Math.Clamp(X,work.Left,Math.Max(work.Left,work.Right-W));_direction=-_direction;SetPose(_direction<0?Pose.Left:Pose.Right,now);}
            if(!world.Support(X,Y+H,W,work).HasValue)Fall(now);
        }
        if(_behavior is Behavior.Jump or Behavior.Fall)
        {
            if(_behavior==Behavior.Jump) X=Math.Clamp(X+_direction*W*.38*(speed/100.0)*dt,work.Left,Math.Max(work.Left,work.Right-W));
            // Airborne time starts at release or takeoff and includes delayed render callbacks.
            double airborneDt = Math.Max(0, (now - _physicsAt) / 1000);
            _physicsAt = now;
            double old=Y+H; double next=Y+FallDistance(ref _vy,airborneDt,DpiScale);
            if(next<work.Top){next=work.Top;_vy=0;}
            if (_behavior == Behavior.Jump && _vy >= 0 && Package.Library is { } library && CurrentAction != "fall")
                StartClip(library.Pick("fall"),now);
            var landing=_vy>=0?world.Landing(X,W,old,next+H,work, _ignorePlatforms ? _ignoredTop : null):null;
            if(landing.HasValue){Y=landing.Value-H;Perform(Behavior.Rest,now);}else Y=next;
        }
        else if(now>=_until) Choose(now);
        _platform = _behavior is Behavior.Jump or Behavior.Fall ? null : world.PlatformAt(X,Y+H,W);
        if (_platform.HasValue) ContactWindow=_platform.Value.Window;
        else if (_behavior!=Behavior.Fall) ContactWindow=IntPtr.Zero;
        ApplyPosition(); double frame=Render(now);
        return Moving?16:Math.Clamp(Math.Min(frame,_until-now),16,500);
    }
    // OpenPets launch and rebound coefficients, integrated against OfflinePets' window platforms.
    private void StepThrow(double now, double dt)
    {
        var work=_world.ThrowArea(X,Y,W,H);
        double scale=DpiScale;
        double drag=Math.Pow(.8,dt);
        _throwVx*=drag;
        if (_sliding) _throwVx*=Math.Pow(.02,dt);
        double right=Math.Max(work.Left,work.Right-W);
        double x=X+_throwVx*dt;
        if(x<work.Left || x>right)
        {
            x=2*Math.Clamp(x,work.Left,right)-x;
            _throwVx*=-.75;
        }
        X=Math.Clamp(x,work.Left,right);
        work=_world.ThrowArea(X,Y,W,H);
        if(_sliding && _world.Support(X,Y+H,W,work) is double surface)
        {
            Y=surface-H;
            if(Math.Abs(_throwVx)<40*scale) Perform(Behavior.Rest,now);
            return;
        }
        _sliding=false;
        _vy=Math.Min(_vy*drag+8600*scale*dt,3000*scale);
        double next=Y+_vy*dt;
        if(next<work.Top)
        {
            next=Math.Min(work.Top+(work.Top-next),Math.Max(work.Top,work.Bottom-H));
            _vy=Math.Abs(_vy)*.75;
        }
        if(_vy>=0 && Package.Library is { } library && CurrentAction!="fall") StartClip(library.Pick("fall"),now);
        var hit=_vy>=0 ? _world.Landing(X,W,Y+H,next+H,work) : null;
        if(hit.HasValue)
        {
            next=hit.Value-H;
            _throwVx*=.7;
            _vy*=-.5;
            if(-_vy<350*scale)
            {
                _vy=0;
                _sliding=true;
                // Keep the same airborne clip through the skid. Rest selects neutral once settled.
            }
        }
        Y=next;
    }
    private double Render(double now)
    {
        if (_clip != null && _clipFrames != null)
        {
            bool walking = !_drag && _behavior == Behavior.Roam;
            bool facesRight = Package.Library!.Id == "maltese";
            Window.SetMirrored(walking && ((_direction > 0) != facesRight));
            double clipElapsed = now - _poseStart;
            if (_clip.Action == "work") clipElapsed = Math.Max(0, clipElapsed) % _clip.Duration;
            int i = _clip.PlaybackIndex(clipElapsed, out double next, walking);
            Window.SetFrame(_clipFrames[i]);
            return next;
        }
        var a=PetPackage.Spec(_pose);double step=(double)a.DurationMs/a.Frames;
        double elapsed=Math.Max(0,now-_poseStart);int index=(int)(elapsed%a.DurationMs/step);index=Math.Min(a.Frames-1,index);
        Window.SetFrame(Package.Frame(_pose,index));return step-(elapsed%step);
    }
    // Shell close requests must not destroy a window that is still in the pet manager.
    private void KeepManagedWindowOpen(object? sender,System.ComponentModel.CancelEventArgs e) => e.Cancel=true;
    public void Dispose()
    {
        Window.Closing -= KeepManagedWindowOpen;
        Window.Detach();
        if(!Window.IsClosed) Window.Close();
    }
}
internal static class Clock { private static readonly System.Diagnostics.Stopwatch Watch=System.Diagnostics.Stopwatch.StartNew(); public static double Now=>Watch.Elapsed.TotalMilliseconds; }
