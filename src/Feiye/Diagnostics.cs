using System.Text;
using System.Diagnostics;
using static Feiye.Native;

namespace Feiye;
internal static class Diagnostics
{
    private sealed class Sample : Form
    {
        protected override bool ShowWithoutActivation=>true;
        public Sample(int x){ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;Bounds=new(x,-8000,950,600);}
    }
    static bool Layer(TextWriter report,bool original)
    {
        using var parent=new Sample(-9600);
        using var back=new Sample(-8000);
        parent.Show();back.Show();
        if(original){Style(parent.Handle,EX,Get(parent.Handle,EX)|LAYER);SetLayeredWindowAttributes(parent.Handle,0,231,2);}
        var before=Get(parent.Handle,EX);
        using var chat=new ChatBackdrop(back.Handle,true);
        var attached=chat.Follow(parent.Handle);
        GetLayeredWindowAttributes(parent.Handle,out _,out var actual,out _);
        var ordered=GetWindow(parent.Handle,2)==back.Handle;
        var eq=Frame(parent.Handle)==Frame(back.Handle);
        parent.Bounds=new(-8100,-7310,1176,744);
        var follows=chat.Follow(parent.Handle)&&Frame(parent.Handle)==Frame(back.Handle);
        chat.Follow(0);
        var clean=Get(parent.Handle,EX)==before&&!IsWindowVisible(back.Handle);
        if(original)clean&=GetLayeredWindowAttributes(parent.Handle,out _,out var prev,out _)&&prev==231;
        report.WriteLine($"originalLayer={original} attach={attached} alpha={actual} order={ordered} bounds={eq} move={follows} restored={clean} reason={chat.Error}");
        return attached&&ordered&&eq&&follows&&clean&&actual is >150 and <230;
    }
    public static int Run(string path)
    {
        using var log=new StreamWriter(path,false,Encoding.UTF8){AutoFlush=true};
        bool success=true;
        try{
            success&=Layer(log,false);
            success&=Layer(log,true);
            var h=GetForegroundWindow();
            log.WriteLine($"foregroundIdentified={Chat(h)} foregroundWithCodex={Chat(h,true,true)} shell={Path.GetFileName(Terminal.ResolveShell())}");
            foreach(var p in Process.GetProcessesByName("ChatGPT")){
                using(p){if(p.MainWindowHandle!=0)log.WriteLine($"clientIdentified={Chat(p.MainWindowHandle)} layered={(Get(p.MainWindowHandle,EX)&LAYER)!=0} frame={Frame(p.MainWindowHandle).Size}");}
            }
            var prog=FindWindow("Progman",null);
            log.WriteLine($"desktop={prog!=0} raised={(Get(prog,EX)&0x200000)!=0} icons={FindWindowEx(prog,0,"SHELLDLL_DefView",null)!=0}");
            foreach(string kind in new[]{"test","test-agy","test-codex","test-claude"}){
                using var term=new Terminal();using var finished=new ManualResetEventSlim(false);
                var output=new StringBuilder();int result=-1;
                term.Start(kind,112,32,Program.Home,s=>{
                    lock(output){output.Append(s);}
                    if(s.Contains("\u001b[6n"))term.Write("\u001b[1;1R");
                },code=>{result=code;finished.Set();});
                term.Resize(105,42);
                if(kind=="test"){
                    SpinWait.SpinUntil(()=>{lock(output)return output.ToString().Contains("FEIYE-PTY");},12000);
                    term.Write("试验42\r");
                }
                var ended=finished.Wait(35000);
                string text;lock(output){text=output.ToString();}
                string body=System.Text.RegularExpressions.Regex.Replace(text,@"\x1B\][^\x07\x1B]*(?:\x07|\x1B\\)","");
                bool ok=ended&&result==0&&(kind=="test"?body.Contains("ECHO-试验42"):
                  System.Text.RegularExpressions.Regex.IsMatch(body,@"\d+\.\d+\.\d+"));
                var ver=System.Text.RegularExpressions.Regex.Match(body,@"\d+\.\d+\.\d+").Value;
                log.WriteLine($"{kind} ended={ended} exit={result} version={ver} utf8={ok} chars={text.Length}");success&=ok;
            }
        }catch(Exception e){log.WriteLine(e.ToString());return 3;}
        log.WriteLine("ok="+success);
        return success?0:1;
    }
}
