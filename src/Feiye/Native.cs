using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Feiye;

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        internal int Left,Top,Right,Bottom;
        public Rectangle Area => Rectangle.FromLTRB(Left,Top,Right,Bottom);
    }
    internal const int STYLE=-16, EX=-20, LAYER=0x80000, TRANSPARENT=0x20, NOACTIVATE=0x08000000, TOOL=0x80, DWMWA_CLOAKED=14;
    internal const uint NOSIZE=1,NOMOVE=2,NOZORDER=4,NA=0x10,SHOW=0x40,HIDE=0x80,FRAME=0x20;
    internal const uint EVENT_SYSTEM_FOREGROUND=0x0003, EVENT_OBJECT_LOCATIONCHANGE=0x800B, WINEVENT_SKIPOWNPROCESS=0x0002;
    internal const long CHILD=0x40000000,POPUP=0x80000000;
    internal delegate bool WindowProc(nint h,nint arg);
    internal delegate void WinEventProc(nint hook,uint eventType,nint hwnd,int idObject,int idChild,uint eventThread,uint eventTime);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool IsWindow(nint h);
    [DllImport("user32.dll")] internal static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint h,out uint pid);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool GetWindowRect(nint h,out RECT rect);
    [DllImport("user32.dll")] internal static extern bool GetClientRect(nint h,out RECT rect);
    [DllImport("user32.dll")] internal static extern bool ClientToScreen(nint h,ref Point pt);
    [DllImport("user32.dll")] internal static extern bool ScreenToClient(nint h,ref Point pt);
    [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(nint h,int attr,out RECT rect,int len);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] internal static extern int DwmGetWindowInt(nint h,int attr,out int val,int len);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW",SetLastError=true)] internal static extern nint Get(nint h,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW",SetLastError=true)] internal static extern nint Put(nint h,int index,nint val);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool SetLayeredWindowAttributes(nint h,uint color,byte alpha,uint flags);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool GetLayeredWindowAttributes(nint h,out uint color,out byte alpha,out uint flags);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool SetWindowPos(nint h,nint after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(nint h,int cmd);
    [DllImport("user32.dll")] internal static extern nint GetWindow(nint h,uint what);
    [DllImport("user32.dll")] internal static extern nint SetWinEventHook(uint min,uint max,nint mod,WinEventProc proc,uint pid,uint tid,uint flags);
    [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetWindowText(nint h,StringBuilder text,int len);
    internal static bool IsCloaked(nint h)=>DwmGetWindowInt(h,DWMWA_CLOAKED,out int cloaked,4)==0&&cloaked!=0;
    internal static bool DirectlyBehind(nint h,nint back)
    {
        for(int i=0;i<80;i++){
            h=GetWindow(h,2);
            if(h==0)return false;
            if(h==back)return true;
            if(IsWindowVisible(h)&&!IsIconic(h)&&!IsCloaked(h)&&Frame(h).IntersectsWith(Frame(back)))return false;
        }
        return false;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(nint h,StringBuilder text,int len);
    public static string Queue(nint h,nint host){
        var lines=new List<string>();
        for(int i=0;h!=0&&i<9;i++,h=GetWindow(h,2)){
            var cls=new StringBuilder(127); GetClassName(h,cls,127);
            lines.Add($"{cls} own={h==host} vis={IsWindowVisible(h)} bounds={Frame(h)} EX={Get(h,EX):x}");
            if(h==host)break;
        }
        return string.Join(" / ",lines);
    }
    [DllImport("user32.dll")] internal static extern nint GetParent(nint h);
    [DllImport("user32.dll",SetLastError=true)] internal static extern nint SetParent(nint child,nint parent);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern nint FindWindow(string cls,string? caption);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern nint FindWindowEx(nint parent,nint after,string cls,string? caption);
    [DllImport("user32.dll")] internal static extern bool EnumWindows(WindowProc proc,nint arg);
    [DllImport("user32.dll",SetLastError=true)] internal static extern nint SendMessageTimeout(nint h,uint m,nint w,nint l,uint flags,uint ms,out nint res);
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(nint h);
    internal static uint Pid(nint h){GetWindowThreadProcessId(h,out var p);return p;}
    internal static Rectangle Frame(nint h){
        if(DwmGetWindowAttribute(h,9,out var r,16)!=0)GetWindowRect(h,out r);
        return r.Area;
    }
    internal static bool Chat(nint h,bool requireVisible=true,bool allowCodex=false)=>Chat(h,allowCodex,out _,requireVisible);
    internal static bool Chat(nint h,bool allowCodex,out string? denyReason,bool requireVisible=true)
    {
        denyReason=null;
        if(h==0 || !IsWindow(h) || (requireVisible && (IsIconic(h)||!IsWindowVisible(h))))return false;
        string name;
        Process p;
        try {
            p=Process.GetProcessById((int)Pid(h));
            name=p.ProcessName.ToLowerInvariant();
        } catch {return false;}
        using(p){
            if(name!="chatgpt"&&(!allowCodex||name!="codex"))return false;
            if(!allowCodex){
                var titleBuf=new StringBuilder(128);
                GetWindowText(h,titleBuf,128);
                string title=titleBuf.ToString().Trim();
                if(title.Equals("Codex",StringComparison.OrdinalIgnoreCase)||
                   title.StartsWith("Codex -",StringComparison.OrdinalIgnoreCase)||
                   title.StartsWith("Codex —",StringComparison.OrdinalIgnoreCase))return false;
            }
            try {
                var file=p.MainModule?.FileName;
                if(file==null)return false;
                string? folder=Path.GetDirectoryName(file);
                return folder!=null&& (Path.GetFileName(folder).Equals("ChatGPT",StringComparison.OrdinalIgnoreCase) ||
                    folder.Contains(@"\WindowsApps\OpenAI.",StringComparison.OrdinalIgnoreCase) ||
                    (File.Exists(Path.Combine(folder,"resources","webview.asar")) && File.Exists(Path.Combine(folder,"resources","app.asar"))));
            } catch(Win32Exception ex) when(ex.NativeErrorCode==5) {
                denyReason="检测到客户端以管理员权限运行，请保持两边同为普通权限。";
                return false;
            } catch {return false;}
        }
    }
    internal static bool Style(nint h,int ix,nint value)
    {
        Marshal.SetLastPInvokeError(0);
        return Put(h,ix,value)!=0||Marshal.GetLastPInvokeError()==0;
    }
    internal static void HideWindow(nint h)=>SetWindowPos(h,0,0,0,0,0,HIDE|NA|NOSIZE|NOMOVE|NOZORDER);
}
