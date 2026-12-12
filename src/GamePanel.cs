using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace NS2Pro;
public partial class MainWindow
{
    const string GameTip="原生启动会切换到 NS2 Pro。使用内置输入库的游戏若无法识别，可先切到 Xbox 或 NS Pro 一代，再按当前模式启动。";
    bool gameBusy;
    bool padInstalled;
    SilksongPackage Silk=>new(engine.Settings.SilksongFolder);

    void ShowAdapterView(bool show)
    {
        AdaptLayer.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        ConsoleView.Visibility=show?Visibility.Collapsed:Visibility.Visible;
        var activeBg=(Brush)Resources["NavActiveBg"];
        var activeFg=(Brush)Resources["NavActiveFg"];
        var mutedFg=(Brush)Resources["TextMuted"];
        NavConsole.Background=show?Brushes.Transparent:activeBg;
        NavConsole.Foreground=show?mutedFg:activeFg;
        AdaptNav.Background=show?activeBg:Brushes.Transparent;
        AdaptNav.Foreground=show?activeFg:mutedFg;
    }

    void UpdateAdapters()
    {
        if(AdaptLayer.Visibility!=Visibility.Visible)return;
        bool native=engine.Settings.Mode==PadMode.Native;
        bool linked=engine.GameLinked && native && padInstalled;
        SilkBadge.Text=linked?"已接入":!padInstalled?"需添加支持":native?"原生 NS2 Pro":"插件已暂停";
        if(linked)
        {
            SilkBadgeBox.Background=lightTheme?BrushOf(22,163,74,24):BrushOf(52,211,153,28);
            SilkBadgeBox.BorderBrush=lightTheme?BrushOf(22,163,74,80):BrushOf(52,211,153,80);
            SilkBadge.Foreground=lightTheme?BrushOf(21,128,61):BrushOf(52,211,153);
        }
        else if(!padInstalled)
        {
            SilkBadgeBox.Background=(Brush)Resources["SubBtnBg"];
            SilkBadgeBox.BorderBrush=(Brush)Resources["SubBtnBorder"];
            SilkBadge.Foreground=(Brush)Resources["TextMuted"];
        }
        else if(native)
        {
            SilkBadgeBox.Background=lightTheme?BrushOf(2,132,199,22):BrushOf(86,216,255,24);
            SilkBadgeBox.BorderBrush=lightTheme?BrushOf(2,132,199,78):BrushOf(86,216,255,75);
            SilkBadge.Foreground=lightTheme?BrushOf(2,132,199):BrushOf(86,216,255);
        }
        else
        {
            SilkBadgeBox.Background=lightTheme?BrushOf(217,119,6,24):BrushOf(251,191,36,26);
            SilkBadgeBox.BorderBrush=lightTheme?BrushOf(217,119,6,80):BrushOf(251,191,36,80);
            SilkBadge.Foreground=lightTheme?BrushOf(180,83,9):BrushOf(251,191,36);
        }
        ToNative.Visibility=native?Visibility.Collapsed:Visibility.Visible;
        ToNative.IsEnabled=engine.State.Phase!=Phase.Linking;
    }

    void ApplyGames(SilksongPackage pack,PackageState state,List<GameProfile> games)
    {
        SilkRoot.Text=pack.Root.Length==0?"尚未选择游戏目录":pack.Root;
        SilkRoot.ToolTip=SilkRoot.Text;
        SilkState.Text=state.Description;
        padInstalled=state.PadInstalled;
        PluginsButton.IsEnabled=Directory.Exists(pack.Plugins);
        WithMod.IsChecked=engine.Settings.IncludeAssist;
        GameRows.ItemsSource=games;
        EmptyGames.Visibility=games.Count==0?Visibility.Visible:Visibility.Collapsed;
        GameHeading.Text="转译游戏 · "+games.Count;
        UpdateAdapters();
    }

    async Task LoadGames()
    {
        var pack=Silk;
        var options=engine.Settings;
        var games=await Task.Run(()=>Recompiled.Find(options.ExtraGames));
        PackageState state;
        try{state=await Task.Run(pack.Inspect);}
        catch(Exception ex)
        {
            Local.Log(ex.Message);
            state=new(LoaderStatus.Conflict,PluginStatus.Missing,PluginStatus.Missing);
        }
        ApplyGames(pack,state,games);
    }

    async Task Work(string initial,Func<Task<string>> work)
    {
        if(gameBusy)return;
        gameBusy=true;GamesPanel.IsEnabled=false;
        GameNotice.Text=initial;
        try{GameNotice.Text=await work();}
        catch(Exception ex){Local.Log("适配 "+ex);GameNotice.Text="未完成 · "+ex.Message;}
        finally{GamesPanel.IsEnabled=true;gameBusy=false;}
    }

    async void AdaptClick(object sender,RoutedEventArgs e)
    {
        ShowAdapterView(true);
        await Work("正在检查插件和转译游戏…",async ()=>{await LoadGames();return GameTip;});
    }
    void RefreshGames(object sender,RoutedEventArgs e)=>AdaptClick(this,e);
    void DismissClick(object sender,RoutedEventArgs e)=>ShowAdapterView(false);

    void PreviewKey(object sender,System.Windows.Input.KeyEventArgs e)
    {
        if(e.Key==System.Windows.Input.Key.Escape && AdaptLayer.Visibility==Visibility.Visible)
        {
            DismissClick(this,e);e.Handled=true;
        }
    }

    void ShowFolder(string folder)
    {
        try
        {
            if(!Directory.Exists(folder))throw new IOException("未找到目录。");
            Process.Start(new ProcessStartInfo(folder){UseShellExecute=true});
        }
        catch(Exception ex){GameNotice.Text=ex.Message;}
    }
    void ShowAssets(object sender,RoutedEventArgs e)=>ShowFolder(GameFiles.Library);
    void ShowPlugins(object sender,RoutedEventArgs e)=>ShowFolder(Silk.Plugins);
    void SelectAdapter(object sender,RoutedEventArgs e)
    {
        SelectMode(PadMode.Native);
        GameNotice.Text="已选用原生 NS2 Pro。请在手柄连接后启动《丝之歌》。";
    }
    void ModChanged(object sender,RoutedEventArgs e)
    {
        Update(engine.Settings with{IncludeAssist=WithMod.IsChecked==true});Save();
        GameNotice.Text=engine.Settings.IncludeAssist?"会同时安装手柄插件和 SilksongAssist，游戏内按 F1 打开辅助面板。":"仅添加手柄支持。若已有 SilksongAssist，会保留原文件。";
    }
    bool LocateSilk()
    {
        var folder=new OpenFolderDialog{Title="选择包含 Hollow Knight Silksong.exe 的目录",Multiselect=false};
        if(Directory.Exists(Silk.Root))folder.InitialDirectory=Silk.Root;
        if(folder.ShowDialog(this)!=true)return false;
        if(!new SilksongPackage(folder.FolderName).ValidGame)
        {
            GameNotice.Text="没有找到 64 位《丝之歌》主程序和游戏程序集，路径未更改。";
            return false;
        }
        Update(engine.Settings with{SilksongFolder=folder.FolderName});Save();
        SilkRoot.Text=folder.FolderName;return true;
    }
    void PickSilksong(object sender,RoutedEventArgs e){if(LocateSilk())AdaptClick(this,e);}
    async void InstallSilk(object sender,RoutedEventArgs e)
    {
        if(!Silk.ValidGame&&!LocateSilk())return;
        await Work("正在核对插件和 BepInEx…",async ()=>{
            var pack=Silk;
            bool mod=WithMod.IsChecked==true;
            int count=await Task.Run(()=>pack.Install(mod));
            await LoadGames();
            if(engine.State.Phase!=Phase.Linking)SelectMode(PadMode.Native);
            string part=mod?"手柄插件和 SilksongAssist":"手柄插件";
            return (count==0?part+"已安装，校验通过。":part+"安装完成。")+"请用原生 NS2 Pro 模式启动《丝之歌》。";
        });
    }
    async void AddGame(object sender,RoutedEventArgs e)
    {
        var pick=new OpenFileDialog{Title="选择转译游戏主程序",Filter="游戏主程序 (*.exe)|*.exe",CheckFileExists=true};
        string? saved=(engine.Settings.ExtraGames??[]).FirstOrDefault(File.Exists);
        if(saved!=null)pick.InitialDirectory=Path.GetDirectoryName(saved);
        if(pick.ShowDialog(this)!=true)return;
        await Work("正在检查输入库…",async ()=>{
            var p=await Task.Run(()=>Recompiled.Read(pick.FileName));
            string[] paths=[p.Exe,..(engine.Settings.ExtraGames??[]).Where(x=>!x.Equals(p.Exe,StringComparison.OrdinalIgnoreCase))];
            Update(engine.Settings with{ExtraGames=paths});Save();
            await LoadGames();
            var row=GameRows.Items.OfType<GameProfile>().FirstOrDefault(x=>string.Equals(x.Exe,p.Exe,StringComparison.OrdinalIgnoreCase));
            if(row!=null){GameRows.UpdateLayout();(GameRows.ItemContainerGenerator.ContainerFromItem(row) as FrameworkElement)?.BringIntoView();}
            return p.Name+" 已加入列表。"+(p.BuiltinSwitch2?"已检测到内置 Switch 2 libusb 驱动，可直接点击原生启动，支持体感与 HD Rumble 2。":p.RecommendedMode==PadMode.Pro1?"已识别内置 SDL3（推荐 NS Pro 一代），点击主按钮可自动切换模式并启动，支持完整体感与震动。":p.Runtime==null?"未发现外置 SDL3，仅传递启动参数，不替换游戏文件。":p.Ready?"可点击原生启动。":"一键适配会备份 SDL3.dll 并补齐所需运行库。");
        });
    }
    async Task<string> LaunchProfile(GameProfile profile,PadMode? targetMode)
    {
        if(engine.State.Phase!=Phase.Playing)throw new IOException("请先连接手柄，等助手显示已连接后再启动游戏。");
        var mode=targetMode??engine.Settings.Mode;
        if(mode!=engine.Settings.Mode)SelectMode(mode);
        long until=Environment.TickCount64+15000;
        while(engine.State.Phase!=Phase.Playing||engine.State.Hint!=mode.Hint())
        {
            if(closing||engine.Settings.Mode!=mode||Environment.TickCount64>until)
                throw new IOException("手柄输出尚未就绪，游戏未启动。");
            await Task.Delay(80);
        }
        if(GameFiles.IsRunning(profile.Exe))throw new IOException("游戏正在运行，请先退出再重新启动。");
        if(mode==PadMode.Native)
        {
            await Task.Run(UsbCheck.WakeVirtual);await Task.Delay(200);
        }
        if(closing||engine.State.Phase!=Phase.Playing||engine.Settings.Mode!=mode||!UsbCheck.Ready(mode))
            throw new IOException("手柄状态已变化，游戏未启动。");
        Recompiled.Launch(profile.Exe,mode);
        return "已启动 "+profile.Name+"  ·  "+mode.Label();
    }
    async void LaunchCurrent(object sender,RoutedEventArgs e)
    {
        if(sender is FrameworkElement{DataContext:GameProfile p})
            await Work("正在准备手柄…",()=>LaunchProfile(p,null));
    }
    async void GameAction(object sender,RoutedEventArgs e)
    {
        if(sender is not FrameworkElement{DataContext:GameProfile p})return;
        if(p.Ready)await Work("正在准备 "+p.RecommendedMode.Label()+"…",()=>LaunchProfile(p,p.RecommendedMode));
        else await Work("正在备份原版 SDL3 并添加支持…",async ()=>{
            await Task.Run(()=>Recompiled.Prepare(p.Exe));
            await LoadGames();
            return p.Name+" 适配完成。可点击原生启动，游戏设置和存档保持原样。";
        });
    }
    async void RestoreGame(object sender,RoutedEventArgs e)
    {
        if(sender is not FrameworkElement{DataContext:GameProfile p})return;
        if(MessageBox.Show(this,"还原 "+p.Name+" 原有的 SDL3.dll？其他文件和游戏设置会保留。","还原运行库",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
        await Work("正在还原…",async ()=>{
            await Task.Run(()=>Recompiled.Restore(p.Exe));await LoadGames();
            return "已还原 "+p.Name+" 的 SDL3.dll。";
        });
    }
}
