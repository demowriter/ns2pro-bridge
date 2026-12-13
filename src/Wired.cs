using System.Text;
using Microsoft.Win32.SafeHandles;
namespace NS2Pro;

interface IInput : IAsyncDisposable
{
    bool Alive {get;}
    Task Open(Target target,Action<string> stage,CancellationToken ct);
    Task Vibrate(byte[] packet,CancellationToken ct);
}

static partial class UsbCheck
{
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Locate_DevNodeW(out uint node,string device,int flags);
    [DllImport("cfgmgr32.dll")]static extern uint CM_Get_Parent(out uint parent,uint node,int flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_IDW(uint node,StringBuilder text,int len,int flags);

    // Walk the real PnP parent chain. A VID/PID alone could point to our own virtual pad.
    public static string? Root(string path,string vidPid="VID_057E&PID_2069")
    {
        if(!path.StartsWith(@"\\?\"))return null;
        int end=path.LastIndexOf("#{",StringComparison.Ordinal);
        if(end<5 || CM_Locate_DevNodeW(out var node,path[4..end].Replace('#','\\'),0)!=0)return null;
        StringBuilder buf=new(512);
        for(int depth=0;depth<6;depth++)
        {
            if(CM_Get_Device_IDW(node,buf,buf.Capacity,0)!=0)return null;
            var id=buf.ToString().ToUpperInvariant();
            if(id.StartsWith(@"USB\"+vidPid+@"\"))return id;
            if(CM_Get_Parent(out var parent,node,0)!=0)break;
            node=parent;
        }
        return null;
    }
    public static string? Physical() => Interfaces(false).FirstOrDefault(p=>Root(p) is string id && !id.EndsWith(@"\B2"));
    public static bool Virtual(bool vendor)=>Interfaces(vendor).Any(p=>Root(p)?.EndsWith(@"\B2")==true);
    public static bool Ready(PadMode mode)
    {
        if(mode==PadMode.Native)return Virtual(false) && Virtual(true);
        string vidPid="VID_"+mode.UsbId().Replace(":","&PID_");
        return Interfaces(false,vidPid).Any(p=>Root(p,vidPid)==@"USB\"+vidPid+@"\"+mode.Serial());
    }
    public static bool Present(PadMode mode)
    {
        string id=@"USB\VID_"+mode.UsbId().Replace(":","&PID_")+@"\"+mode.Serial();
        return CM_Locate_DevNodeW(out _,id,0)==0;
    }
    internal static (Stick left,Stick right,int powerInfo) InitWired(SafeFileHandle fd,FileStream hid)
    {
        if(!WinUsb_Initialize(fd,out var usb))throw new IOException("手柄已被占用，请先退出游戏或 Steam");
        try
        {
            uint timeout=550;
            foreach(byte pipe in new byte[]{2,0x82})WinUsb_SetPipePolicy(usb,pipe,3,4,ref timeout);
            byte[] Send(byte[] r)
            {
                r[2]=0;
                if(!WinUsb_WritePipe(usb,2,r,r.Length,out int written,0)||written!=r.Length)
                    throw new IOException("USB 初始化写入失败，请重新插线");
                byte[] response=new byte[128];
                for(int k=0;k<3;k++)
                {
                    if(!WinUsb_ReadPipe(usb,0x82,response,response.Length,out var n,0))break;
                    if(n>=8 && response[0]==r[0] && response[3]==r[3])return response[..n];
                }
                return [];
            }
            Stick Read(uint address)
            {
                var b=Send(Protocol.Calibration(address));
                if(b.Length>=25 && ReadUInt32LittleEndian(b.AsSpan(12))==address && Stick.Decode(b.AsSpan(16)) is Stick s)return s;
                return Stick.Default;
            }
            Send(Protocol.Setup().First());
            Send(Protocol.Request(9,7,1,0,0,0,0,0,0,0));
            Send(Protocol.Request(0x0c,2,0x27,0,0,0));
            Send(Protocol.Request(0x0c,4,0x27,0,0,0));
            int powerInfo=-1;
            try
            {
                // Peek one native Report 0x09 frame (~4 ms) to read Nintendo's official PowerInfo byte before switching to Report 0x05.
                Send(Protocol.Request(3,0x0a,9,0,0,0));
                using var peekCts=new CancellationTokenSource(120);
                var peekBuf=new byte[64];
                for(int k=0;k<6;k++)
                {
                    int n=hid.ReadAsync(peekBuf,0,peekBuf.Length,peekCts.Token).GetAwaiter().GetResult();
                    if(n>=3 && peekBuf[0]==9){powerInfo=peekBuf[2];break;}
                }
            }
            catch{}
            Send(Protocol.Request(3,0x0a,5,0,0,0));
            return (Read(0x130a8),Read(0x130e8),powerInfo);
        }
        finally {WinUsb_Free(usb);}
    }
    internal static void ReleaseWired(SafeFileHandle fd)
    {
        if(!WinUsb_Initialize(fd,out var usb))return;
        try
        {
            uint timeout=150;
            foreach(byte pipe in new byte[]{2,0x82})WinUsb_SetPipePolicy(usb,pipe,3,4,ref timeout);
            byte[] r=Protocol.Request(3,0x0a,9,0,0,0);r[2]=0;
            if(WinUsb_WritePipe(usb,2,r,r.Length,out _,0))WinUsb_ReadPipe(usb,0x82,new byte[128],128,out _,0);
        }
        finally {WinUsb_Free(usb);}
    }
}

sealed class WiredLink(Action<Frame> receive,Func<Options> config):IInput
{
    FileStream? hid;
    SafeFileHandle? bulk;
    readonly CancellationTokenSource done=new();
    readonly TaskCompletionSource first=new(TaskCreationOptions.RunContinuationsAsynchronously);
    Task? reader;
    public bool Alive=>reader is {IsCompleted:false};
    public async Task Open(Target target,Action<string> stage,CancellationToken ct)
    {
        stage("正在连接有线手柄");
        var input=UsbCheck.Physical()??throw new IOException("USB 线已拔出");
        var root=UsbCheck.Root(input);
        var channel=UsbCheck.Interfaces(true).FirstOrDefault(p=>UsbCheck.Root(p)==root);
        if(channel==null)throw new IOException("正在等待有线手柄 WinUSB 接口");
        try
        {
            bulk=File.OpenHandle(channel,FileMode.Open,FileAccess.ReadWrite,FileShare.None,FileOptions.Asynchronous);
            hid=new FileStream(input,FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite,1,true);
        }
        catch(IOException ex){Local.Log(ex.Message);throw new IOException("USB 被占用，请先退出游戏或 Steam");}
        var (left,right,powerInfo)=UsbCheck.InitWired(bulk,hid);
        string pwrLog=powerInfo>=0?$"，官方电源 0x{powerInfo:X2} ({(powerInfo>>2)&0xF}/9)":"";
        Local.Log($"USB 控制接口已独占，HID 共享读取，摇杆中点 {left.Center} / {right.Center}{pwrLog}");
        reader=Task.Run(async ()=>{
            var buffer=new byte[64];
            try
            {
                while(!done.Token.IsCancellationRequested)
                {
                    int n=await hid.ReadAsync(buffer.AsMemory(),done.Token);
                    if(n==0)throw new IOException("USB 线已拔出");
                    if(n<61||buffer[0]!=5)continue;
                    var f=Protocol.Decode(buffer.AsSpan(1,n-1),left,right,config(),Stopwatch.GetTimestamp(),powerInfo);
                    if(f==null)continue;
                    receive(f);
                    first.TrySetResult();
                }
            }
            catch(Exception ex)
            {
                if(!done.IsCancellationRequested)Local.Log("USB 读取结束 "+ex.Message);
                first.TrySetException(ex);
            }
        });
        await first.Task.WaitAsync(TimeSpan.FromSeconds(3),ct);
    }
    public Task Vibrate(byte[] packet,CancellationToken ct)
    {
        byte[] report=new byte[64];packet.CopyTo(report,0);report[0]=2;
        return hid!.WriteAsync(report.AsMemory(),ct).AsTask().WaitAsync(TimeSpan.FromSeconds(1),ct);
    }
    public async ValueTask DisposeAsync()
    {
        bool connected=Alive;
        done.Cancel();
        if(reader!=null)try{await reader.WaitAsync(TimeSpan.FromMilliseconds(500));}catch{}
        if(connected&&hid!=null&&bulk!=null)
        {
            using var timeout=new CancellationTokenSource(300);
            try{await Vibrate(Protocol.Vibration(0,0,0,0),timeout.Token);}catch{}
            try{UsbCheck.ReleaseWired(bulk);}catch{}
        }
        hid?.Dispose();bulk?.Dispose();done.Dispose();
    }
}
