using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OfflinePets.Core;

// Normalized visual bounds; cache by the immutable frame/clip, not the render tick.
internal static class SpriteVisualBounds
{
    private sealed record Bounds(Rect Rect);
    private static readonly ConditionalWeakTable<BitmapSource,Bounds> FrameCache=new();
    private static readonly ConditionalWeakTable<BitmapSource[],Bounds> ClipCache=new();
    internal static Rect Of(BitmapSource source)=>FrameCache.GetValue(source,s=>new(Measure(s))).Rect;
    private static Rect Measure(BitmapSource source)
    {
        int w=source.PixelWidth,h=source.PixelHeight;
        var bitmap=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        var pixels=new byte[checked(w*h*4)];bitmap.CopyPixels(pixels,w*4,0);
        var xs=new int[w];var ys=new int[h];int total=0;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            if(pixels[(y*w+x)*4+3]>=32){xs[x]++;ys[y]++;total++;}
        if(total==0)return Rect.Empty;
        // Ignore sparse isolated effects and alpha fringe, without relying on pet-specific padding.
        int trim=total/100;
        int Edge(int[] counts,bool reverse)
        {
            int sum=0;
            for(int i=0;i<counts.Length;i++)
            {
                int j=reverse?counts.Length-1-i:i;
                sum+=counts[j];if(sum>trim)return j;
            }
            return reverse?counts.Length-1:0;
        }
        int left=Edge(xs,false),right=Edge(xs,true),top=Edge(ys,false),bottom=Edge(ys,true);
        return new Rect((double)left/w,(double)top/h,(double)(right-left+1)/w,(double)(bottom-top+1)/h);
    }
    internal static Rect Stable(BitmapSource[] frames)=>ClipCache.GetValue(frames,f=>
    {
        var visible=f.Select(Of).Where(b=>!b.IsEmpty).ToArray();
        if(visible.Length==0)return new Bounds(new Rect(0,0,1,1));
        double Quantile(Func<Rect,double> get,double fraction)
        {
            var sorted=visible.Select(get).OrderBy(x=>x).ToArray();
            return sorted[(int)Math.Round((sorted.Length-1)*fraction)];
        }
        double l=Quantile(rect=>rect.Left,.5),r=Quantile(rect=>rect.Right,.5);
        double t=Quantile(rect=>rect.Top,.15),b=Quantile(rect=>rect.Bottom,.85);
        return new Bounds(new Rect(l,t,Math.Max(.01,r-l),Math.Max(.01,b-t)));
    }).Rect;
    // Exact alpha extent for the static bubble art, including the small tail.
    internal static Rect Artwork(BitmapSource source)
    {
        int w=source.PixelWidth,h=source.PixelHeight;
        var bitmap=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        var pixels=new byte[checked(w*h*4)];bitmap.CopyPixels(pixels,w*4,0);
        int l=w,t=h,r=-1,b=-1;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            if(pixels[(y*w+x)*4+3]>=32){l=Math.Min(l,x);t=Math.Min(t,y);r=Math.Max(r,x);b=Math.Max(b,y);}
        return r<l?new Rect(0,0,1,1):new Rect((double)l/w,(double)t/h,(double)(r-l+1)/w,(double)(b-t+1)/h);
    }
}
