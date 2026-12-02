using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OfflinePets.Core;

namespace OfflinePets.UI;

internal sealed class ScheduleWindow : Window
{
    private readonly ScheduleManager _manager;
    private readonly PetManager _pets;
    private readonly ListBox _list=new();
    private readonly Grid _editor=new();
    private PetSchedule? _draft;
    private TextBox? _start,_end;
    private StackPanel? _alerts;
    private TextBlock? _preview;
    private StackPanel? _sessionPanel;
    private DatePicker? _anchor;
    private readonly Dictionary<ScheduleSession,(string Start,string End)> _sessionText=new();
    private static DateTime Monday(DateTime day)=>day.Date.AddDays(-((int)day.DayOfWeek+6)%7);
    private bool ReadSessions()
    {
        if(_draft==null || !_draft.Rotation)return true;
        if(_anchor?.SelectedDate is not DateTime date || date.DayOfWeek!=DayOfWeek.Monday || date.Year<1900 || date.Year>9990)return false;
        _draft.RotationStart=date.Date;
        if(_draft.Sessions.Count<2 || _draft.Sessions.Count>52)return false;
        foreach(var session in _draft.Sessions)
        {
            if(!_sessionText.TryGetValue(session,out var raw) || !ParseTime(raw.Start,out int start) || !ParseTime(raw.End,out int end) || (_draft.Range && start==end))return false;
            session.Start=start;session.End=end;
        }
        return true;
    }
    private void RebuildSessions()
    {
        if(_sessionPanel==null || _draft==null)return;
        var s=_draft;_sessionPanel.Children.Clear();
        for(int i=0;i<s.Sessions.Count;i++)
        {
            var session=s.Sessions[i];int index=i;
            if(!_sessionText.TryGetValue(session,out var raw))_sessionText[session]=raw=(TimeText(session.Start),TimeText(session.End));
            var row=new StackPanel{Margin=new Thickness(0,3,0,3)};
            var buttons=new WrapPanel();
            var up=Button("↑",()=>{(s.Sessions[index-1],s.Sessions[index])=(s.Sessions[index],s.Sessions[index-1]);RebuildSessions();Changed();});up.IsEnabled=index>0;
            var down=Button("↓",()=>{(s.Sessions[index+1],s.Sessions[index])=(s.Sessions[index],s.Sessions[index+1]);RebuildSessions();Changed();});down.IsEnabled=index<s.Sessions.Count-1;
            var remove=Button("삭제",()=>{s.Sessions.Remove(session);_sessionText.Remove(session);RebuildSessions();Changed();});remove.IsEnabled=s.Sessions.Count>2;
            up.Padding=down.Padding=remove.Padding=new Thickness(7,5,7,5);
            var title=Caption($"{i+1}주");title.MinWidth=42;buttons.Children.Add(title);
            buttons.Children.Add(up);buttons.Children.Add(down);buttons.Children.Add(remove);row.Children.Add(buttons);
            var start=TextField(raw.Start,v=>_sessionText[session]=(v,_sessionText[session].End),5);
            var end=TextField(raw.End,v=>_sessionText[session]=(_sessionText[session].Start,v),5);
            if(s.Range)row.Children.Add(Pair(start,end));else row.Children.Add(start);
            _sessionPanel.Children.Add(row);
        }
        var add=Button("＋ 세션 추가",()=>{s.Sessions.Add(new ScheduleSession{Start=s.Start,End=s.End});RebuildSessions();Changed();});add.IsEnabled=s.Sessions.Count<52;_sessionPanel.Children.Add(add);
    }
    private readonly Dictionary<ScheduleAlert,TextBlock> _summaries=new();
    private readonly Dictionary<ScheduleAlert,string> _rawOffsets=new();
    private readonly List<(ScheduleAlert Alert,TextBox Offset)> _offsets=new();
    private bool _loading,_dirty,_selecting;
    internal sealed record ScheduleRow(string Id,string Name,string Detail)
    {
        public string FullText=>Name+"\n"+Detail;
    }
    internal static void ConfigureScheduleList(ListBox list)
    {
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(list,ScrollBarVisibility.Auto);
        list.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var content=new FrameworkElementFactory(typeof(StackPanel));
        content.SetBinding(FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding(nameof(ScheduleRow.FullText)));
        foreach(var property in new[]{nameof(ScheduleRow.Name),nameof(ScheduleRow.Detail)})
        {
            var line=new FrameworkElementFactory(typeof(TextBlock),"Schedule"+property);
            line.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(property));
            line.SetValue(TextBlock.TextWrappingProperty,TextWrapping.NoWrap);
            line.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
            content.AppendChild(line);
        }
        list.ItemTemplate=new DataTemplate(typeof(ScheduleRow)){VisualTree=content};
    }
    private sealed record Choice<T>(T Value,string Label);
    private static readonly string[] DayNames={"일","월","화","수","목","금","토"};
    private static readonly string[] ActionNames={"기본","울기","춤","분노","기쁨","하트","운동","집에 들어가기","웃음","미안","먹기","노동","놀래키기"};
    public ScheduleWindow(ScheduleManager manager,PetManager pets)
    {
        _manager=manager;_pets=pets;
        Title="OfflinePets · 스케줄 관리";Width=940;Height=720;MinWidth=600;MinHeight=360;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        FontFamily=new FontFamily("Malgun Gothic, Segoe UI");FontSize=13;ManagementTheme.Attach(this);
        Loaded+=(_,_)=>FitInitialWindow();
        var shell=new DockPanel{Margin=new Thickness(18)};
        var header=new StackPanel{Margin=new Thickness(2,4,0,16)};
        var title=new TextBlock{Text="스케줄 관리"};title.SetResourceReference(FrameworkElement.StyleProperty,"PetTitle");header.Children.Add(title);
        header.Children.Add(Note("하루의 흐름을 펫과 함께 관리하세요."));
        DockPanel.SetDock(header,Dock.Top);shell.Children.Add(header);
        var root=new Grid();shell.Children.Add(root);
        root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(180)});
        root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var left=new DockPanel{Margin=new Thickness(0,0,12,0)};
        var add=Button("＋ 새 스케줄",()=>{if(CanDiscard())NewDraft();});ManagementTheme.UsePrimary(add);
        DockPanel.SetDock(add,Dock.Top);left.Children.Add(add);
        ConfigureScheduleList(_list);_list.SelectionChanged+=SelectSchedule;left.Children.Add(_list);var sidebar=ManagementTheme.Card(left,true);sidebar.Padding=new Thickness(10);sidebar.Margin=new Thickness(0,0,12,0);left.Margin=new Thickness(0);root.Children.Add(sidebar);
        var right=new DockPanel();
        var footer=new StackPanel{Margin=new Thickness(0,4,0,0)};
        var footerNote=Note("Windows 로컬 시간 · 저장 후 적용");footerNote.HorizontalAlignment=HorizontalAlignment.Right;footerNote.Margin=new Thickness(0,0,6,0);footer.Children.Add(footerNote);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var delete=Button("삭제",Delete);ManagementTheme.UseDanger(delete);actions.Children.Add(delete);
        actions.Children.Add(Button("취소",()=>{if(CanDiscard()){var saved=_manager.Items.FirstOrDefault(x=>x.Id==_draft?.Id);if(saved==null)NewDraft();else Load(saved);}}));var save=Button("저장",Save);ManagementTheme.UsePrimary(save);actions.Children.Add(save);
        footer.Children.Add(actions);
        DockPanel.SetDock(footer,Dock.Bottom);right.Children.Add(footer);
        var editorCard=ManagementTheme.Card(_editor);editorCard.Padding=new Thickness(12);right.Children.Add(editorCard);
        Grid.SetColumn(right,1);root.Children.Add(right);Content=shell;
        Closing+=(_,e)=>{if(!CanDiscard())e.Cancel=true;};
        NewDraft();
    }
    // Screen.WorkingArea is in physical pixels; WPF sizes are device-independent.
    internal static Size FitSize(double width,double height,Size workArea,double dpiX,double dpiY)
        =>new(Math.Min(width,Math.Max(1,workArea.Width/dpiX)),Math.Min(height,Math.Max(1,workArea.Height/dpiY)));
    private void FitInitialWindow()
    {
        var handle=new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var work=System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this);
        var available=FitSize(double.PositiveInfinity,double.PositiveInfinity,new Size(work.Width,work.Height),dpi.DpiScaleX,dpi.DpiScaleY);
        MinWidth=Math.Min(MinWidth,available.Width);MinHeight=Math.Min(MinHeight,available.Height);
        Width=Math.Min(Width,available.Width);Height=Math.Min(Height,available.Height);
    }
    private static Button Button(string text,Action click)
    {
        var b=new Button{Content=text,Margin=new Thickness(0,4,6,6)};
        b.Click+=(_,_)=>click();return b;
    }
    private static TextBlock Caption(string text)=>new(){Text=text,Margin=new Thickness(0,9,0,4),FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
    private static TextBlock Note(string text){var t=new TextBlock{Text=text,FontSize=12,Margin=new Thickness(0,4,0,7),TextWrapping=TextWrapping.Wrap};ManagementTheme.Muted(t);return t;}
    private void Changed(){if(!_loading){_dirty=true;UpdatePreview();UpdateSummaries();}}
    private void UpdatePreview()
    {
        if(_preview==null || _draft==null || _start==null || _end==null)return;
        var s=_draft;var now=DateTime.Now;
        if(s.Rotation)
        {
            if(!ReadSessions()){_preview.Text="월요일 기준일 및 세션 시간을 확인하세요.";return;}
            var week=Monday(now);if(week<s.RotationStart!.Value)week=s.RotationStart.Value;
            var lines=Enumerable.Range(0,4).Select(i=>week.AddDays(i*7)).Select(d=>d.ToString("MM/dd")+" 주간 · "+(s.SessionIndex(d)+1)+"주차   "+TimeText(s.StartMinutes(d))+(s.Range?" ~ "+TimeText(s.EndMinutes(d))+(s.EndMinutes(d)<=s.StartMinutes(d)?" (+1일)":""):""));
            _preview.Text=string.Join("\n",lines);
        }
        else
        {
            if(!ParseTime(_start.Text,out int start) || (s.Range && (!ParseTime(_end.Text,out _) || _start.Text==_end.Text))){_preview.Text="시간 입력을 확인하세요.";return;}
            ParseTime(_end.Text,out int end);
            var lines=Enumerable.Range(0,15).Select(i=>now.Date.AddDays(i)).Where(d=>s.OccursOn(d) && d.AddMinutes(start)>=now).Take(5)
                .Select(d=>d.ToString("MM/dd (ddd)")+"   "+TimeText(start)+(s.Range?" ~ "+TimeText(end)+(end<=start?" (+1일)":""):""));
            _preview.Text=string.Join("\n",lines);if(_preview.Text.Length==0)_preview.Text="예정된 일정 없음";
        }
        if(s.Days==0)_preview.Text="반복 요일을 선택하세요.";
        if(!_draft.Enabled)_preview.Text="비활성화됨\n"+_preview.Text;
    }
    private void UpdateSummaries()
    {
        foreach(var (a,label) in _summaries)
        {
            var raw=_offsets.FirstOrDefault(x=>x.Alert==a).Offset?.Text??a.MinutesBefore.ToString();
            var effect=a.Strength switch{AlertStrength.Normal=>"일반",AlertStrength.Emphasis=>"강조",_=>"집중"};
            label.Text=(a.AtEnd?"종료":"시작")+" · "+(raw=="0"?"정시":raw+"분 전")+" · "+effect+(a.Sound?" · 알림음":"")+"\n"+a.Message;
        }
    }
    private static TabItem Tab(string name,StackPanel panel)=>new(){Header=name,Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}};
    private static Grid Pair(UIElement left,UIElement right)
    {
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});grid.ColumnDefinitions.Add(new ColumnDefinition());grid.Children.Add(left);Grid.SetColumn(right,2);grid.Children.Add(right);return grid;
    }
    private bool CanDiscard()=>!_dirty || MessageBox.Show(this,"저장하지 않은 변경사항을 버릴까요?","스케줄 관리",MessageBoxButton.YesNo)==MessageBoxResult.Yes;
    private void RefreshList(string? selected)
    {
        _selecting=true;
        _list.ItemsSource=_manager.Items.OrderBy(s=>s.Start).ThenBy(s=>s.Name).Select(s=>new ScheduleRow(s.Id,
            (s.Enabled?"":"[꺼짐] ")+s.Name,(s.Rotation?$"{s.Sessions.Count}주 순환":TimeText(s.Start)+(s.Range?" ~ "+TimeText(s.End):""))+" · "+string.Join(" ",Enumerable.Range(0,7).Where(i=>(s.Days&(1<<i))!=0).Select(i=>DayNames[i])))).ToArray();
        _list.SelectedItem=_list.Items.Cast<ScheduleRow>().FirstOrDefault(x=>x.Id==selected);
        _selecting=false;
    }
    private void SelectSchedule(object sender,SelectionChangedEventArgs e)
    {
        if(_selecting || _list.SelectedItem is not ScheduleRow row)return;
        if(!CanDiscard()){RefreshList(_draft?.Id);return;}
        var s=_manager.Items.FirstOrDefault(x=>x.Id==row.Id);if(s!=null)Load(s);
    }
    private void NewDraft()
    {
        RefreshList(null);
        Load(new PetSchedule{Alerts=new(){new ScheduleAlert{Message="{name} 시간이에요!"}}});
    }
    private static string TimeText(int minutes)=>$"{minutes/60:00}:{minutes%60:00}";
    private static bool ParseTime(string text,out int minutes)
    {
        minutes=0;
        if(!DateTime.TryParseExact(text.Trim(),new[]{"HH:mm","H:mm"},CultureInfo.InvariantCulture,DateTimeStyles.None,out var time))return false;
        minutes=time.Hour*60+time.Minute;return true;
    }
    private TextBox TextField(string value,Action<string>? change=null,int max=240)
    {
        var box=new TextBox{Text=value,MaxLength=max,Margin=new Thickness(0,0,0,4)};
        box.TextChanged+=(_,_)=>{change?.Invoke(box.Text);Changed();};return box;
    }
    private CheckBox Toggle(string text,bool value,Action<bool> change)
    {
        var box=new CheckBox{Content=text,IsChecked=value,Margin=new Thickness(0,6,12,6)};
        box.Checked+=(_,_)=>{change(true);Changed();};box.Unchecked+=(_,_)=>{change(false);Changed();};return box;
    }
    private ComboBox Choose<T>(IEnumerable<Choice<T>> items,T value,Action<T> change)
    {
        var box=new ComboBox{ItemsSource=items.ToArray(),DisplayMemberPath="Label",SelectedValuePath="Value",
            SelectedValue=value,Margin=new Thickness(0,0,0,5),MinHeight=28};
        box.SelectionChanged+=(_,_)=>{if(box.SelectedItem is Choice<T> selected){change(selected.Value);Changed();}};
        return box;
    }
    private ComboBox Actions(string value,Action<string> change)
        =>Choose(ScheduleRules.Actions.Select((a,i)=>new Choice<string>(a,i<ActionNames.Length?ActionNames[i]+" ("+a+")":a)),value,change);
    private void Load(PetSchedule value)
    {
        _loading=true;_dirty=false;
        _draft=JsonSerializer.Deserialize<PetSchedule>(JsonSerializer.Serialize(value))!;
        var s=_draft;_editor.Children.Clear();_offsets.Clear();_rawOffsets.Clear();_summaries.Clear();_preview=null;_alerts=null;_sessionPanel=null;_anchor=null;_sessionText.Clear();
        var basic=new StackPanel{Margin=new Thickness(8)};var timing=new StackPanel{Margin=new Thickness(8)};var notifications=new StackPanel{Margin=new Thickness(8)};
        var tabs=new TabControl();tabs.Items.Add(Tab("기본 정보",basic));tabs.Items.Add(Tab("실행 일정",timing));tabs.Items.Add(Tab("알림 설정",notifications));
        _editor.Children.Add(tabs);
        basic.Children.Add(Note("변경사항은 저장 버튼을 눌러야 적용됩니다. 시간은 Windows 로컬 시간 기준입니다."));
        basic.Children.Add(Caption("스케줄 이름"));basic.Children.Add(TextField(s.Name,v=>s.Name=v,80));
        basic.Children.Add(Toggle("스케줄 활성화",s.Enabled,v=>s.Enabled=v));
        basic.Children.Add(Caption("스케줄 유형"));
        var range=new StackPanel();
        var type=Choose(new[]{new Choice<bool>(false,"특정 시간 알림"),new Choice<bool>(true,"시간 구간 · 행동 및 알림")},s.Range,v=>{
            s.Range=v;range.Visibility=v?Visibility.Visible:Visibility.Collapsed;
            if(!v)foreach(var a in s.Alerts)a.AtEnd=false;
            RebuildAlerts();RebuildSessions();
        });
        basic.Children.Add(type);
        var startPanel=new StackPanel();startPanel.Children.Add(Caption("시작 / 실행 (HH:mm)"));
        _start=TextField(TimeText(s.Start),max:5);startPanel.Children.Add(_start);
        var endPanel=new StackPanel{Visibility=s.Range?Visibility.Visible:Visibility.Collapsed};endPanel.Children.Add(Caption("종료 (HH:mm)"));
        _end=TextField(TimeText(s.End),max:5);endPanel.Children.Add(_end);
        type.SelectionChanged+=(_,_)=>endPanel.Visibility=s.Range?Visibility.Visible:Visibility.Collapsed;
        var weekly=Pair(startPanel,endPanel);
        var rotation=new StackPanel();
        var repeat=Choose(new[]{new Choice<bool>(false,"매주 같은 시간"),new Choice<bool>(true,"주간 순환 반복")},s.Rotation,v=>{
            s.Rotation=v;weekly.Visibility=v?Visibility.Collapsed:Visibility.Visible;rotation.Visibility=v?Visibility.Visible:Visibility.Collapsed;
            if(v && s.Sessions.Count==0){s.Sessions.Add(new(){Start=s.Start,End=s.End});s.Sessions.Add(new(){Start=s.Start,End=s.End});}
            RebuildSessions();
        });
        timing.Children.Add(Caption("반복 방식"));timing.Children.Add(repeat);timing.Children.Add(weekly);
        weekly.Visibility=s.Rotation?Visibility.Collapsed:Visibility.Visible;
        rotation.Children.Add(Caption("순환 기준일 (월요일)"));
        _anchor=new DatePicker{SelectedDate=s.RotationStart??Monday(DateTime.Now),Margin=new Thickness(0,0,0,4)};
        _anchor.SelectedDateChanged+=(_,_)=>Changed();rotation.Children.Add(_anchor);
        rotation.Children.Add(Note("기준 주부터 세션 순서대로 매주 전환됩니다. 기준일 이전에는 실행하지 않습니다. 구간은 시작 / 종료 순서입니다."));
        _sessionPanel=new StackPanel();rotation.Children.Add(_sessionPanel);RebuildSessions();
        rotation.Visibility=s.Rotation?Visibility.Visible:Visibility.Collapsed;timing.Children.Add(rotation);
        timing.Children.Add(Caption("반복 요일"));
        var days=new WrapPanel();foreach(int i in new[]{1,2,3,4,5,6,0}){int bit=1<<i;var day=Toggle(DayNames[i],(s.Days&bit)!=0,v=>s.Days=v?s.Days|bit:s.Days&~bit);day.SetResourceReference(FrameworkElement.StyleProperty,"PetDay");day.ClearValue(FrameworkElement.MarginProperty);days.Children.Add(day);}
        timing.Children.Add(days);
        range.Children.Add(Note("종료 시간이 시작보다 이르면 다음 날 종료합니다."));
        range.Children.Add(Caption("구간 내 행동"));
        range.Children.Add(Choose(new[]{new Choice<ScheduleMode>(ScheduleMode.General,"일반 · 기존 자율 행동"),
            new Choice<ScheduleMode>(ScheduleMode.Priority,"우선 · 지정 행동 발생 확률 증가"),new Choice<ScheduleMode>(ScheduleMode.Fixed,"고정 · 지정 행동만 자율 실행")},s.Mode,v=>s.Mode=v));
        range.Children.Add(Actions(s.Action,v=>s.Action=v));
        range.Children.Add(Caption("행동 적용 대상"));
        var targets=new StackPanel();
        range.Children.Add(Toggle("전체 펫 (새 펫 포함)",s.AllPets,v=>{s.AllPets=v;targets.IsEnabled=!v;}));
        var targetIds=_pets.Pets.Select(p=>p.Config.InstanceId).Concat(s.PetIds).Distinct().ToArray();
        foreach(var id in targetIds)
        {
            var pet=_pets.Pets.FirstOrDefault(p=>p.Config.InstanceId==id);
            targets.Children.Add(Toggle(pet==null?"삭제된 펫 ("+id[..8]+")":pet.Config.Name+" · "+id[..8],s.PetIds.Contains(id),v=>{
                if(v){if(!s.PetIds.Contains(id))s.PetIds.Add(id);}else s.PetIds.Remove(id);
            }));
        }
        targets.IsEnabled=!s.AllPets;range.Children.Add(targets);
        range.Visibility=s.Range?Visibility.Visible:Visibility.Collapsed;timing.Children.Add(range);
        var previewPanel=new StackPanel();previewPanel.Children.Add(Caption("다음 실행 예정"));_preview=Note("");previewPanel.Children.Add(_preview);var previewCard=ManagementTheme.Card(previewPanel);previewCard.Margin=new Thickness(0,12,0,0);timing.Children.Add(previewCard);
        notifications.Children.Add(Caption("알림 수행 대상"));
        var alertPets=new List<Choice<string>>{new("","선택된 펫 없음")};
        alertPets.AddRange(_pets.Pets.Select(p=>new Choice<string>(p.Config.InstanceId,p.Config.Name+" · "+p.Config.InstanceId[..8])));
        if(!string.IsNullOrEmpty(s.AlertPetId) && !alertPets.Any(p=>p.Value==s.AlertPetId))alertPets.Add(new(s.AlertPetId,"삭제된 펫"));
        var petChoice=Choose(alertPets,s.AlertPetId??"",v=>s.AlertPetId=v);
        petChoice.IsEnabled=s.Target==AlertTarget.Selected;
        notifications.Children.Add(Choose(new[]{new Choice<AlertTarget>(AlertTarget.Random,"활성 펫 중 무작위 1마리"),
            new Choice<AlertTarget>(AlertTarget.Selected,"지정 펫"),new Choice<AlertTarget>(AlertTarget.All,"전체 펫 · 순차 알림")},s.Target,v=>{s.Target=v;petChoice.IsEnabled=v==AlertTarget.Selected;}));
        notifications.Children.Add(petChoice);
        notifications.Children.Add(Caption("사전 / 정시 / 종료 알림"));
        notifications.Children.Add(Note("0분 전 = 정시. 알림을 모두 삭제하면 행동 제어만 적용됩니다. 치환: {name}, {remaining}, {time}"));
        _alerts=new StackPanel();notifications.Children.Add(_alerts);RebuildAlerts();
        notifications.Children.Add(Button("＋ 알림 추가",()=>{
            if(s.Alerts.Count>=12){MessageBox.Show(this,"알림은 최대 12개입니다.");return;}
            s.Alerts.Add(new ScheduleAlert{MinutesBefore=5,Message="{name}까지 {remaining}분 남았어요!"});Changed();RebuildAlerts();
        }));
        _loading=false;UpdatePreview();UpdateSummaries();
    }
    private void RebuildAlerts()
    {
        if(_alerts==null || _draft==null)return;
        foreach(var (a,box) in _offsets)if(_draft.Alerts.Contains(a))_rawOffsets[a]=box.Text;
        _offsets.Clear();_summaries.Clear();_alerts.Children.Clear();
        foreach(var a in _draft.Alerts)
        {
            var panel=new StackPanel();
            var row=new DockPanel();
            var remove=Button("삭제",()=>{_draft.Alerts.Remove(a);Changed();RebuildAlerts();});
            DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
            row.Children.Add(Caption("알림"));panel.Children.Add(row);
            if(_draft.Range)panel.Children.Add(Choose(new[]{new Choice<bool>(false,"시작 기준"),new Choice<bool>(true,"종료 기준")},a.AtEnd,v=>a.AtEnd=v));
            var offset=TextField(_rawOffsets.TryGetValue(a,out var raw)?raw:a.MinutesBefore.ToString(CultureInfo.InvariantCulture),max:5);
            panel.Children.Add(Caption("몇 분 전 (0~10080)"));panel.Children.Add(offset);_offsets.Add((a,offset));
            panel.Children.Add(Choose(new[]{new Choice<AlertStrength>(AlertStrength.Normal,"일반 · 말풍선"),
                new Choice<AlertStrength>(AlertStrength.Emphasis,"강조 · 우측 하단 확대"),new Choice<AlertStrength>(AlertStrength.Focus,"집중 · 화면 중앙 확대")},a.Strength,v=>a.Strength=v));
            panel.Children.Add(Actions(a.Action,v=>a.Action=v));
            var message=TextField(a.Message,v=>a.Message=v);panel.Children.Add(message);
            var tokens=new WrapPanel();foreach(var token in new[]{"{name}","{remaining}","{time}"})tokens.Children.Add(Button(token,()=>{if(message.Text.Length-message.SelectionLength+token.Length<=message.MaxLength){int pos=message.SelectionStart;message.SelectedText=token;message.SelectionStart=pos+token.Length;message.Focus();}}));panel.Children.Add(tokens);
            panel.Children.Add(Toggle("알림음 사용",a.Sound,v=>a.Sound=v));
            var summary=new TextBlock{TextWrapping=TextWrapping.Wrap,MaxWidth=430};_summaries[a]=summary;
            var expander=new Expander{Header=summary,Content=panel,IsExpanded=_draft.Alerts.Count==1};
            var card=ManagementTheme.Card(expander);card.Padding=new Thickness(12);card.Margin=new Thickness(0,0,0,10);_alerts.Children.Add(card);
        }
        UpdateSummaries();
    }
    private void Save()
    {
        if(_draft==null)return;
        try
        {
            if(_draft.Rotation)
            {
                if(!ReadSessions())throw new FormatException("순환 기준일은 월요일, 시간은 HH:mm 형식으로 입력하세요.");
                _draft.Start=_draft.Sessions[0].Start;_draft.End=_draft.Sessions[0].End;
            }
            else
            {
                if(!ParseTime(_start!.Text,out int start) || !ParseTime(_end!.Text,out int end))throw new FormatException("시간은 HH:mm 형식으로 입력하세요.");
                _draft.Start=start;_draft.End=end;
            }
            foreach(var (a,box) in _offsets){if(!int.TryParse(box.Text,out int n))throw new FormatException("알림 시간을 숫자로 입력하세요.");a.MinutesBefore=n;}
            if(!_draft.Range)foreach(var a in _draft.Alerts)a.AtEnd=false;
            _draft.Name=_draft.Name.Trim();
            ScheduleRules.Validate(_draft);
            var list=_manager.Items.Where(s=>s.Id!=_draft.Id).ToList();
            if(list.Any(s=>ScheduleRules.Overlaps(s,_draft)) &&
                MessageBox.Show(this,"같은 펫에 적용되는 구간 스케줄이 겹칩니다. 최근 시작된 스케줄이 우선합니다. 저장할까요?","스케줄 중복",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            // Persist an independent object; editing the next draft must not mutate active state.
            var saved=JsonSerializer.Deserialize<PetSchedule>(JsonSerializer.Serialize(_draft))!;
            if(!saved.Rotation){saved.Sessions.Clear();saved.RotationStart=null;}
            list.Add(saved);_manager.Replace(list);_dirty=false;RefreshList(saved.Id);Load(saved);
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"스케줄 저장 실패",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private void Delete()
    {
        if(_draft==null)return;
        if(MessageBox.Show(this,"이 스케줄을 삭제할까요?","스케줄 관리",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        try
        {
            _manager.Replace(_manager.Items.Where(s=>s.Id!=_draft.Id).ToList());_dirty=false;
            var first=_manager.Items.FirstOrDefault();
            if(first==null)NewDraft();else{RefreshList(first.Id);Load(first);}
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"삭제 실패");}
    }
}
