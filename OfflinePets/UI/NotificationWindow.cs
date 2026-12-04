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
    private readonly StackPanel _panel;
    private FrameworkElement _bubble;
    private double _bodyWidth=-1;
    private bool? _below;
    public NotificationWindow(DueAlert due,PetInstance pet,Func<bool> valid,Action fallback)
    {
        _due=due;_pet=pet;_valid=valid;_fallback=fallback;
        _seconds=due.Alert.Strength switch{AlertStrength.Normal=>5,AlertStrength.Emphasis=>8,_=>10};
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
        ShowInTaskbar=false;ShowActivated=false;Topmost=true;WindowStartupLocation=WindowStartupLocation.Manual;
        SizeToContent=SizeToContent.WidthAndHeight;
        var panel=_panel=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
        _bubble=BubbleView.Create(due.Text,due.Alert.Strength);
        panel.Children.Add(_bubble);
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
        var area=ScreenNow().WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this);
        double maxW=area.Width/dpi.DpiScaleX,maxH=area.Height/dpi.DpiScaleY;
        var body=_pet.AlertBodyBounds;
        if(body.IsEmpty)body=new Rect(0,0,1,1);
        double bodyWidth=_pet.W*body.Width/dpi.DpiScaleX;
        // Reserve a stable clip-level anchor; do not resize or reposition for each sprite frame.
        if(_bodyWidth<0 || Math.Abs(_bodyWidth-bodyWidth)>2)
        {
            _bodyWidth=bodyWidth;
            _bubble=BubbleView.Create(_due.Text,_due.Alert.Strength,bodyWidth);
            _panel.Children.Clear();_panel.Children.Add(_bubble);_below=null;
        }
        double fit=Math.Min(480,Math.Min(maxW,maxH*480/224));
        if(Math.Abs(_bubble.MaxWidth-fit)>.5)_bubble.MaxWidth=fit;
        if(!double.IsFinite(MaxWidth) || Math.Abs(MaxWidth-maxW)>.5)MaxWidth=maxW;
        if(!double.IsFinite(MaxHeight) || Math.Abs(MaxHeight-maxH)>.5)MaxHeight=maxH;
        UpdateLayout();
        if(!Native.GetWindowRect(_handle,out var r))return;
        int width=r.Right-r.Left,height=r.Bottom-r.Top;
        var art=BubbleView.VisibleBounds(_bubble);
        double gap=6*dpi.DpiScaleY;
        double center=_pet.X+_pet.W*(body.Left+body.Width/2);
        double top=_pet.Y+_pet.H*body.Top,bottom=_pet.Y+_pet.H*body.Bottom;
        var placement=BubblePlacement(area,width,height,art,center,top,bottom,gap);
        if(_below!=placement.Below)
        {
            _below=placement.Below;BubbleView.SetBelow(_bubble,placement.Below);
            _panel.RenderTransformOrigin=new Point(.5,placement.Below?1-art.Bottom:art.Bottom);
        }
        if(r.Left!=placement.X || r.Top!=placement.Y)
            Native.SetWindowPos(_handle,IntPtr.Zero,placement.X,placement.Y,0,0,Native.MoveFlags);
    }
    internal static (int X,int Y,bool Below) BubblePlacement(System.Drawing.Rectangle area,int width,int height,
        Rect art,double center,double top,double bottom,double gap)
    {
        // The tail is at the bottom of the original artwork; flip only the art if shown below.
        double above=top-gap-height*art.Bottom,below=bottom+gap-height*(1-art.Bottom);
        bool useBelow=above<area.Top && (below+height<=area.Bottom || area.Bottom-bottom>top-area.Top);
        int x=(int)Math.Round(center-width/2.0),y=(int)Math.Round(useBelow?below:above);
        return (Math.Clamp(x,area.Left,Math.Max(area.Left,area.Right-width)),
            Math.Clamp(y,area.Top,Math.Max(area.Top,area.Bottom-height)),useBelow);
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
