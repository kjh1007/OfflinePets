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
    private readonly System.Drawing.Point _monitorAnchor;
    private readonly bool _legacyMotion;
    internal static System.Windows.Forms.Screen TargetScreen(AlertStrength strength,PetInstance pet)
        =>strength==AlertStrength.Normal
        ? System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)(pet.X+pet.W/2),(int)(pet.Y+pet.H/2)))
        : System.Windows.Forms.Screen.FromHandle(Native.GetForegroundWindow());
    private readonly DispatcherTimer _timer=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(40)};
    private readonly Image _image=new(){Stretch=Stretch.Uniform};
    private readonly SpriteClip? _clip;
    private readonly BitmapSource[]? _frames;
    private readonly double _start=Clock.Now;
    private readonly int _seconds;
    private IntPtr _handle;
    public NotificationWindow(DueAlert due,PetInstance pet,Func<bool> valid,Action fallback)
    {
        _due=due;_pet=pet;_valid=valid;_fallback=fallback;
        var bounds=TargetScreen(due.Alert.Strength,pet).Bounds;
        _monitorAnchor=new System.Drawing.Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2);
        _seconds=due.Alert.Strength switch{AlertStrength.Normal=>5,AlertStrength.Emphasis=>8,_=>10};
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
        ShowInTaskbar=false;ShowActivated=false;Topmost=true;WindowStartupLocation=WindowStartupLocation.Manual;
        SizeToContent=SizeToContent.WidthAndHeight;
        var panel=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
        var text=new TextBlock{Text=due.Text,FontSize=due.Alert.Strength==AlertStrength.Focus?20:14,Foreground=Brushes.Black,
            TextWrapping=TextWrapping.Wrap,MaxWidth=270,TextAlignment=TextAlignment.Center};
        panel.Children.Add(new Border{Background=Brushes.White,BorderBrush=Brushes.SlateGray,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(12),Padding=new Thickness(14,9,14,9),Child=text});
        if(due.Alert.Strength!=AlertStrength.Normal)
        {
            var lib=pet.Package.Library;
            if(lib!=null)
            {
                _clip=lib.Pick(lib.Actions.Contains(due.Alert.Action)?due.Alert.Action:"neutral");
                _frames=_clip.Frames();_image.Source=_frames[0];
            }
            else{_legacyMotion=true;_image.Source=pet.Package.Frame(Pose.Idle,0);}
            double size=Math.Min(360,Math.Max(96,pet.Config.Size*(due.Alert.Strength==AlertStrength.Focus?2.5:1.5)));
            _image.Width=size;_image.Height=size*pet.Package.Aspect;
            RenderOptions.SetBitmapScalingMode(_image,BitmapScalingMode.HighQuality);
            panel.Children.Add(_image);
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
        _timer.Tick+=Tick;Closed+=(_,_)=>{_timer.Stop();_timer.Tick-=Tick;};
    }
    public void ShowAt()
    {
        // Start invisible until native pixel placement is calculated, including negative monitor coordinates.
        Opacity=0;Show();UpdateLayout();Place();Opacity=1;_timer.Start();
    }
    private System.Windows.Forms.Screen ScreenNow()=>_due.Alert.Strength==AlertStrength.Normal?TargetScreen(AlertStrength.Normal,_pet):System.Windows.Forms.Screen.FromPoint(_monitorAnchor);
    private void Place()
    {
        if(!Native.GetWindowRect(_handle,out var r))return;
        int width=r.Right-r.Left,height=r.Bottom-r.Top;
        var area=ScreenNow().WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this);
        double maxW=area.Width/dpi.DpiScaleX,maxH=area.Height/dpi.DpiScaleY;
        if(Math.Abs(MaxWidth-maxW)>.5)MaxWidth=maxW;
        if(Math.Abs(MaxHeight-maxH)>.5)MaxHeight=maxH;
        int x,y;
        if(_due.Alert.Strength==AlertStrength.Focus){x=area.Left+(area.Width-width)/2;y=area.Top+(area.Height-height)/2;}
        else if(_due.Alert.Strength==AlertStrength.Emphasis){x=area.Right-width-16;y=area.Bottom-height-16;}
        else{x=(int)(_pet.X+(_pet.W-width)/2);y=(int)_pet.Y-height-6;if(y<area.Top)y=(int)(_pet.Y+_pet.H+6);}
        x=Math.Clamp(x,area.Left,Math.Max(area.Left,area.Right-width));y=Math.Clamp(y,area.Top,Math.Max(area.Top,area.Bottom-height));
        if(r.Left!=x || r.Top!=y)Native.SetWindowPos(_handle,IntPtr.Zero,x,y,0,0,Native.MoveFlags);
    }
    private void Tick(object? sender,EventArgs e)
    {
        double elapsed=Clock.Now-_start;
        if(elapsed>=_seconds*1000){Close();return;}
        var bounds=ScreenNow().Bounds;
        if(!_valid() || DesktopWorld.CoversMonitor(DesktopWorld.FullscreenClient(Native.GetForegroundWindow()),new PixelRect(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom)))
        {try{_fallback();}finally{Close();}return;}
        if(_clip!=null && _frames!=null)_image.Source=_frames[_clip.IndexAt(elapsed%_clip.Duration,out _)];
        else if(_legacyMotion){var spec=PetPackage.Spec(Pose.Idle);_image.Source=_pet.Package.Frame(Pose.Idle,(int)(elapsed%spec.DurationMs/spec.DurationMs*spec.Frames));}
        Place();
    }
}
