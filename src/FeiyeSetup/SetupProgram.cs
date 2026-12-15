using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;

namespace FeiyeSetup;

internal static class ShellShortcut
{
    [ComImport,Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink{}

    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile,int cchMaxPath,nint pfd,int fFlags);
        void GetIDList(out nint ppidl);
        void SetIDList(nint pidl);
        void GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName,int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir,int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs,int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath,int cchIconPath,out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath,int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel,int dwReserved);
        void Resolve(nint hwnd,int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    public static bool PointsTo(string file,string expected){
        var link=(IShellLinkW)new ShellLink();
        ((IPersistFile)link).Load(file,0);
        StringBuilder path=new(32768);
        link.GetPath(path,path.Capacity,0,0);
        return expected.Equals(path.ToString(),StringComparison.OrdinalIgnoreCase);
    }
    public static void Create(string lnkPath,string targetExe,string arguments,string workDir,string description,string iconPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lnkPath)!);
        var link=(IShellLinkW)new ShellLink();
        link.SetPath(targetExe);
        if(!string.IsNullOrEmpty(arguments))link.SetArguments(arguments);
        link.SetWorkingDirectory(workDir);
        link.SetDescription(description);
        link.SetIconLocation(iconPath,0);
        ((IPersistFile)link).Save(lnkPath,false);
    }
}

internal sealed class SubStream(Stream inner,long offset,long length) : Stream
{
    long pos;
    public override bool CanRead=>true;
    public override bool CanSeek=>true;
    public override bool CanWrite=>false;
    public override long Length=>length;
    public override long Position{get=>pos;set=>Seek(value,SeekOrigin.Begin);}
    public override void Flush(){}
    public override int Read(byte[] buffer,int off,int count){
        long rem=length-pos;
        if(rem<=0)return 0;
        if(count>rem)count=(int)rem;
        inner.Position=offset+pos;
        int n=inner.Read(buffer,off,count);
        pos+=n;return n;
    }
    public override long Seek(long delta,SeekOrigin origin){
        long next=origin switch{SeekOrigin.Begin=>delta,SeekOrigin.Current=>pos+delta,SeekOrigin.End=>length+delta,_=>pos};
        pos=Math.Clamp(next,0,length);
        return pos;
    }
    public override void SetLength(long value)=>throw new NotSupportedException();
    public override void Write(byte[] buffer,int off,int count)=>throw new NotSupportedException();
}

internal static class InstallerCore
{
    public const string AppVersion="2.3.2";
    public static readonly byte[] Magic="FEIYESET"u8.ToArray();
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint h);
    [DllImport("shell32.dll")] static extern void SHChangeNotify(int wEventId,uint uFlags,nint dwItem1,nint dwItem2);

    public static Icon BrandIcon()
    {
        using Bitmap bmp=new(64,64);
        using var g=Graphics.FromImage(bmp);g.SmoothingMode=SmoothingMode.AntiAlias;
        using var bg=new SolidBrush(Color.FromArgb(34,23,40));g.FillEllipse(bg,0,0,64,64);
        using var pen=new Pen(Color.FromArgb(251,194,209),2.5f);
        g.TranslateTransform(32,32);
        for(int i=0;i<6;i++){g.DrawBezier(pen,0,0,-16,-18,0,-26,0,-26);g.DrawBezier(pen,0,0,16,-18,0,-26,0,-26);g.RotateTransform(60);}
        g.FillEllipse(Brushes.MistyRose,-4,-4,8,8);
        var h=bmp.GetHicon();using var copy=Icon.FromHandle(h);var icon=(Icon)copy.Clone();DestroyIcon(h);return icon;
    }

    public static string DefaultInstallDir()=>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Feiye");

    public static void Notify()=>SHChangeNotify(0x08000000,0,0,0);
    public static string? FindInstalledDir()=>new Integration().Read()?.Path;
    public static string Remove(string root,string helper){
        return Deployment.Run(root,helper,null,new Integration());
    }
}

internal sealed class SetupForm : Form
{
    readonly bool uninstallMode;
    readonly TextBox pathBox=new();
    readonly CheckBox cbDesktop=new(){Text="创建桌面快捷方式",Checked=true,AutoSize=true};
    readonly CheckBox cbStartMenu=new(){Text="创建开始菜单快捷方式组（衣橱 + Antigravity / Codex / Claude）",Checked=true,AutoSize=true};
    readonly CheckBox cbContext=new(){Text="添加文件夹右键菜单「在绯夜终端中打开」",Checked=true,AutoSize=true};
    readonly CheckBox cbAutoWall=new(){Text="登录 Windows 时自动启动系统桌面动态壁纸",Checked=false,AutoSize=true};
    readonly CheckBox cbLaunch=new(){Text="安装完成后立即启动绯夜动态衣橱",Checked=true,AutoSize=true};
    readonly Label cbPurge=new(){Text="保留个人偏好、音乐、用户新增或修改的运行文件。",AutoSize=true};
    readonly Label statusLabel=new(){AutoSize=true,Text="准备就绪 · 普通用户权限即可安装，无需系统提权"};
    readonly ProgressBar bar=new(){Minimum=0,Maximum=100,Value=0,Style=ProgressBarStyle.Continuous,Height=8};
    readonly Button actionBtn=new(){Height=40,Width=156,FlatStyle=FlatStyle.Flat};
    readonly Icon appIcon=InstallerCore.BrandIcon();

    public SetupForm(bool isUninstall)
    {
        uninstallMode=isUninstall;
        var accent=Color.FromArgb(237,187,213);
        var bg=Color.FromArgb(17,15,28);
        var card=Color.FromArgb(28,25,42);
        var ink=Color.FromArgb(245,240,246);
        var muted=Color.FromArgb(196,187,206);

        Text=uninstallMode?"卸载 绯夜 · 桌面动态衣橱":$"绯夜 {InstallerCore.AppVersion} · 安装向导";
        Icon=appIcon;
        BackColor=bg;ForeColor=ink;
        Font=new Font("Microsoft YaHei UI",9.5f);
        FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;
        ClientSize=new Size(590,uninstallMode?300:465);

        var header=new Panel{Dock=DockStyle.Top,Height=88,BackColor=Color.FromArgb(23,20,36),Padding=new Padding(26,18,26,12)};
        var pic=new PictureBox{Image=appIcon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,Bounds=new Rectangle(26,20,46,46)};
        var title=new Label{
            Text=uninstallMode?"卸载 绯夜 · 桌面动态衣橱":$"绯夜 · 桌面动态衣橱  v{InstallerCore.AppVersion}",
            Font=new Font("Microsoft YaHei UI",14f,FontStyle.Bold),
            ForeColor=accent,AutoSize=true,Location=new Point(86,19)
        };
        var sub=new Label{
            Text=uninstallMode?"请先保存工作并退出本安装的所有窗口与托盘背景。":"ChatGPT 桌面 · Windows 主屏 · Antigravity / Codex / Claude 终端 · 氛围音乐",
            ForeColor=muted,AutoSize=true,Location=new Point(88,50)
        };
        header.Controls.AddRange([pic,title,sub]);
        Controls.Add(header);

        if(uninstallMode){
            string? loc=InstallerCore.FindInstalledDir();
            var info=new Label{
                Text="目标安装位置："+(loc??"未找到已登记目录（仅清理快捷方式与注册表项）"),
                ForeColor=ink,AutoSize=false,Size=new Size(540,38),AutoEllipsis=true,Location=new Point(28,106)
            };
            cbPurge.Location=new Point(28,150);
            cbPurge.ForeColor=muted;
            Controls.AddRange([info,cbPurge]);
            statusLabel.Text="点击「立即卸载」完成清理。";
        }else{
            var dirTitle=new Label{Text="安装目录",ForeColor=accent,Font=new Font(Font,FontStyle.Bold),AutoSize=true,Location=new Point(28,104)};
            pathBox.Text=InstallerCore.FindInstalledDir()??InstallerCore.DefaultInstallDir();
            pathBox.BackColor=card;pathBox.ForeColor=ink;pathBox.BorderStyle=BorderStyle.FixedSingle;
            pathBox.Bounds=new Rectangle(28,129,442,29);
            var browseBtn=new Button{
                Text="浏览…",Bounds=new Rectangle(478,127,84,31),
                FlatStyle=FlatStyle.Flat,BackColor=card,ForeColor=ink
            };
            browseBtn.FlatAppearance.BorderColor=Color.FromArgb(72,65,92);
            browseBtn.Click+=(_,_)=>{
                using var fb=new FolderBrowserDialog{Description="选择绯夜安装文件夹",UseDescriptionForTitle=true,SelectedPath=pathBox.Text};
                if(fb.ShowDialog(this)==DialogResult.OK)pathBox.Text=Path.GetFileName(fb.SelectedPath).Equals("Feiye",StringComparison.OrdinalIgnoreCase)?fb.SelectedPath:Path.Combine(fb.SelectedPath,"Feiye");
            };

            var optTitle=new Label{Text="安装与快捷启动选项",ForeColor=accent,Font=new Font(Font,FontStyle.Bold),AutoSize=true,Location=new Point(28,174)};
            int y=202;
            foreach(var cb in new[]{cbDesktop,cbStartMenu,cbContext,cbAutoWall,cbLaunch}){
                cb.Location=new Point(30,y);cb.ForeColor=ink;y+=31;
            }
            Controls.AddRange([dirTitle,pathBox,browseBtn,optTitle,cbDesktop,cbStartMenu,cbContext,cbAutoWall,cbLaunch]);
        }

        int footY=ClientSize.Height-86;
        bar.Bounds=new Rectangle(28,footY,ClientSize.Width-56,8);
        statusLabel.Location=new Point(28,footY+24);
        statusLabel.ForeColor=muted;

        actionBtn.Text=uninstallMode?"立即卸载":"立即安装";
        actionBtn.BackColor=accent;
        actionBtn.ForeColor=Color.FromArgb(26,18,32);
        actionBtn.Font=new Font("Microsoft YaHei UI",10f,FontStyle.Bold);
        actionBtn.FlatAppearance.BorderSize=0;
        actionBtn.Location=new Point(ClientSize.Width-28-actionBtn.Width,footY+16);
        actionBtn.Click+=async(_,_)=>await ExecuteAction();

        Controls.AddRange([bar,statusLabel,actionBtn]);
    }

    bool busy;
    protected override void OnFormClosing(FormClosingEventArgs e){
        if(busy)e.Cancel=true;
        base.OnFormClosing(e);
    }
    async Task ExecuteAction()
    {
        actionBtn.Enabled=false;
        busy=true;
        try{
            if(uninstallMode){
                string dir=InstallerCore.FindInstalledDir()??throw new IOException("没有登记的安装实例。");
                string self=Environment.ProcessPath!;
                if(!Path.GetFullPath(self).Equals(Deployment.Child(Deployment.Clean(dir),Deployment.Uninstaller),StringComparison.OrdinalIgnoreCase))
                    throw new IOException("请从已登记的安装目录打开卸载程序。");
                Deployment.Idle(dir);
                string temp=Directory.CreateTempSubdirectory("Feiye-Remove-").FullName;
                string helper=Path.Combine(temp,"FeiyeRemove.exe");
                File.Copy(self,helper,false);
                var psi=new ProcessStartInfo(helper){UseShellExecute=false,WorkingDirectory=temp,ArgumentList={"--finish-remove",Environment.ProcessId.ToString(),dir}};
                using var worker=Process.Start(psi)??throw new IOException("未能启动卸载助手。");
                busy=false;Close();return;
            }
            string targetDir=Deployment.Clean(pathBox.Text.Trim());
            var options=new Options(cbDesktop.Checked,cbStartMenu.Checked,cbContext.Checked,cbAutoWall.Checked);
            bool openNow=cbLaunch.Checked;
            statusLabel.Text="正在验证目标与发布文件…";
            bar.Value=5;
            var msg=await Task.Run(()=>Deployment.Run(targetDir,Environment.ProcessPath!,options,new Integration(),
                (pct,text)=>BeginInvoke(()=>{bar.Value=Math.Clamp(pct,5,96);statusLabel.Text=text;})));
            busy=false;
            bar.Value=100;
            statusLabel.Text=msg;
            string mainExe=Path.Combine(targetDir,Deployment.MainExe);
            if(msg!="安装完成。"||!openNow)MessageBox.Show(this,msg+"\r\n"+targetDir,"绯夜");
            if(openNow)Process.Start(new ProcessStartInfo(mainExe){UseShellExecute=false,WorkingDirectory=targetDir});
            Close();
        }catch(Exception ex){
            busy=false;actionBtn.Enabled=true;
            statusLabel.Text="操作未完成，原始会话未关闭。";
            MessageBox.Show(this,ex.Message,"绯夜安装程序",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing)appIcon.Dispose();
        base.Dispose(disposing);
    }
}

internal static class SetupProgram
{
    [STAThread]
    static int Main(string[] args)
    {
        try{
            string self=Environment.ProcessPath!;
            ApplicationConfiguration.Initialize();
            if(args.Length==3&&args[0]=="--finish-remove"&&int.TryParse(args[1],out var parent)){
                if(Path.GetFileName(self)!="FeiyeRemove.exe")return 4;
                try{using var p=Process.GetProcessById(parent);if(!p.WaitForExit(15000))throw new IOException("卸载向导仍在运行。");}catch(ArgumentException){}
                string msg=InstallerCore.Remove(args[2],self);
                MessageBox.Show(msg,"绯夜");
                return 0;
            }
            bool uninstall=Path.GetFileName(self).Equals(Deployment.Uninstaller,StringComparison.OrdinalIgnoreCase);
            if(args.Length>0&&args[0]=="--silent"&&!uninstall){
                string target=args.Length==3&&args[1]=="--dir"?args[2]:args.Length==1?
                    InstallerCore.FindInstalledDir()??InstallerCore.DefaultInstallDir():throw new IOException("参数无效。");
                Deployment.Run(target,self,new(true,true,true,false),new Integration());
                return 0;
            }
            if(args.Length!=0&&!(uninstall&&args.Length==1&&args[0]=="--uninstall"))return 4;
            using var form=new SetupForm(uninstall);
            Application.Run(form);
            return 0;
        }catch(Exception e){
            if(args.Contains("--silent"))return 2;
            MessageBox.Show(e.Message,"绯夜安装程序",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return 1;
        }
    }
}
