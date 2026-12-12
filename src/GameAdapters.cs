using System.IO.Compression;
using System.Reflection;
using System.Text.RegularExpressions;

namespace NS2Pro;

enum PluginStatus { Missing, Match, Different }
enum LoaderStatus { Clean, Ready, Conflict, NotGame }
record PackageState(LoaderStatus Loader,PluginStatus Pad,PluginStatus Mod)
{
    public bool PadInstalled=>Loader==LoaderStatus.Ready&&Pad==PluginStatus.Match;
    public string Description=>Loader switch{
        LoaderStatus.NotGame=>"请选择包含 Hollow Knight Silksong.exe 的游戏目录。",
        LoaderStatus.Conflict=>"检测到其他加载器或现有 BepInEx 不完整，已保留原文件。",
        LoaderStatus.Clean=>"将安装 BepInEx 5、手柄插件及勾选的 Mod。",
        _=>"BepInEx 5 已就绪   ·   手柄插件"+Describe(Pad)+"   ·   SilksongAssist "+Describe(Mod)};
    static string Describe(PluginStatus s)=>s switch{PluginStatus.Match=>"已安装",PluginStatus.Different=>"版本不同",_=>"未安装"};
}
sealed class SilksongPackage
{
    public const string Game="Hollow Knight Silksong";
    const string Pad="NS2ProSilksong",Mod="SilksongAssist";
    const string BepZip=@"Dependencies\BepInEx_win_x64_5.4.23.6.zip";
    const string BepHash="6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755";
    public static readonly string Assets=Path.Combine(GameFiles.Library,"Silksong");
    public string Root {get;}
    public string Plugins=>Root.Length==0?"":Path.Combine(Root,@"BepInEx\plugins");
    public string Exe=>Root.Length==0?"":Path.Combine(Root,Game+".exe");
    public SilksongPackage(string? path)=>Root=string.IsNullOrWhiteSpace(path)?"":Path.GetFullPath(path);
    static string Expected(string name)
    {
        using var s=typeof(SilksongPackage).Assembly.GetManifestResourceStream(name+".sha256")??throw new IOException("缺少插件校验信息");
        using var reader=new StreamReader(s);
        return reader.ReadToEnd().Trim().ToUpperInvariant();
    }
    static string Target(string name)=>Path.Combine(@"BepInEx\plugins",name,name+".dll");
    static PluginStatus Check(GameFiles g,string name)
    {
        string file=g.FilePath(Target(name));
        if(!File.Exists(file))return PluginStatus.Missing;
        return GameFiles.Hash(file)==Expected(name)?PluginStatus.Match:PluginStatus.Different;
    }
    public bool ValidGame=>Root.Length>0 && GameFiles.IsX64(Exe) && File.Exists(Path.Combine(Root,Game+@"_Data\Managed\Assembly-CSharp.dll"))
        && File.Exists(Path.Combine(Root,Game+@"_Data\Managed\Assembly-CSharp-firstpass.dll"));
    public PackageState Inspect()
    {
        if(!ValidGame)return new(LoaderStatus.NotGame,PluginStatus.Missing,PluginStatus.Missing);
        var g=new GameFiles(Root);
        bool Has(string n)=>File.Exists(g.FilePath(n));
        string core=g.FilePath(@"BepInEx\core\BepInEx.dll");
        var loader=LoaderStatus.Conflict;
        if(Has("winhttp.dll")&&Has("doorstop_config.ini")&&File.Exists(core)&&Has(@"BepInEx\core\0Harmony.dll")&&Has(@"BepInEx\core\BepInEx.Preloader.dll"))
        {
            string ini=File.ReadAllText(g.FilePath("doorstop_config.ini"));
            try {
                if(AssemblyName.GetAssemblyName(core).Version?.Major==5&&Regex.IsMatch(ini,@"(?im)^\s*enabled\s*=\s*true\b")
                    &&Regex.IsMatch(ini,@"(?im)^\s*target_?assembly\s*=.*BepInEx\.Preloader\.dll"))
                    loader=LoaderStatus.Ready;
            }
            catch(BadImageFormatException){}
        }
        else if(!Has("winhttp.dll")&&!Has("doorstop_config.ini")&&!Has(".doorstop_version")&&!Has("version.dll")
            &&!Has("dobby.dll")&&!Has("doorstop.dll")&&!Directory.Exists(g.FilePath("MelonLoader"))
            &&(!Directory.Exists(g.FilePath("BepInEx"))||!Directory.EnumerateFileSystemEntries(g.FilePath("BepInEx")).Any()))
            loader=LoaderStatus.Clean;
        return new(loader,Check(g,Pad),Check(g,Mod));
    }
    static void AddLoader(GameFiles plan)
    {
        using var stream=new MemoryStream(GameFiles.Asset("Silksong",BepZip,BepHash));
        using var archive=new ZipArchive(stream,ZipArchiveMode.Read);
        foreach(var entry in archive.Entries.OrderBy(x=>x.Name=="winhttp.dll"?1:0))
        {
            if(entry.FullName is not ("winhttp.dll" or ".doorstop_version" or "doorstop_config.ini")
                && !(entry.FullName.StartsWith("BepInEx/core/",StringComparison.Ordinal)&&entry.Name.EndsWith(".dll",StringComparison.Ordinal)))continue;
            using var input=entry.Open();
            using var data=new MemoryStream();
            input.CopyTo(data);
            plan.Add(entry.FullName,data.ToArray());
        }
    }
    public int Install(bool includeMod)
    {
        var state=Inspect();
        if(state.Loader is LoaderStatus.NotGame or LoaderStatus.Conflict)throw new IOException(state.Description);
        var plan=new GameFiles(Root);
        void Add(string name,string source)
        {
            string rel=Target(name);
            string full=plan.FilePath(rel);
            if(Directory.Exists(Plugins))
            {
                var options=new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false};
                if(Directory.EnumerateFiles(Plugins,name+".dll",options).Any(f=>!f.Equals(full,StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("其他目录已安装 "+name+"，请先检查以免重复加载。");
            }
            plan.Add(rel,GameFiles.Asset("Silksong",source,Expected(name)));
        }
        Add(Pad,@"Plugin\NS2ProSilksong.dll");
        if(includeMod)Add(Mod,@"Mods\SilksongAssist\dist\SilksongAssist.dll");
        if(state.Loader==LoaderStatus.Clean)AddLoader(plan);
        int count=plan.Commit(Exe);
        var result=Inspect();
        if(!result.PadInstalled||(includeMod&&result.Mod!=PluginStatus.Match))throw new IOException("安装后校验未通过，请检查游戏目录。");
        return count;
    }
}
