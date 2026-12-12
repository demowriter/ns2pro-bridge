using System.Text;

namespace NS2Pro;

sealed record GameProfile(string Exe,string Name,string? Runtime,string Status,bool Ready,bool RestoreAvailable,PadMode RecommendedMode=PadMode.Native,bool BuiltinSwitch2=false)
{
    public string Root=>Path.GetDirectoryName(Exe)!;
    public string Caption=>Runtime==null
        ?(BuiltinSwitch2?"内置 SDL3 · 原生 Switch 2（含体感与震动）":RecommendedMode==PadMode.Pro1?"内置 SDL3 · 推荐 NS Pro 一代（完整体感与震动）":"内置或其他输入库 · 仅启动参数")
        :(Runtime==Root?"SDL3":"bin / SDL3")+" · "+Status;
    public string Action=>!Ready?"一键适配":RecommendedMode==PadMode.Pro1?"NS Pro 一代启动":Runtime==null&&!BuiltinSwitch2?"尝试原生":"原生启动";
    public string Help=>!Ready
        ?"校验资源后备份原版 SDL3 并安装适配，不会启动游戏。"
        :BuiltinSwitch2
            ?"该游戏内置 SDL3 已集成 Switch 2 libusb 驱动，自动以原生 NS2 Pro（057E:2069）启动，支持原生布局、体感与 HD Rumble 2。"
        :RecommendedMode==PadMode.Pro1
            ?"该游戏内置 SDL3 不含 Switch 2 libusb 驱动，自动切换为 NS Pro 一代（057E:2009）启动，可原生支持任天堂布局、六轴体感与震动。"
            :Runtime==null?"以原生 NS2 Pro 启动，游戏自身的输入库决定能否识别。":"切换为原生 NS2 Pro 后用手柄参数启动游戏。";
    public string ModeAction=>Ready?"按当前模式启动":"仅用启动参数";
    public bool CanRestore=>RestoreAvailable;
}

static class Recompiled
{
    const string Assets=@"Recompiled\SDL3";
    const string Sdl="SDL3.dll",Usb="libusb-1.0.dll",Db="gamecontrollerdb.txt";
    const string SdlHash="832CF4CDD7D4339B8EA82088998C6C4355305D0058E9CDF01AD3AC870334D0C7";
    const string UsbHash="5072054CB3002AE071F382AD5C2C2B0092D9451C537D0C13444C2B6F968F7251";
    const string DbHash="D9C8DE40EB8FF6A561F0860E43867BCC57C216181B128112E7AAA552F6156048";
    const string Backup=Sdl+".ns2pro-original";
    static readonly StringComparer Eq=StringComparer.OrdinalIgnoreCase;
    static readonly byte[] Switch2Marker="SDL_JOYSTICK_HIDAPI_SWITCH2"u8.ToArray();
    static readonly byte[] LibusbMarker="libusb_open"u8.ToArray();

    static bool HasBuiltinSwitch2(string path)
    {
        if(!File.Exists(path))return false;
        try
        {
            const int chunk=65536,overlap=64;
            var buf=new byte[chunk+overlap];
            bool hasSw2=false,hasUsb=false;
            int keep=0;
            using var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
            while(true)
            {
                int n=fs.Read(buf,keep,chunk);
                if(n<=0)break;
                var span=buf.AsSpan(0,keep+n);
                if(!hasSw2&&span.IndexOf(Switch2Marker)>=0)hasSw2=true;
                if(!hasUsb&&span.IndexOf(LibusbMarker)>=0)hasUsb=true;
                if(hasSw2&&hasUsb)return true;
                keep=Math.Min(overlap,span.Length);
                span[^keep..].CopyTo(buf);
            }
            return false;
        }
        catch{return false;}
    }

    public static GameProfile Read(string exe)
    {
        exe=Path.GetFullPath(exe);
        if(!exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||!GameFiles.IsX64(exe))throw new IOException("请选择 64 位游戏主程序。");
        string root=Path.GetDirectoryName(exe)!;
        var game=new GameFiles(root);
        var bin=game.FilePath("bin");
        string? dir=File.Exists(game.FilePath(Sdl))?root:File.Exists(Path.Combine(bin,Sdl))?bin:null;
        string fileName=Path.GetFileName(exe);
        string name=Path.GetFileName(root);
        if(Eq.Equals(name,"runtime")||Eq.Equals(name,"bin"))name=Directory.GetParent(root)?.Name??name;
        if(Eq.Equals(fileName,"xc2.exe"))name="异度神剑 2";
        string fefwRt=Path.Combine(root,"fefw_rt.dll");
        bool isFefw=Eq.Equals(fileName,"fefw.exe")||File.Exists(fefwRt);
        if(isFefw)name="火焰纹章：万紫千红";
        if(dir==null)
        {
            bool builtinSw2=isFefw&&HasBuiltinSwitch2(fefwRt);
            var rec=isFefw?(builtinSw2?PadMode.Native:PadMode.Pro1):PadMode.Native;
            string status=builtinSw2?"原生 Switch 2":isFefw?"推荐 NS Pro 一代":"仅启动参数";
            return new(exe,name,null,status,true,false,rec,builtinSw2);
        }
        var r=new GameFiles(dir);
        string file=r.FilePath(Sdl);
        if(!GameFiles.IsX64(file))throw new IOException("游戏运行库与助手的 x64 适配包不匹配。");
        bool match=GameFiles.Hash(file)==SdlHash;
        var usb=r.FilePath(Usb);
        bool active=match&&File.Exists(usb)&&GameFiles.IsX64(usb);
        var backup=r.FilePath(Backup);
        return new(exe,name,dir,active?"已适配":match?"缺少 libusb":"可适配",active,match&&File.Exists(backup));
    }

    // Only check executable directories. Never walk game content, archives, saves or shader caches.
    public static List<GameProfile> Find(IEnumerable<string>? extras=null,string? folder=null)
    {
        var found=new Dictionary<string,GameProfile>(Eq);
        void Add(string path)
        {
            if(found.ContainsKey(path)||!File.Exists(path))return;
            try{found[path]=Read(path);}catch(Exception ex){Local.Log("跳过游戏 "+ex.Message);}
        }
        if(extras!=null)foreach(var path in extras)Add(path);
        if(!string.IsNullOrWhiteSpace(folder)&&Directory.Exists(folder))
        {
            foreach(string top in Directory.EnumerateDirectories(folder))
            {
                try
                {
                    if((File.GetAttributes(top)&FileAttributes.ReparsePoint)!=0)continue;
                    var candidates=new[]{top,Path.Combine(top,"runtime"),Path.Combine(top,Path.GetFileName(top)),Path.Combine(top,"bin")}.ToList();
                    if(!File.Exists(Path.Combine(top,Sdl))&&!File.Exists(Path.Combine(top,"bin",Sdl)))
                        candidates.AddRange(Directory.EnumerateDirectories(top).Where(x=>File.Exists(Path.Combine(x,Sdl))));
                    foreach(var path in candidates.Distinct(Eq))
                    {
                        if(!Directory.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
                        if(!File.Exists(Path.Combine(path,Sdl))&&!File.Exists(Path.Combine(path,"bin",Sdl))&&!File.Exists(Path.Combine(path,"fefw.exe")))continue;
                        var games=Directory.EnumerateFiles(path,"*.exe").Where(x=>{
                            var n=Path.GetFileNameWithoutExtension(x).ToLowerInvariant();
                            return !n.Contains("xlate")&&!n.Contains("launcher")&&!n.Contains("setup")&&!n.Contains("unins")&&!n.Contains("crash")&&!n.Contains(".part");
                        }).ToArray();
                        var main=games.FirstOrDefault(x=>File.Exists(Path.ChangeExtension(x,"ini")))??(games.Length==1?games[0]:null);
                        if(main!=null){Add(main);break;}
                    }
                }
                catch(Exception e){Local.Log("扫描游戏 "+e.Message);}
            }
        }
        return found.Values.OrderBy(x=>x.Name,Eq).ToList();
    }

    static void Closed(GameProfile g)
    {
        if(GameFiles.IsRunning(g.Exe)||(g.Runtime!=null && GameFiles.IsRunning(Path.Combine(g.Runtime,Path.GetFileName(g.Exe)))))
            throw new IOException("请先关闭这款游戏。");
    }
    public static void Prepare(string exe)
    {
        var g=Read(exe);
        if(g.Runtime==null||g.Ready)return;
        Closed(g);
        var plan=new GameFiles(g.Runtime);
        string file=plan.FilePath(Sdl);
        var version=FileVersionInfo.GetVersionInfo(file);
        if(version.FileMajorPart!=3)throw new IOException("无法确认 SDL3 版本。请使用仅启动参数。");
        if(File.Exists(plan.FilePath(Usb))&&!GameFiles.IsX64(plan.FilePath(Usb)))throw new IOException("已有其他版本 libusb，请先检查文件。");
        if(!File.Exists(plan.FilePath(Usb)))plan.Add(Usb,GameFiles.Asset(Assets,Usb,UsbHash));
        if(!File.Exists(plan.FilePath(Db)))plan.Add(Db,GameFiles.Asset(Assets,Db,DbHash));
        plan.Add(Sdl,GameFiles.Asset(Assets,Sdl,SdlHash),GameFiles.Hash(file));
        plan.Commit(exe);
        if(!Read(exe).Ready)throw new IOException("运行库复核未通过。");
    }
    public static void Restore(string exe)
    {
        var g=Read(exe);
        if(!g.RestoreAvailable||g.Runtime==null)throw new IOException("没有助手生成的备份，已保留当前文件。");
        Closed(g);
        var plan=new GameFiles(g.Runtime);
        var original=plan.FilePath(Backup);
        if(!GameFiles.IsX64(original)||FileVersionInfo.GetVersionInfo(original).FileMajorPart!=3)throw new IOException("原版备份无效，已保留当前文件。");
        File.Replace(original,plan.FilePath(Sdl),null);
    }
    public static ProcessStartInfo StartInfo(GameProfile g,PadMode mode)
    {
        var start=new ProcessStartInfo(g.Exe){UseShellExecute=false,WorkingDirectory=g.Root};
        if(mode==PadMode.Pro1)
        {
            start.Environment["SDL_JOYSTICK_HIDAPI"]="1";
            start.Environment["SDL_JOYSTICK_HIDAPI_SWITCH"]="1";
            return start;
        }
        if(mode!=PadMode.Native)return start;
        foreach(var key in new[]{"SDL_JOYSTICK_HIDAPI","SDL_JOYSTICK_HIDAPI_SWITCH2","SDL_HINT_JOYSTICK_HIDAPI_SWITCH2"})
            start.Environment[key]="1";
        if(g.Runtime!=null&&!Eq.Equals(g.Root,g.Runtime))
            start.Environment["PATH"]=g.Runtime+Path.PathSeparator+start.Environment["PATH"];
        else if(g.Runtime==null)
        {
            // A statically linked SDL can still load libusb at runtime. Keep the lookup local to this process.
            var native=Path.Combine(GameFiles.Library,Assets);
            if(File.Exists(Path.Combine(native,Usb)) && GameFiles.Hash(Path.Combine(native,Usb))==UsbHash)
                start.Environment["PATH"]=start.Environment["PATH"]+Path.PathSeparator+native;
        }
        if(!File.Exists(Path.Combine(g.Root,Db)))
        {
            string db=Encoding.UTF8.GetString(GameFiles.Asset(Assets,Db,DbHash));
            var lines=db.Split('\n').Select(x=>x.Trim()).Where(x=>x.Length>0&&!x.StartsWith('#'));
            start.Environment.TryGetValue("SDL_GAMECONTROLLERCONFIG",out string? previous);
            start.Environment["SDL_GAMECONTROLLERCONFIG"]=string.Join("\n",lines)+"\n"+previous;
        }
        return start;
    }
    public static void Launch(string exe,PadMode mode)
    {
        var g=Read(exe);
        Closed(g);
        using var proc=Process.Start(StartInfo(g,mode))??throw new IOException("启动失败，请检查游戏路径。");
        Local.Log("已启动 "+g.Name+" · "+mode.Label());
    }
}
