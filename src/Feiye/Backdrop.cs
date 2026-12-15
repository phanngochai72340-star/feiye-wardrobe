using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using static Feiye.Native;

namespace Feiye;

// 透明度只在选中的客户端位于前台时启用。守护进程只持有窗口编号、进程编号和透明度，主程序异常退出时也可以撤销。
internal sealed class ChatBackdrop : IDisposable
{
    readonly nint host;
    readonly MemoryMappedFile recovery;
    readonly MemoryMappedViewAccessor slot;
    readonly bool demo;
    nint target;
    uint pid;
    bool originalLayer;
    uint originalKey,originalFlags;
    byte originalAlpha;
    Rectangle last;
    byte applied;
    public byte Strength {get;set;}=30;
    public bool Enabled {get;set;}=true;
    public bool AllowCodex {get;set;}
    public bool Attached => target!=0;
    public nint Target => target;
    readonly Process? guardian;
    public bool Protected => demo || (guardian is {HasExited:false} && slot.ReadInt32(44)==1);
    public string? Error {get;private set;}
    public ChatBackdrop(nint h,bool test=false)
    {
        host=h;demo=test;
        var id=Environment.ProcessId;
        var name=@"Local\Feiye.Shade."+id;
        recovery=MemoryMappedFile.CreateNew(name,128);
        slot=recovery.CreateViewAccessor();
        slot.Write(0,0);
        if(!test){
            guardian=Process.Start(new ProcessStartInfo(Environment.ProcessPath!){ UseShellExecute=false,CreateNoWindow=true,ArgumentList={"--guard",id.ToString()} });
            if(guardian==null)throw new InvalidOperationException("无法建立窗口恢复保护。");
        }
    }
    public static int Guard(int id)
    {
        try{
            using var parent=Process.GetProcessById(id);
            if(!string.Equals(parent.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))return 1;
            using var mem=MemoryMappedFile.OpenExisting(@"Local\Feiye.Shade."+id);
            using var v=mem.CreateViewAccessor();
            v.Write(44,1);
            parent.WaitForExit();
            if(v.ReadInt32(0)==1){
                var h=(nint)v.ReadInt64(8);
                if(Chat(h,false,true))Restore(h,v.ReadUInt32(16),v.ReadBoolean(20),v.ReadUInt32(24),v.ReadByte(28),v.ReadUInt32(32));
            }
            return 0;
        }catch{return 2;}
    }
    static void Restore(nint h,uint pid,bool layer,uint key,byte alpha,uint flags)
    {
        if(h==0||!IsWindow(h)||Pid(h)!=pid)return;
        if((Get(h,EX)&LAYER)==0)return;
        if(layer)SetLayeredWindowAttributes(h,key,alpha,flags);
        else{
            SetLayeredWindowAttributes(h,0,255,2);
            Style(h,EX,Get(h,EX)&~(nint)LAYER);
        }
    }
    public void Detach()
    {
        if(target==0)return;
        Restore(target,pid,originalLayer,originalKey,originalAlpha,originalFlags);
        target=0;pid=0;applied=0;last=Rectangle.Empty;
        slot.Write(0,0);
        HideWindow(host);
    }
    bool Prepare(nint h)
    {
        var ex=Get(h,EX);
        if((ex&8)!=0){Error="请先取消聊天窗口的置顶状态。";return false;}
        originalLayer=(ex&LAYER)!=0;originalAlpha=255;originalKey=originalFlags=0;
        if(originalLayer && (!GetLayeredWindowAttributes(h,out originalKey,out originalAlpha,out originalFlags) || originalFlags!=2)){
            Error="当前窗口有独立的透明效果，未修改它。";return false;
        }
        pid=Pid(h);
        slot.Write(8,(long)h);slot.Write(16,pid);slot.Write(20,originalLayer);slot.Write(24,originalKey);slot.Write(28,originalAlpha);slot.Write(32,originalFlags);
        slot.Write(0,1);
        target=h;
        if(!originalLayer&&!Style(h,EX,ex|LAYER)){Error="当前客户端不接受透明度设置。";Detach();return false;}
        return true;
    }
    public bool Follow(nint sample=0)
    {
        nint h=demo?sample:GetForegroundWindow();
        if(h!=target)Detach();
        string? denyReason=null;
        if(!Enabled||!Protected||h==0||!IsWindow(h)||IsIconic(h)||(!demo&&target==0&&!Chat(h,AllowCodex,out denyReason))||(!demo&&target!=0&&!AllowCodex&&!Chat(h,false,out denyReason))||(target!=0&&Pid(h)!=pid)){
            if(denyReason!=null)Error=denyReason;
            Detach();return false;
        }
        var r=Frame(h);
        if(r.Width<470||r.Height<320||r.Width>16000||r.Height>16000){Detach();return false;}
        if(target==0&&!Prepare(h))return false;
        if(last!=r||!DirectlyBehind(h,host)||!IsWindowVisible(host)){
            if(!SetWindowPos(host,h,r.Left,r.Top,r.Width,r.Height,NA|SHOW)){Error="未能将动画放到窗口下面。";Detach();return false;}
            last=r;
        }
        var a=(byte)Math.Round(255*(1-Math.Clamp((int)Strength,12,55)*.01));
        if(applied!=a){
            if(!SetLayeredWindowAttributes(target,0,a,2)||!GetLayeredWindowAttributes(target,out _,out var actual,out _)||actual!=a){
                Error="系统没有应用聊天透明度，已恢复。";Detach();return false;
            }
            applied=a;
        }
        Error=null;return true;
    }
    public void Dispose(){Detach();slot.Dispose();recovery.Dispose();guardian?.Dispose();}
}

internal sealed class DeskBackdrop : IDisposable
{
    public string Status{get;private set;}="";
    bool Problem(string at){Status=at+" error="+System.Runtime.InteropServices.Marshal.GetLastPInvokeError();return false;}
    readonly nint host;
    nint parent;
    readonly nint initialStyle,initialEx;
    bool raised;
    nint shellWorker;
    Rectangle rect;
    public DeskBackdrop(nint h){host=h;initialStyle=Get(h,STYLE);initialEx=Get(h,EX);}
    public bool Attach()
    {
        nint prog=FindWindow("Progman",null);
        if(prog==0)return Problem("桌面管理器");
        // Win11 的新版桌面把图标和桌布挂在同一个 Progman 下。
        SendMessageTimeout(prog,0x052c,0xd,1,2,1000,out _);
        nint icons=FindWindowEx(prog,0,"SHELLDLL_DefView",null);
        bool modern=(Get(prog,EX)&0x200000)!=0 && icons!=0;
        nint dest=0,after=0;
        if(modern){dest=prog;after=icons;}
        else{
            EnumWindows((h,_)=>{
                if(FindWindowEx(h,0,"SHELLDLL_DefView",null)==0)return true;
                dest=FindWindowEx(0,h,"WorkerW",null);
                return dest==0;
            },0);
        }
        if(dest==0||dest==host||(!modern&&FindWindowEx(dest,0,"SHELLDLL_DefView",null)!=0))return Problem("找不到桌布图层");
        HideWindow(host);
        if(!Style(host,STYLE,(nint)(((long)initialStyle&~POPUP)|CHILD)))return Problem("子窗口样式");
        SetParent(host,dest);
        int err=System.Runtime.InteropServices.Marshal.GetLastPInvokeError();
        if(GetParent(host)!=dest){Status="挂载桌面失败，错误码 "+err;Style(host,STYLE,initialStyle);return false;}
        parent=dest;
        raised=modern;
        shellWorker=modern?FindWindowEx(prog,0,"WorkerW",null):0;
        var area=(Screen.PrimaryScreen??Screen.AllScreens[0]).Bounds;
        Point p=area.Location;ScreenToClient(dest,ref p);rect=area;
        if(!SetWindowPos(host,after,p.X,p.Y,area.Width,area.Height,NA|SHOW|FRAME))return Problem("调整桌布图层");
        if(modern&&shellWorker!=0&&IsWindow(shellWorker))SetWindowPos(shellWorker,1,0,0,0,0,NOSIZE|NOMOVE|NA);
        Status=$"parent={GetParent(host)==dest} visible={IsWindowVisible(host)} modern={modern} worker=0x{shellWorker:X}";
        return Mounted;
    }
    // 进程存活和窗口实际挂到桌面是两件事。隐藏时仍保留原来的父窗口。
    public bool Mounted {
        get {
            if(parent==0||GetParent(host)!=parent||!IsWindowVisible(host)||Frame(host)!=rect)return false;
            if(!raised)return true;
            var icons=FindWindowEx(parent,0,"SHELLDLL_DefView",null);
            return icons!=0&&DirectlyBehind(icons,host);
        }
    }
    public bool Ready {
        get {
            if(parent==0||!IsWindow(parent)||GetParent(host)!=parent||rect!=(Screen.PrimaryScreen??Screen.AllScreens[0]).Bounds)return false;
            if(raised){
                if(shellWorker==0||!IsWindow(shellWorker))shellWorker=FindWindowEx(parent,0,"WorkerW",null);
                if(shellWorker!=0&&IsWindow(shellWorker)&&GetWindow(shellWorker,2)!=0)
                    SetWindowPos(shellWorker,1,0,0,0,0,NOSIZE|NOMOVE|NA);
            }
            return !IsWindowVisible(host)||Mounted;
        }
    }
    // 检查主屏是否被任意可见顶层窗口完全覆盖（含多屏焦点在副屏的场景）。
    public bool Covered()
    {
        var work=(Screen.PrimaryScreen??Screen.AllScreens[0]).WorkingArea;
        nint prog=FindWindow("Progman",null);
        bool covered=false;
        EnumWindows((h,_)=>{
            if(h==0||h==host||h==parent||h==prog||!IsWindowVisible(h)||IsIconic(h)||IsCloaked(h))return true;
            if(FindWindowEx(h,0,"SHELLDLL_DefView",null)!=0)return true;
            long ex=Get(h,EX);
            if((ex&LAYER)!=0&&GetLayeredWindowAttributes(h,out uint _,out byte alpha,out uint flags)&&(flags&2)!=0&&alpha<220)return true;
            var r=Frame(h);
            if(r.Left<=work.Left+1&&r.Top<=work.Top+1&&r.Right>=work.Right-1&&r.Bottom>=work.Bottom-1){
                covered=true;
                return false;
            }
            return true;
        },0);
        return covered;
    }
    public void SetVisible(bool visible){
        if(parent==0||!IsWindow(host))return;
        if(IsWindowVisible(host)==visible)return;
        if(visible)SetWindowPos(host,0,0,0,0,0,NOSIZE|NOMOVE|NOZORDER|NA|SHOW);
        else HideWindow(host);
    }
    public void Dispose()
    {
        if(parent==0||!IsWindow(host))return;
        HideWindow(host);SetParent(host,0);Style(host,STYLE,initialStyle);Style(host,EX,initialEx);parent=0;
    }
}
