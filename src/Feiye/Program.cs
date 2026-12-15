using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Drawing.Drawing2D;

namespace Feiye;
internal record Settings(string look="B",bool auto=true,bool playing=true,int x=71,int size=100,int light=100,int vignette=45,double rate=1,int rounds=2,bool dust=true,bool codex=false)
{
    public Settings Normalize()=>this with{
        look=Program.Outfits.ContainsKey(look??"")?look!:"B",x=Math.Clamp(x,12,88),
        size=Math.Clamp(size,75,128),light=Math.Clamp(light,35,140),vignette=Math.Clamp(vignette,0,100),
        rate=Math.Clamp(rate,.5,1.25),rounds=Math.Clamp(rounds,1,8)
    };
}
internal static class Program
{
    public static readonly Dictionary<string,string> Outfits = new(){
        ["B"]="黑天鹅",["H2"]="玄金夜宴",["A"]="午夜来信",["D"]="翡翠夜曲",["E"]="绯红"
    };
    public static readonly string[] CliModes = ["agy","codex","claude"];
    public static bool IsCliMode(string mode)=>mode is "agy" or "codex" or "claude";
    public static string CliDisplayName(string mode)=>mode switch{"agy"=>"Antigravity CLI","claude"=>"Claude Code",_=>"Codex CLI"};
    public static string Site=Path.Combine(AppContext.BaseDirectory,"Feiye");
    public static string Cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Feiye");
    public static string Home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static bool TestMode;
    public static Settings? LaunchSettings;
    [DllImport("kernel32.dll")] static extern bool SetStdHandle(int n,nint h);
    public static string PathFor(string mode)=>Path.Combine(Cache,mode+".json");
    public static string EndEvent(string mode)=>@"Local\Feiye.End."+mode;
    public static string ApplyEvent(string mode)=>@"Local\Feiye.Apply."+mode;
    public const string WardrobeEvent=@"Local\Feiye.Apply.wardrobe";
    public const string StrengthEvent=@"Local\Feiye.ChatStrength";
    public static string MutexName(string mode)=>@"Local\Feiye.Instance."+mode;
    public static bool IsRunning(string mode)
    {
        if(!EventWaitHandle.TryOpenExisting(EndEvent(mode),out var active))return false;
        active.Dispose();return true;
    }
    public static byte ReadStrength(){
        try{if(byte.TryParse(File.ReadAllText(Path.Combine(Cache,"opacity.txt")).Trim(),out var value))return (byte)Math.Clamp((int)value,12,55);}catch(IOException){}
        return 30;
    }
    public static void WriteStrength(byte value){
        byte clamped=(byte)Math.Clamp((int)value,12,55);
        try{
            string file=Path.Combine(Cache,"opacity.txt"),tmp=file+"."+Environment.ProcessId+".tmp";
            File.WriteAllText(tmp,clamped.ToString());File.Move(tmp,file,true);
        }catch(IOException){}
    }
    public static bool Signal(string name){
        if(TestMode)return false;
        try{using var e=EventWaitHandle.OpenExisting(name);e.Set();return true;}catch{return false;}
    }
    public static Settings? Read(string mode){
        try{return JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathFor(mode)))?.Normalize();}catch{return null;}
    }
    public static Settings? ReadLatest(string mode){
        string modeFile=PathFor(mode),baseFile=PathFor("wardrobe");
        bool hasMode=File.Exists(modeFile),hasBase=File.Exists(baseFile);
        if(hasMode&&hasBase){
            return (File.GetLastWriteTimeUtc(baseFile)>File.GetLastWriteTimeUtc(modeFile)?Read("wardrobe"):Read(mode))??Read(mode)??Read("wardrobe");
        }
        if(hasMode)return Read(mode);
        if(hasBase)return Read("wardrobe");
        return mode=="chat"?new Settings(x:81,light:119):null;
    }
    public static void Save(string mode,Settings opt){
        try{
            Directory.CreateDirectory(Cache);
            var file=PathFor(mode);
            var tmp=file+"."+Environment.ProcessId+".tmp";
            File.WriteAllText(tmp,JsonSerializer.Serialize(opt.Normalize()));File.Move(tmp,file,true);
        }catch(IOException){}
    }
    public static void SaveShared(string mode,Settings opt,bool notifyPreview=false){
        var normalized=opt.Normalize();
        if(mode!="wardrobe")Save(mode,normalized);
        Save("wardrobe",normalized);
        if(notifyPreview)Signal(WardrobeEvent);
    }
    public static void LogDiagnostic(string source,string detail){
        try{
            Directory.CreateDirectory(Cache);
            string logFile=Path.Combine(Cache,"diagnostics.log");
            if(File.Exists(logFile)&&new FileInfo(logFile).Length>262144)File.Move(logFile,logFile+".old",true);
            File.AppendAllText(logFile,$"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] pid={Environment.ProcessId} {source}: {detail}{Environment.NewLine}",Encoding.UTF8);
        }catch{}
    }
    public static string Work(string? path){
        try{
            string cleaned=(path??"").Trim().Trim('"').Trim();
            string current=Path.GetFullPath(string.IsNullOrWhiteSpace(cleaned)?Environment.CurrentDirectory:cleaned);
            if(!Directory.Exists(current)||current.Equals(AppContext.BaseDirectory.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)||
                current.Equals(Environment.SystemDirectory,StringComparison.OrdinalIgnoreCase))return Home;
            return current;
        }catch{return Home;}
    }
    public static void Run(string mode,Settings? opt=null,string? dir=null){
        if(!new[]{"chat","wall","agy","codex","claude","preview"}.Contains(mode))return;
        if(opt!=null&&!IsCliMode(mode))SaveShared(mode=="preview"?"wardrobe":mode,opt);
        if((mode=="chat"||mode=="wall")&&Signal(ApplyEvent(mode)))return;
        string workDir=IsCliMode(mode)?(string.IsNullOrWhiteSpace(dir)?WorkspaceStore.Default():WorkspaceStore.Require(dir)):Work(dir);
        var psi=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,WorkingDirectory=workDir,ArgumentList={"--"+mode}};
        if(IsCliMode(mode)){psi.ArgumentList.Add(workDir);psi.ArgumentList.Add("--transient");if(opt!=null)psi.ArgumentList.Add(JsonSerializer.Serialize(opt.Normalize()));}
        using var proc=Process.Start(psi);
    }
    public static void ApplyRunning(Settings opt){
        Save("wardrobe",opt);
        foreach(var mode in new[]{"chat","wall"}){
            if(IsRunning(mode)){Save(mode,opt);Signal(ApplyEvent(mode));}
        }
    }
    public static Icon Flower(){
        using Bitmap bmp=new(64,64);
        using var g=Graphics.FromImage(bmp);g.SmoothingMode=SmoothingMode.AntiAlias;
        using var bg=new SolidBrush(Color.FromArgb(34,23,40));g.FillEllipse(bg,0,0,64,64);
        using var pen=new Pen(Color.FromArgb(251,194,209),2.5f);
        g.TranslateTransform(32,32);
        for(int i=0;i<6;i++){g.DrawBezier(pen,0,0,-16,-18,0,-26,0,-26);g.DrawBezier(pen,0,0,16,-18,0,-26,0,-26);g.RotateTransform(60);}
        g.FillEllipse(Brushes.MistyRose,-4,-4,8,8);
        var h=bmp.GetHicon();using var copy=Icon.FromHandle(h);var icon=(Icon)copy.Clone();Native.DestroyIcon(h);return icon;
    }
    [STAThread]
    static int Main(string[] args)
    {
        var mode=args.Length==0?"preview":args[0].TrimStart('-');
        try{
            TestMode=mode.StartsWith("check-")||mode=="diagnose";
            if(TestMode)Cache=Path.Combine(Path.GetTempPath(),"Feiye-Tests-232");
            if(IsCliMode(mode)||TestMode){
                // WinExe 不使用调用方的标准流。避免带重定向启动时污染子进程的控制台。
                foreach(int stream in new[]{-10,-11,-12})SetStdHandle(stream,0);
            }
            if(mode=="guard"&&args.Length==2&&int.TryParse(args[1],out var process))return ChatBackdrop.Guard(process);
            ApplicationConfiguration.Initialize();
            if(mode=="stop"){Signal(EndEvent("chat"));Signal(EndEvent("wall"));return 0;}
            if(mode=="diagnose"&&args.Length==2)return Diagnostics.Run(args[1]);
            if(mode=="icon"&&args.Length==2){using var f=File.Create(args[1]);using var ico=Flower();ico.Save(f);return 0;}
            var validModes=new[]{
                "chat","wall","preview","agy","codex","claude",
                "check-ui","check-tty","check-agy","check-codex","check-claude",
                "check-wall","check-layer","check-clothes","check-layout","check-panel",
                "check-drop-agy","check-drop-codex","check-drop-claude","check-motion","check-stage","check-music"
            };
            if(!validModes.Contains(mode))return 1;
            if(!File.Exists(Path.Combine(Site,"index.html")))throw new InvalidOperationException("请将绯夜程序与 Feiye 文件夹放在一起，然后再打开。");
            Directory.CreateDirectory(Cache);
            Directory.CreateDirectory(MusicStore.Folder);
            var unique=mode=="chat"||mode=="wall";
            using var mutex=new Mutex(true,unique?MutexName(mode):null,out var first);
            if(unique&&!first){Signal(ApplyEvent(mode));return 0;}
            string? testPath=mode.StartsWith("check-")&&args.Length>1?Path.GetFullPath(args[1]):null;
            string cwd=Work(null);
            if(IsCliMode(mode)){
                cwd=args.Length>1?WorkspaceStore.Require(args[1]):WorkspaceStore.Default();
                if(args.Length>=4&&args[2]=="--transient")LaunchSettings=JsonSerializer.Deserialize<Settings>(args[3])?.Normalize();
            }
            while(true){
                using var form = new FeiyeWindow(mode,cwd,testPath);
                Application.Run(form);
                if(mode=="wall"&&form.ExplorerLost){
                    LogDiagnostic("Wall","Explorer 重启导致宿主子窗口卸载，等待桌面重建后自动恢复。");
                    bool recovered=false;
                    for(int i=0;i<60;i++){
                        Thread.Sleep(500);
                        var prog=Native.FindWindow("Progman",null);
                        if(prog!=0&&Native.IsWindow(prog)){recovered=true;Thread.Sleep(600);break;}
                    }
                    if(recovered)continue;
                }
                return form.Result;
            }
        }catch(Exception e){
            LogDiagnostic("Main."+mode,e.ToString());
            if(mode.StartsWith("check-")||mode=="diagnose"){
                if(args.Length>=2)File.WriteAllText(args[1]+".error",e.ToString());return 3;
            }
            MessageBox.Show("未能打开绯夜。\r\n"+e.Message,"绯夜",MessageBoxButtons.OK,MessageBoxIcon.Information);return 2;
        }
    }
}
