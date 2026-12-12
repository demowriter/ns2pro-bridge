namespace NS2Pro;

// Request execution speed for this session only. Do not change the power plan,
// global clock resolution, the radio driver, or scheduling policy of any game.
sealed class LowLatency : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct PowerState { public uint Version,Control,State; }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetProcessInformation(IntPtr process,int kind,ref PowerState state,int bytes);
    static bool Apply(IntPtr process,uint mask)
    {
        const int ProcessPowerThrottling=4;
        var p=new PowerState{Version=1,Control=mask,State=0};
        return SetProcessInformation(process,ProcessPowerThrottling,ref p,Marshal.SizeOf<PowerState>());
    }
    readonly bool requested;
    public LowLatency()
    {
        try {
            requested=Apply(new IntPtr(-1),1);
            Local.Log(requested?"BLE 会话已请求 Windows HighQoS":"BLE 使用默认调度");
        }catch(EntryPointNotFoundException){}
    }
    public static void Child(Process p)
    {
        try{Apply(p.Handle,1);}catch(Exception ex){Local.Log("USB 组件沿用默认调度 "+ex.Message);}
    }
    public void Dispose(){if(requested)Apply(new IntPtr(-1),0);}
}
