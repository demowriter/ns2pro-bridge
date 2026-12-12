namespace NS2Pro;
enum Phase { Idle, Wired, Looking, Linking, Playing, Retry }
record Status(Phase Phase,string Title,string Hint);

sealed class Engine
{
    Options settings=Local.Load();
    public Options Settings { get=>Volatile.Read(ref settings); set=>Volatile.Write(ref settings,value); }
    readonly Lazy<GameFeed> game=new();
    public bool GameLinked=>Settings.Mode==PadMode.Native && game.IsValueCreated && game.Value.GameIsOpen;
    public event Action? ModeReverted;
    void RevertMode(PadMode failed,PadMode fallback)
    {
        Options old;
        do {
            old=Settings;
            if(old.Mode!=failed)return;
        } while(!ReferenceEquals(Interlocked.CompareExchange(ref settings,old with{Mode=fallback},old),old));
        Note=$"{failed.Label()} 未就绪，已恢复{fallback.Label()}。详情见日志。";
        ModeReverted?.Invoke();
    }
    public volatile Status State=new(Phase.Idle,"已暂停","点击开始搜索，然后插线或长按 SYNC 键。");
    public volatile Frame Current=Frame.Neutral;
    public volatile int Hz;
    public volatile int Signal;
    public volatile bool Wired;
    public int UiSamples;
    public long UiDelay;
    public void Displayed(Frame f)
    {
        Interlocked.Increment(ref UiSamples);
        Interlocked.Add(ref UiDelay,Stopwatch.GetTimestamp()-f.At);
    }
    public volatile string Note="";
    public volatile bool Calibrating;
    long buzzUntil;
    public bool Buzzing => Environment.TickCount64<Interlocked.Read(ref buzzUntil);
    public void Buzz() => Interlocked.Exchange(ref buzzUntil,Environment.TickCount64+400);
    public event Action<Vector3>? CalibrationCompleted;
    public event Action<Status>? Changed;
    int calibratedCount;
    long calStart;
    Vector3 sum, sum2;
    void ObserveCalibration(Frame f)
    {
        if(!Calibrating){calStart=0;return;}
        if(calStart==0){calStart=f.At;calibratedCount=0;sum=sum2=default;}
        calibratedCount++;
        sum+=f.Rate; sum2+=f.Rate*f.Rate;
        if(f.Rate.Length()>12 || f.Accel.Length() is <.78f or >1.22f)
        {
            Calibrating=false;Note="请将手柄平放，保持静止再校准";return;
        }
        if(Stopwatch.GetElapsedTime(calStart,f.At).TotalSeconds<2)return;
        Vector3 mean=sum/calibratedCount;
        var variance=sum2/calibratedCount-mean*mean;
        Calibrating=false;
        if(calibratedCount<20 || variance.Length()>1.3f || mean.Length()>9)
        {Note="手柄移动或数据不足，请重试";return;}
        CalibrationCompleted?.Invoke(mean);
        Note="体感零点已校准";
    }
    void Set(Phase s,string title,string hint="")
    {
        var status=new Status(s,title,hint);
        if(status==State)return;
        State=status; Local.Log(title+" "+hint); Changed?.Invoke(status);
    }
    public async Task Run(CancellationToken ct)
    {
        bool useLast=true;
        try
        {
            while(!ct.IsCancellationRequested)
            {
                try
                {
                    Target target;
                    Wired=UsbCheck.Physical()!=null;
                    if(Wired)target=Target.Usb;
                    else target=await RadioScan.Find(name=>Set(Phase.Looking,"正在搜索手柄","插入 USB 线，或长按顶部 SYNC 键至指示灯滚动。\n蓝牙连接无需在 Windows 里手动配对。"),useLast,ct);
                    useLast=false;
                    Wired=target.Wired;
                    Signal=target.Signal;
                    Local.Log(Wired?"发现有线 NS2 Pro":Signal==0?"使用已验证的蓝牙地址":$"发现 NS2 Pro，信号 {Signal} dBm，地址类型 {target.Type}");
                    await Connect(target,ct);
                    if(!ct.IsCancellationRequested)Set(Phase.Linking,"正在切换连接","正在准备另一种连接方式。");
                }
                catch(Exception e) when(!ct.IsCancellationRequested)
                {
                    Local.Log(e.ToString());
                    var reason=e switch{
                        TimeoutException=>"连接超时，请长按 SYNC 重试",
                        UnauthorizedAccessException=>"请检查 Windows 蓝牙与位置访问权限",
                        IOException=>e.Message,_=>$"连接失败 · 0x{e.HResult:X8}"};
                    Set(Phase.Retry,reason,"稍后自动重试。可插入数据线或长按 SYNC。");
                    await Task.Delay(2600,ct);
                }
                finally
                {
                    Current=Frame.Neutral;Hz=0;Calibrating=false;calStart=0;Note="";
                    Interlocked.Exchange(ref buzzUntil,0);
                }
            }
        }
        catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        catch(Exception e)when(ct.IsCancellationRequested){Local.Log("停止 "+e.Message);}
        finally {Set(Phase.Idle,"已暂停","点击开始搜索，再长按手柄顶部的 SYNC 键。");}
    }
    async Task Connect(Target target,CancellationToken ct)
    {
        using var latency=target.Wired?null:new LowLatency();
        int count=0;Key observed=0;float peak=0;long hapticCount=0;
        NativePad? usb=null;
        var gate=new object();
        var silksong=game.Value;
        async Task Detach()
        {
            NativePad? previous;
            lock(gate)
            {
                previous=usb;
                usb=null;
                silksong.Stop();
            }
            if(previous!=null)await previous.DisposeAsync();
        }
        long lastUI=0;
        void Input(Frame f){
            var o=Settings;
            ObserveCalibration(f);
            Current=f;
            Interlocked.Increment(ref count);
            observed|=f.Raw;
            peak=Math.Max(peak,f.Rate.Length());
            lock(gate)
            {
                if(usb==null||usb.Mode!=o.Mode)return;
                usb.Push(f,o);
                if(usb.Mode==PadMode.Native)silksong.Send(f,o);
            }
        }
        IInput session=target.Wired?new WiredLink(Input,()=>Settings):new BluetoothLink(Input,()=>Settings);
        string source=target.Wired?"USB":"BLE";
        Feedback? feedback=null;
        try
        {
            await session.Open(target,s=>Set(Phase.Linking,s,target.Wired?"请保持 USB 数据线连接。":"请保持手柄在电脑附近。"),ct);
            if(!target.Wired && UsbCheck.Physical()!=null)return;
            long last=Environment.TickCount64, lastReport=last; int previous=count,seq=0;
            int failures=0;
            bool wasTest=false;
            bool wasGame=false;
            long nextGameFeedback=0;
            PadMode fallback=PadMode.Native;
            bool recovering=false;
            while(!ct.IsCancellationRequested)
            {
                var mode=Settings.Mode;
                if(usb==null || usb.Mode!=mode)
                {
                    bool switching=usb!=null;
                    if(!recovering)Note="";
                    Set(Phase.Linking,(switching?"正在切换为 ":"正在创建 ")+mode.Label(),
                        switching?"正在更新游戏手柄，实体连接保持不变。":"已收到手柄输入，正在等待 Windows 就绪。");
                    if(switching)
                    {
                        Interlocked.Exchange(ref buzzUntil,0);
                        wasTest=wasGame=false;
                        try{await session.Vibrate(Protocol.Vibration(seq++,0,0,0),ct);}
                        catch(Exception ex)when(!ct.IsCancellationRequested){Local.Log("停止震动 "+ex.Message);}
                        await Detach();
                        ct.ThrowIfCancellationRequested();
                        if(Settings.Mode!=mode)continue;
                    }
                    var nextPad=new NativePad(mode,!target.Wired);
                    var motors=new Feedback(mode);
                    lock(gate)usb=nextPad;
                    try
                    {
                        await nextPad.Start(b=>{motors.Receive(b);Interlocked.Increment(ref hapticCount);},ct);
                    }
                    catch(Exception ex)when(!ct.IsCancellationRequested && session.Alive && !recovering && mode!=fallback)
                    {
                        Local.Log(mode.Label()+" 切换失败 "+ex);
                        await Detach();
                        recovering=true;
                        RevertMode(mode,fallback);
                        continue;
                    }
                    feedback=motors;
                    fallback=mode;
                    recovering=false;
                    if(Settings.Mode!=mode)continue;
                    Set(Phase.Playing,target.Wired?"有线已连接":"蓝牙已连接",mode.Hint());
                    last=lastReport=Environment.TickCount64;previous=Volatile.Read(ref count);
                }
                long now=Environment.TickCount64;
                var f=Current;
                var age=Stopwatch.GetElapsedTime(f.At).TotalMilliseconds;
                if(!target.Wired && now-lastUI>=600){lastUI=now;if(UsbCheck.Physical()!=null)return;}
                if(target.Wired && !session.Alive)return;
                if(age>2200 || (age>380&&!session.Alive))throw new IOException(source+" 连接已断开");
                if(!usb.Online)throw new IOException(mode.Label()+" 输出已断开");
                if(now-last>=1000)
                {
                    if(session is BluetoothLink bluetooth)bluetooth.CheckInterval(now);
                    int total=Volatile.Read(ref count);
                    Hz=(int)Math.Round((total-previous)*1000.0/(now-last));previous=total;last=now;
                    if(now-lastReport>=5000)
                    {
                        int ui=Interlocked.Exchange(ref UiSamples,0);
                        double lag=Interlocked.Exchange(ref UiDelay,0)*1000.0/Math.Max(1,ui)/Stopwatch.Frequency;
                        Local.Log($"{source} {Hz} Hz，界面取帧 {ui} 次，平均等待 {lag:F1} ms，累计 {total} 帧，GL={(observed&Key.GL)!=0} GR={(observed&Key.GR)!=0}，角速度峰值 {peak:F1} °/s，游戏震动包 {hapticCount}{usb.DispatchStats()}");
                        lastReport=now;
                    }
                }
                byte[]? packet=null;
                var requested=feedback!.Next(now,seq,Settings.Gain);
                bool test=Buzzing;
                if(test||wasTest)packet=Protocol.Vibration(seq++,200,145,test?Settings.Gain:0);
                else if(requested!=null){packet=requested;seq++;}
                else if(mode==PadMode.Native && now>=nextGameFeedback)
                {
                    nextGameFeedback=now+12;
                    if(wasGame!=GameLinked)
                    {
                        wasGame=!wasGame;
                        Local.Log(wasGame?"《丝之歌》插件已连接":"《丝之歌》插件已暂停或退出");
                    }
                    packet=silksong.Rumble(seq,Settings.Gain);
                    if(packet!=null){seq++;Interlocked.Increment(ref hapticCount);}
                }
                if(packet!=null)
                {
                    try
                    {
                        await session.Vibrate(packet,ct);
                        if(!wasTest && test)Local.Log($"已写入 {source} 震动测试");
                        if(failures>0)Note="";
                        failures=0;
                    }
                    catch(Exception e)when(!ct.IsCancellationRequested)
                    {
                        if(failures++==0)Local.Log("震动 "+e.Message);
                        Note="震动写入失败，请尝试重新连接";
                    }
                }
                wasTest=test;
                await Task.Delay(test?12:5,ct);
            }
        }
        finally
        {
            Local.Log($"连接结束，输入 {count} 帧，GL={(observed&Key.GL)!=0} GR={(observed&Key.GR)!=0}，角速度峰值 {peak:F1} °/s，游戏震动包 {hapticCount}");
            await Task.WhenAll(session.DisposeAsync().AsTask(),Detach());
        }
    }
}
