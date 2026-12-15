using System.Text.Json;

namespace Feiye;

internal record WorkspaceState(string current="",string[]? recent=null);
internal record MusicState(bool playing=false,int volume=45,string current="",bool singleLoop=false)
{
    public MusicState Normalize(IReadOnlyList<string> tracks)
    {
        int vol=Math.Clamp(volume,0,100);
        if(tracks.Count==0)return new(false,vol,"",singleLoop);
        string pick=tracks.FirstOrDefault(t=>t.Equals(current,StringComparison.OrdinalIgnoreCase))??tracks[0];
        return this with{volume=vol,current=pick};
    }
}

internal static class WorkspaceStore
{
    public const string ChangedEvent=@"Local\Feiye.Apply.workspace";
    static string FilePath=>Path.Combine(Program.Cache,"workspace.json");

    public static string Require(string? input){
        string path=(input??"").Trim().Trim('"').Trim();
        if(!Path.IsPathFullyQualified(path)||!Directory.Exists(path))throw new IOException("工作目录不可用，请在衣橱中重新选择目录。");
        return Path.GetFullPath(path);
    }
    public static string Default(){
        if(!File.Exists(FilePath))return Program.Home;
        var saved=JsonSerializer.Deserialize<WorkspaceState>(File.ReadAllText(FilePath));
        return Require(saved?.current);
    }
    public static WorkspaceState Load(string? fallback=null)
    {
        string def=Program.Work(fallback);
        WorkspaceState? raw=null;
        try{if(File.Exists(FilePath))raw=JsonSerializer.Deserialize<WorkspaceState>(File.ReadAllText(FilePath));}catch{}
        var valid=new List<string>();
        void AddDir(string? candidate){
            if(string.IsNullOrWhiteSpace(candidate))return;
            try{
                string full=Path.GetFullPath(candidate.Trim());
                if(!Directory.Exists(full))return;
                
                if(!valid.Any(x=>x.Equals(full,StringComparison.OrdinalIgnoreCase)))valid.Add(full);
            }catch{}
        }
        if(!string.IsNullOrWhiteSpace(raw?.current))valid.Add(raw.current);
        if(raw?.recent!=null)foreach(var r in raw.recent)AddDir(r);
        AddDir(def);
        if(valid.Count==0)valid.Add(Program.Home);
        var trimmed=valid.Take(6).ToArray();
        return new WorkspaceState(trimmed[0],trimmed);
    }

    public static WorkspaceState Remember(string? path)
    {
        string chosen=Require(path);
        var prev=Load(chosen);
        var list=new List<string>{chosen};
        if(prev.recent!=null){
            foreach(var item in prev.recent){
                if(!list.Any(x=>x.Equals(item,StringComparison.OrdinalIgnoreCase))&&Directory.Exists(item))
                    list.Add(item);
            }
        }
        var state=new WorkspaceState(chosen,list.Take(6).ToArray());
        try{
            Directory.CreateDirectory(Program.Cache);
            string tmp=FilePath+"."+Environment.ProcessId+".tmp";
            File.WriteAllText(tmp,JsonSerializer.Serialize(state));
            File.Move(tmp,FilePath,true);
            Program.Signal(ChangedEvent);
        }catch(IOException e){throw new IOException("保存工作目录失败。",e);}
        return state;
    }
}

internal static class MusicStore
{
    public const string ChangedEvent=@"Local\Feiye.Apply.music";
    public static readonly HashSet<string> Extensions=new(StringComparer.OrdinalIgnoreCase){
        ".mp3",".flac",".wav",".m4a",".ogg",".aac",".opus"
    };
    public static string Folder=>Path.Combine(Program.Cache,"music");
    static string ConfigPath=>Path.Combine(Program.Cache,"music.json");

    public static bool IsAudioFile(string? path)=>
        !string.IsNullOrWhiteSpace(path)&&Extensions.Contains(Path.GetExtension(path));

    public static string[] ListTracks(string? customFolder=null)
    {
        string dir=customFolder??Folder;
        try{
            if(!Directory.Exists(dir))return [];
            return new DirectoryInfo(dir).GetFiles()
                .Where(f=>f.Length>0&&Extensions.Contains(f.Extension))
                .Select(f=>f.Name)
                .OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }catch{return [];}
    }

    public static MusicState Read(IReadOnlyList<string>? tracks=null,string? customConfig=null)
    {
        var list=tracks??ListTracks();
        string cfg=customConfig??ConfigPath;
        try{
            if(File.Exists(cfg)){
                var parsed=JsonSerializer.Deserialize<MusicState>(File.ReadAllText(cfg));
                if(parsed!=null)return parsed.Normalize(list);
            }
        }catch{}
        return new MusicState(false,45,"",false).Normalize(list);
    }

    public static MusicState Save(MusicState state,IReadOnlyList<string>? tracks=null,bool notify=true,string? customConfig=null)
    {
        var list=tracks??ListTracks();
        var normalized=state.Normalize(list);
        string cfg=customConfig??ConfigPath;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(cfg)!);
            string tmp=cfg+"."+Environment.ProcessId+".tmp";
            File.WriteAllText(tmp,JsonSerializer.Serialize(normalized));
            File.Move(tmp,cfg,true);
            if(notify&&customConfig==null)Program.Signal(ChangedEvent);
        }catch(IOException e){throw new IOException("音乐设置未能保存。",e);}
        return normalized;
    }

    static string CopyUnique(string src,string dir,string name){
        string stem=Path.GetFileNameWithoutExtension(name),ext=Path.GetExtension(name);
        string temp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
        try{
            File.Copy(src,temp,false);
            using var a=File.OpenRead(temp);
            var hash=System.Security.Cryptography.SHA256.HashData(a);
            foreach(string other in ListTracks(dir)){
                var file=Path.Combine(dir,other);
                if(new FileInfo(file).Length!=a.Length)continue;
                using var b=File.OpenRead(file);
                if(hash.AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(b)))return other;
            }
            a.Dispose();
            for(int n=1;n<=10000;n++){
                string candidate=n==1?name:$"{stem} ({n}){ext}";
                var path=Path.Combine(dir,candidate);
                try{File.Move(temp,path,false);return candidate;}catch(IOException) when(File.Exists(path)){}
            }
            throw new IOException("同名曲目过多。");
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static (int imported,MusicState state,string[] tracks) Import(IEnumerable<string> files,string? customFolder=null,string? customConfig=null)
    {
        string dir=customFolder??Folder;
        Directory.CreateDirectory(dir);
        string? firstImported=null;
        int count=0;
        foreach(var src in files){
            if(string.IsNullOrWhiteSpace(src)||!IsAudioFile(src)||!File.Exists(src))continue;
            string rawName=Path.GetFileName(src).Trim();
            string cleanName=string.Concat(rawName.Where(ch=>!Path.GetInvalidFileNameChars().Contains(ch)&&!char.IsControl(ch)));
            if(string.IsNullOrWhiteSpace(cleanName))continue;
            string dest=Path.Combine(dir,cleanName);
            if(!Path.GetFullPath(src).Equals(Path.GetFullPath(dest),StringComparison.OrdinalIgnoreCase)){
                cleanName=CopyUnique(src,dir,cleanName);
            }
            firstImported??=cleanName;
            count++;
        }
        var tracks=ListTracks(dir);
        var current=Read(tracks,customConfig);
        if(firstImported!=null){
            current=Save(current with{playing=true,current=firstImported},tracks,customConfig==null,customConfig);
        }
        return (count,current,tracks);
    }

    public static (MusicState state,string[] tracks) Remove(string? trackName,string? customFolder=null,string? customConfig=null)
    {
        string dir=customFolder??Folder;
        string safe=Path.GetFileName(trackName??"").Trim();
        if(safe.Length>0){
            string target=Path.Combine(dir,safe);
            if(!ListTracks(dir).Contains(safe,StringComparer.OrdinalIgnoreCase))throw new IOException("曲目不存在。");
            File.Delete(target);
            if(File.Exists(target))throw new IOException("未能移除曲目。");
        }
        var tracks=ListTracks(dir);
        var prev=Read(tracks,customConfig);
        var next=Save(tracks.Length==0?prev with{playing=false,current=""}:prev,tracks,customConfig==null,customConfig);
        return (next,tracks);
    }

    public static (MusicState state,string[] tracks) Step(int delta,string? customFolder=null,string? customConfig=null)
    {
        var tracks=ListTracks(customFolder);
        var cur=Read(tracks,customConfig);
        if(tracks.Length==0)return (cur,tracks);
        int idx=Array.FindIndex(tracks,t=>t.Equals(cur.current,StringComparison.OrdinalIgnoreCase));
        int nextIdx=((idx<0?0:idx)+delta%tracks.Length+tracks.Length)%tracks.Length;
        var next=Save(cur with{current=tracks[nextIdx],playing=true},tracks,customConfig==null,customConfig);
        return (next,tracks);
    }
}

// 保证多窗口同时开启时全局仅有一个实例输出氛围音乐，窗口关闭时自动无缝移交。
internal sealed class AudioArbiter : IDisposable
{
    readonly Mutex? mutex;
    readonly bool notify;
    bool owns;
    public bool IsMaster=>owns;
    public AudioArbiter(bool enabled,string? mutexName=null)
    {
        notify=mutexName==null;
        if(!enabled)return;
        mutex=new Mutex(false,mutexName??@"Local\Feiye.AudioMaster");
    }
    public bool Evaluate(bool wantsToPlay)
    {
        if(mutex==null)return false;
        if(!wantsToPlay){
            Release();
            return false;
        }
        if(owns)return true;
        try{owns=mutex.WaitOne(0);}
        catch(AbandonedMutexException){owns=true;}
        catch{owns=false;}
        return owns;
    }
    public void Release()
    {
        if(!owns||mutex==null)return;
        owns=false;
        try{mutex.ReleaseMutex();}catch{}
        if(notify)Program.Signal(MusicStore.ChangedEvent);
    }
    public void Dispose()
    {
        Release();
        mutex?.Dispose();
    }
}
