using System.Text.Json;
namespace FeiyeSetup;

internal sealed class FakeSystem : IIntegration
{
    public Registration? reg;
    public bool fail;
    public Registration? Read()=>reg;
    public void Apply(Receipt receipt,Options? options,Undo journal){
        var old=reg;
        journal.Add(()=>reg=old);
        reg=options==null?null:new(receipt.Root,receipt.Version,Deployment.Hash(Path.Combine(receipt.Root,Deployment.Stamp)));
        if(fail)throw new IOException("模拟登记失败");
    }
}

internal static class Suite
{
    static void Check(bool ok,string label){
        if(!ok)throw new InvalidOperationException(label);
        Console.WriteLine("通过 "+label);
    }
    static void Denied(Action action,string label){
        try{action();}catch(Exception e) when(e is IOException or InvalidDataException){Console.WriteLine("通过 "+label+" "+e.Message);return;}
        throw new InvalidOperationException("未拒绝 "+label);
    }
    static string[] Tree(string root)=>Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories)
        .Select(p=>Path.GetRelativePath(root,p)+":"+Deployment.Hash(p)).Order().ToArray();
    [STAThread]
    static void Main(string[] args){
        var pkg=Path.GetFullPath(args[0]);
        var old=Path.GetFullPath(args[1]);
        var dir=Directory.CreateTempSubdirectory("Feiye-SetupSuite-").FullName;
        var root=Path.Combine(dir,"独立安装 1");
        var sys=new FakeSystem();
        var opt=new Options(false,false,false,false);
        string FileAt(string name)=>Path.Combine(root,name);
        void Install()=>Deployment.Run(root,pkg,opt,sys);
        void Remove()=>Deployment.Run(root,FileAt("Uninstall.exe"),null,sys);
        try{
            Denied(()=>Deployment.Clean(Path.GetPathRoot(root)!),"根目录");
            Denied(()=>Deployment.Child(root,"../其他/abc"),"越界路径");
            Directory.CreateDirectory(root);
            File.WriteAllText(FileAt("客户.old.文档"),"保留");
            Denied(Install,"陌生非空目录");
            Check(File.ReadAllText(FileAt("客户.old.文档"))=="保留","同名旧文件未动");
            File.Delete(FileAt("客户.old.文档"));
            File.WriteAllText(Path.Combine(dir,"坏包.exe"),new string('x',4096));
            Denied(()=>Deployment.Run(root,Path.Combine(dir,"坏包.exe"),opt,sys),"损坏的安装器");
            sys.fail=true;
            Denied(Install,"首次安装失败回滚");
            Check(Tree(root).Length==0&&sys.reg==null,"空目录恢复");
            sys.fail=false;
            Install();
            Check(Tree(root).Length==45&&sys.reg?.Version=="2.3.2","正式包解压和清单");
            ShellShortcut.Create(Path.Combine(dir,"入口.lnk"),FileAt("绯夜.exe"),"--agy",root,"快捷方式",FileAt("绯夜.exe"));
            Check(ShellShortcut.PointsTo(Path.Combine(dir,"入口.lnk"),FileAt("绯夜.exe")),"快捷方式回读");
            Check(Integration.IsOwnIcon($"\"{FileAt("绯夜.exe")}\",0",FileAt("绯夜.exe"))&&Integration.IsOwnIcon(FileAt("绯夜.exe"),FileAt("绯夜.exe"))&&!Integration.IsOwnIcon("\"C:\\Other\\绯夜.exe\",0",FileAt("绯夜.exe")),"旧版右键图标格式兼容");
            string stamp=FileAt(Deployment.Stamp);
            string stamp0=File.ReadAllText(stamp);
            File.AppendAllText(stamp," ");
            Denied(Remove,"清单变更时拒绝卸载");
            File.WriteAllText(stamp,stamp0);
            Remove();
            Check(!Directory.Exists(root)&&sys.reg==null,"干净卸载");
            Directory.CreateDirectory(root);
            foreach(var src in Directory.GetFiles(Path.Combine(old,"成品"),"*",SearchOption.AllDirectories)){
                var dst=FileAt(Path.GetRelativePath(Path.Combine(old,"成品"),src));
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);File.Copy(src,dst);
            }
            File.Copy(Path.Combine(old,"制作","软件","dist_setup","FeiyeSetup.exe"),FileAt("Uninstall.exe"));
            File.WriteAllText(FileAt("个人.old.txt"),"保留");
            File.WriteAllText(FileAt(@"Feiye\资料.txt"),"保留");
            sys.reg=new(root,"2.3.0",null);
            var baseline=Tree(root);
            sys.fail=true;
            Denied(Install,"旧版登记失败回滚");
            Check(Tree(root).SequenceEqual(baseline)&&sys.reg?.Version=="2.3.0","旧版逐项恢复");
            sys.fail=false;
            using(var hold=File.Open(FileAt("绯夜.exe"),FileMode.Open,FileAccess.Read,FileShare.Read))
                Denied(Install,"文件占用后回滚");
            Check(Tree(root).SequenceEqual(baseline),"占用回滚校验");
            Install();
            Check(sys.reg?.Version=="2.3.2"&&File.Exists(FileAt("个人.old.txt")),"迁移 2.3.0");
            Install();
            string html=FileAt(@"Feiye\index.html");
            File.AppendAllText(html,"个人修改");
            var changed=Tree(root);
            Denied(Install,"修改文件保护");
            Check(Tree(root).SequenceEqual(changed),"拒绝覆盖后完整");
            Remove();
            Check(Tree(root).Length==3&&File.ReadAllText(html).EndsWith("个人修改")&&File.ReadAllText(FileAt("个人.old.txt"))=="保留"&&File.ReadAllText(FileAt(@"Feiye\资料.txt"))=="保留","只卸载已确认的文件");
            Console.WriteLine("ok=True");
        }finally{
            if(Path.GetDirectoryName(dir)==Path.TrimEndingDirectorySeparator(Path.GetTempPath())&&
               Path.GetFileName(dir).StartsWith("Feiye-SetupSuite-")&&Deployment.Clean(dir)==dir)
                Directory.Delete(dir,true);
        }
    }
}

