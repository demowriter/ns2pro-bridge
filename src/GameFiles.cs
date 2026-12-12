using System.Security.Cryptography;
using System.Reflection.PortableExecutable;

namespace NS2Pro;

// A copy plan is validated in memory. Existing files are never replaced except for an
// explicitly selected SDL3 runtime, for which the original is kept in the game directory.
sealed class GameFiles
{
    public static readonly string Library=Path.Combine(AppContext.BaseDirectory,"Adapters");
    public readonly string Root;
    public GameFiles(string root)
    {
        if(!Path.IsPathFullyQualified(root)||!Directory.Exists(root))throw new IOException("请先选择游戏所在的文件夹。");
        Root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    }
    public string FilePath(string relative)
    {
        string path=Path.GetFullPath(relative,Root);
        if(!path.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new IOException("文件路径超出游戏目录。");
        for(string? p=path;p!=null && !p.Equals(Root,StringComparison.OrdinalIgnoreCase);p=Path.GetDirectoryName(p))
        {
            if((File.Exists(p)||Directory.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("目标文件或目录为链接，已保留原状。");
        }
        return path;
    }
    public static bool IsX64(string path)
    {
        try
        {
            using var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            using var pe=new PEReader(f);
            return pe.PEHeaders.CoffHeader.Machine==Machine.Amd64;
        }
        catch(Exception e)when(e is IOException or BadImageFormatException or UnauthorizedAccessException){return false;}
    }
    public static string Digest(byte[] data)=>Convert.ToHexString(SHA256.HashData(data));
    public static string Hash(string path)
    {
        using var data=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(data));
    }
    public static byte[] Asset(string folder,string file,string expected)
    {
        string path=Path.Combine(Library,folder,file);
        if(!File.Exists(path))throw new IOException("缺少适配资源 "+Path.GetFileName(file));
        byte[] data=File.ReadAllBytes(path);
        if(Digest(data)!=expected)throw new IOException("资源校验失败，已停止安装 "+Path.GetFileName(file));
        return data;
    }
    public static bool IsRunning(string exe)
    {
        bool found=false;
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
        {
            using(p)
            {
                try{found|=string.Equals(p.MainModule?.FileName,exe,StringComparison.OrdinalIgnoreCase);}
                catch{found=true;}
            }
        }
        return found;
    }

    readonly List<(string path,byte[] data,string? replace)> pending=new();
    public void Add(string relative,byte[] bytes,string? replaceHash=null)
    {
        var dest=FilePath(relative);
        if(File.Exists(dest))
        {
            string old=Hash(dest);
            if(old==Digest(bytes))return;
            if(old!=replaceHash)throw new IOException("已有不同版本，未覆盖 "+Path.GetFileName(dest));
        }
        if(Directory.Exists(dest))throw new IOException("目标位置存在同名目录 "+Path.GetFileName(dest));
        pending.Add((dest,bytes,replaceHash));
    }
    public int Commit(string exe)
    {
        if(pending.Count==0)return 0;
        if(IsRunning(exe))throw new IOException("请关闭游戏后再添加支持。");
        var written=new Stack<(string path,string hash,string? original)>();
        var dirs=new Stack<string>();
        try
        {
            foreach(var (path,data,replace) in pending)
            {
                var parent=Path.GetDirectoryName(path)!;
                var missing=new Stack<string>();
                for(string? d=parent;d!=null&&!Directory.Exists(d);d=Path.GetDirectoryName(d))missing.Push(d);
                while(missing.TryPop(out var d)){Directory.CreateDirectory(d);dirs.Push(d);}
                string temp=Path.Combine(parent,".ns2pro-"+Guid.NewGuid().ToString("N")+".tmp");
                try
                {
                    using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(data);
                    string? backup=null;
                    if(replace==null)File.Move(temp,path);
                    else
                    {
                        if(Hash(path)!=replace)throw new IOException("游戏文件在安装中发生变化，请重新检查。");
                        backup=path+".ns2pro-original";
                        if(File.Exists(backup))throw new IOException("已有原版备份，请先还原。");
                        File.Replace(temp,path,backup);
                    }
                    written.Push((path,Digest(data),backup));
                    if(Hash(path)!=written.Peek().hash)throw new IOException("文件写入校验失败。");
                }
                finally{if(File.Exists(temp))File.Delete(temp);}
            }
            return written.Count;
        }
        catch
        {
            foreach(var item in written)
                try
                {
                    if(Hash(item.path)!=item.hash)continue;
                    if(item.original==null)File.Delete(item.path);
                    else File.Replace(item.original,item.path,null);
                }
                catch(Exception e){Local.Log("回滚 "+e.Message);}
            foreach(var d in dirs)try{Directory.Delete(d,false);}catch{}
            throw;
        }
    }
}
