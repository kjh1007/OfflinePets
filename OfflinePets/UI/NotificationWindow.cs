using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OfflinePets.Core;
using Clock = OfflinePets.Core.Clock;

namespace OfflinePets.UI;

internal sealed class NotificationWindow : Window
{
    private readonly DueAlert _due;
    private readonly PetInstance _pet;
    private readonly Func<bool> _valid;
    private readonly Action _fallback;
    // Normal follows the existing pet; enlarged alerts target the foreground monitor.
    internal static System.Windows.Forms.Screen TargetScreen(AlertStrength strength,PetInstance pet)
        =>strength!=AlertStrength.Normal && Native.GetForegroundWindow()!=IntPtr.Zero
            ?System.Windows.Forms.Screen.FromHandle(Native.GetForegroundWindow())
            :System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)(pet.X+pet.W/2),(int)(pet.Y+pet.H/2)));
    private readonly DispatcherTimer _timer=new(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(16)};
    private double? _shownAt;
    private bool _started,_soundPlayed,_returning;
    private System.Windows.Forms.Screen? _screen;
    private readonly int _seconds;
    private IntPtr _handle;
    public NotificationWindow(DueAlert due,PetInstance pet,Func<bool> valid,Action fallback)
    {
        _due=due;_pet=pet;_valid=valid;_fallback=fallback;
        _seconds=due.Alert.Strength switch{AlertStrength.Normal=>5,AlertStrength.Emphasis=>8,_=>10};
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
        ShowInTaskbar=false;ShowActivated=false;Topmost=true;WindowStartupLocation=WindowStartupLocation.Manual;
        SizeToContent=SizeToContent.WidthAndHeight;
        var panel=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
        panel.Children.Add(BubbleView.Create(due.Text,due.Alert.Strength));
        if(due.Alert.Strength!=AlertStrength.Normal)
        {
            var scale=new ScaleTransform(.75,.75);panel.RenderTransformOrigin=new Point(.5,.5);panel.RenderTransform=scale;
            var anim=new DoubleAnimation(.75,1,TimeSpan.FromMilliseconds(260)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,anim);scale.BeginAnimation(ScaleTransform.ScaleYProperty,anim);
        }
        Content=panel;
        SourceInitialized+=(_,_)=>{
            _handle=new WindowInteropHelper(this).Handle;
            int style=Native.GetWindowLong(_handle,Native.ExtendedStyle);
            Native.SetWindowLong(_handle,Native.ExtendedStyle,(style|Native.ToolWindow|0x08000000)&~Native.AppWindow);
        };
        MouseLeftButtonUp+=(_,_)=>Close();
        _timer.Tick+=Tick;Closed+=(_,_)=>{_timer.Stop();_timer.Tick-=Tick;if(_started)_pet.EndScheduleAlert();};
    }
    public void ShowAt()
    {
        // Start invisible until native pixel placement is calculated, including negative monitor coordinates.
        _screen=TargetScreen(_due.Alert.Strength,_pet);
        _started=_pet.BeginScheduleAlert(_due,_screen.WorkingArea,Clock.Now);
        if(!_started)throw new InvalidOperationException("No available notification pet.");
        Opacity=0;Show();UpdateLayout();
        Advance();_timer.Start();
    }
    private System.Windows.Forms.Screen ScreenNow()=>_screen??TargetScreen(_due.Alert.Strength,_pet);
    private void Place()
    {
        if(!Native.GetWindowRect(_handle,out var r))return;
        int width=r.Right-r.Left,height=r.Bottom-r.Top;
        var area=ScreenNow().WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this);
        double maxW=area.Width/dpi.DpiScaleX,maxH=area.Height/dpi.DpiScaleY;
        if(Math.Abs(MaxWidth-maxW)>.5)MaxWidth=maxW;
        if(Math.Abs(MaxHeight-maxH)>.5)MaxHeight=maxH;
        int x=(int)(_pet.X+(_pet.W-width)/2),y=(int)_pet.Y-height-6;
        if(y<area.Top)y=(int)(_pet.Y+_pet.H+6);
        x=Math.Clamp(x,area.Left,Math.Max(area.Left,area.Right-width));y=Math.Clamp(y,area.Top,Math.Max(area.Top,area.Bottom-height));
        if(r.Left!=x || r.Top!=y)Native.SetWindowPos(_handle,IntPtr.Zero,x,y,0,0,Native.MoveFlags);
    }
    private void Advance()
    {
        double now=Clock.Now;
        if(_returning){if(_pet.AdvanceScheduleReturn(now))Close();return;}
        if(!_pet.AdvanceScheduleAlert(now))return;
        Place();
        if(_shownAt==null)
        {
            _shownAt=now;Opacity=1;
            if(_due.Alert.Sound && !_soundPlayed){_soundPlayed=true;System.Media.SystemSounds.Asterisk.Play();}
        }
        if(now-_shownAt.Value>=_seconds*1000)
        {
            Opacity=0;_returning=true;_pet.BeginScheduleReturn(now);
            if(!_pet.Alerting)Close();
        }
    }
    private void Tick(object? sender,EventArgs e)
    {
        try
        {
            var bounds=ScreenNow().Bounds;
            if(!_valid() || !_pet.Alerting || DesktopWorld.CoversMonitor(DesktopWorld.FullscreenClient(Native.GetForegroundWindow()),new PixelRect(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom)))
            {try{if(_shownAt==null)_fallback();}finally{Close();}return;}
            Advance();
        }
        catch(Exception ex){ScheduleDiagnostics.Record("display",ex);try{if(_shownAt==null)_fallback();}finally{Close();}}
    }
}
