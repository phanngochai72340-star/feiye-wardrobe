using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Feiye;

// 仅将本地 xterm.js 连接到当前用户的伪控制台。没有本地服务器或远程命令接口。
internal sealed class Terminal : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Coord {public short X,Y;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Startup {
        public int cb;public nint reserved,desktop,title;public uint x,y,xsize,ysize,xc,yc,fill,flags;
        public ushort show,cbres;public nint reserved2,input,output,error;
    }
    [StructLayout(LayoutKind.Sequential)] struct Info {public Startup startup;public nint attrs;}
    [StructLayout(LayoutKind.Sequential)] struct ProcessInfo {public nint proc,thread;public int pid,tid;}
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool CreatePipe(out SafeFileHandle read,out SafeFileHandle write,nint security,int size);
    [DllImport("kernel32.dll")] static extern int CreatePseudoConsole(Coord size,SafeFileHandle read,SafeFileHandle write,uint flags,out nint console);
    [DllImport("kernel32.dll")] static extern int ResizePseudoConsole(nint h,Coord size);
    [DllImport("kernel32.dll")] static extern void ClosePseudoConsole(nint h);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool InitializeProcThreadAttributeList(nint ptr,int count,int flags,ref nint size);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool UpdateProcThreadAttribute(nint p,uint flags,nint key,nint val,nuint size,nint prev,nint ret);
    [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(nint ptr);
    [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool CreateProcess(string app,StringBuilder cmd,nint ps,nint ts,bool inherit,uint flags,nint env,string cwd,ref Info startup,out ProcessInfo proc);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(nint h,uint ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(nint h,out uint code);

    nint console;
    volatile bool stopped;
    FileStream? stdin,stdout;
    readonly System.Collections.Concurrent.BlockingCollection<(string Text,Action<bool>? Ack)> outgoing=new(4096);
    static Coord Size(int c,int r)=>new(){X=(short)Math.Clamp(c,16,600),Y=(short)Math.Clamp(r,4,240)};
    public static string ResolveShell()
    {
        var pathEnv=Environment.GetEnvironmentVariable("PATH")??"";
        string? aliasCandidate=null;
        foreach(var seg in pathEnv.Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries)){
            try{
                string candidate=Path.Combine(seg.Trim(),"pwsh.exe");
                if(!File.Exists(candidate))continue;
                if(!candidate.Contains(@"\WindowsApps\",StringComparison.OrdinalIgnoreCase)&&new FileInfo(candidate).Length>0)return candidate;
                aliasCandidate??=candidate;
            }catch{}
        }
        string standard=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"PowerShell","7","pwsh.exe");
        if(File.Exists(standard))return standard;
        if(aliasCandidate!=null)return aliasCandidate;
        return Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
    }
    public void Start(string kind,int c,int r,string cwd,Action<string> output,Action<int> end)
    {
        if(console!=0||stopped)throw new InvalidOperationException("会话已经开始。");
        if(!CreatePipe(out var hostIn,out var clientIn,0,0))throw new Win32Exception();
        if(!CreatePipe(out var clientOut,out var hostOut,0,0)){hostIn.Dispose();clientIn.Dispose();throw new Win32Exception();}
        using(hostIn)using(hostOut){
            stdin=new FileStream(clientIn,FileAccess.Write,4096,false);
            stdout=new FileStream(clientOut,FileAccess.Read,16384,false);
            Marshal.ThrowExceptionForHR(CreatePseudoConsole(Size(c,r),hostIn,hostOut,0,out console));
        }
        nint len=0;
        InitializeProcThreadAttributeList(0,1,0,ref len);
        var attrs=Marshal.AllocHGlobal(len);
        bool prepared=false;
        try{
            if(!(prepared=InitializeProcThreadAttributeList(attrs,1,0,ref len)))throw new Win32Exception();
            if(!UpdateProcThreadAttribute(attrs,0,0x20016,console,(nuint)IntPtr.Size,0,0))throw new Win32Exception();
            string shell=ResolveShell();
            string call=kind switch{
              "agy"=>"agy",
              "codex"=>"codex",
              "claude"=>"claude",
              "test-agy"=>"agy --version",
              "test-codex"=>"codex --version",
              "test-claude"=>"claude --version",
              "test-drop"=>"[Console]::Write('DROP-READY> ');$inputLine=[Console]::ReadLine();[Console]::Write('DROP-LINE> '+[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($inputLine)))",
              "test"=>"[Console]::WriteLine('FEIYE-PTY 终端就绪');$v=[Console]::ReadLine();'ECHO-'+$v",
              _=>throw new ArgumentOutOfRangeException(nameof(kind))
            };
            bool test=kind.StartsWith("test");
            string pathPrep="foreach($d in @((Join-Path $env:LOCALAPPDATA 'agy\\bin'),(Join-Path $env:USERPROFILE '.local\\bin'),(Join-Path $env:APPDATA 'npm'))){if((Test-Path -LiteralPath $d) -and ($env:PATH -notlike ('*'+$d+'*'))){$env:PATH=$d+';'+$env:PATH}};";
            string script="chcp 65001 > $null;$OutputEncoding=[Console]::OutputEncoding=[Console]::InputEncoding=[System.Text.UTF8Encoding]::new($false);"+pathPrep+call;
            // 不附加 -NoExit，使 CLI 退出后会话正常结束并激活前端状态栏「重新启动」按钮。
            var cmd=new StringBuilder("\""+shell+"\" -NoLogo "+(test?"-NoProfile ":"")+"-Command \""+script+"\"");
            Info info=new(){startup=new(){cb=Marshal.SizeOf<Info>()},attrs=attrs};
            if(!CreateProcess(shell,cmd,0,0,false,0x80000,0,cwd,ref info,out var pi))throw new Win32Exception();
            CloseHandle(pi.thread);
            Task.Factory.StartNew(()=>{
                try{
                    using var rd=new StreamReader(stdout,new UTF8Encoding(false),false,8192,leaveOpen:true);
                    var buffer=new char[8192];int count;
                    while((count=rd.Read(buffer,0,buffer.Length))>0){
                        if(!stopped)output(new string(buffer,0,count));
                    }
                }catch(IOException){}catch(ObjectDisposedException){}
            },TaskCreationOptions.LongRunning);
            Task.Factory.StartNew(()=>{
                try{
                  foreach(var v in outgoing.GetConsumingEnumerable()){
                    if(stopped){v.Ack?.Invoke(false);break;}
                    try{
                        var bytes=Encoding.UTF8.GetBytes(v.Text);
                        stdin.Write(bytes);stdin.Flush();
                        v.Ack?.Invoke(true);
                    }catch{v.Ack?.Invoke(false);throw;}
                  }
                }catch(IOException){}catch(ObjectDisposedException){}
                finally{pipeClosed=true;while(outgoing.TryTake(out var item))item.Ack?.Invoke(false);}
            },TaskCreationOptions.LongRunning);
            Task.Factory.StartNew(()=>{
                WaitForSingleObject(pi.proc,uint.MaxValue);
                GetExitCodeProcess(pi.proc,out var code);
                CloseHandle(pi.proc);
                if(!stopped)end((int)code);
            },TaskCreationOptions.LongRunning);
        }finally{if(prepared)DeleteProcThreadAttributeList(attrs);Marshal.FreeHGlobal(attrs);}
    }
    public void Resize(int c,int r){if(console!=0&&!stopped)ResizePseudoConsole(console,Size(c,r));}
    public bool Write(string s,Action<bool>? ack=null){
        if(!stopped&&!pipeClosed&&s.Length>0){
            try{if(outgoing.TryAdd((s,ack)))return true;}catch(InvalidOperationException){}
        }
        ack?.Invoke(false);return false;
    }
    volatile bool pipeClosed;
    public void Dispose(){
        if(stopped)return;stopped=true;outgoing.CompleteAdding();
        var h=Interlocked.Exchange(ref console,0);
        if(h!=0)ClosePseudoConsole(h);
        stdin?.Dispose();stdout?.Dispose();

    }
}
