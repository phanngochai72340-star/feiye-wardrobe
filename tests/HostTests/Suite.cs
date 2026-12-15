using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using System.Text.Json;
using System.Globalization;

namespace Feiye;
internal static class Suite
{
    public static string? Group;
    public static int Worker;
    public static string Dir="";
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
        Console.WriteLine("通过 "+name);
    }
    [STAThread]
    static int Main(string[] args){
        Program.TestMode=true;
        Program.Site=Path.GetFullPath(@"src\web");
        if(args.Length>0){
            Group=args[0]; Worker=int.Parse(args[1]);Dir=args[2];
            Program.Cache=Path.Combine(Dir,"browser");
            ApplicationConfiguration.Initialize();
            using var w=new FeiyeWindow("check-music",Dir,Path.Combine(Dir,Worker+".log"));
            Application.Run(w);
            return w.Result;
        }
        var temp=Directory.CreateTempSubdirectory("FeiyeHost-");
        Dir=temp.FullName;
        Program.Cache=Dir;
        using var master=new MusicClock(@"Local\Feiye.Test.Record."+Environment.ProcessId);
        master.Record("a",2.65);
        Check(master.Read("a")==2.65&&master.Read("b")==0,"音轨进度隔离");
        var s=new SessionState{Locked=true};s.Suspended=true;s.Suspended=false;
        Check(s.Blocked,"唤醒后保持锁定");
        s.Suspended=true;s.Locked=false;
        Check(s.Blocked,"仅解锁仍在睡眠");
        s.Suspended=false;Check(!s.Blocked,"睡眠和锁定均解除");
        var a=temp.CreateSubdirectory("工程 A").FullName;
        var b=temp.CreateSubdirectory("工程 B").FullName;
        WorkspaceStore.Remember(a);
        var ws=Path.Combine(Dir,"workspace.json");
        var data=File.ReadAllBytes(ws);
        foreach(string kind in Program.CliModes){
            Check(WorkspaceStore.Default()==a&&WorkspaceStore.Require(b)==b&&WorkspaceStore.Default()==a&&data.SequenceEqual(File.ReadAllBytes(ws)),kind+" A→B→A");
        }
        var tempFile=Path.Combine(a,"音乐.wav");var other=Path.Combine(b,"音乐.wav");
        File.WriteAllText(tempFile,"1");File.WriteAllText(other,"2");
        var import=MusicStore.Import([tempFile,other,tempFile]);
        Check(import.tracks.Length==2&&File.ReadAllText(Path.Combine(MusicStore.Folder,"音乐.wav"))=="1","同名保留与去重");
        MusicStore.Remove("音乐.wav");
        Check(File.Exists(tempFile)&&MusicStore.ListTracks().Length==1,"仅移除导入副本");
        WorkspaceStore.Remember(temp.CreateSubdirectory("不存在").FullName);
        Directory.Delete(Path.Combine(Dir,"不存在"),false);
        bool rejected=false;try{WorkspaceStore.Default();}catch(IOException){rejected=true;}
        Check(rejected,"目录失效不回退到主目录");
        var id=Guid.NewGuid().ToString("N");
        var workers=new List<Process>();
        for(int i=0;i<3;i++){
            var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,ArgumentList={id,i.ToString(),Dir}};
            workers.Add(Process.Start(info)!);
        }
        bool ok=true;
        foreach(var p in workers){
            if(!p.WaitForExit(50000)||p.ExitCode!=0)ok=false;
            p.Dispose();
        }
        foreach(string file in Directory.GetFiles(Dir,"*.error"))Console.WriteLine(File.ReadAllText(file));
        if(!ok)Console.WriteLine(Dir);
        Check(ok,"三进程十次播放权接力");
        foreach(var file in Directory.GetFiles(Dir,"turn-*").Order()){
            Console.WriteLine(Path.GetFileName(file)+" "+File.ReadAllText(file));
        }
        Console.WriteLine("ok=True");
        Thread.Sleep(900);
        if(temp.Parent!.FullName==Path.TrimEndingDirectorySeparator(Path.GetTempPath())&&temp.Name.StartsWith("FeiyeHost-")&&!temp.Attributes.HasFlag(FileAttributes.ReparsePoint))
            try{temp.Delete(true);}catch(IOException){}
        return 0;
    }
}
internal sealed partial class FeiyeWindow
{
    async Task CheckGroup(CoreWebView2 core){
        var dir=Suite.Dir;int index=Suite.Worker;
        string track="测试.wav";
        WriteSilentWav(Path.Combine(testMusicDir!,track),20000);
        MusicStore.Save(new(true,5,track,true),[track],false,testMusicCfg);
        File.WriteAllText(Path.Combine(dir,"ready-"+index),"ok");
        while(Directory.GetFiles(dir,"ready-*").Length!=3)await Task.Delay(50);
        async Task<double> Clock(){
            var t=await core.ExecuteScriptAsync("Feiye.music.audio.currentTime");
            return double.Parse(t,CultureInfo.InvariantCulture);
        }
        string Turn(int n)=>Path.Combine(dir,"turn-"+n.ToString("00"));
        for(int n=index;n<11;n+=3){
            if(n>0)while(!File.Exists(Turn(n-1)))await Task.Delay(25);
            double prior=clock.Read(track);
            SyncMusic(true);
            if(!audioArbiter.IsMaster)throw new Exception("未获得音频主控");
            await Task.Delay(195);
            double start=await Clock();
            await Task.Delay(385);
            var end=await Clock();
            if(start<prior-.15||start>prior+.30||end<=start+.10)throw new Exception($"接力异常 {n} {prior} {start} {end}");
            await core.ExecuteScriptAsync("Feiye.music.audio.pause()");
            await Task.Delay(30);
            audioArbiter.Release();
            Send(new{kind="music",playing=false,volume=5,current=track,singleLoop=true,tracks=new[]{track},master=false});
            File.WriteAllText(Turn(n),$"worker={index} previous={prior:F3} resumed={start:F3} end={end:F3}");
        }
        while(!File.Exists(Turn(10)))await Task.Delay(40);
        done=true;intentionalClose=true;Result=0;Close();
    }
}
