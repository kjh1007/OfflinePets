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
    // No jump source assets in this release. Keep the real pet and its normal position.
    internal static System.Windows.Forms.Screen TargetScreen(AlertStrength strength,PetInstance pet)
        =>System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)(pet.X+pet.W/2),(int)(pet.Y+pet.H/2)));
    private readonly DispatcherTimer _timer=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(40)};
    private readonly double _start=Clock.Now;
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
        _timer.Tick+=Tick;Closed+=(_,_)=>{_timer.Stop();_timer.Tick-=Tick;};
    }
    public void ShowAt()
    {
        // Start invisible until native pixel placement is calculated, including negative monitor coordinates.
        Opacity=0;Show();UpdateLayout();Place();Opacity=1;_timer.Start();
    }
    private System.Windows.Forms.Screen ScreenNow()=>TargetScreen(_due.Alert.Strength,_pet);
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
    private void Tick(object? sender,EventArgs e)
    {
        double elapsed=Clock.Now-_start;
        if(elapsed>=_seconds*1000){Close();return;}
        var bounds=ScreenNow().Bounds;
        if(!_valid() || DesktopWorld.CoversMonitor(DesktopWorld.FullscreenClient(Native.GetForegroundWindow()),new PixelRect(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom)))
        {try{_fallback();}finally{Close();}return;}
        Place();
    }
}
