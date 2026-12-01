using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OfflinePets.Core;

namespace OfflinePets.UI;

internal static class BubbleView
{
    internal static string AssetName(AlertStrength strength)=>strength switch
    {
        AlertStrength.Normal=>"bubble_oval_ivory",AlertStrength.Emphasis=>"bubble_cloud_sage",_=>"bubble_fluffy_blue"
    };
    internal static FrameworkElement Create(string message,AlertStrength strength)
    {
        // The approved PNG is used directly; scale the whole design uniformly.
        var source=new BitmapImage(new Uri("pack://application:,,,/Assets/UI/Bubbles/"+AssetName(strength)+".png"));
        var art=new Grid{Width=480,Height=224};
        var image=new Image{Source=source,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        art.Children.Add(image);
        var text=new TextBlock{Text=Regex.Replace(message,@"(?:\r?\n[ \t]*){3,}","\n\n"),FontFamily=new FontFamily("Malgun Gothic, Segoe UI"),FontWeight=FontWeights.SemiBold,
            Foreground=new SolidColorBrush(Color.FromRgb(54,52,48)),TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,
            Width=308,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        double size=26;
        for(;size>=10;size--)
        {
            text.FontSize=size;text.Measure(new Size(308,double.PositiveInfinity));
            if(text.DesiredSize.Height<=108)break;
        }
        art.Children.Add(new Viewbox{Child=text,Width=308,Height=108,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,0,26)});
        double width=strength switch{AlertStrength.Normal=>280,AlertStrength.Emphasis=>350,_=>420};
        if(message.Length>65)width=Math.Max(width,420);
        return new Viewbox{Child=art,Width=width,MaxWidth=480,Stretch=Stretch.Uniform};
    }
}
