using NS2Pro;
using System.IO.MemoryMappedFiles;

// Explicit integration test. Requires a USB-connected controller and runtime next to checks.
static class WiredCycle
{
    [DllImport("xinput1_4")]static extern uint XInputGetState(int index,[Out] byte[] state);
    public static async Task Run(int dwellMs=1350)
    {
        using var guard=new Mutex(true,@"Local\NS2Pro_BLE_2069",out var first);
        if(!first||UsbCheck.Physical()==null)throw new IOException("Close the assistant and attach one wired NS2 Pro");
        using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var e=new Engine{Settings=new()};
        int opens=0;
        e.Changed+=s=>{
            Console.WriteLine(s.Title+" "+s.Hint);
            if(s.Title=="正在连接有线手柄")opens++;
        };
        var running=Task.Run(()=>e.Run(ct.Token));
        try
        {
            foreach(var m in new[]{PadMode.Native,PadMode.Xbox,PadMode.Pro1,PadMode.Native})
            {
                var sw=Stopwatch.StartNew();
                e.Settings=e.Settings with{Mode=m};
                while(e.State.Phase!=Phase.Playing || e.State.Hint!=m.Hint() || !UsbCheck.Ready(m))
                {
                    if(e.State.Phase==Phase.Retry || sw.Elapsed.TotalSeconds>=15 || e.Settings.Mode!=m)
                        throw new IOException("Failed to select "+m+" "+e.State+" "+e.Note);
                    await Task.Delay(40,ct.Token);
                }
                Console.WriteLine("Active "+m+" in "+sw.ElapsedMilliseconds+" ms");
                await Task.Delay(dwellMs,ct.Token);
                var found=Enum.GetValues<PadMode>().Where(UsbCheck.Present).ToArray();
                using var area=MemoryMappedFile.OpenExisting(@"Local\NS2Pro.Silksong.2069.v1",MemoryMappedFileRights.Read);
                using var view=area.CreateViewAccessor(0,128,MemoryMappedFileAccess.Read);
                bool feed=view.ReadInt32(4)==0x2069057e;
                Console.WriteLine($"Virtual pads [{string.Join(",",found)}], feed={feed}, input={e.Hz} Hz, physical opens={opens}");
                if(!found.SequenceEqual(new[]{m})||!e.Wired || opens!=1 || e.Hz<1 || feed!=(m==PadMode.Native))throw new Exception("Unexpected state");
                if(m==PadMode.Xbox && !Enumerable.Range(0,4).Any(i=>XInputGetState(i,new byte[16])==0))throw new Exception("XInput missing");
            }
        }
        finally{ct.Cancel();await running;}
        if(Enum.GetValues<PadMode>().Any(UsbCheck.Present))throw new Exception("output left behind");
        Console.WriteLine("Wired cycle passed");
    }
}
