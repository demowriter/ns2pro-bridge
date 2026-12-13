using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

namespace NS2Pro;

public partial class MainWindow : Window
{
    readonly Engine engine=new();
    readonly DispatcherTimer refresh=new(){ Interval=TimeSpan.FromMilliseconds(120) };
    readonly DispatcherTimer save=new(){Interval=TimeSpan.FromMilliseconds(300)};
    readonly Forms.NotifyIcon tray=new();
    Forms.ToolStripMenuItem? trayNative,trayXbox,trayPro1,trayTheme;
    CancellationTokenSource? cancel;
    Task? running;
    bool initialized,closing,exiting,quitRequested,trayTipShown,dirty,saveError,lightTheme;
    double smoothedMv;
    Status? rendered;
    string? lastNote;
    readonly string? preview;
    readonly EventWaitHandle? wake;
    RegisteredWaitHandle? listener;

    [StructLayout(LayoutKind.Sequential)]
    struct MARGINS { public int Left,Right,Top,Bottom; }
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    [DllImport("dwmapi.dll")]
    static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref MARGINS margins);

    public MainWindow(string? previewPath=null,EventWaitHandle? wakeEvent=null)
    {
        InitializeComponent();
        preview=previewPath;wake=wakeEvent;
        Width=Math.Min(920,Math.Min(SystemParameters.WorkArea.Width-12,(SystemParameters.WorkArea.Height-14)*920/670));
        Height=Width*670/920;
        var o=engine.Settings;
        WithMod.IsChecked=o.IncludeAssist;
        ApplyTheme(o.LightTheme);
        ShowMode(o);
        engine.ModeReverted+=()=>Dispatcher.BeginInvoke(()=>{
            ShowMode(engine.Settings);dirty=true;Save();
        });
        Gain.Value=o.Gain;DeadLeft.Value=o.LeftDead;DeadRight.Value=o.RightDead;
        ShowSettings();
        Art.SetDeadzone(o.LeftDead,o.RightDead);
        Art.BackKeyClicked+=left=>{
            var box=left?LeftKey:RightKey;
            box.Focus();
            box.IsDropDownOpen=true;
        };
        initialized=true;
        engine.CalibrationCompleted+=v=>Dispatcher.BeginInvoke(()=>{
            Update(engine.Settings with{BiasX=v.X,BiasY=v.Y,BiasZ=v.Z});
            MotionView.ResetOrientation();
        });
        refresh.Tick+=(_,_)=>RenderState();
        save.Tick+=(_,_)=>Save();
        Loaded+=OnLoaded;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd=new WindowInteropHelper(this).Handle;
        if(HwndSource.FromHwnd(hwnd) is { } src)
            src.AddHook(WndProc);
        ApplyBackdrop(lightTheme);
    }

    static IntPtr WndProc(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled)
    {
        const int WM_NCCALCSIZE=0x0083;
        if(msg==WM_NCCALCSIZE && wParam!=IntPtr.Zero)
        {
            handled=true;
            return IntPtr.Zero;
        }
        return IntPtr.Zero;
    }

    void TitleDrag(object sender,System.Windows.Input.MouseButtonEventArgs e)
    {
        if(e.ButtonState==System.Windows.Input.MouseButtonState.Pressed)
        {
            try{DragMove();}catch{}
        }
    }

    void ApplyBackdrop(bool light)
    {
        try
        {
            var hwnd=new WindowInteropHelper(this).Handle;
            if(hwnd==IntPtr.Zero)return;
            if(HwndSource.FromHwnd(hwnd) is {CompositionTarget: not null} src)
                src.CompositionTarget.BackgroundColor=Colors.Transparent;
            var margins=new MARGINS{Left=-1,Right=-1,Top=-1,Bottom=-1};
            DwmExtendFrameIntoClientArea(hwnd,ref margins);
            int dark=light?0:1, round=2, acrylic=3;
            DwmSetWindowAttribute(hwnd,20,ref dark,sizeof(int));
            DwmSetWindowAttribute(hwnd,33,ref round,sizeof(int));
            DwmSetWindowAttribute(hwnd,38,ref acrylic,sizeof(int));
        }
        catch{}
    }

    static SolidColorBrush Hex(string hex)=>new((Color)ColorConverter.ConvertFromString(hex));

    void ApplyTheme(bool light)
    {
        lightTheme=light;
        void Set(string key,string hex)=>Resources[key]=Hex(hex);
        if(light)
        {
            Set("ShellBg","#C2F4F5F8");
            Set("ShellBorder","#2218181B");
            Set("CardBg","#B2FFFFFF");
            Set("CardBorder","#1818181B");
            Set("CardHoverBg","#D6FFFFFF");
            Set("InputBg","#B8EAECEF");
            Set("InputBorder","#2218181B");
            Set("InputHoverBorder","#4F18181B");
            Set("PopupBg","#F5FAFAFC");
            Set("PopupHoverBg","#1418181B");
            Set("PopupSelBg","#18181B");
            Set("PopupSelFg","#FAFAFA");
            Set("StripBg","#98E8EBEF");
            Set("BarBg","#A4ECEDF1");
            Set("LineSoft","#1418181B");
            Set("TextMain","#18181B");
            Set("TextSecondary","#3F3F46");
            Set("TextMuted","#666670");
            Set("TextDim","#82828D");
            Set("CtaBg","#18181B");
            Set("CtaFg","#FAFAFA");
            Set("CtaHoverBg","#2E2E34");
            Set("CtaDisabledBg","#1A18181B");
            Set("CtaDisabledFg","#6618181B");
            Set("SubBtnBg","#1018181B");
            Set("SubBtnBorder","#1E18181B");
            Set("SubBtnFg","#18181B");
            Set("SubBtnHoverBg","#1C18181B");
            Set("GhostHoverBg","#1218181B");
            Set("ModeSelectedBg","#D8FFFFFF");
            Set("ModeSelectedBorder","#8018181B");
            Set("ModeBarFill","#18181B");
            Set("PidBg","#1018181B");
            Set("PidBorder","#1C18181B");
            Set("TrackBg","#1E18181B");
            Set("TrackFill","#18181B");
            Set("ThumbFill","#FFFFFF");
            Set("ThumbStroke","#18181B");
            Set("NavPillBg","#88E4E6EC");
            Set("NavActiveBg","#18181B");
            Set("NavActiveFg","#FAFAFA");
            Set("HintCardBg","#80E8EBEF");
            Set("EmptyBg","#78FFFFFF");
            Set("DangerHoverBg","#20E11D48");
            Set("DangerHoverBorder","#88E11D48");
            Set("DangerHoverFg","#BE123C");
            Set("GlColor","#0284C7");
            Set("GrColor","#E11D48");
            Set("AxisYColor","#16A34A");
            Set("AxisZeroLine","#2818181B");
            Resources["StageBg"]=new RadialGradientBrush
            {
                Center=new Point(.5,.42),RadiusX=.78,RadiusY=.72,
                GradientStops=[new((Color)ColorConverter.ConvertFromString("#C8FFFFFF"),0),
                    new((Color)ColorConverter.ConvertFromString("#B4F2F4F8"),.72),
                    new((Color)ColorConverter.ConvertFromString("#A8E6E9F0"),1)]
            };
            Resources["SilkCardBg"]=new LinearGradientBrush
            {
                StartPoint=new Point(0,0),EndPoint=new Point(1,1),
                GradientStops=[new((Color)ColorConverter.ConvertFromString("#CEFFFFFF"),0),
                    new((Color)ColorConverter.ConvertFromString("#B4F0F2F7"),1)]
            };
        }
        else
        {
            Set("ShellBg","#B80B0B0D");
            Set("ShellBorder","#1FFAFAFA");
            Set("CardBg","#8816161B");
            Set("CardBorder","#1AFAFAFA");
            Set("CardHoverBg","#A6202026");
            Set("InputBg","#961D1D23");
            Set("InputBorder","#24FAFAFA");
            Set("InputHoverBorder","#55FAFAFA");
            Set("PopupBg","#F016161B");
            Set("PopupHoverBg","#22FAFAFA");
            Set("PopupSelBg","#30FAFAFA");
            Set("PopupSelFg","#FAFAFA");
            Set("StripBg","#7809090B");
            Set("BarBg","#8009090B");
            Set("LineSoft","#14FAFAFA");
            Set("TextMain","#FAFAFA");
            Set("TextSecondary","#C8C8CE");
            Set("TextMuted","#8D8D96");
            Set("TextDim","#686871");
            Set("CtaBg","#FAFAFA");
            Set("CtaFg","#0B0B0D");
            Set("CtaHoverBg","#E4E4E7");
            Set("CtaDisabledBg","#20FAFAFA");
            Set("CtaDisabledFg","#66FAFAFA");
            Set("SubBtnBg","#14FAFAFA");
            Set("SubBtnBorder","#22FAFAFA");
            Set("SubBtnFg","#E4E4E7");
            Set("SubBtnHoverBg","#24FAFAFA");
            Set("GhostHoverBg","#16FAFAFA");
            Set("ModeSelectedBg","#1EFAFAFA");
            Set("ModeSelectedBorder","#4CFAFAFA");
            Set("ModeBarFill","#FAFAFA");
            Set("PidBg","#5009090B");
            Set("PidBorder","#1EFAFAFA");
            Set("TrackBg","#22FAFAFA");
            Set("TrackFill","#EAEAEF");
            Set("ThumbFill","#FAFAFA");
            Set("ThumbStroke","#27272A");
            Set("NavPillBg","#78141418");
            Set("NavActiveBg","#FAFAFA");
            Set("NavActiveFg","#0B0B0D");
            Set("HintCardBg","#68121216");
            Set("EmptyBg","#58141418");
            Set("DangerHoverBg","#34F43F5E");
            Set("DangerHoverBorder","#99F43F5E");
            Set("DangerHoverFg","#FDA4AF");
            Set("GlColor","#56D8FF");
            Set("GrColor","#FF725C");
            Set("AxisYColor","#34D399");
            Set("AxisZeroLine","#30FAFAFA");
            Resources["StageBg"]=new RadialGradientBrush
            {
                Center=new Point(.5,.42),RadiusX=.78,RadiusY=.72,
                GradientStops=[new((Color)ColorConverter.ConvertFromString("#7226262E"),0),
                    new((Color)ColorConverter.ConvertFromString("#8A141419"),.72),
                    new((Color)ColorConverter.ConvertFromString("#9E0D0D11"),1)]
            };
            Resources["SilkCardBg"]=new LinearGradientBrush
            {
                StartPoint=new Point(0,0),EndPoint=new Point(1,1),
                GradientStops=[new((Color)ColorConverter.ConvertFromString("#8C1E1E25"),0),
                    new((Color)ColorConverter.ConvertFromString("#80141419"),1)]
            };
        }
        SunIcon.Visibility=light?Visibility.Collapsed:Visibility.Visible;
        MoonIcon.Visibility=light?Visibility.Visible:Visibility.Collapsed;
        if(trayTheme!=null)trayTheme.Text=light?"切换为深色磨砂":"切换为浅色磨砂";
        Art.SetTheme(light);
        MotionView.SetTheme(light);
        ApplyBackdrop(light);
        ShowAdapterView(AdaptLayer.Visibility==Visibility.Visible);
        rendered=null;
        if(initialized)
        {
            ShowMode(engine.Settings);
            RenderState();
        }
    }

    void ToggleTheme()
    {
        ApplyTheme(!lightTheme);
        Update(engine.Settings with{LightTheme=lightTheme});
        Save();
    }
    void ThemeClick(object sender,RoutedEventArgs e)=>ToggleTheme();

    void OnLoaded(object sender,RoutedEventArgs e)
    {
        refresh.Start();
        if(preview!=null)
        {
            engine.State=new(Phase.Looking,"正在搜索手柄","拔下 USB 线，长按顶部 SYNC 键至指示灯滚动。\n不用在 Windows 蓝牙设置中配对。");
            RenderState();
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                MotionView.Step(Frame.Neutral,engine.Settings,false,false);
                Screen(preview);
                engine.State=new(Phase.Playing,"蓝牙已连接",engine.Settings.Mode.Hint());
                engine.Current=new(Key.A|Key.GL|Key.Plus|Key.Up,new(.5f,.7f),default,new(0.18f,-0.25f,0.95f),new(12,-55,130),3920,1);
                engine.Signal=-56;engine.Hz=130;RenderState();
                MotionView.SetPreviewPose(18,-22,16,new(12,-55,130));
                Screen(preview+".connected.png");
                ApplyTheme(true);
                RenderState();
                MotionView.SetPreviewPose(18,-22,16,new(12,-55,130));
                Screen(preview+".light.png");
                ApplyTheme(false);
                foreach(var mode in new[]{PadMode.Xbox,PadMode.Pro1})
                {
                    engine.Settings=engine.Settings with{Mode=mode};
                    ShowMode(engine.Settings);
                    engine.State=new(Phase.Playing,"有线已连接",mode.Hint());
                    engine.Wired=true;engine.Hz=250;RenderState();
                    MotionView.SetPreviewPose(18,-22,16,new(12,-55,130));
                    Screen(preview+"."+mode.Id()+".png");
                }
                ShowAdapterView(true);
                ApplyGames(new SilksongPackage(null),new SilksongPackage(null).Inspect(),Recompiled.Find());
                GameNotice.Text=GameTip;UpdateAdapters();Screen(preview+".list.png");
                ApplyTheme(true);
                UpdateAdapters();Screen(preview+".list.light.png");
                exiting=true;Close();
            }));
            return;
        }
        CompositionTarget.Rendering+=DrawLatest;
        var menu=new Forms.ContextMenuStrip();
        var showItem=new Forms.ToolStripMenuItem("显示手柄助手",null,(_,_)=>Dispatcher.BeginInvoke(Restore));
        showItem.Font=new System.Drawing.Font(showItem.Font,System.Drawing.FontStyle.Bold);
        menu.Items.Add(showItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        trayNative=new Forms.ToolStripMenuItem("原生 NS2 Pro",null,(_,_)=>Dispatcher.BeginInvoke(()=>SelectMode(PadMode.Native)));
        trayXbox=new Forms.ToolStripMenuItem("Xbox 360",null,(_,_)=>Dispatcher.BeginInvoke(()=>SelectMode(PadMode.Xbox)));
        trayPro1=new Forms.ToolStripMenuItem("NS Pro 一代",null,(_,_)=>Dispatcher.BeginInvoke(()=>SelectMode(PadMode.Pro1)));
        menu.Items.Add(trayNative);
        menu.Items.Add(trayXbox);
        menu.Items.Add(trayPro1);
        menu.Items.Add(new Forms.ToolStripSeparator());
        trayTheme=new Forms.ToolStripMenuItem(lightTheme?"切换为深色磨砂":"切换为浅色磨砂",null,(_,_)=>Dispatcher.BeginInvoke(ToggleTheme));
        menu.Items.Add(trayTheme);
        menu.Items.Add("断开并退出",null,(_,_)=>Dispatcher.BeginInvoke(QuitApp));
        UpdateTrayModes();
        tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        tray.ContextMenuStrip=menu;tray.Text="NS2 Pro 手柄助手";
        tray.Visible=true;
        tray.MouseClick+=(_,args)=>{if(args.Button==Forms.MouseButtons.Left)Dispatcher.BeginInvoke(Restore);};
        if(Application.Current!=null)Application.Current.SessionEnding+=(_,_)=>QuitApp();
        if(wake!=null)listener=ThreadPool.RegisterWaitForSingleObject(wake,(_,_)=>Dispatcher.BeginInvoke(Restore),null,-1,false);
        Start();
    }
    void Screen(string path)
    {
        UpdateLayout();
        var v=(FrameworkElement)Content;
        int w=(int)Math.Round(v.ActualWidth), h=(int)Math.Round(v.ActualHeight);
        // Simulate subtle blurred desktop ambient backdrop for offline preview renders
        var dv=new DrawingVisual();
        using(var dc=dv.RenderOpen())
        {
            var bg=lightTheme
                ?new LinearGradientBrush(Color.FromRgb(210,224,242),Color.FromRgb(238,228,244),35)
                :new LinearGradientBrush(Color.FromRgb(22,30,48),Color.FromRgb(32,20,42),35);
            dc.DrawRectangle(bg,null,new Rect(0,0,w,h));
            var orb1=new RadialGradientBrush(lightTheme?Color.FromArgb(140,147,197,253):Color.FromArgb(110,56,189,248),Colors.Transparent);
            var orb2=new RadialGradientBrush(lightTheme?Color.FromArgb(130,253,164,175):Color.FromArgb(95,244,63,94),Colors.Transparent);
            dc.DrawEllipse(orb1,null,new Point(w*0.22,h*0.28),w*0.42,h*0.48);
            dc.DrawEllipse(orb2,null,new Point(w*0.80,h*0.74),w*0.38,h*0.45);
            dc.DrawRectangle(new VisualBrush(v),null,new Rect(0,0,w,h));
        }
        var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bitmap.Render(dv);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file=File.Create(path);encoder.Save(file);
    }
    void Start()
    {
        if(closing||running is {IsCompleted:false})return;
        cancel?.Dispose();cancel=new();
        var ct=cancel.Token;
        running=Task.Run(()=>engine.Run(ct));
        ActionButton.IsEnabled=true;
    }
    async Task Stop()
    {
        if(cancel!=null)cancel.Cancel();
        if(running!=null)
        {
            try{await running;}catch(Exception ex){Local.Log(ex.ToString());}
        }
    }
    void Restore()
    {
        if(closing)return;
        Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();
        Topmost=true;Topmost=false;
    }
    void HideToTray(bool notify)
    {
        if(closing||preview!=null)return;
        tray.Visible=true;
        Hide();
        if(notify&&!trayTipShown)
        {
            trayTipShown=true;
            tray.ShowBalloonTip(2000,"NS2 Pro 手柄助手","已收至系统托盘后台运行。单击图标可恢复窗口，右键可断开并退出。",Forms.ToolTipIcon.Info);
        }
    }
    void QuitApp()
    {
        if(closing)return;
        quitRequested=true;
        Close();
    }
    void UpdateTrayModes()
    {
        if(trayNative==null||trayXbox==null||trayPro1==null)return;
        var mode=engine.Settings.Mode;
        bool canSwitch=engine.State.Phase!=Phase.Linking;
        trayNative.Checked=mode==PadMode.Native;trayNative.Enabled=canSwitch;
        trayXbox.Checked=mode==PadMode.Xbox;trayXbox.Enabled=canSwitch;
        trayPro1.Checked=mode==PadMode.Pro1;trayPro1.Enabled=canSwitch;
    }
    long lastDisplayed;
    void DrawLatest(object? sender,EventArgs e)
    {
        if(!IsVisible||WindowState==WindowState.Minimized||AdaptLayer.Visibility==Visibility.Visible)return;
        bool on=engine.State.Phase==Phase.Playing;
        var frame=on?engine.Current:Frame.Neutral;
        var o=engine.Settings;
        MotionView.Step(frame,o,on,engine.Calibrating);
        if(on)
        {
            if(frame.At!=lastDisplayed&&frame.At!=0)
            {
                lastDisplayed=frame.At;
                engine.Displayed(frame);
                Art.Set(frame,true);
            }
            UpdateMotionReadout(frame.Rate-new Vector3(o.BiasX,o.BiasY,o.BiasZ),true);
        }
    }
    static SolidColorBrush BrushOf(byte r,byte g,byte b,byte a=255)=>new(Color.FromArgb(a,r,g,b));
    static void SetAxisBar(System.Windows.Controls.Border bar,float rate)
    {
        double mag=Math.Clamp(Math.Abs(rate)/180.0,0,1);
        double half=48;
        double w=Math.Max(4,mag*half);
        bar.Width=w;
        bar.Margin=new Thickness(rate>=0?half:half-w,0,0,0);
    }
    void UpdateMotionReadout(Vector3 g,bool on)
    {
        if(!on||engine.Calibrating)
        {
            MotionX.Text="—";MotionY.Text="—";MotionZ.Text="—";
            SetAxisBar(BarX,0);SetAxisBar(BarY,0);SetAxisBar(BarZ,0);
            return;
        }
        // Align readout with 3D model axes (X=Pitch, Y=Yaw, Z=Roll) per Switch 2 Pro IMU layout
        float gx=g.X, gy=g.Z, gz=-g.Y;
        MotionX.Text=$"{gx:F1}";
        MotionY.Text=$"{gy:F1}";
        MotionZ.Text=$"{gz:F1}";
        SetAxisBar(BarX,gx);
        SetAxisBar(BarY,gy);
        SetAxisBar(BarZ,gz);
    }
    void RenderState()
    {
        var s=engine.State;
        bool on=s.Phase==Phase.Playing;
        ModeChoices.IsEnabled=s.Phase!=Phase.Linking;
        UpdateTrayModes();
        SilkNavDot.Visibility=on&&engine.GameLinked?Visibility.Visible:Visibility.Collapsed;
        UpdateAdapters();
        if(s!=rendered)
        {
            rendered=s;
            var wired=on&&engine.Wired;
            BleGlyph.Visibility=on&&!wired?Visibility.Visible:Visibility.Collapsed;
            Transport.Text=on?(wired?"USB":"BLE"):"USB · BLE";
            if(on&&wired)
            {
                Transport.Foreground=lightTheme?BrushOf(21,128,61):BrushOf(52,211,153);
                TransportBadge.Background=lightTheme?BrushOf(22,163,74,24):BrushOf(52,211,153,26);
                TransportBadge.BorderBrush=lightTheme?BrushOf(22,163,74,80):BrushOf(52,211,153,75);
            }
            else if(on)
            {
                Transport.Foreground=lightTheme?BrushOf(2,132,199):BrushOf(86,216,255);
                TransportBadge.Background=lightTheme?BrushOf(2,132,199,22):BrushOf(86,216,255,24);
                TransportBadge.BorderBrush=lightTheme?BrushOf(2,132,199,78):BrushOf(86,216,255,75);
            }
            else
            {
                Transport.Foreground=(Brush)Resources["TextMuted"];
                TransportBadge.Background=(Brush)Resources["SubBtnBg"];
                TransportBadge.BorderBrush=(Brush)Resources["SubBtnBorder"];
            }
            SignalLabel.Text=wired?"输入间隔":engine.Signal==0&&on?"输入间隔":"连接时信号";
            Headline.FontSize=s.Title.Length>18?15:s.Title.Length>12?17:20;
            Headline.Text=s.Title;Hint.Text=s.Hint;
            Headline.ToolTip=s.Title;
            var dotColor=s.Phase switch{
                Phase.Playing=>lightTheme?Color.FromRgb(22,163,74):Color.FromRgb(52,211,153),
                Phase.Retry=>lightTheme?Color.FromRgb(217,119,6):Color.FromRgb(251,191,36),
                Phase.Idle=>Color.FromRgb(148,163,184),
                _=>lightTheme?Color.FromRgb(2,132,199):Color.FromRgb(86,216,255)};
            Dot.Fill=new SolidColorBrush(dotColor);
            DotGlow.Fill=new SolidColorBrush(Color.FromArgb(64,dotColor.R,dotColor.G,dotColor.B));
            FooterDot.Fill=new SolidColorBrush(dotColor);
            ActionButton.Style=(Style)FindResource(s.Phase==Phase.Idle?"PrimaryBtn":"DangerGhostBtn");
            ActionButton.Content=s.Phase switch{
                Phase.Playing=>"断开连接",Phase.Idle=>"开始搜索",Phase.Linking=>"取消连接",_=>"暂停搜索"};
            tray.Text="NS2 Pro · "+(s.Title.Length>40?s.Title[..40]:s.Title);
            if(on && !IsVisible)tray.ShowBalloonTip(1800,"NS2 Pro","手柄已连接，可以启动游戏。",Forms.ToolTipIcon.Info);
        }
        var f=on?engine.Current:Frame.Neutral;
        if(!on||preview!=null)Art.Set(f,on);
        bool lowBle=on&&!engine.Wired&&engine.Hz is >0 and <35;
        Frequency.Text=on && engine.Hz>0?$"{engine.Hz} Hz":"—";
        Frequency.Foreground=lowBle?(lightTheme?BrushOf(217,119,6):BrushOf(251,191,36)):(Brush)Resources["TextMain"];

        if(on && (f.Millivolts is >=2500 and <=4700 || f.PowerInfo>=0))
        {
            if(f.Millivolts is >=2500 and <=4700)
                smoothedMv=(preview!=null||smoothedMv<=0||Math.Abs(f.Millivolts-smoothedMv)>300)?f.Millivolts:smoothedMv+(f.Millivolts-smoothedMv)*0.18;
            int mv=(int)Math.Round(smoothedMv);
            var (pct,charge)=Protocol.EstimateBattery(mv,f.ChargeState,f.PowerInfo);
            BatteryPct.Text=$"{pct}%";
            string voltText=mv>0?$"{mv/1000.0:F2} V":"—";
            Voltage.Text=charge switch{
                ChargeMode.Full=>$"已充满 · {voltText}",
                ChargeMode.Charging=>$"充电中 · {voltText}",
                _=>$"电池 · {voltText}"
            };
            BatteryPanel.ToolTip=f.PowerInfo>=0
                ?$"任天堂官方电量 {(f.PowerInfo>>2)&0xF}/9 格 · 电压 {voltText}"
                :$"手柄电池电压 {voltText}（按实机曲线估算）";
            BatteryBar.Width=Math.Max(2,13.4*pct/100.0);
            BatteryBar.Background=charge==ChargeMode.Charging
                ?(lightTheme?BrushOf(2,132,199):BrushOf(86,216,255))
                :pct>50?(lightTheme?BrushOf(22,163,74):BrushOf(52,211,153))
                :pct>20?(lightTheme?BrushOf(217,119,6):BrushOf(251,191,36))
                :BrushOf(244,63,94);
        }
        else
        {
            smoothedMv=0;
            BatteryPct.Text="—";
            Voltage.Text="电池电量";
            BatteryPanel.ToolTip="手柄电池电压与估算电量";
            BatteryBar.Width=0;
        }

        Rssi.Text=on?(engine.Wired||engine.Signal==0?(engine.Hz>0?$"{1000.0/engine.Hz:F1} ms":"—"):$"{engine.Signal} dBm"):"—";
        var o=engine.Settings;
        var g=f.Rate-new Vector3(o.BiasX,o.BiasY,o.BiasZ);
        UpdateMotionReadout(g,on);

        Buzz.IsEnabled=on&&!engine.Buzzing&&!engine.Calibrating&&Gain.Value>0;
        Cal.IsEnabled=on&&!engine.Calibrating&&!engine.Buzzing;
        var note=saveError?"未能保存设置，请检查目录权限":engine.Note;
        if(note==""&&lowBle)note="蓝牙输入偏慢，请靠近天线或接入 USB 数据线。";
        if(on&&engine.GameLinked&&!saveError&&engine.Note=="")note="《丝之歌》已接入   ·   NS2 Pro";
        if(note!=lastNote||note=="")
        {
            lastNote=note;
            Footer.Text=note!=""?note:o.Mode.Label()+(on?" 已就绪":"")+"   ·   "+o.Mode.UsbId();
        }
    }
    bool showingMode;
    void ShowMode(Options o)
    {
        showingMode=true;
        try
        {
            (o.Mode switch{PadMode.Xbox=>ModeXbox,PadMode.Pro1=>ModePro1,_=>ModeNative}).IsChecked=true;
            var activePid=(Brush)Resources["TextMain"];
            var idlePid=(Brush)Resources["TextMuted"];
            NativePid.Foreground=o.Mode==PadMode.Native?activePid:idlePid;
            XboxPid.Foreground=o.Mode==PadMode.Xbox?activePid:idlePid;
            Pro1Pid.Foreground=o.Mode==PadMode.Pro1?activePid:idlePid;
            string[] Keys(string name)=>[name,"禁用","B","A","Y","X","L","R","ZL","ZR","左摇杆按下","右摇杆按下","＋","－","方向上","方向下","方向左","方向右","HOME"];
            LeftKey.ItemsSource=Keys(o.Mode==PadMode.Native?"原生背键":"默认 · 左摇杆按下");
            RightKey.ItemsSource=Keys(o.Mode==PadMode.Native?"原生背键":"默认 · 右摇杆按下");
            LeftKey.SelectedIndex=(int)o.Left;RightKey.SelectedIndex=(int)o.Right;
            MotionHeading.Text=o.Mode==PadMode.Xbox?"六轴体感 · 仅预览":"六轴体感";
            RumbleHeading.Text=o.Mode==PadMode.Xbox?"双马达震动":"HD 震动";
            UpdateTrayModes();
        }
        finally{showingMode=false;}
    }
    void SelectMode(PadMode mode)
    {
        if(mode==engine.Settings.Mode)return;
        engine.Note="";
        Update(engine.Settings with{Mode=mode});
        ShowMode(engine.Settings);
        Save();
        RenderState();
    }
    void ModeChanged(object sender,RoutedEventArgs e)
    {
        if(!initialized||showingMode)return;
        if(sender is System.Windows.Controls.RadioButton b && Enum.TryParse<PadMode>(b.Tag?.ToString(),out var mode))
            SelectMode(mode);
    }
    void ShowSettings(){GainText.Text=$"{Gain.Value:0}%";DeadLeftText.Text=$"{DeadLeft.Value:0}%";DeadRightText.Text=$"{DeadRight.Value:0}%";}
    void Update(Options o)
    {
        engine.Settings=o.Normalize();dirty=true;
        save.Stop();save.Start();
    }
    void Save()
    {
        save.Stop();
        if(dirty){saveError=!Local.Save(engine.Settings);dirty=saveError;}
    }
    void SettingsChanged(object sender,RoutedEventArgs e)
    {
        if(!initialized||showingMode)return;
        ShowSettings();
        int dl=(int)DeadLeft.Value, dr=(int)DeadRight.Value;
        Art.SetDeadzone(dl,dr);
        Update(engine.Settings with{Left=(Map)LeftKey.SelectedIndex,Right=(Map)RightKey.SelectedIndex,Gain=(int)Gain.Value,Dead=dl,DeadLeft=dl,DeadRight=dr});
    }
    void ResetBack(object sender,RoutedEventArgs e){LeftKey.SelectedIndex=0;RightKey.SelectedIndex=0;}
    void ResetDead(object sender,RoutedEventArgs e){DeadLeft.Value=5;DeadRight.Value=5;}
    void CalClick(object sender,RoutedEventArgs e){engine.Note="";engine.Calibrating=true;}
    void BuzzClick(object sender,RoutedEventArgs e){engine.Note="";engine.Buzz();}
    async void ToggleClick(object sender,RoutedEventArgs e)
    {
        if(running is {IsCompleted:false})
        {
            ActionButton.IsEnabled=false;
            await Stop();RenderState();ActionButton.IsEnabled=true;
        }
        else Start();
    }
    void MinimizeClick(object sender,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    void ExitClick(object sender,RoutedEventArgs e)=>HideToTray(true);
    void QuitClick(object sender,RoutedEventArgs e)=>QuitApp();
    void TrayClick(object sender,RoutedEventArgs e)=>HideToTray(false);
    void LogClick(object sender,RoutedEventArgs e)
    {
        try{Process.Start(new ProcessStartInfo("notepad.exe"){ArgumentList={Local.LogFile},UseShellExecute=false});}
        catch(Exception ex){MessageBox.Show(this,ex.Message);}
    }
    void HelpClick(object sender,RoutedEventArgs e)
    {
        MessageBox.Show(this,"1. 有线模式会占用手柄的控制接口。先退出游戏和其他手柄工具，插入 USB 数据线，等程序显示有线已连接。\n\n"+
            "2. 无线使用时打开电脑蓝牙，拔掉数据线。长按顶部 USB-C 口旁的 SYNC 小圆键至指示灯滚动。不要在系统中手动配对。\n\n"+
            "3. 优先选原生 NS2 Pro。游戏只支持 XInput 时选 Xbox 360，支持初代 Switch Pro 时可选 NS Pro 一代。等助手显示已连接再开游戏。切换后若未识别，请重启游戏。\n\n"+
            "4. Xbox 模式按位置对应，实体 B / A / Y / X 对应 Xbox A / B / X / Y。体感只在助手里预览。两种兼容模式默认将 GL 和 GR 对应到按下左右摇杆。自定义背键按实体键名设置，也可直接点击左侧手柄图上的 GL / GR。\n\n"+
            "5. 点击窗口右上角关闭或底部「收至托盘」会常驻系统托盘继续运行；右键托盘图标可快速切换模式、明暗主题或断开退出。\n\n"+
            "6. 《丝之歌》和转译游戏可在顶部的「游戏适配」页中管理。","连接帮助",MessageBoxButton.OK,MessageBoxImage.Information);
    }
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if(exiting)return;
        e.Cancel=true;
        if(!quitRequested)
        {
            HideToTray(true);
            return;
        }
        if(closing)return;
        closing=true;CompositionTarget.Rendering-=DrawLatest;refresh.Stop();Save();listener?.Unregister(null);
        IsEnabled=false;tray.Visible=false;tray.Dispose();
        await Task.Yield();
        await Task.WhenAny(Stop(),Task.Delay(3500));
        exiting=true;Close();
    }
}
