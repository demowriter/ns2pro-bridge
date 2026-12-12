using System.Windows;
namespace NS2Pro;
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if(args.Length==2 && args[0]=="--preview")
            {
                var preview=new Application();
                return preview.Run(new MainWindow(Path.GetFullPath(args[1])));
            }
            if(args.Contains("--usb-check")){UsbCheck.Test(3,Local.Log).GetAwaiter().GetResult();return 0;}
            using var gate=new Mutex(true,@"Local\NS2Pro_BLE_2069",out bool first);
            using var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\NS2Pro_Restore_2069");
            if(!first){wake.Set();return 0;}
            BluetoothLink.TrialRequested=args.Contains("--ble-rate-trial")?1:0;
            Local.Log("启动 NS2 Pro 手柄助手 1.0");
            var app=new Application();
            return app.Run(new MainWindow(null,wake));
        }
        catch(Exception e)
        {
            Local.Log(e.ToString());
            if(args.Length==0)MessageBox.Show("启动失败。"+e.Message,"NS2 Pro 手柄助手");
            return 1;
        }
    }
}
