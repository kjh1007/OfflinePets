using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using OfflinePets.Core;

namespace OfflinePets.UI;

internal sealed class UpdateHistoryWindow : Window
{
    public UpdateHistoryWindow(Window owner,string history,Version? available=null)
    {
        Owner=owner;Title=available==null?"OfflinePets · 업데이트 내역":"OfflinePets · 업데이트 안내";
        Width=590;Height=540;MinWidth=420;MinHeight=320;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        FontFamily=new FontFamily("Malgun Gothic, Segoe UI");FontSize=13;ManagementTheme.Attach(this);
        var root=new DockPanel{Margin=new Thickness(18)};
        var header=new StackPanel{Margin=new Thickness(0,0,0,12)};
        var headingText=new TextBlock{Text=available==null?"업데이트 내역":"새로운 버전이 출시되었습니다"};headingText.SetResourceReference(FrameworkElement.StyleProperty,"PetTitle");header.Children.Add(headingText);
        var version=new TextBlock{Text="현재 v"+ReleaseUpdate.Current.ToString(3)+(available==null?"":"  →  최신 v"+available.ToString(3)),Margin=new Thickness(0,5,0,0)};ManagementTheme.Muted(version);header.Children.Add(version);
        DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var buttons=new DockPanel{Margin=new Thickness(0,12,0,0)};
        var github=new Button{Content="GitHub 릴리스",Padding=new Thickness(10,6,10,6)};
        github.Click+=(_,_)=>PetManager.Safe(()=>Process.Start(new ProcessStartInfo("https://github.com/kjh1007/OfflinePets/releases"){UseShellExecute=true}));
        DockPanel.SetDock(github,Dock.Left);buttons.Children.Add(github);
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var close=new Button{Content=available==null?"닫기":"나중에",IsCancel=true,Padding=new Thickness(12,6,12,6),Margin=new Thickness(5,0,0,0)};
        row.Children.Add(close);
        if(available!=null)
        {
            var install=new Button{Content="업데이트 설치",IsDefault=true,Padding=new Thickness(12,6,12,6),Margin=new Thickness(8,0,0,0)};
            ManagementTheme.UsePrimary(install);install.Click+=(_,_)=>DialogResult=true;row.Children.Add(install);
        }
        buttons.Children.Add(row);DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);
        var document=new FlowDocument{FontSize=13,PagePadding=new Thickness(6),FontFamily=FontFamily};document.SetResourceReference(FlowDocument.ForegroundProperty,"PetText");
        foreach(var raw in history.Replace("\r","").Split('\n'))
        {
            var line=raw.Trim();if(line.Length==0)continue;
            int level=0;while(level<line.Length && line[level]=='#')level++;
            bool heading=level>0 && level<line.Length && line[level]==' ';
            string content=heading?line[(level+1)..]:line.StartsWith("- ")?"• "+line[2..]:line;
            var p=new Paragraph(new Run(content)){Margin=new Thickness(0,heading?10:2,0,heading?4:2),FontSize=heading?(level<=2?17:14):13};
            if(heading)p.FontWeight=FontWeights.Bold;
            document.Blocks.Add(p);
        }
        var viewer=new FlowDocumentScrollViewer{Document=document,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,IsToolBarVisible=false,Background=Brushes.Transparent};
        root.Children.Add(ManagementTheme.Card(viewer));
        Content=root;
    }
}
