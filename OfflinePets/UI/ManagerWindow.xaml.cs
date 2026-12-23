using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using OfflinePets.Core;

namespace OfflinePets.UI;

public partial class ManagerWindow : Window
{
    private readonly PetManager _manager;
    private readonly System.Threading.CancellationTokenSource _closed = new();
    private async void CheckUpdate(object sender,RoutedEventArgs e)
    {
        string stage = "버전 확인";
        UpdateButton.IsEnabled = false;
        UpdateButton.Content = "확인 중…";
        try
        {
            var update = await ReleaseUpdate.CheckAsync(_closed.Token);
            if (_closed.IsCancellationRequested) return;
            string current = ReleaseUpdate.Current.ToString(3);
            if (update == null) { MessageBox.Show(this,$"현재 최신 버전입니다 (v{current}).","OfflinePets"); return; }
            string history=await update.ReadRemoteHistoryAsync(_closed.Token);
            if(_closed.IsCancellationRequested)return;
            if(new UpdateHistoryWindow(this,history,update.Version).ShowDialog()!=true)return;
            stage = "다운로드 및 검증";
            UpdateButton.Content = "다운로드 중…";
            await update.InstallAsync(_closed.Token);
            Application.Current.Shutdown();
        }
        catch (Exception ex) when (!_closed.IsCancellationRequested)
        {
            Diagnostics.Write("update "+stage,ex);
            UpdateButton.Content = "업데이트 확인";
            UpdateButton.IsEnabled = true;
            string reason = ex is System.Net.Http.HttpRequestException { HttpRequestError: System.Net.Http.HttpRequestError.SecureConnectionError }
                ? "보안 연결에 실패했습니다. 네트워크와 인증서 설정을 확인해 주세요."
                : ex.GetBaseException().Message;
            if (MessageBox.Show(this,$"{stage} 실패\n{reason}\n\nGitHub에서 직접 다운로드하시겠습니까?",
                "업데이트 실패",MessageBoxButton.YesNo,MessageBoxImage.Warning)==MessageBoxResult.Yes)
                PetManager.Safe(()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "https://github.com/kjh1007/OfflinePets/releases/latest"){UseShellExecute=true}));
        }
        catch (Exception) when (_closed.IsCancellationRequested) { }
        finally { UpdateButton.Content = "업데이트 확인"; UpdateButton.IsEnabled = true; }
    }
    private void OpenHistory(object sender,RoutedEventArgs e)
        =>PetManager.Safe(()=>new UpdateHistoryWindow(this,ReleaseUpdate.ReadLocalHistory()).ShowDialog());
    private sealed record Row(PetInstance Pet,string Name,string Detail,BitmapSource Preview);
    private (string Name, int Size, bool Paused) _loaded;
    private bool _refreshing;
    private PetInstance? Selected=>(PetList.SelectedItem as Row)?.Pet;
    internal ManagerWindow(PetManager manager)
    {
        _manager=manager;InitializeComponent();ManagementTheme.Attach(this);_manager.Changed+=Refresh;
        VersionText.Text="v"+ReleaseUpdate.Current.ToString(3);
        Closed+=(_,_)=>{ _closed.Cancel(); _manager.Changed-=Refresh; };
        RetrieverIcon.IsChecked=manager.Settings.UseRetrieverIcon;
        MalteseIcon.IsChecked=!manager.Settings.UseRetrieverIcon;
        LoginCheck.IsChecked=System.IO.File.Exists(LoginStartup.ShortcutPath);
        RoamCheck.IsChecked=manager.Settings.CrossDisplayRoaming;
        TopCheck.IsChecked=manager.Settings.AlwaysOnTop;PlatformCheck.IsChecked=manager.Settings.WindowPlatforms;GreetingCheck.IsChecked=manager.Settings.PetGreetings;SpeedSlider.Value=manager.Settings.Speed;
        Refresh();
    }
    private void Refresh()
    {
        var selected=Selected;var pack=PackagesBox.SelectedItem as string;
        string? pendingName = NameBox.Text != _loaded.Name ? NameBox.Text : null;
        double? pendingSize = SizeSlider.Value != _loaded.Size ? SizeSlider.Value : null;
        bool? pendingPause = PausedCheck.IsChecked != _loaded.Paused ? PausedCheck.IsChecked : null;
        _refreshing=true;
        PetList.ItemsSource=_manager.Pets.Select(p=>new Row(p,p.Config.Name,(p.Config.Paused?"정지":"활동 중")+" · "+p.Config.PackageId+" · "+p.Config.Size+" DIP",p.Package.Preview)).ToArray();
        var rows=PetList.Items.Cast<Row>().ToArray();PetList.SelectedItem=rows.FirstOrDefault(r=>r.Pet==selected)??rows.FirstOrDefault();
        _refreshing=false;
        CountText.Text=$"내 펫  {_manager.Pets.Count} / {Settings.MaxPets}";
        try{var ids=_manager.InstalledIds().ToArray();PackagesBox.ItemsSource=ids;PackagesBox.SelectedItem=ids.Contains(pack)?pack:ids.FirstOrDefault();}catch(Exception ex){System.Diagnostics.Trace.TraceWarning(ex.Message);}
        HideButton.Content=_manager.Settings.Hidden?"모두 표시":"모두 숨기기";
        LoadSelection();
        if(selected!=null && selected==Selected)
        {
            if(pendingName!=null) NameBox.Text=pendingName;
            if(pendingSize.HasValue) SizeSlider.Value=pendingSize.Value;
            if(pendingPause.HasValue) PausedCheck.IsChecked=pendingPause.Value;
        }
    }
    private void SelectionChanged(object sender,SelectionChangedEventArgs e){if(!_refreshing)LoadSelection();}
    private void LoadSelection()
    {
        if(EditPanel==null || NameBox==null || SizeSlider==null || PausedCheck==null)return;var p=Selected;EditPanel.IsEnabled=p!=null;
        NameBox.Text=p?.Config.Name??"";SizeSlider.Value=p?.Config.Size??112;PausedCheck.IsChecked=p?.Config.Paused??false;
        _loaded=(NameBox.Text,(int)SizeSlider.Value,PausedCheck.IsChecked==true);
    }
    private void ApplyGlobal(object sender,RoutedEventArgs e)
    {
        bool retriever=RetrieverIcon.IsChecked==true;
        if (_manager.Settings.UseRetrieverIcon!=retriever)
        {
            ((App)Application.Current).ApplyIcon(retriever);
            _manager.Settings.UseRetrieverIcon=retriever;
        }
        _manager.ApplyGlobal(TopCheck.IsChecked==true,PlatformCheck.IsChecked==true,GreetingCheck.IsChecked==true,(int)SpeedSlider.Value,RoamCheck.IsChecked==true);
        PetManager.Safe(() =>
        {
            string path=LoginStartup.ShortcutPath;
            try
            {
                bool enabled=LoginCheck.IsChecked==true;
                if (enabled!=System.IO.File.Exists(path))
                    LoginStartup.Apply(enabled,path,Environment.ProcessPath!);
            }
            finally { LoginCheck.IsChecked=System.IO.File.Exists(path); }
        });
    }
    private void ApplyPet(object sender,RoutedEventArgs e){if(Selected is { } p)_manager.UpdatePet(p,NameBox.Text,(int)SizeSlider.Value,PausedCheck.IsChecked==true);LoadSelection();}
    private void RemovePet(object sender,RoutedEventArgs e){if(Selected is { } p)_manager.Remove(p);}
    private void AddPet(object sender,RoutedEventArgs e){if(PackagesBox.SelectedItem is string id)PetManager.Safe(()=>_manager.Add(id));}
    private void ImportPet(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog{Title="로컬 OpenPets pet.json 선택",Filter="Pet manifest (pet.json)|pet.json",CheckFileExists=true,Multiselect=false};
        if(dialog.ShowDialog(this)==true)PetManager.Safe(()=>_manager.Import(dialog.FileName));
    }
    private void ShowPetsPage(object sender,RoutedEventArgs e)=>SelectPage(false);
    private void ShowSettingsPage(object sender,RoutedEventArgs e)=>SelectPage(true);
    private void SelectPage(bool settings)
    {
        PetsPage.Visibility=settings?Visibility.Collapsed:Visibility.Visible;
        SettingsPage.Visibility=settings?Visibility.Visible:Visibility.Collapsed;
        if(settings){PetsNav.ClearValue(FrameworkElement.StyleProperty);SettingsNav.SetResourceReference(FrameworkElement.StyleProperty,"PetNavSelected");}
        else{SettingsNav.ClearValue(FrameworkElement.StyleProperty);PetsNav.SetResourceReference(FrameworkElement.StyleProperty,"PetNavSelected");}
    }
    private void OpenSchedules(object sender,RoutedEventArgs e)=>((App)Application.Current).ShowSchedules();
    private void ToggleHide(object sender,RoutedEventArgs e)=>_manager.SetHidden(!_manager.Settings.Hidden);
    private void PauseAll(object sender,RoutedEventArgs e)=>_manager.PauseAll(true);
    private void ResumeAll(object sender,RoutedEventArgs e)=>_manager.PauseAll(false);
}
