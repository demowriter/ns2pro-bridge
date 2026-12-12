using Microsoft.Win32.SafeHandles;

namespace NS2Pro;

// HID enumeration, WinUSB interop and the optional single-device console check.
static partial class UsbCheck
{
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_Interface_List_SizeW(out uint size, ref Guid g, string? id, uint flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_Interface_ListW(ref Guid g, string? id, [Out]char[] list,uint size,uint flags);
    [DllImport("winusb.dll", SetLastError=true)]
    static extern bool WinUsb_Initialize(SafeFileHandle f, out IntPtr usb);
    [DllImport("winusb.dll")] static extern bool WinUsb_Free(IntPtr usb);
    [DllImport("winusb.dll",SetLastError=true)]
    static extern bool WinUsb_WritePipe(IntPtr u, byte pipe, byte[] b,int n, out int done,IntPtr ov);
    [DllImport("winusb.dll",SetLastError=true)]
    static extern bool WinUsb_ReadPipe(IntPtr u, byte pipe,[Out]byte[] b,int n, out int done,IntPtr ov);
    [DllImport("winusb.dll")]
    static extern bool WinUsb_SetPipePolicy(IntPtr u, byte pipe,uint kind,uint len,ref uint v);
    public static string[] Interfaces(bool vendor,string vidPid="VID_057E&PID_2069")
    {
        Guid g=new(vendor?"6f13725e-ef0e-4fd3-ae5f-b2de989ec825":"4d1e55b2-f16f-11cf-88cb-001111000030");
        if(CM_Get_Device_Interface_List_SizeW(out uint len,ref g,null,0)!=0)return [];
        var ch=new char[len];
        if(CM_Get_Device_Interface_ListW(ref g,null,ch,len,0)!=0)return [];
        return new string(ch).Split('\0').Where(x=>x.Contains(vidPid,StringComparison.OrdinalIgnoreCase)).ToArray();
    }
    public static async Task Test(int seconds, Action<string> show, bool rumble=true)
    {
        var hids=Interfaces(false);
        var bulk=Interfaces(true);
        show($"NS2 Pro HID={hids.Length}, WinUSB={bulk.Length}");
        if(hids.Length!=1 || bulk.Length!=1) throw new IOException("需要且只允许一个 NS2 Pro。");
        await using var hid = new FileStream(hids[0],FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite,64,true);
        using var fd=File.OpenHandle(bulk[0],FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite,FileOptions.Asynchronous);
        if (!WinUsb_Initialize(fd,out var usb)) throw new System.ComponentModel.Win32Exception();
        var sw=Stopwatch.StartNew();
        try
        {
            uint timeout=450;
            foreach(byte pipe in new byte[]{2,0x82}) WinUsb_SetPipePolicy(usb,pipe,3,4,ref timeout);
            byte[] ack = new byte[128];
            foreach(var r in new[]{Protocol.Setup().First(),Protocol.Request(9,7,1,0,0,0,0,0,0,0),
                Protocol.Request(0x0c,2,0x27,0,0,0), Protocol.Request(0x0c,4,0x27,0,0,0),Protocol.Request(3,0x0a,5,0,0,0),
                Protocol.Calibration(0x130a8),Protocol.Calibration(0x130e8)})
            {
                r[2]=0;
                if(!WinUsb_WritePipe(usb,2,r,r.Length,out _,0))throw new System.ComponentModel.Win32Exception();
                if(WinUsb_ReadPipe(usb,0x82,ack,ack.Length,out int n,0))
                    show($"{r[0]:X2}/{r[3]:X2}  {Convert.ToHexString(ack,0,Math.Min(n,r[0]==2?25:8))}");
                else show("no ACK: "+Marshal.GetLastWin32Error());
            }
            sw.Restart();
            using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(seconds+3));
            var data=new byte[64]; int count=0; int samples=0; Key buttons=0;
            Vector3 max=default; Vector3 accel=default; Key prev=0;
            var rumbleTask = rumble ? Buzz(hid,cts.Token) : Task.CompletedTask;
            while(sw.Elapsed.TotalSeconds<seconds)
            {
                int n=await hid.ReadAsync(data.AsMemory(),cts.Token);
                if(n<1)throw new IOException("HID closed");
                if(count++==0) show("First report ID="+data[0].ToString("X2")+" length="+n);
                if(data[0]!=5 || n<61)continue;
                var m=Protocol.Decode(data.AsSpan(1),Stick.Default,Stick.Default,new(),Stopwatch.GetTimestamp());
                if(m==null)continue;
                if(samples++==0)show("Common "+Convert.ToHexString(data));
                if(m.Raw!=prev && m.Raw!=0)show("Keys "+m.Raw);
                prev=m.Raw; buttons|=m.Raw;
                max=Vector3.Max(max,Vector3.Abs(m.Rate));accel+=m.Accel;
            }
            await rumbleTask;
            show($"HID total {count}, common {samples}, {samples/sw.Elapsed.TotalSeconds:F1} Hz, keys {buttons}, avg accel g {accel/Math.Max(1,samples)}, peak gyro deg/s {max}, vibration sent={rumble}");
            if(samples==0)throw new IOException("No full NS2 Pro report");
        }
        finally {WinUsb_Free(usb);}
    }
    static async Task Buzz(FileStream hid,CancellationToken ct)
    {
        await Task.Delay(300,ct);
        byte[] b=new byte[64];
        for(int i=0;i<15;i++){
            Protocol.Vibration(i, i<13?(byte)210:(byte)0, i<13?(byte)155:(byte)0,65).CopyTo(b,0);
            b[0]=2;
            await hid.WriteAsync(b.AsMemory(),ct);
            await Task.Delay(16,ct);
        }
    }
}
