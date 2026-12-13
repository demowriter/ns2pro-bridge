using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;
using Windows.Storage.Streams;
using Windows.Foundation;

namespace NS2Pro;

record Target(ulong Address, BluetoothAddressType Type, short Signal)
{
    public bool Wired=>Address==0;
    public static Target Usb=>new(0,BluetoothAddressType.Public,0);
    static string PathName=>Path.Combine(Local.Folder,"last.txt");
    public void Remember()
    {
        if(Wired||Type!=BluetoothAddressType.Public)return;
        try{File.WriteAllText(PathName,Address.ToString("X12"));}catch{}
    }
    public static Target? Last()
    {
        try {
            var addr=Convert.ToUInt64(File.ReadAllText(PathName).Trim(),16);
            if(addr is >0 and <0x1000000000000) return new(addr,BluetoothAddressType.Public,0);
        }catch{}
        return null;
    }
}
static class RadioScan
{
    public static async Task<Target> Find(Action<string> onReady, bool saved, CancellationToken ct)
    {
        var adapter=await BluetoothAdapter.GetDefaultAsync().AsTask(ct).WaitAsync(TimeSpan.FromSeconds(6),ct);
        if(adapter==null || !adapter.IsLowEnergySupported) throw new IOException("未检测到支持 BLE 的蓝牙适配器");
        var radio=await adapter.GetRadioAsync().AsTask(ct).WaitAsync(TimeSpan.FromSeconds(5),ct);
        if(radio?.State is RadioState.Off or RadioState.Disabled)throw new IOException("请打开电脑蓝牙");
        var found = new TaskCompletionSource<Target>(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher=new BluetoothLEAdvertisementWatcher {ScanningMode=BluetoothLEScanningMode.Active};
        int received=0;
        void Received(BluetoothLEAdvertisementWatcher _,BluetoothLEAdvertisementReceivedEventArgs e)
        {
            try
            {
                if (Interlocked.Increment(ref received)==1) Local.Log("已收到 BLE 广播");
                var ad=e.Advertisement;
                bool match=false;
                foreach(var m in ad.ManufacturerData)
                {
                    if(m.CompanyId!=0x0553)continue;
                    var b=m.Data.ToArray();
                    if(Protocol.IsPro(m.CompanyId,b)){match=true;break;}
                    if(b.Length>=7 && ReadUInt16LittleEndian(b.AsSpan(3))==0x057e)return;
                }
                // Some scan responses carry only a local name. Confirm the Pro-only motor UUID before writing.
                if(!match && !ad.LocalName.EndsWith("Switch 2 Pro Controller",StringComparison.OrdinalIgnoreCase)) return;
                found.TrySetResult(new(e.BluetoothAddress,e.BluetoothAddressType,e.RawSignalStrengthInDBm));
            }
            catch (Exception ex) { found.TrySetException(ex); }
        }
        void Stopped(BluetoothLEAdvertisementWatcher _,BluetoothLEAdvertisementWatcherStoppedEventArgs e) =>
            found.TrySetException(new IOException($"蓝牙扫描中止 · {e.Error}"));
        watcher.Received+=Received;watcher.Stopped+=Stopped;
        try
        {
            watcher.Start();
            for(int i=0;i<20 && watcher.Status==BluetoothLEAdvertisementWatcherStatus.Created;i++)await Task.Delay(50,ct);
            if(watcher.Status!=BluetoothLEAdvertisementWatcherStatus.Started) {
                await Task.WhenAny(found.Task, Task.Delay(300,ct));
                if(found.Task.IsCompleted)return await found.Task;
                throw new IOException("扫描无法启动 · "+watcher.Status);
            }
            onReady(radio?.Name??"Bluetooth LE");
            long start=Environment.TickCount64;
            var known=saved?Target.Last():null;
            while(!found.Task.IsCompleted){
                if(UsbCheck.Physical()!=null)return Target.Usb;
                if (known!=null && Environment.TickCount64-start>4000) {
                    Local.Log("尝试上次成功连接的手柄地址");
                    return known;
                }
                await Task.WhenAny(found.Task,Task.Delay(600,ct));
                ct.ThrowIfCancellationRequested();
            }
            return await found.Task;
        }
        finally
        {
            watcher.Received-=Received;watcher.Stopped-=Stopped;
            if(watcher.Status==BluetoothLEAdvertisementWatcherStatus.Started)watcher.Stop();
        }
    }
}

sealed class BluetoothLink : IInput
{
    BluetoothLEDevice? device;
    GattSession? session;
    BluetoothLEPreferredConnectionParametersRequest? preference;
    Y700Switch2V60Viiper.Win11CustomConnectionParameters? fast;
    GattCharacteristic? input,proInput,reply,command,motor;
    readonly List<GattDeviceService> services = new();
    readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Action<Frame> receive;
    readonly Func<Options> config;
    Stick left = Stick.Default, right = Stick.Default;
    int powerInfo = -1;
    record Pending(byte[] Request, TaskCompletionSource<byte[]> Answer);
    volatile Pending? pending;
    volatile bool closing;
    readonly object inputGate = new();
    public bool Alive => device?.ConnectionStatus==BluetoothConnectionStatus.Connected;
    public BluetoothLink(Action<Frame> onInput,Func<Options> options) {receive=onInput;config=options;}
    static Task<T> Call<T>(IAsyncOperation<T> operation,CancellationToken ct,double seconds=5)
        => operation.AsTask(ct).WaitAsync(TimeSpan.FromSeconds(seconds),ct);
    public async Task Open(Target target, Action<string> stage,CancellationToken ct)
    {
        stage("正在连接手柄");
        device=await Call(BluetoothLEDevice.FromBluetoothAddressAsync(target.Address,target.Type),ct,8)
            ?? throw new IOException("无法打开手柄，请再次长按 SYNC");
        try
        {
            session=await Call(GattSession.FromDeviceIdAsync(device.BluetoothDeviceId),ct);
            if(session?.CanMaintainConnection==true)session.MaintainConnection=true;
        }
        catch(Exception e) when(!ct.IsCancellationRequested){Local.Log("GATT 会话 "+e.Message);}
        stage("正在查找手柄服务");
        var sr=await Call(device.GetGattServicesAsync(BluetoothCacheMode.Uncached),ct,13);
        if(sr.Status!=GattCommunicationStatus.Success)throw new IOException($"未找到手柄服务 · {sr.Status}");
        services.AddRange(sr.Services);
        Local.Log($"GATT 服务 {services.Count}，MTU {session?.MaxPduSize}");
        foreach(var s in services.OrderByDescending(x=>x.Uuid==Protocol.Service))
        {
            if(s.Uuid==new Guid("00001800-0000-1000-8000-00805f9b34fb")||s.Uuid==new Guid("00001801-0000-1000-8000-00805f9b34fb"))continue;
            var chars=await Call(s.GetCharacteristicsAsync(BluetoothCacheMode.Uncached),ct,7);
            if(chars.Status!=GattCommunicationStatus.Success)continue;
            foreach(var c in chars.Characteristics)
            {
                if(c.Uuid==Protocol.Input)input=c;
                if(c.Uuid==Protocol.ProInput)proInput=c;
                if(c.Uuid==Protocol.Reply)reply=c;
                if(c.Uuid==Protocol.Command)command=c;
                if(c.Uuid==Protocol.Motor)motor=c;
            }
            if(input!=null&&reply!=null&&command!=null&&motor!=null)break;
        }
        Local.Log($"GATT 特征 input={input?.AttributeHandle},ack={reply?.AttributeHandle},cmd={command?.AttributeHandle},rumble={motor?.AttributeHandle}");
        if(input==null||reply==null||command==null||motor==null)
            throw new IOException("NS2 Pro 特征不完整，请关闭其他手柄工具再试");
        try
        {
            try
            {
                fast=new();
                preference=device.RequestPreferredConnectionParameters(fast.Parameters);
                Local.Log("申请 7.5 ms 连接间隔 "+preference.Status);
            }
            catch(Exception e){Local.Log("使用 Windows 标准参数 "+e.Message);}
            if(preference?.Status!=BluetoothLEPreferredConnectionParametersRequestStatus.Success)
            {
                preference?.Dispose();fast=null;
                preference=device.RequestPreferredConnectionParameters(BluetoothLEPreferredConnectionParameters.ThroughputOptimized);
            }
            Local.Log("Windows BLE 参数 "+preference.Status);
        }
        catch(Exception e){Local.Log("使用默认连接参数 "+e.Message);}
        stage("正在启用体感和震动");
        reply.ValueChanged+=OnAck;
        await Notify(reply,ct);
        int missing=0;
        foreach(var r in Protocol.Setup())
        {
            var data=await Request(r,ct);
            missing=data==null?missing+1:0;
            if(missing>=3)throw new IOException("手柄连续未应答，请再次长按 SYNC");
        }
        left=await ReadStick(0x1fc042,0x130a8,ct);
        right=await ReadStick(0x1fc062,0x130e8,ct);
        if(proInput!=null)
        {
            try
            {
                var p=await Call(proInput.ReadValueAsync(BluetoothCacheMode.Uncached),ct,1);
                if(p.Status==GattCommunicationStatus.Success && p.Value.Length>=2)
                {
                    powerInfo=p.Value.ToArray()[1];
                    Local.Log($"BLE 官方电源 0x{powerInfo:X2} ({(powerInfo>>2)&0xF}/9)");
                }
            }
            catch{}
        }
        Local.Log($"摇杆中点 {left.Center} / {right.Center}");
        await SetRate(133,ct);
        stage("正在等待第一帧输入");
        input.ValueChanged+=OnReport;
        await Notify(input,ct);
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(4),ct);
        target.Remember();
        if(rateDescriptor!=null&&Interlocked.Exchange(ref TrialRequested,0)==1)
            trial=RunTrial(trialStop.Token);
        try{var p=device.GetConnectionParameters();Local.Log($"连接间隔 {p.ConnectionInterval*1.25:F2} ms，外设延迟 {p.ConnectionLatency}");}catch{}
    }
    public static int TrialRequested;
    readonly CancellationTokenSource trialStop=new();
    Task? trial;
    GattDescriptor? rateDescriptor;
    int requestedRate;
    int slowSeconds,refreshes;
    long nextRefresh;
    double intervalMs;
    public void CheckInterval(long now)
    {
        if(device==null||closing)return;
        try
        {
            var p=device.GetConnectionParameters();
            double ms=p.ConnectionInterval*1.25;
            if(intervalMs!=ms)
            {
                intervalMs=ms;
                Local.Log($"BLE 实际连接间隔 {ms:F2} ms，外设延迟 {p.ConnectionLatency}");
            }
            if(ms<=7.5 && p.ConnectionLatency==0){slowSeconds=0;return;}
            if(++slowSeconds<3 || now<nextRefresh || refreshes>=2)return;
            nextRefresh=now+30000;refreshes++;
            // Retain the existing request unless Windows accepts the new one.
            var candidate=new Y700Switch2V60Viiper.Win11CustomConnectionParameters();
            var next=device.RequestPreferredConnectionParameters(candidate.Parameters);
            Local.Log("BLE 重新申请 7.5 ms · "+next.Status);
            if(next.Status!=BluetoothLEPreferredConnectionParametersRequestStatus.Success){next.Dispose();return;}
            preference?.Dispose();preference=next;fast=candidate;
        }
        catch(Exception e){if(refreshes<2)Local.Log("BLE 参数检查 "+e.Message);refreshes=2;}
    }
    async Task<bool> SetRate(ushort value,CancellationToken ct)
    {
        try
        {
            if(rateDescriptor==null){
                var info=await Call(input!.GetDescriptorsAsync(BluetoothCacheMode.Uncached),ct,3);
                rateDescriptor=info.Descriptors.FirstOrDefault(d=>d.Uuid==new Guid("679d5510-5a24-4dee-9557-95df80486ecb"));
            }
            if(rateDescriptor==null){Local.Log("未发现手柄上报速率描述符");return false;}
            var write=await Call(rateDescriptor.WriteValueAsync(BitConverter.GetBytes(value).AsBuffer()),ct,2);
            Local.Log($"BLE 输入描述符请求 {value} · {write}，速率以新数据为准");
            if(write!=GattCommunicationStatus.Success)return false;
            Volatile.Write(ref requestedRate,value);
            return true;
        }
        catch(Exception e)when(!ct.IsCancellationRequested){Local.Log("保持原上报参数 "+e.Message);return false;}
    }
    long distinct;
    async Task RunTrial(CancellationToken ct)
    {
        // Diagnostic mode only, one active connection. Never change a stored bond or firmware.
        bool changed=false;
        try
        {
            await Task.Delay(5400,ct);
            if(!Alive||closing)return;
            changed=true;
            if(!await SetRate(250,ct))return;
            await Task.Delay(450,ct);
            long begin=Stopwatch.GetTimestamp(),n=Interlocked.Read(ref distinct);
            for(int i=0;i<12;i++)
            {
                await Task.Delay(500,ct);
                if(!Alive||Interlocked.Read(ref distinct)==n)break;
            }
            double seconds=Stopwatch.GetElapsedTime(begin).TotalSeconds;
            long received=Interlocked.Read(ref distinct)-n;
            Local.Log($"BLE 参数 250 单次测量 · {received} 个新时间戳 / {seconds:F3} 秒 = {received/seconds:F1} Hz");
        }
        catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        catch(Exception e){Local.Log("BLE 短测 "+e.Message);}
        finally
        {
            if(changed && Alive)
            {
                // A write ACK does not prove a new report rate. Always leave the known working setting in place.
                if(!await SetRate(133,CancellationToken.None))Local.Log("蓝牙参数恢复未确认，请重连。");
            }
        }
    }
    readonly byte[] payload=new byte[64];
    long started,previous;
    double maxGap,maxAge,totalAge;
    uint counter,previousClock;
    int samples,unique,longGaps;
    void Timings(Frame frame,ReadOnlySpan<byte> bytes,DateTimeOffset stack,DateTimeOffset entry)
    {
        uint now=ReadUInt32LittleEndian(bytes);
        if(started==0){started=previous=frame.At;counter=previousClock=now;return;}
        double interval=Stopwatch.GetElapsedTime(previous,frame.At).TotalMilliseconds;
        previous=frame.At;
        double age=(entry-stack).TotalMilliseconds;
        maxAge=Math.Max(maxAge,age);totalAge+=age;samples++;
        if(unchecked(now-previousClock) is >0 and <0x80000000u)
        {
            unique++;Interlocked.Increment(ref distinct);previousClock=now;
        }
        if(interval>12)longGaps++;
        maxGap=Math.Max(maxGap,interval);
        double ms=Stopwatch.GetElapsedTime(started,frame.At).TotalMilliseconds;
        if(ms<5000)return;
        var report=$"BLE 窗口 {samples*1000/ms:F1} Hz，新时间戳 {unique*1000/ms:F1} Hz，最大间隔 {maxGap:F1} ms，超过 12 ms 共 {longGaps} 次，Windows 回调均值/最大 {totalAge/samples:F2}/{maxAge:F2} ms，计数差 {unchecked(now-counter)} / {ms:F0} ms，参数 {Volatile.Read(ref requestedRate)}";
        ThreadPool.QueueUserWorkItem(_=>Local.Log(report));
        started=frame.At;counter=now;maxAge=totalAge=maxGap=0;samples=unique=longGaps=0;
    }
    static async Task Notify(GattCharacteristic c,CancellationToken ct)
    {
        var mode = (c.CharacteristicProperties & GattCharacteristicProperties.Notify)!=0
            ? GattClientCharacteristicConfigurationDescriptorValue.Notify : GattClientCharacteristicConfigurationDescriptorValue.Indicate;
        var status=await Call(c.WriteClientCharacteristicConfigurationDescriptorAsync(mode),ct);
        if(status!=GattCommunicationStatus.Success)throw new IOException("无法订阅手柄数据 · "+status);
    }
    static async Task Write(GattCharacteristic c, byte[] bytes, CancellationToken ct)
    {
        var mode=(c.CharacteristicProperties&GattCharacteristicProperties.WriteWithoutResponse)!=0
            ? GattWriteOption.WriteWithoutResponse:GattWriteOption.WriteWithResponse;
        var status=await Call(c.WriteValueAsync(bytes.AsBuffer(),mode),ct,2);
        if(status!=GattCommunicationStatus.Success)throw new IOException("手柄写入失败 · "+status);
    }
    async Task<byte[]?> Request(byte[] r,CancellationToken ct)
    {
        var wait=new Pending(r,new(TaskCreationOptions.RunContinuationsAsynchronously));
        pending=wait;
        try
        {
            await Write(command!,r,ct);
            var b=await wait.Answer.Task.WaitAsync(TimeSpan.FromMilliseconds(600),ct);
            Local.Log($"指令 {r[0]:X2}/{r[3]:X2} 收到 {b.Length} 字节，应答 {b[1]:X2}/{b[5]:X2}");
            return b;
        }
        catch(TimeoutException) { Local.Log($"指令 {r[0]:X2}/{r[3]:X2} 超时");return null; }
        finally {pending=null;}
    }
    async Task<Stick> ReadStick(uint saved,uint factory,CancellationToken ct)
    {
        foreach(uint address in new[]{saved,factory})
        {
            byte[]? v=await Request(Protocol.Calibration(address),ct);
            if(v?.Length>=25 && v[1]==1 && Stick.Decode(v.AsSpan(16,9)) is Stick s)return s;
        }
        return Stick.Default;
    }
    void OnAck(GattCharacteristic sender,GattValueChangedEventArgs e)
    {
        var wait=pending;
        if(wait==null||closing)return;
        try { byte[] b=e.CharacteristicValue.ToArray();if(Protocol.Matches(wait.Request,b))wait.Answer.TrySetResult(b); }
        catch(Exception err){wait.Answer.TrySetException(err);}
    }
    void OnReport(GattCharacteristic sender,GattValueChangedEventArgs e)
    {
        lock(inputGate)
        {
            if(closing)return;
            try
            {
                long at=Stopwatch.GetTimestamp();
                var entry=DateTimeOffset.UtcNow;
                var inputBytes=e.CharacteristicValue;
                int length=(int)Math.Min(inputBytes.Length,(uint)payload.Length);
                if(length<60)return;
                inputBytes.CopyTo(0,payload,0,length);
                var b=payload.AsSpan(0,length);
                var frame=Protocol.Decode(b,left,right,config(),at,powerInfo);
                if(frame==null)return;
                receive(frame);
                Timings(frame,b,e.Timestamp,entry);
                if(ready.TrySetResult()) Local.Log($"首帧 {b.Length} 字节，电压 {frame.Millivolts} mV");
            }
            catch(Exception ex){if(!ready.Task.IsCompleted)ready.TrySetException(ex);}
        }
    }
    public Task Vibrate(byte[] packet,CancellationToken ct) => Write(motor!,packet,ct);
    public async ValueTask DisposeAsync()
    {
        lock(inputGate)closing=true;
        trialStop.Cancel();
        if(trial!=null)try{await trial;}catch(Exception ex){Local.Log("结束蓝牙短测 "+ex.Message);}
        trialStop.Dispose();
        if(input!=null)input.ValueChanged-=OnReport;
        if(reply!=null)reply.ValueChanged-=OnAck;
        if(ready.Task.IsCompletedSuccessfully && Alive)
        {
            using var stop=new CancellationTokenSource(450);
            try {await Vibrate(Protocol.Vibration(0,0,0,0),stop.Token);} catch{}
            foreach(var c in new[]{input,reply}) if(c!=null)
                try {await Call(c.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.None),stop.Token,.35);}catch{}
        }
        try {preference?.Dispose();}catch{}
        try {if(session?.CanMaintainConnection==true)session.MaintainConnection=false;}catch{}
        foreach(var s in services)try{s.Dispose();}catch{}
        session?.Dispose();
        device?.Dispose();
    }
}
