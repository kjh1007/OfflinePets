using System;
using System.Threading;
using System.Windows;
using OfflinePets.Core;
using OfflinePets.UI;
using Forms=System.Windows.Forms;

namespace OfflinePets;

public partial class App : Application
{
    private Mutex? _mutex;
    private bool _ownsMutex;
    private PetManager? _manager;
    private Forms.NotifyIcon? _tray;
    private System.Drawing.Icon? _icon;
    private ManagerWindow? _window;
    private ScheduleManager? _schedules;
    private ScheduleWindow? _scheduleWindow;
    private System.Windows.Media.Imaging.BitmapFrame? _windowIcon;
    internal void ApplyIcon(bool retriever)
    {
        var uri=new Uri(retriever ? "pack://application:,,,/Assets/retriever.ico" : "pack://application:,,,/Assets/pet.ico");
        var frame=System.Windows.Media.Imaging.BitmapFrame.Create(uri);
        using var stream=GetResourceStream(uri)!.Stream;
        using var source=new System.Drawing.Icon(stream,System.Windows.Forms.SystemInformation.SmallIconSize);
        var next=(System.Drawing.Icon)source.Clone();
        if (_tray!=null) _tray.Icon=next;
        _icon?.Dispose();
        _icon=next;
        _windowIcon=frame;
        if (_window!=null) _window.Icon=frame;
        if (_scheduleWindow!=null) _scheduleWindow.Icon=frame;
    }
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if(e.Args.Length==2 && e.Args[0]=="--self-test")
        {
            try { System.IO.File.WriteAllText(e.Args[1],SelfTest.Run());Shutdown(0); }
            catch(Exception ex) { try { System.IO.File.WriteAllText(e.Args[1],ex.ToString()); } catch { } Shutdown(1); }
            return;
        }
        try
        {
            _mutex=new Mutex(true,@"Local\OfflinePets-7c29d4c5",out _ownsMutex);
            if(!_ownsMutex){MessageBox.Show("OfflinePets가 이미 실행 중입니다. 시스템 트레이를 확인하세요.","OfflinePets");Shutdown();return;}
            var settings=Settings.Load(out var warning);_manager=new PetManager(settings);
            CreateTray();
            LoginStartup.CheckTarget();
            _schedules=new ScheduleManager(_manager,(title,text)=>_tray?.ShowBalloonTip(5000,title,text,Forms.ToolTipIcon.Info));
            if(_schedules.Warning!=null)MessageBox.Show(_schedules.Warning,"OfflinePets");
            if(warning!=null)MessageBox.Show(warning,"OfflinePets");
            if(_manager.StartupWarnings.Count>0)MessageBox.Show(string.Join("\n",_manager.StartupWarnings),"불러오지 못한 펫");
            if(_manager.Pets.Count==0)ShowManager();
        }
        catch(Exception ex){MessageBox.Show("시작 오류: "+ex.Message,"OfflinePets",MessageBoxButton.OK,MessageBoxImage.Error);Shutdown(-1);}
    }
    private void CreateTray()
    {
        ApplyIcon(_manager!.Settings.UseRetrieverIcon);
        var menu=new Forms.ContextMenuStrip();
        void Item(string name,Action action){menu.Items.Add(name,null,(_,_)=>Dispatcher.Invoke(()=>PetManager.Safe(action)));}
        Item("펫 관리",ShowManager);Item("스케줄 관리",ShowSchedules);Item("리트리버 추가",()=>_manager!.Add("retriever"));
        menu.Items.Add(new Forms.ToolStripSeparator());Item("모두 숨기기 / 표시",()=>_manager!.SetHidden(!_manager.Settings.Hidden));
        Item("모두 멈춤",()=>_manager!.PauseAll(true));Item("모두 재개",()=>_manager!.PauseAll(false));
        menu.Items.Add(new Forms.ToolStripSeparator());Item("종료",()=>Shutdown());
        _tray=new Forms.NotifyIcon{Icon=_icon,Text="OfflinePets · 더블클릭으로 펫 관리",ContextMenuStrip=menu,Visible=true};
        _tray.DoubleClick+=(_,_)=>Dispatcher.Invoke(ShowManager);
    }
    private void ShowWithIcon(Window window)
    {
        // Reapply once the shell has created the taskbar button for this HWND.
        window.ContentRendered += Refresh;
        window.Show();
        void Refresh(object? sender, EventArgs args)
        {
            window.ContentRendered -= Refresh;
            window.Icon = null;
            window.Icon = _windowIcon;
        }
    }
    internal void ShowManager()
    {
        if(_manager==null)return;
        if(_window==null){_window=new ManagerWindow(_manager){Icon=_windowIcon};_window.Closed+=(_,_)=>_window=null;ShowWithIcon(_window);}
        else{if(_window.WindowState==WindowState.Minimized)_window.WindowState=WindowState.Normal;_window.Activate();}
    }
    internal void ShowSchedules()
    {
        if(_schedules==null || _manager==null)return;
        if(_scheduleWindow==null){_scheduleWindow=new ScheduleWindow(_schedules,_manager){Icon=_windowIcon};_scheduleWindow.Closed+=(_,_)=>_scheduleWindow=null;ShowWithIcon(_scheduleWindow);}
        else{if(_scheduleWindow.WindowState==WindowState.Minimized)_scheduleWindow.WindowState=WindowState.Normal;_scheduleWindow.Activate();}
    }
    protected override void OnExit(ExitEventArgs e)
    {
        _schedules?.Dispose();
        if(_tray!=null){_tray.Visible=false;_tray.ContextMenuStrip?.Dispose();_tray.Dispose();}_icon?.Dispose();
        _manager?.Dispose();if(_ownsMutex)_mutex?.ReleaseMutex();_mutex?.Dispose();base.OnExit(e);
    }
}
