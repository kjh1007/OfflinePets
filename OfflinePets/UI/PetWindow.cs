using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OfflinePets.Core;

namespace OfflinePets.UI;

internal sealed class PetWindow : Window
{
    private readonly Image _image;
    internal IntPtr Handle { get; private set; }
    internal bool IsClosed { get; private set; }
    internal Action? Clicked, MenuRequested, DragStarted, MetricsChanged;
    internal Action<Vector>? DragEnded;
    private readonly DragVelocity _velocity = new();
    internal Action<int,int>? DragMoved;
    private bool _pressed,_dragging;
    private Native.POINT _down;
    private int _startX,_startY;
    private readonly double _aspect;
    public PetWindow(int size,bool topmost,double aspect=208.0/192)
    {
        _aspect=aspect; Width=size; Height=size*aspect; WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true; Background=Brushes.Transparent; ShowInTaskbar=false; ShowActivated=false; Topmost=topmost;
        WindowStartupLocation=WindowStartupLocation.Manual; Left=0;Top=0;
        _image=new Image { Stretch=Stretch.Fill, SnapsToDevicePixels=true, UseLayoutRounding=true };
        RenderOptions.SetBitmapScalingMode(_image,BitmapScalingMode.HighQuality);
        _image.RenderTransformOrigin = new Point(.5, .5);
        _image.RenderTransform = _facing;
        Content=_image;
        SourceInitialized+=(_,_)=>
        {
            Handle=new WindowInteropHelper(this).Handle;
            // Set shell visibility before the first Show, preserving transparency and topmost styles.
            int styles=Native.GetWindowLong(Handle,Native.ExtendedStyle);
            Native.SetWindowLong(Handle,Native.ExtendedStyle,(styles | Native.ToolWindow) & ~Native.AppWindow);
            HwndSource.FromHwnd(Handle)?.AddHook(OnWindowMessage);
        };
        Closed+=(_,_)=>{IsClosed=true;Handle=IntPtr.Zero;};
        SizeChanged+=(_,_)=>MetricsChanged?.Invoke();
        DpiChanged+=(_,_)=>Dispatcher.BeginInvoke(new Action(()=>MetricsChanged?.Invoke()));
        MouseLeftButtonDown+=OnDown; MouseMove+=OnMove; MouseLeftButtonUp+=OnUp;
        LostMouseCapture+=(_,_)=>Finish(false);
        MouseRightButtonUp+=(_,e)=>{ e.Handled=true; MenuRequested?.Invoke(); };
    }
    private bool _behindFullscreen;
    internal void UpdateLayer(bool alwaysOnTop,bool behindFullscreen)
    {
        bool top=alwaysOnTop && !behindFullscreen;
        if(Topmost!=top) Topmost=top;
        if (Handle != IntPtr.Zero && IsVisible && HasTopmostStyle() != top)
            Native.SetWindowPos(Handle, new IntPtr(top ? -1 : -2), 0, 0, 0, 0, 0x0213);
        // Demotion alone can leave the pet first among normal windows.
        if(behindFullscreen && !_behindFullscreen && Handle!=IntPtr.Zero)
            Native.SetWindowPos(Handle,new IntPtr(1),0,0,0,0,0x0001|0x0002|0x0010|0x0200);
        _behindFullscreen=behindFullscreen;
    }
    private bool _restorePending;
    private IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int PositionChanged = 0x0047;
        if (message == PositionChanged && IsVisible && Topmost && !_restorePending && !HasTopmostStyle())
        {
            _restorePending = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _restorePending = false;
                if (Handle != IntPtr.Zero && IsVisible && Topmost && !HasTopmostStyle())
                    Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
            }));
        }
        return IntPtr.Zero;
    }
    private bool HasTopmostStyle() => (Native.GetWindowLong(Handle, -20) & 0x0008) != 0;
    public void SetSize(int size){Width=size;Height=size*_aspect;}
    private readonly ScaleTransform _facing = new ScaleTransform(1, 1);
    public void SetMirrored(bool mirrored)
    {
        double x = mirrored ? -1 : 1;
        if (_facing.ScaleX != x) _facing.ScaleX = x;
    }
    public void SetFrame(BitmapSource frame){if(!ReferenceEquals(_image.Source,frame)) _image.Source=frame;}
    public bool MovePixels(int x,int y)=>Handle!=IntPtr.Zero && Native.SetWindowPos(Handle,IntPtr.Zero,x,y,0,0,Native.MoveFlags);
    private void OnDown(object sender,MouseButtonEventArgs e)
    {
        if(!Native.GetCursorPos(out _down) || !Native.GetWindowRect(Handle,out var rect)) return;
        _velocity.Begin(Clock.Now,new Point(_down.X,_down.Y));
        _startX=rect.Left;_startY=rect.Top;_pressed=CaptureMouse();_dragging=false;e.Handled=true;
    }
    private void OnMove(object sender,MouseEventArgs e)
    {
        if(!_pressed || !Native.GetCursorPos(out var p)) return;
        _velocity.Sample(Clock.Now,new Point(p.X,p.Y));
        int dx=p.X-_down.X,dy=p.Y-_down.Y;
        if(!_dragging && Math.Abs(dx)+Math.Abs(dy)>=5){_dragging=true;DragStarted?.Invoke();}
        if(_dragging) DragMoved?.Invoke(_startX+dx,_startY+dy);
    }
    private void OnUp(object sender,MouseButtonEventArgs e){if(!_pressed)return;Finish(true);e.Handled=true;}
    private void Finish(bool click)
    {
        if(!_pressed)return; bool drag=_dragging;_pressed=false;_dragging=false;
        if(IsMouseCaptured) ReleaseMouseCapture();
        if(drag)
        {
            if(click && Native.GetCursorPos(out var cursor))
            {
                _velocity.Sample(Clock.Now,new Point(cursor.X,cursor.Y));
                DragMoved?.Invoke(_startX+cursor.X-_down.X,_startY+cursor.Y-_down.Y);
            }
            DragEnded?.Invoke(click ? _velocity.Release(Clock.Now,VisualTreeHelper.GetDpi(this).DpiScaleX) : default);
        }
        else if(click) Clicked?.Invoke();
    }
    public void Detach()
    {
        _pressed=false;_dragging=false;if(IsMouseCaptured)ReleaseMouseCapture();
        Clicked=null;MenuRequested=null;DragStarted=null;DragEnded=null;DragMoved=null;MetricsChanged=null;
        _image.Source=null;ContextMenu=null;
    }
}
