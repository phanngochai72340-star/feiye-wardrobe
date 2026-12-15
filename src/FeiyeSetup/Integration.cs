using Microsoft.Win32;
using System.Text.Json;

namespace FeiyeSetup;

internal sealed class Integration: IIntegration
{
    const string Unkey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Feiye";
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Auto="FeiyeWallpaper";
    const string Dirs=@"Software\Classes\Directory\";
    public Registration? Read(){
        using var k=Registry.CurrentUser.OpenSubKey(Unkey);
        if(k==null)return null;
        return new((string?)k.GetValue("InstallLocation")??throw new IOException("安装登记不完整。"),
            (string?)k.GetValue("DisplayVersion")??"",(string?)k.GetValue("ReceiptHash"));
    }
    static void Set(string key,string name,object? value,Undo undo){
        using var before=Registry.CurrentUser.OpenSubKey(key);
        var prior=before?.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
        var kind=prior!=null?before!.GetValueKind(name):RegistryValueKind.None;
        if(Equals(prior,value))return;
        bool fresh=before==null;
        using var k=Registry.CurrentUser.CreateSubKey(key);
        undo.Add(()=>{
            using(var b=Registry.CurrentUser.CreateSubKey(key)){
                if(prior==null)b.DeleteValue(name,false);else b.SetValue(name,prior,kind);
            }
            if(fresh)TryEmpty(key);
        });
        if(value==null)k.DeleteValue(name,false);else k.SetValue(name,value);
    }
    static void TryEmpty(string path){
        try{
            using(var k=Registry.CurrentUser.OpenSubKey(path)){
                if(k==null||k.ValueCount>0||k.SubKeyCount>0)return;
            }
            Registry.CurrentUser.DeleteSubKey(path,false);
        }catch{}
    }
    internal static bool IsOwnIcon(object? value,string exe)=>
        value is string s&&(s.Equals(exe,StringComparison.OrdinalIgnoreCase)||s.Equals($"\"{exe}\",0",StringComparison.OrdinalIgnoreCase));
    public void Apply(Receipt receipt,Options? options,Undo undo){
        bool removing=options==null;
        var root=receipt.Root;
        var exe=Path.Combine(root,Deployment.MainExe);
        var icon=$"\"{exe}\",0";
        var un=Path.Combine(root,Deployment.Uninstaller);
        var prior=Read();
        using var registered=Registry.CurrentUser.OpenSubKey(Unkey);
        var saved=JsonSerializer.Deserialize<Dictionary<string,string>>((string?)registered?.GetValue("Links")??"{}")!;
        var links=new Dictionary<string,string>();
        string group=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"绯夜");
        string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        void Link(string folder,string label,string target,string args,bool create){
            string path=Deployment.Clean(Path.Combine(folder,label+".lnk"));
            var previous=File.Exists(path)?File.ReadAllBytes(path):null;
            if(previous!=null){
                bool own=saved.TryGetValue(path,out var sig)?Deployment.Hash(path)==sig:
                    prior?.Version=="2.3.0"&&ShellShortcut.PointsTo(path,target);
                if(!own){
                    if(create)throw new IOException("个人快捷方式已存在，未覆盖 "+label);
                    return;
                }
            }
            if(!create&&previous==null)return;
            undo.Add(()=>{if(previous!=null)File.WriteAllBytes(path,previous);else File.Delete(path);});
            if(!create)File.Delete(path);
            else{
                ShellShortcut.Create(path,target,args,args.StartsWith("--")&&target==exe?Environment.GetFolderPath(Environment.SpecialFolder.UserProfile):root,label,exe);
                links[path]=Deployment.Hash(path);
            }
        }
        Link(desktop,"绯夜 · 动态衣橱",exe,"",options?.Desktop==true);
        Link(group,"绯夜 · 动态衣橱",exe,"",options?.Menu==true);
        Link(group,"卸载绯夜",un,"--uninstall",options?.Menu==true);
        var modes=new[]{("01_agy","Antigravity CLI","--agy"),("02_codex","Codex CLI","--codex"),("03_claude","Claude Code","--claude")};
        foreach(var (_,name,flag) in modes)Link(group,"绯夜 · "+name,exe,flag,options?.Menu==true);
        using var run=Registry.CurrentUser.OpenSubKey(Run);
        string auto="\""+exe+"\" --wall";
        if(run?.GetValue(Auto) is string old&&!old.Equals(auto,StringComparison.OrdinalIgnoreCase)){
            if(options?.Auto==true)throw new IOException("启动项已被其他实例使用。");
        }else Set(Run,Auto,options?.Auto==true?auto:null,undo);
        List<string> prune=[];
        foreach(bool bg in new[]{false,true}){
            var verb=Dirs+(bg?@"Background\":"")+@"shell\Feiye";
            var commands=Dirs+@"ContextMenus\Feiye"+(bg?"Bg":"");
            var reference=@"Directory\ContextMenus\Feiye"+(bg?"Bg":"");
            bool enabled=options?.Context==true;
            using var oldVerb=Registry.CurrentUser.OpenSubKey(verb);
            if(oldVerb!=null&&!IsOwnIcon(oldVerb.GetValue("Icon"),exe)){
                if(enabled)throw new IOException("目录菜单已被其他实例使用。");
                continue;
            }
            void Menu(string key,string name,string text){
                using var current=Registry.CurrentUser.OpenSubKey(key);
                if(current?.GetValue(name) is object v&&!Equals(v,text)&&!(name=="Icon"&&IsOwnIcon(v,exe))){
                    if(enabled)throw new IOException("检测到自定义菜单，取消覆盖。");
                    return;
                }
                Set(key,name,enabled?text:null,undo);
                prune.Add(key);
            }
            Menu(verb,"MUIVerb","在绯夜终端中打开");
            Menu(verb,"Icon",icon);
            Menu(verb,"ExtendedSubCommandsKey",reference);
            foreach(var (id,name,flag) in modes){
                string item=commands+@"\shell\"+id;
                Menu(item,"MUIVerb",name);Menu(item,"Icon",icon);
                Menu(item+@"\command","",$"\"{exe}\" {flag} \"%V \"");
            }
            prune.Add(commands+@"\shell");prune.Add(commands);
        }
        var values=new Dictionary<string,object>{
            ["DisplayName"]="绯夜 · 桌面动态衣橱",["DisplayVersion"]=receipt.Version,["Publisher"]="绯夜",
            ["DisplayIcon"]=$"\"{exe}\",0",["InstallLocation"]=root,["UninstallString"]=$"\"{un}\" --uninstall",
            ["NoModify"]=1,["NoRepair"]=1,["EstimatedSize"]=(int)(receipt.Files.Sum(f=>f.Bytes)/1024),
            ["InstanceId"]=receipt.Id.ToString(),["Links"]=JsonSerializer.Serialize(links),
            ["ReceiptHash"]=removing?"":Deployment.Hash(Path.Combine(root,Deployment.Stamp))};
        foreach(var kv in values)Set(Unkey,kv.Key,removing?null:kv.Value,undo);
        if(removing)prune.Add(Unkey);
        foreach(var key in prune.OrderByDescending(x=>x.Length))TryEmpty(key);
        if(options?.Menu!=true)try{Directory.Delete(group,false);}catch{}
        InstallerCore.Notify();
    }
}
