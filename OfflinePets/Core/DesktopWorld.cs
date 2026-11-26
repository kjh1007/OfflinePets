using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace OfflinePets.Core;

internal readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool Overlaps(double x, double width) => x + width * .72 > Left && x + width * .28 < Right;
}
internal readonly record struct DesktopMonitor(PixelRect Bounds, PixelRect Work);
internal static class Native
{
    [StructLayout(LayoutKind.Sequential)] internal struct RECT { public int Left,Top,Right,Bottom; public PixelRect Value => new(Left,Top,Right,Bottom); }
    [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int X,Y; }
    internal delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd,out RECT r);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd,IntPtr insertAfter,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc callback,IntPtr data);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] internal static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] internal static extern IntPtr GetDesktopWindow();
    internal const int ExtendedStyle = -20, ToolWindow = 0x80, AppWindow = 0x40000;
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")] internal static extern int SetWindowLong(IntPtr hwnd,int index,int value);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] internal static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] internal static extern int DwmRect(IntPtr hwnd,int attr,out RECT value,int size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] internal static extern int DwmInt(IntPtr hwnd,int attr,out int value,int size);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool GetClientRect(IntPtr hwnd,out RECT rect);
    [DllImport("user32.dll")] internal static extern bool ClientToScreen(IntPtr hwnd,ref POINT point);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder buffer,int capacity);
    internal const uint MoveFlags = 0x0001 | 0x0004 | 0x0010 | 0x0200; // NOSIZE | NOZORDER | NOACTIVATE | NOOWNERZORDER
}

internal sealed class DesktopWorld
{
    private DesktopMonitor[] _monitors = Array.Empty<DesktopMonitor>();
    internal readonly record struct Platform(IntPtr Window, PixelRect Bounds, PixelRect Edge);
    private readonly List<Platform> _platforms = new();

    public Platform? PlatformAt(double x, double bottom, double width)
    {
        foreach (var platform in _platforms)
            if (Math.Abs(platform.Edge.Top - bottom) <= 5 && platform.Edge.Overlaps(x, width))
                return platform;
        return null;
    }

    // Poll only the supporting window between the regular desktop scans. Re-enumerate
    // on a geometry change so occluded and resized portions of its edge stay correct.
    public void RefreshContact(IntPtr handle)
    {
        if (handle==IntPtr.Zero) return;
        foreach (var platform in _platforms)
        {
            if (platform.Window!=handle) continue;
            if (!Native.IsWindowVisible(handle) || Native.IsIconic(handle) ||
                (Native.DwmRect(handle,9,out var rect,16)!=0 && !Native.GetWindowRect(handle,out rect)) ||
                rect.Value!=platform.Bounds)
                Scan(true);
            return;
        }
    }

    public Platform? Contact(Platform previous,double x,double bottom,double width,double scale,double dt)
    {
        foreach (var current in _platforms)
            if (current.Window==previous.Window && KeepsContact(current.Edge,x,bottom,width,scale,dt))
                return current;
        return null;
    }

    internal static bool KeepsContact(PixelRect edge,double x,double bottom,double width,double scale,double dt)
        => edge.Overlaps(x,width) && edge.Top-bottom <= Math.Max(1,90*scale*dt);

    public PixelRect ThrowArea(double x,double y,double width,double height)
    {
        var current=Monitor(x+width/2,y+height/2);
        return CrossDisplayRoaming ? ThrowArea(current,_monitors,x,y,width,height) : current.Work;
    }

    internal static PixelRect ThrowArea(DesktopMonitor current,DesktopMonitor[] screens,double x,double y,double w,double h)
    {
        var a=current.Bounds;
        var limits=current.Work;
        int left=limits.Left,right=limits.Right,top=limits.Top,bottom=limits.Bottom;
        foreach (var screen in screens)
        {
            var b=screen.Bounds;
            if (!SharedPassage(a,b,w,h)) continue;
            if (a.Right==b.Left || b.Right==a.Left)
            {
                int lo=Math.Max(current.Work.Top,screen.Work.Top), hi=Math.Min(current.Work.Bottom,screen.Work.Bottom);
                if (y<lo || y+h>hi) continue;
                if (a.Right==b.Left) right=screen.Work.Right; else left=screen.Work.Left;
                if ((x<a.Left && b.Right==a.Left) || (x+w>a.Right && b.Left==a.Right))
                { top=Math.Max(top,lo);bottom=Math.Min(bottom,hi); }
            }
            else
            {
                int lo=Math.Max(current.Work.Left,screen.Work.Left), hi=Math.Min(current.Work.Right,screen.Work.Right);
                if (x<lo || x+w>hi) continue;
                if (a.Bottom==b.Top) bottom=screen.Work.Bottom; else top=screen.Work.Top;
                if ((y<a.Top && b.Bottom==a.Top) || (y+h>a.Bottom && b.Top==a.Bottom))
                { left=Math.Max(left,lo);right=Math.Min(right,hi); }
            }
        }
        return new(left,top,right,bottom);
    }
    public bool CrossDisplayRoaming { get; set; }
    internal static bool SharedPassage(PixelRect a, PixelRect b, double width, double height)
    {
        if (width > Math.Min(a.Width,b.Width) || height > Math.Min(a.Height,b.Height)) return false;
        if (a.Right == b.Left || b.Right == a.Left)
            return Math.Min(a.Bottom,b.Bottom)-Math.Max(a.Top,b.Top) >= height;
        return (a.Bottom == b.Top || b.Bottom == a.Top)
            && Math.Min(a.Right,b.Right)-Math.Max(a.Left,b.Left) >= width;
    }

    public DesktopMonitor? Neighbor(DesktopMonitor from, double width, double height)
    {
        DesktopMonitor? selected = null;
        int count = 0;
        foreach (var candidate in _monitors)
            if (SharedPassage(from.Bounds,candidate.Bounds,width,height) &&
                candidate.Work.Width >= width && candidate.Work.Height >= height &&
                Random.Shared.Next(++count)==0)
                selected = candidate;
        return selected;
    }

    public void RefreshMonitors()
    {
        var screens=Forms.Screen.AllScreens;
        _monitors=new DesktopMonitor[screens.Length];
        for(int i=0;i<screens.Length;i++) { var b=screens[i].Bounds; var w=screens[i].WorkingArea; _monitors[i]=new(new(b.Left,b.Top,b.Right,b.Bottom),new(w.Left,w.Top,w.Right,w.Bottom)); }
    }
    public DesktopMonitor Monitor(double x,double y)
    {
        if(_monitors.Length==0) RefreshMonitors();
        if(_monitors.Length==0) return new(new(0,0,1920,1080),new(0,0,1920,1040));
        var best=_monitors[0]; double distance=double.PositiveInfinity;
        foreach(var m in _monitors)
        {
            var b=m.Bounds; double dx=x-Math.Clamp(x,b.Left,b.Right-1),dy=y-Math.Clamp(y,b.Top,b.Bottom-1); double d=dx*dx+dy*dy;
            if(d<distance){distance=d;best=m;}
        }
        return best;
    }
    internal static PixelRect? FullscreenClient(IntPtr hwnd)
    {
        if(hwnd==IntPtr.Zero || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) ||
           hwnd==Native.GetDesktopWindow() || hwnd==Native.GetShellWindow()) return null;
        var name=new System.Text.StringBuilder(128);
        Native.GetClassName(hwnd,name,name.Capacity);
        if(name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return null;
        // Normal maximized windows can extend outside the screen; compare their client area instead.
        if(!Native.GetClientRect(hwnd,out var client)) return null;
        var origin=new Native.POINT();
        if(!Native.ClientToScreen(hwnd,ref origin)) return null;
        return new PixelRect(origin.X,origin.Y,origin.X+client.Right,origin.Y+client.Bottom);
    }
    internal static bool CoversMonitor(PixelRect? client,PixelRect bounds) =>
        client is PixelRect c && c.Left<=bounds.Left+1 && c.Top<=bounds.Top+1 &&
        c.Right>=bounds.Right-1 && c.Bottom>=bounds.Bottom-1;

    public void Scan(bool enabled)
    {
        _platforms.Clear(); if(!enabled) return;
        IntPtr shell=Native.GetShellWindow(), desktop=Native.GetDesktopWindow();
        uint own=(uint)Environment.ProcessId;
        var above=new List<PixelRect>(64);
        Native.EnumWindows((hwnd,_)=>
        {
            if(above.Count>=256) return false;
            if(hwnd==shell || hwnd==desktop || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd)) return true;
            Native.GetWindowThreadProcessId(hwnd,out uint pid); if(pid==own || pid==0) return true;
            if((Native.GetWindowLong(hwnd,-20)&0x80)!=0) return true; // tool windows
            if(Native.DwmInt(hwnd,14,out int cloaked,4)==0 && cloaked!=0) return true;
            if(Native.DwmRect(hwnd,9,out var r,16)!=0 && !Native.GetWindowRect(hwnd,out r)) return true;
            var rect=r.Value; if(rect.Width<100 || rect.Height<70) return true;
            var m=Monitor((rect.Left+rect.Right)*.5,rect.Top+1);
            // Ignore maximized/fullscreen windows as landing surfaces; keep them as occluders.
            if(rect.Top>m.Work.Top+8 && rect.Top<m.Work.Bottom-24)
            {
                // Split top edge where higher windows obscure it. Rectangles are collected in Z order.
                var segments=new List<(int L,int R)>{(rect.Left,rect.Right)};
                foreach(var cover in above)
                {
                    if(cover.Top>rect.Top || cover.Bottom<=rect.Top) continue;
                    for(int i=segments.Count-1;i>=0;i--)
                    {
                        var s=segments[i]; if(cover.Right<=s.L || cover.Left>=s.R) continue;
                        segments.RemoveAt(i);
                        if(cover.Left>s.L) segments.Add((s.L,cover.Left));
                        if(cover.Right<s.R) segments.Add((cover.Right,s.R));
                    }
                    if(segments.Count==0) break;
                }
                foreach(var s in segments) if(s.R-s.L>=24) _platforms.Add(new(hwnd,rect,new(s.L,rect.Top,s.R,rect.Bottom)));
            }
            above.Add(rect); return true;
        },IntPtr.Zero);
    }
    public double? Support(double x,double bottom,double width,PixelRect work)
    {
        if(Math.Abs(bottom-work.Bottom)<=5) return work.Bottom;
        foreach(var platform in _platforms) { var p=platform.Edge; if(p.Top>=work.Top && p.Top<=work.Bottom && Math.Abs(p.Top-bottom)<=5 && p.Overlaps(x,width)) return p.Top; }
        return null;
    }
    public double? Landing(double x,double width,double oldBottom,double newBottom,PixelRect work,double? ignoredTop=null)
    {
        double? result=null;
        if(newBottom>=work.Bottom) result=work.Bottom;
        foreach(var platform in _platforms)
        {
            var p=platform.Edge;
            if(ignoredTop.HasValue && Math.Abs(p.Top-ignoredTop.Value)<=1) continue;
            if(p.Top<=work.Top || p.Top>work.Bottom || !p.Overlaps(x,width)) continue;
            if(p.Top>=oldBottom-1 && p.Top<=newBottom && (!result.HasValue || p.Top<result.Value)) result=p.Top;
        }
        return result;
    }
}
