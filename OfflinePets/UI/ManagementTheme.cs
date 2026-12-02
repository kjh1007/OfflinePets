using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Controls;
using Microsoft.Win32;

namespace OfflinePets.UI;

// Management windows only: never attach to the transparent pet or notification HWNDs.
internal static class ManagementTheme
{
    internal static void Attach(Window window)
    {
        window.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source=new Uri("pack://application:,,,/OfflinePets;component/UI/ManagementTheme.xaml",UriKind.Absolute)
        });
        window.SetResourceReference(Window.BackgroundProperty,"PetBackground");
        window.SetResourceReference(Window.ForegroundProperty,"PetText");
        window.UseLayoutRounding=true;
        window.SnapsToDevicePixels=true;
        void Refresh()=>ApplyBackdrop(window);
        window.SourceInitialized+=(_,_)=>Refresh();
        window.Activated+=(_,_)=>Refresh();
        System.ComponentModel.PropertyChangedEventHandler changed=(_,e)=>
        {
            if(e.PropertyName==nameof(SystemParameters.HighContrast) || e.PropertyName==nameof(SystemParameters.IsRemoteSession))
                window.Dispatcher.BeginInvoke(new Action(()=>{if(window.IsLoaded)Refresh();}));
        };
        SystemParameters.StaticPropertyChanged+=changed;
        window.Closed+=(_,_)=>SystemParameters.StaticPropertyChanged-=changed;
        ApplyPalette(window);
    }

    internal static void UsePrimary(Button button)=>button.SetResourceReference(FrameworkElement.StyleProperty,"PetPrimary");
    internal static void UseDanger(Button button)=>button.SetResourceReference(FrameworkElement.StyleProperty,"PetDangerButton");
    internal static Border Card(UIElement content,bool glass=false)
    {
        var card=new Border{Child=content};card.SetResourceReference(FrameworkElement.StyleProperty,glass?"PetGlassCard":"PetCard");return card;
    }
    internal static void Muted(TextBlock text)=>text.SetResourceReference(TextBlock.ForegroundProperty,"PetMuted");
    private static readonly string[] PaletteKeys={"PetBackground","PetSurface","PetGlass","PetText","PetMuted","PetField","PetLine","PetAccent","PetAccentHover","PetSelected","PetOnAccent","PetDanger"};
    private static void ApplyPalette(Window window)
    {
        foreach(var key in PaletteKeys)window.Resources.Remove(key);
        if(!SystemParameters.HighContrast)return;
        Brush[] colors={SystemColors.WindowBrush,SystemColors.WindowBrush,SystemColors.WindowBrush,SystemColors.WindowTextBrush,SystemColors.WindowTextBrush,
            SystemColors.ControlBrush,SystemColors.WindowTextBrush,SystemColors.HighlightBrush,SystemColors.HighlightBrush,SystemColors.WindowBrush,
            SystemColors.HighlightTextBrush,SystemColors.WindowTextBrush};
        for(int i=0;i<PaletteKeys.Length;i++)window.Resources[PaletteKeys[i]]=colors[i];
    }
    internal static bool CanUseBackdrop(bool highContrast,bool remote,bool transparency,bool accelerated,bool supported)
        => !highContrast && !remote && transparency && accelerated && supported;
    private static bool TransparencyEnabled()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","EnableTransparency",1) is int value && value!=0;
        }
        catch{return false;}
    }
    private static void ApplyBackdrop(Window window)
    {
        ApplyPalette(window);
        var source=PresentationSource.FromVisual(window) as HwndSource;
        if(source?.CompositionTarget==null)return;
        bool supported=OperatingSystem.IsWindowsVersionAtLeast(10,0,22621);
        if(!supported)return;
        var handle=source.Handle;
        bool allowed=CanUseBackdrop(SystemParameters.HighContrast,SystemParameters.IsRemoteSession,TransparencyEnabled(),
            (RenderCapability.Tier>>16)>0,supported);
        try
        {
            // DWMWA_SYSTEMBACKDROP_TYPE=38; DWMSBT_TRANSIENTWINDOW=3 (desktop acrylic).
            int mode=allowed?3:1;
            var margins=new Margins{Left=allowed?-1:0,Right=allowed?-1:0,Top=allowed?-1:0,Bottom=allowed?-1:0};
            if(allowed && DwmSetWindowAttribute(handle,38,ref mode,sizeof(int))==0 && DwmExtendFrameIntoClientArea(handle,ref margins)==0)
            {
                source.CompositionTarget.BackgroundColor=Colors.Transparent;
                window.Background=Brushes.Transparent;
                int round=2;DwmSetWindowAttribute(handle,33,ref round,sizeof(int));
                return;
            }
            mode=1;DwmSetWindowAttribute(handle,38,ref mode,sizeof(int));
            margins=new Margins();DwmExtendFrameIntoClientArea(handle,ref margins);
        }
        catch(Exception ex) when(ex is DllNotFoundException or EntryPointNotFoundException or COMException)
        { System.Diagnostics.Trace.TraceWarning("Management backdrop: "+ex.Message); }
        window.SetResourceReference(Window.BackgroundProperty,"PetBackground");
        // Solid HWND background for unsupported/disabled modes.
        if(window.Background is SolidColorBrush solid)source.CompositionTarget.BackgroundColor=solid.Color;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left,Right,Top,Bottom; }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
}
