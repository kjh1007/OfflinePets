using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using OfflinePets.UI;

namespace OfflinePets.Core;

internal sealed class ScheduleManager : IDisposable
{
    private readonly PetManager _pets;
    private readonly DispatcherTimer _timer=new(DispatcherPriority.Normal){Interval=TimeSpan.FromSeconds(1)};
    private readonly NotificationManager _notifications;
    private DateTime _last=DateTime.Now;
    private readonly Dictionary<string,DateTime> _fired=new();
    private bool _disposed;
    public List<PetSchedule> Items {get;private set;}
    public string? Warning {get;}
    public ScheduleManager(PetManager pets,Action<string,string> fallback)
    {
        _pets=pets;
        Items=ScheduleStore.Load(out var warning);Warning=warning;
        _notifications=new(pets,fallback);
        _timer.Tick+=Tick;_pets.Changed+=Refresh;
        Refresh();
    }
    public void Replace(List<PetSchedule> items)
    {
        ScheduleStore.Save(items);
        Items=items;
        _last=DateTime.Now;
        _notifications.ClearPending();
        Refresh();
    }
    private void Refresh()
    {
        if(_disposed)return;
        Apply(DateTime.Now);
        if(Items.Any(s=>s.Enabled)){if(!_timer.IsEnabled){_last=DateTime.Now;_timer.Start();}}
        else _timer.Stop();
    }
    private void Apply(DateTime now)
    {
        foreach(var pet in _pets.Pets)
        {
            var s=ScheduleRules.Active(Items,pet.Config.InstanceId,now);
            try{pet.SetScheduleBehavior(s?.Action,s?.Mode??ScheduleMode.General);}
            catch(Exception ex){ScheduleDiagnostics.Record("apply",ex);}
        }
    }
    private void Tick(object? sender,EventArgs e)
    {
        var now=DateTime.Now;
        try
        {
            Apply(now);
            // Skip old notifications after sleep or clock jumps; preserve the last minute.
            var from=_last<now.AddMinutes(-1)?now.AddMinutes(-1):_last;
            foreach(var d in ScheduleRules.Due(Items,from,now).OrderBy(x=>x.At).ThenBy(x=>x.Key))
                if(_fired.TryAdd(d.Key,now))
                    try{_notifications.Enqueue(d);}catch(Exception ex){ScheduleDiagnostics.Record("enqueue",ex);}
            foreach(var key in _fired.Where(x=>x.Value<now.AddDays(-9)).Select(x=>x.Key).ToArray())_fired.Remove(key);
        }
        catch(Exception ex){ScheduleDiagnostics.Record("tick",ex);}
        finally{_last=now;}
    }
    public void Dispose()
    {
        if(_disposed)return;_disposed=true;
        _timer.Stop();_timer.Tick-=Tick;_pets.Changed-=Refresh;_notifications.Dispose();
    }
}

internal sealed class NotificationManager : IDisposable
{
    private readonly PetManager _pets;
    private readonly Action<string,string> _fallback;
    private readonly Queue<(DueAlert Due,string? PetId)> _queue=new();
    private NotificationWindow? _window;
    private bool _disposed;
    public NotificationManager(PetManager pets,Action<string,string> fallback){_pets=pets;_fallback=fallback;}
    private PetInstance[] Eligible()=>_pets.Settings.Hidden?Array.Empty<PetInstance>():_pets.Pets.Where(p=>p.CanScheduleAlert && p.Window.IsVisible).ToArray();
    public void Enqueue(DueAlert due)
    {
        var eligible=Eligible();
        if(due.Schedule.Target==AlertTarget.All && eligible.Length>0)
        {
            foreach(var p in eligible)if(_queue.Count<100)_queue.Enqueue((due,p.Config.InstanceId));
        }
        else if(_queue.Count<100)_queue.Enqueue((due,due.Schedule.Target==AlertTarget.Selected?due.Schedule.AlertPetId:null));
        Next();
    }
    private void Next()
    {
        if(_disposed || _window!=null)return;
        while(_queue.Count>0)
        {
            var (d,id)=_queue.Dequeue();
            if(DateTime.Now-d.At>TimeSpan.FromMinutes(3))continue;
            var eligible=Eligible();
            var p=eligible.FirstOrDefault(x=>x.Config.InstanceId==id)??(eligible.Length==0?null:eligible[Random.Shared.Next(eligible.Length)]);
            if(p==null){Fallback(d);continue;}
            try
            {
                var screen=NotificationWindow.TargetScreen(d.Alert.Strength,p);
                var bounds=screen.Bounds;
                if(DesktopWorld.CoversMonitor(DesktopWorld.FullscreenClient(Native.GetForegroundWindow()),new PixelRect(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom)))
                {Fallback(d);continue;}
                var window=new NotificationWindow(d,p,()=>!_pets.Settings.Hidden && _pets.Pets.Contains(p) && !p.Config.Paused && p.Window.IsVisible,()=>_fallback(d.Schedule.Name,d.Text));
                _window=window;
                window.Closed+=(_,_)=>{if(ReferenceEquals(_window,window))_window=null;System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(Next));};
                window.ShowAt();
                _pets.Wake();
                return;
            }
            catch(Exception ex)
            {
                ScheduleDiagnostics.Record("notification",ex);
                var failed=_window;_window=null;try{failed?.Close();}catch{}
                Fallback(d);
            }
        }
    }
    private void Fallback(DueAlert d){try{_fallback(d.Schedule.Name,d.Text);if(d.Alert.Sound)System.Media.SystemSounds.Asterisk.Play();}catch(Exception ex){ScheduleDiagnostics.Record("fallback",ex);}}
    public void ClearPending(){_queue.Clear();var w=_window;_window=null;w?.Close();}
    public void Dispose(){_disposed=true;ClearPending();}
}

internal static class ScheduleDiagnostics
{
    internal static void Record(string stage,Exception ex)
    {
        System.Diagnostics.Trace.TraceWarning("Schedule "+stage+": "+ex.Message);
        try
        {
            var path=System.IO.Path.Combine(Settings.Root,"schedule-errors.log");
            System.IO.Directory.CreateDirectory(Settings.Root);
            if(System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length>256*1024)
                System.IO.File.Move(path,path+".old",true);
            System.IO.File.AppendAllText(path,DateTime.Now.ToString("O")+" "+stage+" "+ex.GetType().Name+": "+ex.Message+Environment.NewLine);
        }
        catch{}
    }
}
