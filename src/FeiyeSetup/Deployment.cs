using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace FeiyeSetup;

internal record Entry(string Path,long Bytes,string Sha);
internal record Receipt(Guid Id,string Root,string Version,Entry[] Files);
internal record Registration(string Path,string Version,string? ReceiptHash);
internal record Options(bool Desktop,bool Menu,bool Context,bool Auto);
internal interface IIntegration
{
    Registration? Read();
    void Apply(Receipt receipt,Options? options,Undo journal);
}

internal sealed class Undo
{
    readonly Stack<Action> tasks=new();
    public void Add(Action task)=>tasks.Push(task);
    public void Rollback(){
        List<Exception> errors=[];
        while(tasks.TryPop(out var task)){
            try{task();}catch(Exception e){errors.Add(e);}
        }
        if(errors.Count!=0)throw new AggregateException(errors);
    }
}

internal static class Deployment
{
    public const string Stamp=".feiye-install.json";
    public const string Uninstaller="Uninstall.exe";
    public const string MainExe="绯夜.exe";
    static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
    const string LegacyStub="366AC9CA96AF32B7D56BE035818BBE5CA052687961F093D2CBE107D6D883B73A";
    public static string Hash(string path){
        using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(f));
    }
    public static string Clean(string path){
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||path[1]!=':'||path[2]!='\\')
            throw new IOException("请选择本机磁盘上的完整目录。");
        string full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if(full.Length<=3 || full[2..].Contains(':') || full[3..].Split('\\').Any(x=>x.EndsWith('.')||x.EndsWith(' ')))
            throw new IOException("请选择独立的应用目录。");
        for(string? p=full;p!=null;p=Path.GetDirectoryName(p)){
            try{
                if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("目录中包含链接或重解析点，已取消。");
            }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
        return full;
    }
    internal static string Child(string root,string path){
        if(string.IsNullOrWhiteSpace(path)||path.Contains(':')||path.Contains('\\')||
           path.Split('/').Any(s=>s is "" or "." or ".." || s.EndsWith('.')||s.EndsWith(' ')))
            throw new InvalidDataException("清单路径格式无效。");
        string full=Clean(Path.Combine(root,path));
        if(!full.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("清单路径超界。");
        return full;
    }
    static Dictionary<string,string> Catalog(string resource){
        using var r=new StreamReader(typeof(Deployment).Assembly.GetManifestResourceStream(resource)??throw new IOException("缺少发布清单。"));
        var ret=new Dictionary<string,string>(CI);
        while(r.ReadLine() is string line){
            if(string.IsNullOrWhiteSpace(line))continue;
            var parts=line.Split("  ",2);
            if(parts.Length!=2||parts[0].Length!=64)throw new InvalidDataException("清单损坏。");
            ret.Add(parts[1].StartsWith("成品/")?parts[1][3..]:parts[1],parts[0]);
        }
        return ret;
    }
    public static void Idle(string root){
        string exe=Child(root,MainExe);
        foreach(var proc in Process.GetProcessesByName("绯夜")){
            using(proc){
                string? file;
                try{file=proc.MainModule?.FileName;}catch{continue;}
                if(CI.Equals(file,exe))
                    throw new IOException("此安装的窗口仍在使用中。请先保存终端任务并自行退出窗口与托盘背景，稍后再试。");
            }
        }
    }
    static Entry Inspect(string root,string name){
        var path=Child(root,name);
        return new(name,new FileInfo(path).Length,Hash(path));
    }
    static Receipt? Existing(string root,Registration? reg,bool uninstall){
        if(reg==null){
            if(uninstall)throw new IOException("未找到本实例的登记，已保留全部文件。");
            if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())
                throw new IOException("目标目录已有其他文件，请选择空的专用子目录。");
            return null;
        }
        if(!CI.Equals(root,Clean(reg.Path)))throw new IOException("已登记另一安装位置，请使用原安装目录或便携版。");
        if(reg.Version=="2.3.0"&&string.IsNullOrEmpty(reg.ReceiptHash)){
            if(uninstall)throw new IOException("旧版请先使用新版安装器进行原位升级。");
            var known=Catalog("legacy230");
            known.Remove("绯夜·Windows桌面版.zip");
            known.Add(Uninstaller,LegacyStub);
            if(known.Count!=44)throw new IOException("旧版清单不完整。");
            var items=known.Select(k=>new Entry(k.Key,0,k.Value)).ToArray();
            if(File.Exists(Child(root,Stamp)))throw new IOException("新版清单文件已存在，请核对安装位置。");
            return new Receipt(Guid.NewGuid(),root,"2.3.0",items);
        }
        var file=Child(root,Stamp);
        var bytes=File.ReadAllBytes(file);
        if(!CI.Equals(Convert.ToHexString(SHA256.HashData(bytes)),reg.ReceiptHash))throw new IOException("登记与安装清单不一致，未修改。");
        var receipt=JsonSerializer.Deserialize<Receipt>(bytes)??throw new IOException("清单缺失。");
        if(receipt.Id==Guid.Empty||!CI.Equals(receipt.Root,root)||receipt.Version!=reg.Version||
           !Version.TryParse(reg.Version,out var prior)||prior>Version.Parse(InstallerCore.AppVersion)||
           !receipt.Files.Any(x=>CI.Equals(x.Path,Uninstaller))||!receipt.Files.Any(x=>CI.Equals(x.Path,MainExe)))
            throw new IOException("实例或版本不匹配。");
        return receipt;
    }
    public static Receipt Unpack(string package,string stage,string root,Guid id,Action<int,string>? progress){
        var map=Catalog("release");
        string zipHash=map["绯夜·Windows桌面版.zip"];
        map.Remove("绯夜·Windows桌面版.zip");
        using var fs=File.OpenRead(package);
        fs.Position=fs.Length-16;
        Span<byte> footer=stackalloc byte[16];
        fs.ReadExactly(footer);
        long offset=BitConverter.ToInt64(footer[..8]);
        if(!footer[8..].SequenceEqual(InstallerCore.Magic)||offset<1024||offset>fs.Length-100000)
            throw new InvalidDataException("未找到完整的安装载荷。");
        using var payload=new SubStream(fs,offset,fs.Length-offset-16);
        if(!CI.Equals(Convert.ToHexString(SHA256.HashData(payload)),zipHash))throw new IOException("运行包摘要有误。");
        payload.Position=0;
        using var zip=new ZipArchive(payload,ZipArchiveMode.Read,true);
        if(zip.Entries.Count!=map.Count||!map.ContainsKey(MainExe))throw new InvalidDataException("文件数量有误。");
        if(new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace<offset+zip.Entries.Sum(e=>e.Length)+8*1024*1024)
            throw new IOException("暂存空间不足。");
        List<Entry> entries=[];
        foreach(var e in zip.Entries){
            if(!e.FullName.StartsWith("绯夜/",StringComparison.Ordinal)||!map.Remove(e.FullName[3..],out var hash))throw new IOException("压缩包项目无效。");
            string name=e.FullName[3..],path=Child(stage,name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using(var dst=File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var stream=e.Open())stream.CopyTo(dst);
            var item=Inspect(stage,name);
            if(!CI.Equals(hash,item.Sha)||item.Bytes!=e.Length)throw new IOException("核验失败 "+name);
            entries.Add(item);
            progress?.Invoke(entries.Count*80/zip.Entries.Count,"已验证 "+Path.GetFileName(name));
        }
        fs.Position=0;
        using(var stub=File.Open(Child(stage,Uninstaller),FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            using var part=new SubStream(fs,0,offset);
            part.CopyTo(stub);
        }
        entries.Add(Inspect(stage,Uninstaller));
        return new(id,root,InstallerCore.AppVersion,entries.ToArray());
    }
    static void Restore(string b,string p){Directory.CreateDirectory(Path.GetDirectoryName(Clean(p))!); File.Move(b,p);}
    static void EmptyParents(string path,string root){
        for(var dir=Path.GetDirectoryName(path);dir!=null&&!CI.Equals(dir,root);dir=Path.GetDirectoryName(dir)){
            if(!dir.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))break;
            try{Clean(dir);Directory.Delete(dir,false);}catch{break;}
        }
    }
    static void Cleanup(string stage){
        // 仅处理随机暂存目录中的普通文件，不跟随目录链接。
        Clean(stage);
        foreach(string file in Directory.GetFiles(stage))File.Delete(Clean(file));
        foreach(string dir in Directory.GetDirectories(stage))Cleanup(Clean(dir));
        Directory.Delete(stage,false);
    }
    public static string Run(string directory,string package,Options? options,IIntegration sys,Action<int,string>? progress=null){
        using var gate=new Mutex(false,@"Local\Feiye.Setup.232");
        try{if(!gate.WaitOne(0))throw new IOException("另一个维护任务正在运行。");}catch(AbandonedMutexException){}
        try{return Execute(directory,package,options,sys,progress);}finally{gate.ReleaseMutex();}
    }
    static string Execute(string directory,string package,Options? options,IIntegration sys,Action<int,string>? progress){
        string root=Clean(directory);
        bool uninstall=options==null;
        Idle(root);
        var reg=sys.Read();
        var old=Existing(root,reg,uninstall);
        var owned=old?.Files.ToDictionary(x=>x.Path,CI)??new Dictionary<string,Entry>(CI);
        if(old!=null&&old.Version!="2.3.0")owned.Add(Stamp,new(Stamp,0,reg!.ReceiptHash!));
        if(uninstall&&(!CI.Equals(Hash(package),owned[Uninstaller].Sha)||!CI.Equals(Hash(Child(root,Uninstaller)),owned[Uninstaller].Sha)))
            throw new IOException("卸载程序与实例不匹配。");
        Directory.CreateDirectory(root);
        string work=Child(root,".feiye-"+Guid.NewGuid().ToString("N"));
        string stage=Path.Combine(work,"new"),backup=Path.Combine(work,"old");
        Directory.CreateDirectory(stage);
        var undo=new Undo();
        bool keep=false,cleaned=false;
        var preserved=new List<string>();
        try{
            var receipt=uninstall?old!:Unpack(package,stage,root,old?.Id??Guid.NewGuid(),progress);
            var incoming=new Dictionary<string,Entry>(CI);
            if(!uninstall){
                File.WriteAllText(Child(stage,Stamp),JsonSerializer.Serialize(receipt));
                incoming=receipt.Files.Append(Inspect(stage,Stamp)).ToDictionary(x=>x.Path,CI);
            }
            foreach(var n in incoming.Keys){
                var p=Child(root,n);
                if(Directory.Exists(p)||File.Exists(p)&&!owned.ContainsKey(n))throw new IOException("已存在非本应用的同名项目 "+n);
            }
            Idle(root);
            if(sys.Read()!=reg)throw new IOException("安装登记已发生变化。");
            foreach(var (name,item) in owned){
                var p=Child(root,name);
                if(!File.Exists(p)){
                    if(old?.Version=="2.3.0")throw new IOException("旧版文件不完整，请保留原目录。");
                    continue;
                }
                if(!CI.Equals(Hash(p),item.Sha)){
                    if(incoming.ContainsKey(name)||old?.Version=="2.3.0")throw new IOException("用户文件已更改，取消覆盖 "+name);
                    preserved.Add(name);continue;
                }
            }
            progress?.Invoke(86,"正在切换已验证文件…");
            foreach(var (name,item) in owned){
                string p=Child(root,name);
                if(preserved.Contains(name)||!File.Exists(p))continue;
                string b=Child(backup,name);
                Directory.CreateDirectory(Path.GetDirectoryName(b)!);
                File.Move(p,b);
                undo.Add(()=>Restore(b,p));
                if(!CI.Equals(Hash(b),item.Sha))throw new IOException("文件发生变化，操作取消。");
            }
            foreach(var (name,item) in incoming){
                string dest=Child(root,name),src=Child(stage,name);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Move(src,dest);
                undo.Add(()=>{
                    if(!CI.Equals(Hash(Clean(dest)),item.Sha))throw new IOException("回滚时检测到外部修改。");
                    File.Move(dest,src);EmptyParents(dest,root);
                });
            }
            progress?.Invoke(94,"正在更新当前用户的入口…");
            sys.Apply(receipt,options,undo);
        }catch(Exception error){
            try{undo.Rollback();}catch(Exception ex){
                keep=true;
                throw new IOException("回滚未全部完成，请保留恢复目录 "+work+"。"+error.Message+"。"+ex.Message);
            }
            throw;
        }finally{
            if(!keep)try{Cleanup(work);cleaned=true;}catch{}
        }
        if(!cleaned)return "维护已完成，仍有暂存文件。请核实 "+work;
        foreach(var name in owned.Keys)EmptyParents(Child(root,name),root);
        if(uninstall){
            try{Directory.Delete(root,false);}catch{}
            if(Directory.Exists(root))return "已移除程序。修改过的文件或其他剩余项已保留在 "+root;
        }
        return uninstall?"已移除程序，个人设置和音乐已保留。":"安装完成。";
    }
}
