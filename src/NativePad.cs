namespace NS2Pro;

sealed class NativePad(PadMode mode=PadMode.Native,bool wireless=false) : IAsyncDisposable
{
    public PadMode Mode {get;} = mode;
    static readonly Key[] Bits = [Key.B,Key.A,Key.Y,Key.X,Key.R,Key.ZR,Key.Plus,Key.RS,
        Key.Down,Key.Right,Key.Left,Key.Up,Key.L,Key.ZL,Key.Minus,Key.LS,Key.Home,Key.Shot,Key.GR,Key.GL,Key.Chat];
    public static byte[] Encode(Frame f,Options o)
    {
        var b=new byte[30];
        EncodeInto(f,o,b);
        return b;
    }
    static void EncodeInto(Frame f,Options o,byte[] b)
    {
        uint bits=0;
        Key k=f.Remap(o);
        for(int i=0;i<Bits.Length;i++) if((k&Bits[i])!=0)bits|=1u<<i;
        WriteUInt32LittleEndian(b,bits);
        void Put(int i,float v)=> WriteInt16LittleEndian(b.AsSpan(i),(short)Math.Clamp(MathF.Round(v),short.MinValue,short.MaxValue));
        static float Axis(float x)=>2048+x*(x>=0?2047:2048);
        Put(4,Axis(f.Left.X));Put(6,Axis(f.Left.Y));Put(8,Axis(f.Right.X));Put(10,Axis(f.Right.Y));
        Put(12,f.Accel.X*4096);Put(14,f.Accel.Y*4096);Put(16,f.Accel.Z*4096);
        // The first-generation encoder converts its input from 16.384 counts per degree/s.
        float scale=o.Mode==PadMode.Pro1?16.384f:1f/.07f;
        Put(18,(f.Rate.X-o.BiasX)*scale);Put(20,(f.Rate.Y-o.BiasY)*scale);Put(22,(f.Rate.Z-o.BiasZ)*scale);
        WriteUInt32LittleEndian(b.AsSpan(24),unchecked((uint)(long)(f.At*(1000000.0/Stopwatch.Frequency))));
        WriteUInt16LittleEndian(b.AsSpan(28),(ushort)f.Millivolts);
    }
    public static byte[] Scale(byte[] raw,int gain)
    {
        var result=new byte[33];
        raw.AsSpan(0,32).CopyTo(result.AsSpan(1));
        if(gain==100)return result;
        if(gain<=0)return Protocol.Vibration(raw[0]&15,0,0,0);
        for(int side=1;side<=17;side+=16)
        {
            int n=(result[side]>>4)-4;
            if(n is <1 or >3)continue;
            for(int i=0;i<n;i++)
            {
                var part=result.AsSpan(side+1+i*5,5);
                ulong w=0;
                for(int j=4;j>=0;j--)w=(w<<8)|part[j];
                foreach(int offset in new[]{10,30})
                {
                    const ulong mask=1023;
                    var a=(((w>>offset)&mask)*(uint)gain+50)/100;
                    w=(w&~(mask<<offset))|(a<<offset);
                }
                for(int j=0;j<5;j++)part[j]=(byte)(w>>(j*8));
            }
        }
        return result;
    }
    readonly PadOutbox frames=new();
    readonly CancellationTokenSource closing=new();
    readonly TaskCompletionSource attached=new(TaskCreationOptions.RunContinuationsAsynchronously);
    Process? proc;
    Task? reader,writer;
    public bool Online => proc is {HasExited:false} && reader?.IsCompleted==false && writer?.IsCompleted==false;
    public void Push(Frame f,Options o)=>frames.Post(f,o);
    public string DispatchStats()=>frames.TakeStats();
    public async Task Start(Action<byte[]> feedback,CancellationToken ct)
    {
        var exe=Path.Combine(AppContext.BaseDirectory,"runtime","NS2Pro.USB.exe");
        if(!File.Exists(exe))throw new IOException("缺少手柄输出组件");
        if(!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"USBip","usbip.exe")))
            throw new IOException("请先安装 usbip-win2");
        var p=new Process{StartInfo=new(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=AppContext.BaseDirectory}};
        p.StartInfo.ArgumentList.Add(Mode.Id());
        p.ErrorDataReceived+=(_,e)=>{if(!string.IsNullOrWhiteSpace(e.Data))Local.Log(e.Data);};
        if(!p.Start())throw new IOException("启动 USB 组件失败");
        proc=p;
        if(wireless)LowLatency.Child(p);
        p.BeginErrorReadLine();
        var token=closing.Token;
        // Do not block a WinRT callback, and do not queue an asynchronous pipe write
        // to the shared thread pool on every BLE notification.
        writer=Task.Factory.StartNew(()=>{
            try
            {
                try{Thread.CurrentThread.Priority=ThreadPriority.AboveNormal;}catch{}
                Stream w=p.StandardInput.BaseStream;
                var bytes=new byte[30];
                while(frames.Take(out var sample))
                {
                    EncodeInto(sample.Frame,sample.Config,bytes);
                    w.Write(bytes,0,bytes.Length);
                    w.Flush();
                    frames.Dispatched(sample.Frame.At);
                }
            }
            catch(Exception ex){if(!frames.Closed)Local.Log("手柄输出写入 "+ex.Message);}
            finally{try{p.StandardInput.Close();}catch{}}
        },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
        reader=Task.Run(async ()=>{
            try
            {
                Stream r=p.StandardOutput.BaseStream;
                while(!token.IsCancellationRequested)
                {
                    byte[] b=new byte[34];
                    await r.ReadExactlyAsync(b,token);
                    if((b[32]&128)!=0)attached.TrySetResult();
                    if((b[32]&1)!=0)feedback(b);
                }
            }
            catch(Exception ex)
            {
                if(!token.IsCancellationRequested&&!frames.Closed)Local.Log("USB 组件结束 "+ex.Message);
                attached.TrySetException(new IOException("USB/IP 连接失败，请检查驱动或重启电脑"));
            }
        });
        await attached.Task.WaitAsync(TimeSpan.FromSeconds(15),ct);
        for(int n=0;n<60;n++)
        {
            if(!Online)break;
            if(UsbCheck.Ready(Mode))
            {
                Local.Log($"Windows 已枚举 {Mode.Label()} · {Mode.UsbId()}");
                return;
            }
            await Task.Delay(125,ct);
        }
        throw new IOException(Mode.Label()+" 未就绪，请检查 USB/IP 驱动");
    }
    public async ValueTask DisposeAsync()
    {
        frames.Close();
        if(proc!=null)
        {
            try
            {
                await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(1));
            }
            catch {try { if(!proc.HasExited)proc.Kill(); } catch{}}
            closing.Cancel();
            try {await Task.WhenAll(reader??Task.CompletedTask,writer??Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(1));}catch{}
            proc.Dispose();
            for(int i=0;i<25 && UsbCheck.Present(Mode);i++)await Task.Delay(40);
        }
        closing.Dispose();
    }
}

// The input producer wakes a single dedicated USB writer. Keep transitions in order,
// replace pending motion-only samples with the latest pose, never poll or spin.
sealed class PadOutbox
{
    public readonly record struct Sample(Frame Frame,Options Config,Key Buttons);
    readonly Sample[] queue=new Sample[32];
    readonly object gate=new();
    int read,count,merged,dropped,delivered;
    long sum,peak;
    public volatile bool Closed;
    public void Post(Frame frame,Options config)
    {
        Sample incoming=new(frame,config,frame.Remap(config));
        lock(gate)
        {
            if(Closed)return;
            int last=(read+count-1)&31;
            if(count!=0 && incoming.Buttons==queue[last].Buttons)
            {
                queue[last]=incoming;merged++;
                return;
            }
            if(count==queue.Length){read=(read+1)&31;count--;dropped++;}
            queue[(read+count)&31]=incoming;
            if(++count==1)Monitor.Pulse(gate);
        }
    }
    public bool Take(out Sample item)
    {
        lock(gate)
        {
            while(!Closed&&count==0)Monitor.Wait(gate);
            if(Closed){item=default;return false;}
            item=queue[read];read=(read+1)&31;count--;
            return true;
        }
    }
    public void Close(){lock(gate){Closed=true;Monitor.PulseAll(gate);}}
    public void Dispatched(long at)
    {
        long elapsed=Stopwatch.GetTimestamp()-at;
        lock(gate){delivered++;sum+=elapsed;peak=Math.Max(peak,elapsed);}
    }
    public string TakeStats()
    {
        int n,m,d;long ticks,max;
        lock(gate)
        {
            n=delivered;m=merged;d=dropped;ticks=sum;max=peak;
            delivered=merged=dropped=0;sum=peak=0;
        }
        if(n==0)return "";
        double unit=1000.0/Stopwatch.Frequency;
        return $"，收包至管道均值/最大 {ticks*unit/n:F3}/{max*unit:F3} ms，合并 {m}，溢出 {d}";
    }
}
