using NS2Pro;

static class SdlProbe
{
    public static bool Start()
    {
        if(!UsbCheck.Ready(PadMode.Native))throw new InvalidOperationException("Connect a native pad before testing SDL");
        string? exe=Environment.GetEnvironmentVariable("NS2PRO_GAME");
        if(string.IsNullOrWhiteSpace(exe))throw new InvalidOperationException("Set NS2PRO_GAME to the game executable before the SDL probe.");
        var p=Recompiled.Read(exe);
        if(!p.Ready||p.Runtime==null)throw new IOException("SDL profile missing");
        UsbCheck.WakeVirtual();Thread.Sleep(200);
        var info=Recompiled.StartInfo(p,PadMode.Native);
        info.FileName=Environment.ProcessPath!;
        info.ArgumentList.Add("--sdl-reader");
        info.Environment["SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS"]="1";
        info.CreateNoWindow=true;info.RedirectStandardOutput=true;
        using var proc=Process.Start(info)!;
        if(!proc.WaitForExit(13000)){proc.Kill();return false;}
        Console.WriteLine(proc.StandardOutput.ReadToEnd());
        return proc.ExitCode==0;
    }
    [DllImport("probe")]static extern byte SDL_Init(uint flags);
    [DllImport("probe")]static extern IntPtr SDL_GetGamepads(out int count);
    [DllImport("probe")]static extern ushort SDL_GetGamepadVendorForID(uint id);
    [DllImport("probe")]static extern ushort SDL_GetGamepadProductForID(uint id);
    [DllImport("probe")]static extern IntPtr SDL_OpenGamepad(uint id);
    [DllImport("probe")]static extern byte SDL_SetGamepadSensorEnabled(IntPtr pad,int type,byte enabled);
    [DllImport("probe")]static extern byte SDL_GetGamepadSensorData(IntPtr pad,int type,[Out]float[] data,int size);
    [DllImport("probe")]static extern void SDL_PumpEvents();
    [DllImport("probe")]static extern void SDL_UpdateGamepads();
    [DllImport("probe")]static extern void SDL_CloseGamepad(IntPtr pad);
    [DllImport("probe")]static extern void SDL_Quit();
    public static int Read()
    {
        foreach(var key in new[]{"SDL_JOYSTICK_HIDAPI","SDL_JOYSTICK_HIDAPI_SWITCH2","SDL_HINT_JOYSTICK_HIDAPI_SWITCH2"})
            if(Environment.GetEnvironmentVariable(key)!="1")return 1;
        string folder=Path.Combine(GameFiles.Library,@"Recompiled\SDL3");
        NativeLibrary.Load(Path.Combine(folder,"libusb-1.0.dll"));
        var sdl=NativeLibrary.Load(Path.Combine(folder,"SDL3.dll"));
        NativeLibrary.SetDllImportResolver(typeof(SdlProbe).Assembly,(name,_,_)=>name=="probe"?sdl:IntPtr.Zero);
        if(SDL_Init(0x2000)==0)return 2;
        try{
            var list=SDL_GetGamepads(out int n);
            Console.WriteLine("SDL gamepads "+n);
            for(int i=0;i<n;i++){
                var id=unchecked((uint)Marshal.ReadInt32(list,i*4));
                var vid=SDL_GetGamepadVendorForID(id);
                var pid=SDL_GetGamepadProductForID(id);
                Console.WriteLine($"SDL {vid:X4}:{pid:X4}");
                if(vid!=0x057e||pid!=0x2069)continue;
                var p=SDL_OpenGamepad(id);
                if(p==IntPtr.Zero)return 3;
                try{
                    if(SDL_SetGamepadSensorEnabled(p,1,1)==0||SDL_SetGamepadSensorEnabled(p,2,1)==0)return 4;
                    for(int j=0;j<70;j++){SDL_PumpEvents();SDL_UpdateGamepads();Thread.Sleep(12);}
                    var v=new float[3];
                    if(SDL_GetGamepadSensorData(p,1,v,3)==0)return 5;
                    Console.WriteLine("Acceleration m/s2 "+string.Join(",",v));
                    if(v.All(x=>x==0))return 6;
                    if(SDL_GetGamepadSensorData(p,2,v,3)==0)return 7;
                    Console.WriteLine("Gyro rad/s "+string.Join(",",v));
                    return 0;
                }finally{SDL_CloseGamepad(p);}
            }
            return 8;
        }finally{SDL_Quit();}
    }
}
