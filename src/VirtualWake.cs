namespace NS2Pro;

static partial class UsbCheck
{
    // Equivalent to the optional Pro2 pre-wake step in the user's launch scripts.
    // The physical controller is already active. Address only our B2 endpoint.
    internal static IEnumerable<byte[]> WakeCommands()
    {
        foreach(var cmd in Protocol.Setup())
        {
            cmd[2]=0;
            if(cmd[0]==0x0C)cmd[8]=0x64;
            if(cmd[0]==3&&cmd[3]==0x0A)cmd[8]=5;
            if(cmd[0]==1)cmd[3]=1;
            yield return cmd;
        }
    }
    internal static void WakeVirtual()
    {
        try
        {
            var path=Interfaces(true).FirstOrDefault(p=>Root(p)?.EndsWith(@"\B2")==true);
            if(path==null)return;
            using var file=File.OpenHandle(path,FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite,FileOptions.Asynchronous);
            if(!WinUsb_Initialize(file,out var u))return;
            try
            {
                uint ms=110;
                foreach(byte ep in new byte[]{2,0x82})if(!WinUsb_SetPipePolicy(u,ep,3,4,ref ms))return;
                byte[] response=new byte[128];
                int writes=0;
                foreach(var cmd in WakeCommands())
                {
                    if(!WinUsb_WritePipe(u,2,cmd,cmd.Length,out int n,0)||n!=cmd.Length)break;
                    writes++;
                    if(!WinUsb_ReadPipe(u,0x82,response,response.Length,out _,0))break;
                    Thread.Sleep(20);
                }
                Local.Log("转译游戏 · 虚拟 NS2 Pro 预唤醒写入 "+writes+" 条");
            }
            finally{WinUsb_Free(u);}
        }
        catch(Exception ex){Local.Log("跳过预唤醒，使用 SDL 初始化 "+ex.Message);}
    }
}
