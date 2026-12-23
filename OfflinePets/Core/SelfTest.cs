using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OfflinePets.Core;

internal static class SelfTest
{
    internal static void MovingSurfaceTests(Action<bool,string> check)
    {
        var edge=new PixelRect(150,300,450,600);
        check(DesktopWorld.KeepsContact(edge,180,310,100,1,.016),"Rising window pushes pet vertically");
        check(DesktopWorld.KeepsContact(edge,180,299,100,1,.016),"Slow descent retains contact");
        check(!DesktopWorld.KeepsContact(edge,180,294,100,1,.016),"Fast retreat starts free fall");
        check(!DesktopWorld.KeepsContact(edge,425,300,100,1,.016),"Walking off exposed edge releases pet");
        check(!DesktopWorld.KeepsContact(edge,-100,300,100,1,.016),"Horizontal window motion leaves pet behind");
        var screen=new DesktopMonitor(new(0,0,800,600),new(0,0,800,560));
        var left=new DesktopMonitor(new(-800,100,0,700),new(-800,100,0,660));
        var lower=new DesktopMonitor(new(0,600,800,1200),new(0,600,800,1160));
        var screens=new[]{screen,left,lower};
        check(DesktopWorld.ThrowArea(screen,screens,5,200,80,80).Left==-800,"Throw into left display");
        check(DesktopWorld.ThrowArea(left,screens,-85,200,80,80).Right==800,"Throw back to right display");
        check(DesktopWorld.ThrowArea(screen,screens,5,10,80,80).Left==0,"Unshared edge rebounds");
        check(DesktopWorld.ThrowArea(screen,screens,-20,105,80,80).Top==100,"Straddling pet stays above shared corner");
        check(DesktopWorld.ThrowArea(screen,screens,100,480,80,80).Bottom==1160,"Downward throw passes taskbar seam");
        check(DesktopWorld.ThrowArea(lower,screens,100,605,80,80).Top==0,"Upward throw passes seam");
    }

    internal static void ScheduleTests(Action<bool,string> check)
    {
        var monday=new DateTime(2026,1,5);
        var id=Guid.NewGuid().ToString("N");
        var s=new PetSchedule{Range=true,Start=22*60,End=6*60,Days=2,Mode=ScheduleMode.Fixed,AllPets=false,PetIds=new(){id},
            Alerts=new(){new ScheduleAlert{MinutesBefore=10},new ScheduleAlert{AtEnd=true,MinutesBefore=5}}};
        ScheduleRules.Validate(s);
        check(ScheduleRules.Active(new[]{s},id,monday.AddHours(23))==s,"Monday overnight schedule starts");
        check(ScheduleRules.Active(new[]{s},id,monday.AddDays(1).AddHours(5))==s,"Overnight persists on Tuesday");
        check(ScheduleRules.Active(new[]{s},id,monday.AddDays(1).AddHours(6))==null,"Schedule expires at exclusive end");
        check(ScheduleRules.Active(new[]{s},"other",monday.AddHours(23))==null,"Pet instance target respected");
        var due=System.Linq.Enumerable.ToArray(ScheduleRules.Due(new[]{s},monday.AddHours(21),monday.AddDays(1).AddHours(6)));
        check(due.Length==2 && due[0].At==monday.AddHours(22).AddMinutes(-10) && due[1].At==monday.AddDays(1).AddHours(6).AddMinutes(-5),"Start and end reminders");
        var early=new PetSchedule{Start=5,Days=2,Alerts=new(){new ScheduleAlert{MinutesBefore=10}}};
        var cross=System.Linq.Enumerable.ToArray(ScheduleRules.Due(new[]{early},monday.AddMinutes(-6),monday.AddMinutes(-4)));
        check(cross.Length==1 && cross[0].At==monday.AddMinutes(-5),"Reminder fires on previous day");
        var later=new PetSchedule{Range=true,Start=0,End=180,Days=4,Mode=ScheduleMode.Priority};
        check(ScheduleRules.Overlaps(s,later),"Overnight overlapping schedules detected");
        check(ScheduleRules.Active(new[]{s,later},id,monday.AddDays(1).AddHours(1))==later,"Latest start takes priority");
        var json=System.Text.Json.JsonSerializer.Serialize(s);
        var roundTrip=System.Text.Json.JsonSerializer.Deserialize<PetSchedule>(json)!;
        ScheduleRules.Validate(roundTrip);
        check(roundTrip.Id==s.Id && roundTrip.Alerts.Count==2 && roundTrip.AppliesTo(id),"Schedule settings round trip");
        var anchor=new DateTime(2026,11,30);
        var rotation=new PetSchedule{Rotation=true,RotationStart=anchor,Days=62,
            Sessions=new(){new(){Start=740},new(){Start=700},new(){Start=720}},
            Alerts=new(){new ScheduleAlert()}};
        ScheduleRules.Validate(rotation);
        for(int i=0;i<12;i++)
        {
            var date=anchor.AddDays(i*7);
            var expected=new[]{740,700,720}[i%3];
            check(rotation.StartAt(date)==date.AddMinutes(expected) && rotation.StartMinutes(date.AddDays(4))==expected,"Rotation week "+(i+1));
            var fires=System.Linq.Enumerable.ToArray(ScheduleRules.Due(new[]{rotation},date,date.AddDays(1)));
            check(fires.Length==1 && fires[0].EventAt==date.AddMinutes(expected),"Rotation reminder week "+(i+1));
        }
        check(!rotation.OccursOn(anchor.AddDays(-7)) && !rotation.OccursOn(anchor.AddDays(5)),"Rotation respects anchor and weekdays");
        var restored=System.Text.Json.JsonSerializer.Deserialize<PetSchedule>(System.Text.Json.JsonSerializer.Serialize(rotation))!;
        ScheduleRules.Validate(restored);
        check(restored.SessionIndex(anchor.AddDays(70))==1 && restored.StartMinutes(anchor.AddDays(70))==700,"Rotation round trip after ten weeks");
        var old=System.Text.Json.JsonSerializer.Deserialize<PetSchedule>("{\"Start\":700}")!;
        ScheduleRules.Validate(old);
        check(!old.Rotation && old.StartMinutes(anchor)==700,"Old JSON keeps weekly behavior");
        rotation.Alerts[0].MinutesBefore=10080;
        var prior=System.Linq.Enumerable.ToArray(ScheduleRules.Due(new[]{rotation},anchor.AddMinutes(739).AddDays(-7),anchor.AddMinutes(741).AddDays(-7)));
        check(prior.Length==1 && prior[0].EventAt==anchor.AddMinutes(740),"Week-ahead reminder uses target session");
        rotation.Range=true;rotation.Mode=ScheduleMode.Fixed;rotation.Days=1;
        rotation.Sessions[0].Start=1320;rotation.Sessions[0].End=360;
        rotation.Sessions[1].Start=720;rotation.Sessions[1].End=780;
        rotation.Sessions[2].Start=780;rotation.Sessions[2].End=840;
        rotation.Alerts[0].AtEnd=true;rotation.Alerts[0].MinutesBefore=0;
        ScheduleRules.Validate(rotation);
        var nextMonday=anchor.AddDays(7);
        check(ScheduleRules.Active(new[]{rotation},id,nextMonday.AddHours(5))==rotation && ScheduleRules.Active(new[]{rotation},id,nextMonday.AddHours(6))==null,"Overnight rotation uses start-day session across week boundary");
        var ends=System.Linq.Enumerable.ToArray(ScheduleRules.Due(new[]{rotation},nextMonday.AddHours(5),nextMonday.AddHours(6)));
        check(ends.Length==1 && ends[0].EventAt==nextMonday.AddHours(6),"Overnight rotation end reminder");
        var overlap=new PetSchedule{Range=true,Mode=ScheduleMode.Fixed,Days=2,Start=300,End=420};
        check(ScheduleRules.Overlaps(rotation,overlap),"Rotation overlapping overnight interval");
        overlap.Start=600;overlap.End=660;
        check(!ScheduleRules.Overlaps(rotation,overlap),"Rotation nonoverlapping interval");
        rotation.RotationStart=anchor.AddDays(1);
        bool rejected=false;try{ScheduleRules.Validate(rotation);}catch(System.IO.InvalidDataException){rejected=true;}
        check(rejected,"Non-Monday rotation anchor rejected");
        s.Enabled=false;
        check(ScheduleRules.Active(new[]{s},id,monday.AddHours(23))==null && !System.Linq.Enumerable.Any(ScheduleRules.Due(new[]{s},monday,monday.AddDays(1))),"Disabled schedule ignored");
    }

    internal static void ManagementThemeTests(Action<bool,string> check)
    {
        check(UI.ManagementTheme.CanUseBackdrop(false,false,true,true,true),"Backdrop permitted on supported accelerated desktop");
        check(!UI.ManagementTheme.CanUseBackdrop(true,false,true,true,true) &&
            !UI.ManagementTheme.CanUseBackdrop(false,true,true,true,true) &&
            !UI.ManagementTheme.CanUseBackdrop(false,false,false,true,true) &&
            !UI.ManagementTheme.CanUseBackdrop(false,false,true,false,true) &&
            !UI.ManagementTheme.CanUseBackdrop(false,false,true,true,false),"Backdrop fallback for accessibility, remote, transparency, software and older Windows");
        var window=new System.Windows.Window{Width=740,Height=520,ShowActivated=false,ShowInTaskbar=false};
        UI.ManagementTheme.Attach(window);
        var panel=new System.Windows.Controls.StackPanel();
        var text=new System.Windows.Controls.TextBox{Text="12:20"};
        var button=new System.Windows.Controls.Button{Content="저장"};
        UI.ManagementTheme.UsePrimary(button);
        var toggle=new System.Windows.Controls.CheckBox{Content="활성화",IsChecked=true};
        var day=new System.Windows.Controls.CheckBox{Content="월",IsChecked=true};
        day.SetResourceReference(System.Windows.FrameworkElement.StyleProperty,"PetDay");
        var list=new System.Windows.Controls.ListBox{Width=145,Height=100};
        UI.ScheduleWindow.ConfigureScheduleList(list);
        var longRow=new UI.ScheduleWindow.ScheduleRow("test",new string('가',80),"52주 순환 · 월 화 수 목 금 토 일");
        list.Items.Add(longRow);list.SelectedIndex=0;
        var tabs=new System.Windows.Controls.TabControl();
        tabs.Items.Add(new System.Windows.Controls.TabItem{Header="기본 정보",Content=new System.Windows.Controls.TextBlock{Text="OfflinePets"}});
        tabs.Items.Add(new System.Windows.Controls.TabItem{Header="실행 일정",Content=new System.Windows.Controls.TextBlock{Text="Timing"}});
        tabs.Items.Add(new System.Windows.Controls.TabItem{Header="알림 설정",Content=new System.Windows.Controls.TextBlock{Text="Alerts"}});
        foreach(var control in new System.Windows.Controls.Control[]{text,button,toggle,day,list,tabs})panel.Children.Add(control);
        window.Content=UI.ManagementTheme.Card(panel,true);
        try
        {
            window.Show();window.UpdateLayout();
            check(window.TryFindResource("PetAccent") is System.Windows.Media.Brush,"Management theme dictionary loads");
            check(text.Template.FindName("PART_ContentHost",text)!=null,"Rounded text input retains WPF editing host");
            check(button.ActualWidth>0 && toggle.ActualHeight>0 && day.ActualHeight>0 && list.ActualHeight>0 && tabs.ActualHeight>0,
                "Styled controls measure and arrange at minimum window size");
            // Exercise the real schedule list template at the reported narrow sidebar width.
            T? FindVisual<T>(System.Windows.DependencyObject node,string? name=null) where T:System.Windows.FrameworkElement
            {
                if(node is T match && (name==null || match.Name==name))return match;
                for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                {
                    var found=FindVisual<T>(VisualTreeHelper.GetChild(node,i),name);
                    if(found!=null)return found;
                }
                return null;
            }
            foreach(double width in new[]{145d,180d,300d})
            {
                list.Width=width;window.UpdateLayout();
                var item=(System.Windows.Controls.ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
                var presenter=FindVisual<System.Windows.Controls.ContentPresenter>(item);
                check(presenter!=null && presenter.ContentTemplate!=null,"Schedule item uses its data template at width "+width);
                var nameLine=presenter!.ContentTemplate.FindName("ScheduleName",presenter) as System.Windows.Controls.TextBlock;
                var detailLine=presenter.ContentTemplate.FindName("ScheduleDetail",presenter) as System.Windows.Controls.TextBlock;
                var scroll=FindVisual<System.Windows.Controls.ScrollViewer>(list);
                check(scroll!=null && scroll.ScrollableWidth<=1 &&
                    scroll.ComputedHorizontalScrollBarVisibility!=System.Windows.Visibility.Visible,
                    "Schedule list has no horizontal scrolling at width "+width);
                var bounds=item.TransformToAncestor(list).TransformBounds(new System.Windows.Rect(item.RenderSize));
                check(bounds.Left>=-1 && bounds.Right<=list.ActualWidth+1,"Schedule card stays within sidebar at width "+width);
                check(nameLine!=null && detailLine!=null,"Schedule template creates both text lines at width "+width);
                check(nameLine!.Text==longRow.Name && detailLine!.Text==longRow.Detail,
                    "Schedule bindings preserve source text at width "+width);
                check(nameLine.TextTrimming==System.Windows.TextTrimming.CharacterEllipsis &&
                    detailLine.TextTrimming==System.Windows.TextTrimming.CharacterEllipsis &&
                    nameLine.TextWrapping==System.Windows.TextWrapping.NoWrap && detailLine.TextWrapping==System.Windows.TextWrapping.NoWrap,
                    "Schedule name and detail trim independently at width "+width);
                foreach(var line in new[]{nameLine,detailLine})
                {
                    var lineBounds=line!.TransformToAncestor(item).TransformBounds(new System.Windows.Rect(line.RenderSize));
                    check(line.ActualWidth>0 && lineBounds.Left>=-1 && lineBounds.Right<=item.ActualWidth+1,
                        "Schedule text stays inside card at width "+width+": "+line.Name+" ("+lineBounds+" / "+item.ActualWidth+")");
                }
                check((nameLine.Parent as System.Windows.FrameworkElement)?.ToolTip as string==longRow.FullText,
                    "Schedule tooltip preserves full name and detail");
            }
            // A constrained header must wrap rather than clip the selected rounded tab.
            tabs.Width=180;
            for(int index=0;index<tabs.Items.Count;index++)
            {
                tabs.SelectedIndex=index;window.UpdateLayout();
                foreach(System.Windows.Controls.TabItem tab in tabs.Items)
                {
                    var bounds=tab.TransformToAncestor(tabs).TransformBounds(new System.Windows.Rect(tab.RenderSize));
                    check(bounds.Left>=-1 && bounds.Top>=-1 && bounds.Right<=tabs.ActualWidth+1 && bounds.Bottom<=tabs.ActualHeight+1,
                        "Compact tab header remains inside control: "+index+"/"+tab.Header);
                }
                check(tabs.SelectedContent==((System.Windows.Controls.TabItem)tabs.Items[index]).Content,"Compact tab selection preserves content");
            }
            check(tabs.Template.FindName("HeaderPanel",tabs) is System.Windows.Controls.WrapPanel,"Tab headers use non-overlapping wrap layout");
            var compact=UI.ScheduleWindow.FitSize(940,720,new System.Windows.Size(1366,728),1.5,1.5);
            check(compact.Width<=1366/1.5 && compact.Height<=728/1.5,"Schedule window fits 150 percent laptop work area");
            var full=UI.ScheduleWindow.FitSize(940,720,new System.Windows.Size(1920,1040),1,1);
            check(full.Width==940 && full.Height==720,"Schedule window keeps preferred size on large displays");
            toggle.IsChecked=false;day.IsChecked=false;window.UpdateLayout();
            check(toggle.IsChecked==false && day.IsChecked==false && text.Text=="12:20","Styled controls preserve selection and text state");
            var history=new UI.UpdateHistoryWindow(window,"## v0.5.0 — 2026-12-02\n- 테스트");
            try{history.Show();history.UpdateLayout();check(history.ActualWidth>0 && history.TryFindResource("PetCard")!=null,"Update history uses management theme");}
            finally{history.Close();}
        }
        finally{window.Close();}
    }

    public static string Run()
    {
        var results=new List<string>();
        void Check(bool condition,string name){if(!condition)throw new InvalidOperationException("FAIL: "+name);results.Add("PASS: "+name);}
        ScheduleTests(Check);
        ManagementThemeTests(Check);
        Check(LoginStartup.SamePath(@"C:\Pets\..\Pets\App.exe",@"c:\pets\app.exe"),"Startup path normalization");
        Check(!LoginStartup.SamePath(@"C:\Old\App.exe",@"C:\New\App.exe"),"Distinct startup paths");
        Check(ReleaseUpdate.Transient(new System.Net.Http.HttpRequestException(System.Net.Http.HttpRequestError.ConnectionError)),
            "Retry transient connection failures");
        Check(!ReleaseUpdate.Transient(new System.Net.Http.HttpRequestException(System.Net.Http.HttpRequestError.SecureConnectionError))
            && !ReleaseUpdate.Transient(new System.IO.InvalidDataException()),"Reject TLS and digest retries");
        string scratch = System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        string shortcut = System.IO.Path.Combine(scratch,"test.lnk");
        try
        {
            LoginStartup.Apply(true,shortcut,Environment.ProcessPath!);
            Check(System.IO.File.Exists(shortcut),"Shortcut target and working directory verified");
            LoginStartup.Apply(false,shortcut,Environment.ProcessPath!);
            Check(!System.IO.File.Exists(shortcut),"Remove test shortcut");
        }
        finally { if(System.IO.Directory.Exists(scratch)) System.IO.Directory.Delete(scratch,true); }
        Check(ReleaseUpdate.ReadLocalHistory().Contains("## v"+ReleaseUpdate.Current.ToString(3)+" —"),"Embedded changelog includes installed version");
        foreach(var strength in Enum.GetValues<AlertStrength>())
        {
            var bubble=UI.BubbleView.Create(new string('가',240),strength);
            bubble.Measure(new System.Windows.Size(500,300));
            Check(bubble.DesiredSize.Width>0 && bubble.DesiredSize.Height>0,"Bubble asset and text layout: "+strength);
        }
        Check(PetInstance.MotionDirection(-100,1,.5)==-1 && PetInstance.MotionDirection(.1,-1,.5)==-1,
            "Motion direction follows reflection and preserves near-zero direction");
        Check(PetInstance.MovementMirrored("maltese","fall",-1) && !PetInstance.MovementMirrored("maltese","fall",1) &&
            PetInstance.MovementMirrored("retriever","fall",1) && !PetInstance.MovementMirrored("retriever","fall",-1) &&
            !PetInstance.MovementMirrored("retriever","neutral",1),"Directional fall art and neutral pose");
        Check(UI.BubbleView.SuggestedWidth("short",150)>UI.BubbleView.SuggestedWidth("short",50) &&
            UI.BubbleView.SuggestedWidth(new string('가',240),50)>=420,"Bubble scales with visible body and long text");
        var bubbleBounds=new System.Windows.Rect(.05,.1,.9,.8);
        var bubbleArea=new System.Drawing.Rectangle(-1000,-100,1000,800);
        var upper=UI.NotificationWindow.BubblePlacement(bubbleArea,200,100,bubbleBounds,-500,300,400,6);
        var lower=UI.NotificationWindow.BubblePlacement(bubbleArea,200,100,bubbleBounds,-980,-90,0,6);
        Check(!upper.Below && upper.Y==204 && lower.Below && lower.Y==-4 && lower.X==-1000,
            "Bubble tail anchors, lower flip and negative monitor coordinates");
        var pack=PetPackage.LegacySample();
        Check(pack.Id=="retriever" && pack.Version==1,"Embedded manifest / WebP header / PNG decode");
        int count=0;
        foreach(Pose pose in Enum.GetValues<Pose>())
        {
            var spec=PetPackage.Spec(pose);
            for(int i=0;i<spec.Frames;i++)
            {
                var bmp=pack.Frame(pose,i);
                if(bmp.PixelWidth!=192 || bmp.PixelHeight!=208 || !bmp.IsFrozen)throw new InvalidOperationException("Invalid frame: "+pose+"/"+i);
                var converted=new FormatConvertedBitmap(bmp,PixelFormats.Bgra32,null,0);
                var pixels=new byte[192*208*4];converted.CopyPixels(pixels,192*4,0);
                bool visible=false;for(int j=3;j<pixels.Length;j+=4)if(pixels[j]!=0){visible=true;break;}
                if(!visible)throw new InvalidOperationException("Empty frame: "+pose+"/"+i);
                count++;
            }
        }
        Check(count==57,"All 57 sprite frames are nonempty, frozen and correctly cropped");
        Check(PetPackage.ValidId("retriever") && !PetPackage.ValidId("../bad") && !PetPackage.ValidId("bad\n") && !PetPackage.ValidId("builtin"),"Package ID validation");
        foreach (var (id, minimumClips) in new[]{("maltese",39),("retriever",37)})
        {
            var full = PetPackage.BuiltIn(id);
            var variants=new HashSet<string>();
            foreach (var variant in full.Library!.Actions["run"])
                variants.Add(full.Library.Pick("run").Id);
            Check(variants.Count==2,id+": both run variants appear in one rotation");
            if(id=="maltese")
            {
                var roll=System.Linq.Enumerable.Single(full.Library.Actions["run"],c=>c.Id=="run2");
                Check(roll.Duration==1320 && roll.MovingMilliseconds(480,1000)==0,"Maltese roll holds seated frames");
                Check(roll.MovingMilliseconds(440,520)==40 && roll.MovingMilliseconds(960,1040)==40,"Roll movement integrates frame boundaries");
                Check(roll.MovingMilliseconds(0,roll.Duration)==800 && roll.MovingMilliseconds(roll.Duration-40,roll.Duration+40)==80,"Roll movement integrates across cycles");
            }
            foreach (string action in new[]{"eat","work","shock"})
            {
                var newClip = full.Library.Pick(action);
                Check(newClip.Action == action && newClip.FrameEnds.Length > 1,
                    id + ": animated " + action);
            }
            var workClip = full.Library.Pick("work");
            Check(PetInstance.ActionDuration(workClip) == 2000, id + ": work lasts two seconds");
            foreach (string action in PetInstance.IdleEmotions)
                Check(full.Library.Actions.Contains(action), id + ": registered action " + action);
            var jump=full.Library.Pick("jump");
            Check(jump.FrameEnds.Length==(id=="maltese"?19:18) && jump.LoopCount==4 &&
                PetInstance.AlertTravel(jump)==(id=="maltese"?1460:1380),id+": original jump timing, excluding last hold");
            Check(jump.JumpAnchors?.Length==jump.FrameEnds.Length,id+": body anchor metadata");
            int clips = 0, frames = 0;
            foreach (var group in full.Library!.Actions)
            foreach (var clip in group)
            {
                clips++;
                var sheetFrames = clip.Frames();
                if (id=="maltese" && clip.Id=="neutral3")
                {
                    Check(!System.IO.File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory,"Assets","Clips",id,"neutral3.png")),
                        "Maltese neutral3 works without extracted PNG");
                    using var missingJson=System.Text.Json.JsonDocument.Parse("""{"id":"missing","sheet":"missing.png","action":"neutral","loopCount":0,"frameCount":2,"durationsMs":[100,100]}""");
                    var missing=new SpriteClip(missingJson.RootElement,"Assets/Clips/maltese",360,360,2);
                    var idle=missing.FramesOrIdle(full.Preview);
                    Check(idle.Length==2 && idle[1]==full.Preview && ReferenceEquals(idle,missing.FramesOrIdle(full.Preview)),
                        "Missing clip safely reuses idle for all frames");
                }
                int start = 0;
                foreach (var end in clip.FrameEnds)
                {
                    int i = clip.IndexAt(start, out double next);
                    if (next != end-start || sheetFrames[i].PixelWidth != 360 || sheetFrames[i].PixelHeight != 360 ||
                        clip.IndexAt(end-.5, out _) != i) throw new InvalidOperationException("Timing/crop: "+clip.Id);
                    frames++;
                    start = end;
                }
                if (clip.Action is "run" or "walk_heart")
                {
                    Check(clip.PlaybackIndex(clip.Duration * 12.0, out double delay, true) == 0
                        && delay == clip.FrameEnds[0], id + ": sustained movement " + clip.Id);
                }
                if (clip.Action == "fall")
                {
                    Check(clip.PlaybackIndex(clip.AirborneOffsetMs,out _)==10,id+": release starts on airborne pose");
                    double elapsed = 0;
                    for (int i=0; i<sheetFrames.Length+30; ++i)
                    {
                        int expected = i<20 ? i : 10+(i-20)%10;
                        int actual = clip.PlaybackIndex(elapsed, out double wait);
                        int previous = expected==0 ? 0 : clip.FrameEnds[expected-1];
                        if (actual!=expected || wait!=(clip.FrameEnds[expected]-previous)/2.0)
                            throw new InvalidOperationException("Fall loop: "+id);
                        elapsed += wait;
                    }
                    Check(true,id+": double speed intro, sustained airborne loop");
                    Check(PetInstance.ReturnFrame(clip,0,.5)==0 &&
                        PetInstance.ReturnFrame(clip,.5,.5)==clip.PlaybackIndex(clip.AirborneOffsetMs,out _) &&
                        PetInstance.ReturnFrame(clip,1,.5)==sheetFrames.Length-1 &&
                        PetInstance.ReturnFrame(clip,0,0)==clip.PlaybackIndex(clip.AirborneOffsetMs,out _),
                        id+": return-only ascent and descent timing");
                    var body=SpriteVisualBounds.Stable(sheetFrames);
                    Check(!body.IsEmpty && body.Width<1 && body.Height<1,id+": stable visible sprite bounds");
                }
                if (clip.IndexAt(clip.Duration, out _) != (clip.LoopCount == 1 ? clip.FrameEnds.Length - 1 : 0)) throw new InvalidOperationException("Loop: "+clip.Id);
            }
            Check(full.Library.Actions.Count>=18 && clips>=minimumClips && frames>=clips,
                $"{id}: {clips} clips, {frames} native frames and playback boundaries");
        }
        var world=new DesktopWorld();var floor=new PixelRect(0,0,1920,1040);
        Check(world.Support(100,1040,112,floor)==1040,"Floor support");
        Check(world.Support(100,500,112,floor)==null,"Unsupported position");
        Check(world.Landing(100,112,1000,1100,floor)==1040,"Swept floor collision");
        Check(world.Landing(100,112,700,900,floor)==null,"Free fall without collision");
        MovingSurfaceTests(Check);
        var left=new PixelRect(-1920,0,0,1080);
        Check(DesktopWorld.SharedPassage(left,floor,112,112),"Negative-coordinate neighbor");
        Check(DesktopWorld.SharedPassage(new(0,-900,1440,0),floor,112,112),"Stacked monitors");
        Check(!DesktopWorld.SharedPassage(new(-1900,0,-10,1080),floor,112,112),"Gap blocks crossing");
        Check(!DesktopWorld.SharedPassage(new(-1920,1000,0,2000),floor,112,112),"Narrow overlap blocks crossing");
        world.RefreshMonitors();
        var pet = new PetInstance(new PetConfig(), PetPackage.BuiltIn(), world, true, 0, 0, _=>{}, ()=>{}, ()=>{});
        try
        {
            pet.Show();
            pet.Window.Close();
            Check(!pet.Window.IsClosed && pet.Window.IsVisible,"External close leaves managed pet usable");
            pet.Hide();pet.Show();
            Check(pet.Window.IsVisible,"Managed pet can be shown again after shell close request");
            var notice=new UI.NotificationWindow(new DueAlert(new PetSchedule(),new ScheduleAlert{Strength=AlertStrength.Normal},DateTime.Now,DateTime.Now),pet,()=>true,()=>{});
            try
            {
                notice.ShowAt();
                var hwnd=new System.Windows.Interop.WindowInteropHelper(notice).Handle;
                Check(notice.IsVisible && (Native.GetWindowLong(hwnd,Native.ExtendedStyle)&0x08000000)!=0 && !notice.ShowInTaskbar,"Notification window shown without activation");
                Check(notice.Content is System.Windows.Controls.StackPanel panel && panel.Children.Count==1,"Notification shows bubble only, no duplicate pet");
            }
            finally{notice.Close();}
            Check(!pet.Alerting,"Closing notification releases pet");
            Check(PetInstance.AlertProgress(450,450)==1 && PetInstance.AlertArc(0,100)==0 && PetInstance.AlertArc(1,100)==0 && PetInstance.AlertArc(.5,100)==100,"Alert trajectory endpoints and apex");
            var original=(pet.X,pet.Y,pet.Config.Size);
            double alertStart=Clock.Now;
            var alert=new DueAlert(new PetSchedule(),new ScheduleAlert{Strength=AlertStrength.Emphasis},DateTime.Now,DateTime.Now);
            var workArea=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)pet.X,(int)pet.Y)).WorkingArea;
            Check(pet.BeginScheduleAlert(alert,workArea,alertStart),"Existing pet reserved for emphasis");
            Check(!pet.AdvanceScheduleAlert(alertStart+10) && pet.Alerting,"Jump not landed early");
            Check(pet.AdvanceScheduleAlert(alertStart+2000) && pet.Alerting && pet.Config.Size==original.Size,"Jump lands without persisting enlarged size");
            pet.SavePosition();
            Check(pet.Config.X==(int)Math.Round(original.X) && pet.Config.Y==(int)Math.Round(original.Y),"Alert position is not persisted");
            pet.BeginScheduleReturn(alertStart+8000);
            Check(!pet.AdvanceScheduleReturn(alertStart+8200),"Return interpolates instead of teleporting");
            Check(PetInstance.AlertProgress(450-1e-10,450)==1,"Exact return deadline tolerates clock rounding");
            double returnTravel=PetInstance.ReturnTravel(pet.Package.Library!.Pick("fall"));
            Check(PetInstance.ReturnApex(100,100)<.5 && PetInstance.ReturnApex(-100,100)>.5,
                "Return apex follows actual height difference");
            bool returned=pet.AdvanceScheduleReturn(alertStart+8000+returnTravel);
            Check(returned && !pet.Alerting && Math.Abs(pet.X-original.X)<1 && Math.Abs(pet.Y-original.Y)<1,
                $"Return restores original pet position (complete={returned}, active={pet.Alerting}, original={original.X:F3},{original.Y:F3}, actual={pet.X:F3},{pet.Y:F3}, size={pet.W:F3}x{pet.H:F3})");
            pet.Perform(Behavior.Wave,0);
            Check(pet.CurrentAction=="hi","Greeting command starts hi");
            double duration=pet.Package.Library!.Pick("hi").Duration;
            pet.Tick(duration-1,.016,world,100);
            Check(pet.CurrentAction=="hi","Greeting plays through last frame");
            pet.Tick(duration,.001,world,100);
            Check(pet.CurrentAction=="neutral","Completed greeting returns to neutral");
            foreach (string action in PetInstance.IdleEmotions)
            {
                pet.PlayAction(action,0);
                Check(pet.CurrentAction == action, "Idle action: " + action);
            }
            pet.PlayAction("work",0);
            pet.Tick(1000,.016,world,100);
            Check(pet.CurrentAction=="work","Work continues through the second cycle");
            pet.Tick(2000,.016,world,100);
            Check(pet.CurrentAction=="neutral","Work ends after two seconds");
            pet.SetScheduleBehavior("work",ScheduleMode.Fixed);
            pet.Perform(Behavior.Wave,0);
            pet.Tick(duration,.016,world,100);
            Check(pet.CurrentAction=="work","Fixed schedule resumes after greeting");
            pet.SetScheduleBehavior(null,ScheduleMode.General);
            pet.Tick(duration+2000,.016,world,100);
            Check(pet.CurrentAction=="neutral","Ending schedule restores autonomous behavior");
            pet.Perform(Behavior.Rest,0);
            foreach (string reserved in new[]{"drag","fall","run","walk_heart"})
                pet.PlayAction(reserved,0);
            Check(pet.CurrentAction=="neutral","Context-only actions excluded from idle playback");
            pet.Perform(Behavior.Roam,0);
            Check(pet.CurrentAction is "run" or "walk_heart","Locomotion selects a movement clip");
            pet.Window.DragStarted!.Invoke();
            Check(pet.CurrentAction=="drag","Drag gesture starts drag animation");
            pet.Window.DragEnded!.Invoke(default);
            Check(pet.CurrentAction=="neutral","Grounded release returns to neutral");
            pet.Window.DragStarted.Invoke();
            pet.Window.DragMoved!.Invoke((int)pet.X,(int)pet.Y-80);
            pet.Window.DragEnded.Invoke(default);
            Check(pet.CurrentAction=="fall","Airborne release starts fall animation");
            var area=world.Monitor(pet.X+pet.W/2,pet.Y+pet.H/2).Work;
            pet.Y=area.Top;
            pet.ApplyPosition();
            pet.Perform(Behavior.Fall,0);
            Native.GetWindowRect(pet.Window.Handle,out var origin);
            int previousY=origin.Top, previousStep=0;
            var steps=new List<int>();
            for(int tick=1;tick<=4;tick++)
            {
                pet.Tick(tick*100,.08,world,100);
                if(!Native.GetWindowRect(pet.Window.Handle,out var rect)) throw new InvalidOperationException("No pet HWND");
                int step=rect.Top-previousY;
                if(step<=previousStep || Math.Abs(rect.Top-origin.Top-750*(pet.W/pet.Config.Size)*Math.Pow(tick*.1,2))>1)
                    throw new InvalidOperationException("Unexpected window trajectory: "+step);
                previousY=rect.Top;previousStep=step;steps.Add(step);
            }
            Check(true,"Native window travel per simulated 100 ms (px): "+string.Join(", ",steps));
            var samples=new DragVelocity();
            samples.Begin(0,new System.Windows.Point(0,0));
            samples.Sample(40,new System.Windows.Point(40,-20));
            var launch=samples.Release(45,1);
            Check(launch.X==1000 && launch.Y==-500 && samples.Release(130,1).Length==0,"Flick velocity and stale release");
            samples.Begin(0,new System.Windows.Point(0,0));
            samples.Sample(50,new System.Windows.Point(5,0));
            Check(samples.Release(50,1).Length==0,"Slow drag is a plain drop");
            pet.Window.DragStarted.Invoke();
            pet.Window.DragMoved.Invoke(area.Left+area.Width/2,(int)(area.Bottom-pet.H-70));
            pet.Window.DragEnded.Invoke(launch);
            Check(pet.CurrentAction=="fall","Upward release skips neutral");
            double released=Clock.Now, startX=pet.X, lastY=pet.Y;
            double direction=0;int bounces=0;bool sideways=false;
            for(int i=1;i<=500 && pet.Moving;i++)
            {
                pet.Tick(released+i*8,.008,world,100);
                if(pet.Moving && pet.CurrentAction!="fall") throw new InvalidOperationException("Pose changed before throw settled");
                sideways|=Math.Abs(pet.X-startX)>5;
                double dy=pet.Y-lastY;
                if(dy<0 && direction>0)bounces++;
                if(dy!=0)direction=dy;
                lastY=pet.Y;
            }
            Check(pet.CurrentAction=="neutral","Neutral resumes after throw settles");
            Check(sideways && bounces>=1 && !pet.Moving && Math.Abs(pet.Y+pet.H-area.Bottom)<1,"Drag release travels sideways, rebounds and settles");
            // A native move can invalidate the requested-position cache without changing X/Y.
            pet.Clamp(world);pet.ApplyPosition();
            int expectedX=(int)Math.Round(pet.X), expectedY=(int)Math.Round(pet.Y);
            Check(pet.Window.MovePixels(expectedX,area.Bottom+10),"Simulate external HWND displacement");
            pet.ApplyPosition();
            Check(Native.GetWindowRect(pet.Window.Handle,out var restored) &&
                restored.Left==expectedX && restored.Top==expectedY,"Cached position restores displaced HWND");
            pet.Y=area.Bottom+20;
            pet.Perform(Behavior.Jump,0);
            pet.Tick(16,.016,world,100);
            Check(pet.Y+pet.H<=area.Bottom,"Ascending pet recovers from below work area");
            pet.Y=area.Bottom-pet.H;pet.ApplyPosition();
            pet.Perform(Behavior.Jump,0);
            Check(pet.CurrentAction!="fall","Ascending jump excludes fall animation");
            bool descended=false;
            for (int i=1;i<=180;i++)
            {
                pet.Tick(i*16,.016,world,100);
                if(pet.CurrentAction=="fall") descended=true;
                if(descended && pet.CurrentAction=="neutral") break;
            }
            Check(descended && pet.CurrentAction=="neutral","Descent uses fall until landing");
        }
        finally {pet.Dispose();}
        Check(pet.Window.IsClosed,"Managed removal closes pet window");
        double velocity = 0;
        double first = PetInstance.FallDistance(ref velocity, .1, 1);
        double second = PetInstance.FallDistance(ref velocity, .1, 1);
        Check(second > first, "Free fall accelerates");
        double singleVelocity = 0;
        double combined = PetInstance.FallDistance(ref singleVelocity, .2, 1);
        Check(Math.Abs(first + second - combined) < .0001, "Fall distance independent of frame interval");
        var window = new UI.PetWindow(80, true);
        try
        {
            bool ExcludedFromSwitcher() => (Native.GetWindowLong(window.Handle,Native.ExtendedStyle) &
                (Native.ToolWindow | Native.AppWindow)) == Native.ToolWindow;
            window.Show();
            Check(ExcludedFromSwitcher(),"Pet has Alt+Tab exclusion style on first show");
            window.Hide();
            window.Show();
            Check(ExcludedFromSwitcher(),"Pet retains Alt+Tab exclusion after hide/show");
            Native.SetWindowPos(window.Handle, new IntPtr(-2), 0, 0, 0, 0, 0x13);
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            Check((Native.GetWindowLong(window.Handle, -20) & 8) != 0, "Visible pet recovers native topmost style");
            var screen=world.Monitor(0,0).Bounds;
            var game = new System.Windows.Window {WindowStyle=System.Windows.WindowStyle.None,
                ResizeMode=System.Windows.ResizeMode.NoResize, ShowActivated=false, ShowInTaskbar=false};
            try
            {
                game.Show();
                var hwnd=new System.Windows.Interop.WindowInteropHelper(game).Handle;
                Native.SetWindowPos(hwnd,IntPtr.Zero,screen.Left,screen.Top,screen.Width,screen.Height,0x0010);
                var client=DesktopWorld.FullscreenClient(hwnd);
                Check(DesktopWorld.CoversMonitor(client,screen),"Borderless full-monitor client detected");
                Check(!DesktopWorld.CoversMonitor(client,new PixelRect(screen.Right,screen.Top,screen.Right+screen.Width,screen.Bottom)),"Second monitor unaffected");
                window.UpdateLayer(true,DesktopWorld.CoversMonitor(client,screen));
                Check(window.IsVisible && (Native.GetWindowLong(window.Handle,-20)&8)==0,"Fullscreen demotes pet without hiding");
                Native.SetWindowPos(hwnd,IntPtr.Zero,screen.Left,screen.Top,screen.Width/2,screen.Height/2,0x0010);
                client=DesktopWorld.FullscreenClient(hwnd);
                Check(!DesktopWorld.CoversMonitor(client,screen),"Windowed client does not suppress pet");
                window.UpdateLayer(true,DesktopWorld.CoversMonitor(client,screen));
                Check((Native.GetWindowLong(window.Handle,-20)&8)!=0,"Returning to ordinary client restores native topmost");
                Check(ExcludedFromSwitcher(),"Pet retains Alt+Tab exclusion after fullscreen transition");
                window.UpdateLayer(false,false);
                Check(!window.Topmost,"Foreground change respects disabled preference");
            }
            finally {game.Close();}
            window.Topmost = false;
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            Check((Native.GetWindowLong(window.Handle, -20) & 8) == 0, "Always-on-top opt-out is respected");
        }
        finally { window.Close(); }
        return string.Join(Environment.NewLine,results);
    }
}
