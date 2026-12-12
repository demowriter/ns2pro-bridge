using NS2Pro;

static class PackageChecks
{
    public static void Run(Action<bool,string> check)
    {
        string test=Path.Combine(AppContext.BaseDirectory,"sandbox-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(test);
        var game=new SilksongPackage(test);
        var live=new SilksongPackage(null);
        Console.WriteLine("Live Silksong: "+live.Inspect().Description);
        foreach(var g in Recompiled.Find())
        {
            Console.WriteLine(g.Name+" "+g.Caption+" "+g.Exe);
            var info=Recompiled.StartInfo(g,PadMode.Native);
            check(info.WorkingDirectory==g.Root&&info.Environment["SDL_JOYSTICK_HIDAPI_SWITCH2"]=="1","game params");
            if(g.Name=="SAIERD")check(info.Environment["PATH"]!.StartsWith(Path.Combine(g.Root,"bin")+";"),"bin path");
            if(g.Runtime!=null&&g.Ready)check(GameFiles.Hash(Path.Combine(g.Runtime,"SDL3.dll"))==GameFiles.Hash(Path.Combine(GameFiles.Library,@"Recompiled\SDL3\SDL3.dll")),"SDL hash");
        }
        string mod=Path.Combine(game.Plugins,@"SilksongAssist\SilksongAssist.dll");
        string pad=Path.Combine(game.Plugins,@"NS2ProSilksong\NS2ProSilksong.dll");
        try
        {
            void ExpectRefusal(Action run,string label)
            {
                try{run();check(false,label);}catch(IOException){check(true,label);}
            }
            ExpectRefusal(()=>game.Install(true),"no game");
            File.Copy(Environment.ProcessPath!,game.Exe);
            string managed=Path.Combine(test,SilksongPackage.Game+@"_Data\Managed");
            Directory.CreateDirectory(managed);
            foreach(var name in new[]{"Assembly-CSharp","Assembly-CSharp-firstpass"})File.WriteAllText(Path.Combine(managed,name+".dll"),"dummy");
            string conflict=Path.Combine(test,"winhttp.dll");
            File.WriteAllText(conflict,"other");
            ExpectRefusal(()=>game.Install(true),"framework conflict");
            check(File.ReadAllText(conflict)=="other"&&!File.Exists(pad),"no overwrite");
            File.Delete(conflict);
            check(game.Install(false)>1&&game.Inspect().PadInstalled&&!File.Exists(mod),"fresh loader and pad only");
            check(game.Install(true)==1&&game.Inspect().Mod==PluginStatus.Match,"add local mod");
            check(game.Install(true)==0&&game.Install(false)==0&&File.Exists(mod),"idempotent preserve installed mod");
            File.Delete(pad);
            File.WriteAllText(mod,"user version");
            ExpectRefusal(()=>game.Install(true),"conflicting mod");
            check(!File.Exists(pad)&&File.ReadAllText(mod)=="user version","no partial install");
            check(game.Install(false)==1,"independent pad");
            var app=Path.Combine(test,"demo.exe");
            File.Copy(Environment.ProcessPath!,app);
            var plan=Recompiled.Read(app);
            check(plan.Runtime==null&&plan.Ready,"static SDL");
            var start=Recompiled.StartInfo(plan,PadMode.Native);
            check(start.Environment["SDL_GAMECONTROLLERCONFIG"]!.Contains("paddle1"),"mapping");
            var fefwApp=Path.Combine(test,"fefw.exe");
            File.Copy(Environment.ProcessPath!,fefwApp);
            var fefwPlan=Recompiled.Read(fefwApp);
            check(fefwPlan.Name=="火焰纹章：万紫千红"&&fefwPlan.RecommendedMode==PadMode.Pro1&&!fefwPlan.BuiltinSwitch2&&fefwPlan.Ready,"fefw legacy profile");
            var fefwStart=Recompiled.StartInfo(fefwPlan,PadMode.Pro1);
            check(fefwStart.Environment["SDL_JOYSTICK_HIDAPI"]=="1"&&fefwStart.Environment["SDL_JOYSTICK_HIDAPI_SWITCH"]=="1","fefw pro1 env");
            string fefwRt=Path.Combine(test,"fefw_rt.dll");
            File.WriteAllText(fefwRt,"SDL_JOYSTICK_HIDAPI_SWITCH2\0old-runtime-without-libusb");
            var fefwOldRt=Recompiled.Read(fefwApp);
            check(fefwOldRt.RecommendedMode==PadMode.Pro1&&!fefwOldRt.BuiltinSwitch2,"fefw old rt fallback pro1");
            File.WriteAllText(fefwRt,"SDL_JOYSTICK_HIDAPI_SWITCH2\0libusb_open\0renhdrum_pro2_create");
            var fefwNewRt=Recompiled.Read(fefwApp);
            check(fefwNewRt.RecommendedMode==PadMode.Native&&fefwNewRt.BuiltinSwitch2&&fefwNewRt.Action=="原生启动","fefw native switch2 rt");
            File.Delete(fefwRt);
            var stub=Path.Combine(test,"bin");
            Directory.CreateDirectory(stub);
            string? gameExe=Environment.GetEnvironmentVariable("NS2PRO_GAME");
            var old=string.IsNullOrWhiteSpace(gameExe)?null:Path.Combine(Path.GetDirectoryName(Path.GetFullPath(gameExe))!,"SDL3.dll.bak_stock");
            if(File.Exists(old))
            {
                string runtime=Path.Combine(stub,"SDL3.dll");
                string db=Path.Combine(stub,"gamecontrollerdb.txt");
                File.Copy(old,runtime);
                File.WriteAllText(db,"local settings");
                Recompiled.Prepare(app);
                var updated=Recompiled.Read(app);
                check(updated.Ready&&updated.RestoreAvailable&&File.Exists(Path.Combine(stub,"libusb-1.0.dll")),"adapt bin");
                Recompiled.Prepare(app);
                check(File.ReadAllText(db)=="local settings"&&GameFiles.Hash(runtime+".ns2pro-original")==GameFiles.Hash(old),"backup and mapping preserved");
                Recompiled.Restore(app);
                check(GameFiles.Hash(runtime)==GameFiles.Hash(old),"restore original");
            }
            var tx=new GameFiles(test);
            tx.Add("test-one",[1,2]);tx.Add("test-two",[3,4]);
            File.WriteAllText(Path.Combine(test,"test-two"),"concurrent write");
            ExpectRefusal(()=>tx.Commit(app),"race refused");
            check(!File.Exists(Path.Combine(test,"test-one")),"rollback");
        }
        finally
        {
            if(Directory.GetParent(test)!.FullName==Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)
                &&Path.GetFileName(test).StartsWith("sandbox-"))Directory.Delete(test,true);
        }
    }
}
