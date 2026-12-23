using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Microsoft.Win32;
using OfflinePets.UI;
using SettingsModel = OfflinePets.Core.Settings;

namespace OfflinePets.Core;

internal sealed class PetManager : IDisposable
{
    private readonly DesktopWorld _world=new();
    private readonly List<PetInstance> _pets=new();
    private readonly Dictionary<string,PetPackage> _cache=new(StringComparer.Ordinal);
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _layerTimer=new(DispatcherPriority.Background)
        {Interval=TimeSpan.FromMilliseconds(150)};
    private double _last,_scanAt;
    private bool _disposed;
    private bool _ready;
    private bool _rendering;
    public Settings Settings { get; }
    public event Action? Changed;
    public IReadOnlyList<PetInstance> Pets=>_pets;
    public PetManager(Settings settings)
    {
        Settings=settings;
        _timer=new DispatcherTimer(DispatcherPriority.Render);_timer.Tick+=OnTick;
        _world.CrossDisplayRoaming=settings.CrossDisplayRoaming;
        _world.RefreshMonitors();_world.Scan(settings.WindowPlatforms);
        foreach(var config in settings.Pets.ToArray())
        {
            try { Spawn(config, true); }
            catch(Exception ex){Diagnostics.Write($"startup pet={config.PackageId}",ex);StartupWarnings.Add(config.Name+": "+ex.Message);}
        }
        SystemEvents.DisplaySettingsChanged+=DisplayChanged;
        _layerTimer.Tick+=RefreshLayers;
        _ready=true;Wake();
    }
    public List<string> StartupWarnings { get; }=new();
    private PetPackage Acquire(string id)
    {
        if(!PetPackage.ValidId(id))throw new InvalidDataException("잘못된 펫 ID");
        if(_cache.TryGetValue(id,out var pack))return pack;
        string folder = Path.Combine(SettingsModel.Packages,id);
        pack = id=="retriever" || (id=="maltese" && !File.Exists(Path.Combine(folder,"pet.json")))
            ? PetPackage.BuiltIn(id) : PetPackage.Load(folder);
        if(pack.Id!=id)throw new InvalidDataException("패키지 ID가 폴더와 일치하지 않습니다.");
        _cache.Add(id,pack);return pack;
    }
    private void Spawn(PetConfig config, bool restoring=false)
    {
        PetPackage pack;
        try { pack=Acquire(config.PackageId); }
        catch(Exception ex) when(restoring && config.PackageId is not ("retriever" or "maltese") && ex is not OutOfMemoryException)
        {
            Diagnostics.Write($"restore pet={config.PackageId}",ex);
            StartupWarnings.Add(config.Name+": 원본 패키지를 읽지 못해 이번 실행에만 기본 펫을 표시합니다. "+ex.Message);
            pack=Acquire("retriever");
        }
        PetInstance? pet=null;
        try
        {
            pet=new PetInstance(config,pack,_world,Settings.AlwaysOnTop,Clock.Now,_pets.Count,ShowPetMenu,Save,Wake);
            _pets.Add(pet);if(!Settings.Hidden)pet.Show();
        }
        catch { if(pet!=null){_pets.Remove(pet);pet.Dispose();} ReleaseUnused(config.PackageId);throw; }
    }
    private void ReleaseUnused(string id){if(!_pets.Any(p=>p.Config.PackageId==id))_cache.Remove(id);}
    public IEnumerable<string> InstalledIds()
    {
        yield return "retriever";
        yield return "maltese";
        if(!Directory.Exists(SettingsModel.Packages))yield break;
        foreach(string dir in Directory.EnumerateDirectories(SettingsModel.Packages).OrderBy(x=>x,StringComparer.Ordinal))
        { string id=Path.GetFileName(dir);if(id!="retriever" && id!="maltese" && PetPackage.ValidId(id) && File.Exists(Path.Combine(dir,"pet.json")))yield return id; }
    }
    public void Add(string id)
    {
        if(Settings.Pets.Count>=SettingsModel.MaxPets)throw new InvalidOperationException($"최대 {SettingsModel.MaxPets}마리까지 추가할 수 있습니다.");
        var pack=Acquire(id);var cfg=new PetConfig{PackageId=id,Name=id=="retriever"?"리트리버":pack.DisplayName};
        Spawn(cfg);Settings.Pets.Add(cfg);Save();Wake();Changed?.Invoke();
    }
    public void Import(string file)
    {
        if(Settings.Pets.Count>=SettingsModel.MaxPets)throw new InvalidOperationException("펫을 먼저 한 마리 제거하세요.");
        var pack=PetPackage.Import(file);_cache[pack.Id]=pack;Add(pack.Id);
    }
    public void Remove(PetInstance pet)
    {
        if(!_pets.Remove(pet))return;
        Settings.Pets.Remove(pet.Config);pet.Dispose();ReleaseUnused(pet.Config.PackageId);Save();Wake();Changed?.Invoke();
    }
    public void UpdatePet(PetInstance pet,string name,int size,bool paused)
    {
        if(!_pets.Contains(pet))return;
        pet.EndScheduleAlert();
        name=name.Trim();pet.Config.Name=name.Length==0?pet.Package.DisplayName:name[..Math.Min(40,name.Length)];
        pet.Config.Size=Math.Clamp(size,64,240);pet.Window.SetSize(pet.Config.Size);
        if(pet.Config.Paused!=paused)pet.SetPaused(paused,Clock.Now);
        pet.Clamp(_world);pet.ApplyPosition();Save();Wake();Changed?.Invoke();
    }
    public void TogglePause(PetInstance pet)=>UpdatePet(pet,pet.Config.Name,pet.Config.Size,!pet.Config.Paused);
    public void PauseAll(bool pause)
    {
        foreach(var pet in _pets)if(pet.Config.Paused!=pause)pet.SetPaused(pause,Clock.Now);
        Save();Wake();Changed?.Invoke();
    }
    public void SetHidden(bool hidden)
    {
        if(Settings.Hidden==hidden)return;
        Settings.Hidden=hidden;double now=Clock.Now;
        if(hidden){foreach(var pet in _pets)pet.Hide();}
        else{_world.RefreshMonitors();_world.Scan(Settings.WindowPlatforms);foreach(var pet in _pets){if(!pet.Config.Paused)pet.Perform(Behavior.Rest,now);pet.Clamp(_world);pet.Show();}}
        Save();Wake();Changed?.Invoke();
    }
    public void ApplyGlobal(bool top,bool platforms,bool greetings,int speed,bool roaming)
    {
        foreach(var pet in _pets)pet.EndScheduleAlert();
        Settings.CrossDisplayRoaming=_world.CrossDisplayRoaming=roaming;
        if(!roaming) foreach(var pet in _pets) pet.CancelCrossing();
        Settings.AlwaysOnTop=top;Settings.WindowPlatforms=platforms;Settings.PetGreetings=greetings;Settings.Speed=Math.Clamp(speed,50,200);
        RefreshLayers(null,EventArgs.Empty);
        _world.Scan(platforms);Save();Wake();Changed?.Invoke();
    }
    private void ShowPetMenu(PetInstance pet)
    {
        if(!_pets.Contains(pet))return;
        var menu=new ContextMenu{Placement=PlacementMode.MousePoint,PlacementTarget=pet.Window};
        void Item(string text,Action action,bool enabled=true){var item=new MenuItem{Header=text,IsEnabled=enabled};item.Click+=(_,_)=>action();menu.Items.Add(item);}
        Item(pet.Config.Name,()=>{},false);menu.Items.Add(new Separator());
        Item("인사하기",()=>{pet.Perform(Behavior.Wave,Clock.Now,manual:true);Wake();},!pet.Config.Paused);
        if (pet.Package.Library is { } library)
        {
            if (library.Actions.Contains("eat"))
                Item("밥주기",()=>{pet.PlayAction("eat",Clock.Now);Wake();},!pet.Config.Paused);
            var clips = new MenuItem { Header = "동작 골라 보기", IsEnabled = !pet.Config.Paused };
            foreach (var group in library.Actions)
            {
                if (group.Key == "eat") continue;
                string label = group.Key switch {
                    "cry"=>"울기", "dance"=>"춤", "drag"=>"드래그", "fall"=>"낙하", "fury"=>"분노",
                    "happy"=>"기쁨", "health"=>"운동", "house"=>"집에 들어가기", "laugh"=>"웃음",
                    "love"=>"하트", "neutral"=>"기본", "run"=>"달리기", "sorry"=>"미안", "walk_heart"=>"하트 달리기",
                    "work"=>"노동", "shock"=>"놀래키기",
                    _=>group.Key };
                if (group.Key != "neutral" && Array.IndexOf(PetInstance.IdleEmotions, group.Key) < 0) continue;
                var category = new MenuItem { Header = label };
                category.Click += (_,_) => { pet.PlayAction(group.Key, Clock.Now); Wake(); };
                clips.Items.Add(category);
            }
            menu.Items.Add(clips);
        }
        Item("아래로 내려가기",()=>{pet.DropThrough(Clock.Now);Wake();},!pet.Config.Paused);
        menu.Items.Add(new Separator());
        Item(pet.Config.Paused?"다시 움직이기":"잠시 멈추기",()=>TogglePause(pet));
        Item("같은 펫 한 마리 추가",()=>Safe(()=>Add(pet.Config.PackageId)),Settings.Pets.Count<SettingsModel.MaxPets);
        Item("이 펫 제거",()=>Remove(pet));
        Item("펫 관리",()=>((App)Application.Current).ShowManager());
        menu.Closed+=(_,_)=>{if(ReferenceEquals(pet.Window.ContextMenu,menu))pet.Window.ContextMenu=null;};
        pet.Window.ContextMenu=menu;menu.IsOpen=true;
    }
    public static void Safe(Action a){try{a();}catch(Exception ex){MessageBox.Show(ex.Message,"OfflinePets",MessageBoxButton.OK,MessageBoxImage.Warning);}}
    public void Save()
    {
        foreach(var pet in _pets)pet.SavePosition();
        try{Settings.Save();}catch(Exception ex){System.Diagnostics.Trace.TraceError(ex.Message);MessageBox.Show("설정을 저장하지 못했습니다.\n"+ex.Message,"OfflinePets",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private void DisplayChanged(object? sender,EventArgs args)
    {
        Application.Current?.Dispatcher.BeginInvoke(new Action(()=>
        { if(_disposed)return;_world.RefreshMonitors();_world.Scan(Settings.WindowPlatforms);foreach(var pet in _pets){pet.EndScheduleAlert();pet.CancelCrossing();pet.Clamp(_world);pet.ApplyPosition();}Wake(); }));
    }
    private void RefreshLayers(object? sender,EventArgs args)
    {
        var client=Settings.AlwaysOnTop ? DesktopWorld.FullscreenClient(Native.GetForegroundWindow()) : null;
        foreach(var pet in _pets)
        {
            var monitor=_world.Monitor(pet.X+pet.W/2,pet.Y+pet.H/2);
            pet.Window.UpdateLayer(Settings.AlwaysOnTop,DesktopWorld.CoversMonitor(client,monitor.Bounds));
        }
    }
    public void Wake()
    {
        if(!_ready || _disposed)return;
        bool trackLayers=Settings.AlwaysOnTop && !Settings.Hidden && _pets.Count!=0;
        if(trackLayers && !_layerTimer.IsEnabled){RefreshLayers(null,EventArgs.Empty);_layerTimer.Start();}
        else if(!trackLayers)_layerTimer.Stop();
        if(Settings.Hidden || !_pets.Any(p=>!p.Config.Paused)){StopUpdates();return;}
        if(_rendering)return;
        if(!_timer.IsEnabled){_last=Clock.Now;_scanAt=0;_timer.Interval=TimeSpan.FromMilliseconds(16);_timer.Start();}
        else if(_timer.Interval.TotalMilliseconds>16)_timer.Interval=TimeSpan.FromMilliseconds(16);
    }
    private void SetRendering(bool enabled)
    {
        if (_rendering == enabled) return;
        _rendering = enabled;
        if (enabled) System.Windows.Media.CompositionTarget.Rendering += OnTick;
        else System.Windows.Media.CompositionTarget.Rendering -= OnTick;
    }
    private void StopUpdates()
    {
        _timer.Stop();
        SetRendering(false);
    }
    private void OnTick(object? sender,EventArgs args)
    {
        if(_disposed || Settings.Hidden){StopUpdates();return;}
        double now=Clock.Now,dt=Math.Clamp((now-_last)/1000,0,.08);_last=now;
        if(Settings.WindowPlatforms && now>=_scanAt){_world.Scan(true);_scanAt=now+500;}
        if(Settings.WindowPlatforms)
            foreach(var pet in _pets)
                if(!pet.Config.Paused) _world.RefreshContact(pet.ContactWindow);
        double next=500;
        foreach(var pet in _pets)next=Math.Min(next,pet.Tick(now,dt,_world,Settings.Speed));

        if(Settings.PetGreetings)
        {
            for(int i=0;i<_pets.Count;i++)for(int j=i+1;j<_pets.Count;j++)
            {
                var a=_pets[i];var b=_pets[j];
                if(a.CanGreet(now)&&b.CanGreet(now)&&Math.Abs(a.X+a.W/2-b.X-b.W/2)<(a.W+b.W)*.6&&Math.Abs(a.Y+a.H-b.Y-b.H)<20)
                {a.Greet(now);b.Greet(now);next=Math.Min(next,100);}
            }
        }
        if(!_pets.Any(p=>!p.Config.Paused)){StopUpdates();return;}
        if (_pets.Any(p => p.Moving || (p.OnPlatform && !p.Config.Paused)))
        {
            _timer.Stop();
            SetRendering(true);
            return;
        }
        SetRendering(false);
        var interval=TimeSpan.FromMilliseconds(Math.Clamp(next,16,500));
        if(Math.Abs((_timer.Interval-interval).TotalMilliseconds)>3)_timer.Interval=interval;
        if (!_timer.IsEnabled) _timer.Start();
    }
    public void Dispose()
    {
        if(_disposed)return;_disposed=true;_layerTimer.Stop();_layerTimer.Tick-=RefreshLayers;StopUpdates();_timer.Tick-=OnTick;SystemEvents.DisplaySettingsChanged-=DisplayChanged;
        Save();foreach(var p in _pets)p.Dispose();_pets.Clear();_cache.Clear();Changed=null;
    }
}
