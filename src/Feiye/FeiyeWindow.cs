using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Diagnostics;
using System.Text.Json;
using System.Runtime.InteropServices;
using Timer = System.Windows.Forms.Timer;

namespace Feiye;
internal sealed partial class FeiyeWindow : Form
{
    readonly string mode,cwd;
    readonly string? report;
    WebView2 browser=NewBrowser();
    static WebView2 NewBrowser()=>new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Color.FromArgb(17,15,28),AllowExternalDrop=false};
    readonly Timer follow=new();
    readonly Timer watch=new(){Interval=35000};
    readonly Stopwatch startup=Stopwatch.StartNew();
    readonly bool background,cli,testing;
    readonly Icon icon=Program.Flower();
    readonly AudioArbiter audioArbiter;
    readonly string? testMusicDir,testMusicCfg;
    ChatBackdrop? chat; DeskBackdrop? desk; Terminal? term; NotifyIcon? tray;
    EventWaitHandle? stop,apply,strengthChanged,wardrobeChanged,musicChanged,workspaceChanged;
    const string MountedEvent=@"Local\Feiye.WallMounted";
    const string AttachedEvent=@"Local\Feiye.ChatAttached.232",HiddenEvent=@"Local\Feiye.ChatHidden.232";
    EventWaitHandle? mounted,attached,hidden;
    bool failedMedia;
    long lastWorkspace,lastWardrobe;
    Native.WinEventProc? winEventDelegate;
    nint hookForeground,hookLocation;
    Settings settings=new();
    readonly string page;
    bool closing,done,ready,ptyStarted,shown,intentionalClose;
    bool enabled=true;
    string? error;
    int misses;
    string lastMusicSignature="";
    public int Result{get;private set;}
    public bool ExplorerLost{get;private set;}
    public FeiyeWindow(string m,string work,string? reportPath)
    {
        mode=m;cwd=work;report=reportPath;
        testing=mode.StartsWith("check-");
        background=mode=="chat"||mode=="wall";
        cli=mode is "agy" or "codex" or "claude" or "check-tty" or "check-agy" or "check-codex" or "check-claude" or "check-drop-agy" or "check-drop-codex" or "check-drop-claude";
        string displayMode=mode switch{
            "check-agy" or "check-drop-agy"=>"agy",
            "check-claude" or "check-drop-claude"=>"claude",
            "check-tty" or "check-codex" or "check-drop-codex"=>"codex",
            "check-wall"=>"wall",
            "check-layer"=>"chat",
            _=>testing?"preview":mode
        };
        browser.AllowExternalDrop=!background;
        string? testMutex=mode=="check-music"?@"Local\Feiye.AudioMaster.Test."+Environment.ProcessId:null;
        string channel=Program.TestMode?@"Local\Feiye.Test.Clock."+Environment.ProcessId:@"Local\Feiye.Clock.232";
#if FEIYE_TEST
        if(Suite.Group!=null){
            channel=@"Local\Feiye.Group."+Suite.Group;
            testMutex=channel+".Master";
        }
#endif
        clock=new(channel);
        audioArbiter=new AudioArbiter(!testing||mode=="check-music",testMutex);
        if(mode=="check-music"){
            testMusicDir=Directory.CreateTempSubdirectory("FeiyeMusicTest-").FullName;
            Directory.CreateDirectory(testMusicDir);
            testMusicCfg=Path.Combine(testMusicDir,"music.json");
        }
        page="https://feiye.invalid/"+(cli?"site/terminal.html":"index.html")+"?mode="+displayMode+(testing?"&test=1":"");
        Text=mode switch{
            "chat"=>"绯夜 · ChatGPT 背景",
            "wall"=>"绯夜 · 系统桌面",
            "agy"=>"绯夜 · Antigravity CLI",
            "codex"=>"绯夜 · Codex CLI",
            "claude"=>"绯夜 · Claude Code",
            _=>"绯夜 · 动态衣橱"
        };
        Icon=icon;BackColor=Color.FromArgb(17,15,28);AutoScaleMode=AutoScaleMode.Dpi;
        Controls.Add(browser);
        if(background||testing){
            ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            Bounds=new Rectangle(-12000,-12000,1440,900);
        }else{
            var bounds=(Screen.PrimaryScreen??Screen.AllScreens[0]).WorkingArea;
            StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(Math.Min((int)(bounds.Width*.84),cli?1740:1536),Math.Min((int)(bounds.Height*.84),cli?1100:960));
            MinimumSize=new Size(650,480);
        }
        if(background){
            stop=new(false,EventResetMode.AutoReset,Program.EndEvent(mode));
            apply=new(false,EventResetMode.AutoReset,Program.ApplyEvent(mode));
            if(mode=="chat"){
                strengthChanged=new(false,EventResetMode.AutoReset,Program.StrengthEvent);
                attached=new(false,EventResetMode.ManualReset,AttachedEvent);
                hidden=new(false,EventResetMode.ManualReset,HiddenEvent);
            }
            if(mode=="wall")mounted=new(false,EventResetMode.ManualReset,MountedEvent);
        }else if(mode=="preview"&&!testing){
            wardrobeChanged=new(false,EventResetMode.AutoReset,Program.WardrobeEvent);
            workspaceChanged=new(false,EventResetMode.AutoReset,WorkspaceStore.ChangedEvent);
        }
        if(!testing){
            musicChanged=new(false,EventResetMode.AutoReset,MusicStore.ChangedEvent);
        }
        if(mode=="check-motion")watch.Interval=165000;
        if(testing)watch.Tick+=(_,_)=>Fail("运行测试超时。");
        Shown+=async(_,_)=>{if(!shown){shown=true;await Open();}};
        Resize+=(_,_)=>{if(ready&&!background)Send(new{kind="visible",value=!asleep&&WindowState!=FormWindowState.Minimized});};
        SystemEventsHook(true);
    }
    protected override bool ShowWithoutActivation=>background||testing;
    protected override CreateParams CreateParams{
        get{
            var cp=base.CreateParams;
            if(background||testing)cp.ExStyle|=Native.NOACTIVATE|Native.TOOL;
            return cp;
        }
    }
    void InstallChatHooks()
    {
        if(mode!="chat"||winEventDelegate!=null)return;
        winEventDelegate=OnWinEvent;
        hookForeground=Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND,Native.EVENT_SYSTEM_FOREGROUND,0,winEventDelegate,0,0,Native.WINEVENT_SKIPOWNPROCESS);
        hookLocation=Native.SetWinEventHook(Native.EVENT_OBJECT_LOCATIONCHANGE,Native.EVENT_OBJECT_LOCATIONCHANGE,0,winEventDelegate,0,0,Native.WINEVENT_SKIPOWNPROCESS);
    }
    void UninstallChatHooks()
    {
        if(hookForeground!=0){Native.UnhookWinEvent(hookForeground);hookForeground=0;}
        if(hookLocation!=0){Native.UnhookWinEvent(hookLocation);hookLocation=0;}
        winEventDelegate=null;
    }
    void OnWinEvent(nint hook,uint eventType,nint hwnd,int idObject,int idChild,uint eventThread,uint eventTime)
    {
        if(closing||!ready||chat==null||idObject!=0||idChild!=0)return;
        if(eventType==Native.EVENT_SYSTEM_FOREGROUND||(chat.Attached&&hwnd==chat.Target))Follow();
    }
    void SystemEventsHook(bool install)
    {
        if(testing)return;
        if(install){
            Microsoft.Win32.SystemEvents.SessionSwitch+=OnSwitch;
            Microsoft.Win32.SystemEvents.SessionEnding+=OnEnd;
            Microsoft.Win32.SystemEvents.PowerModeChanged+=OnPower;
        }else{
            Microsoft.Win32.SystemEvents.SessionSwitch-=OnSwitch;
            Microsoft.Win32.SystemEvents.SessionEnding-=OnEnd;
            Microsoft.Win32.SystemEvents.PowerModeChanged-=OnPower;
        }
    }
    readonly SessionState session=new();
    readonly MusicClock clock;
    bool asleep=>session.Blocked;
    bool importing;

    void OnSwitch(object s,Microsoft.Win32.SessionSwitchEventArgs e){
        if(e.Reason==Microsoft.Win32.SessionSwitchReason.SessionLock)SetSleep(true,true);
        if(e.Reason==Microsoft.Win32.SessionSwitchReason.SessionUnlock)SetSleep(false,true);
    }
    void OnEnd(object s,Microsoft.Win32.SessionEndingEventArgs e){intentionalClose=true;Safe(()=>Close());}
    void OnPower(object s,Microsoft.Win32.PowerModeChangedEventArgs e){
        if(e.Mode==Microsoft.Win32.PowerModes.Suspend)SetSleep(true);if(e.Mode==Microsoft.Win32.PowerModes.Resume)SetSleep(false);
    }
    void SetSleep(bool value,bool isLock=false)=>Safe(()=>{
        if(isLock)session.Locked=value;else session.Suspended=value;
        if(asleep){
            chat?.Detach();attached?.Reset();
            SetMedia(false);
            audioArbiter.Release();
        }else if(!background)SetMedia(WindowState!=FormWindowState.Minimized);
        SyncMusic(true);
    });
    void Safe(Action fn){if(closing||IsDisposed||!IsHandleCreated)return;try{BeginInvoke(fn);}catch(InvalidOperationException){}}
    void Send(object m){if(closing||browser.IsDisposed||browser.CoreWebView2==null)return;try{browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(m));}catch(InvalidOperationException){}}
    readonly Queue<string> history=new();
    int buffered, recoveryTries;
    bool recovering;
    void Relay(string text){
        if(!testing){
            history.Enqueue(text);buffered+=text.Length;
            while(buffered>131072&&history.TryDequeue(out var oldest))buffered-=oldest.Length;
        }
        if(!recovering)Send(new{kind="data",text});
    }
    void RecoverTerminal(bool rebuild){
        if(closing||term==null)return;
        if(++recoveryTries>3){
            Text="绯夜 · 会话仍在运行，按 F5 重建视图";
            return;
        }
        recovering=true;
        if(!rebuild){
            try{browser.CoreWebView2.Reload();return;}catch{}
        }
        var old=browser;
        browser=NewBrowser();browser.AllowExternalDrop=true;
        Controls.Remove(old);old.Dispose();Controls.Add(browser);
        _=Open();
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keys){
        if(recovering&&keys==Keys.F5){recoveryTries=0;RecoverTerminal(true);return true;}
        return base.ProcessCmdKey(ref msg,keys);
    }
    async Task Open()
    {
        try{
            if(testing)watch.Start();
            // 背景壁纸窗口永远没有用户手势，必须放开有声自动播放；选项变化后改用新用户数据目录，避免与仍在运行的旧版窗口冲突。
            var opt=new CoreWebView2EnvironmentOptions("--disable-features=CalculateNativeWinOcclusion --autoplay-policy=no-user-gesture-required");
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Program.Cache,testing?"TestPlayer23":"WebPlayer"),opt);
            await browser.EnsureCoreWebView2Async(env);
            var c=browser.CoreWebView2;
            c.SetVirtualHostNameToFolderMapping("feiye.invalid",Program.Site,CoreWebView2HostResourceAccessKind.DenyCors);
            string musicFolder=testMusicDir??MusicStore.Folder;
            Directory.CreateDirectory(musicFolder);
            c.SetVirtualHostNameToFolderMapping("music.feiye.invalid",musicFolder,CoreWebView2HostResourceAccessKind.DenyCors);
            c.Settings.AreDefaultContextMenusEnabled=false;c.Settings.AreDevToolsEnabled=false;
            c.Settings.AreBrowserAcceleratorKeysEnabled=false;c.Settings.IsStatusBarEnabled=false;
            c.Settings.IsZoomControlEnabled=false;c.Settings.IsPinchZoomEnabled=false;
            c.Settings.IsGeneralAutofillEnabled=false;c.Settings.IsPasswordAutosaveEnabled=false;
            c.Settings.AreHostObjectsAllowed=false;
            c.NewWindowRequested+=(_,e)=>e.Handled=true;
            c.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
            c.DownloadStarting+=(_,e)=>e.Cancel=true;
            c.NavigationStarting+=(_,e)=>{if(e.Uri!=page)e.Cancel=true;};
            c.NavigationCompleted+=(_,e)=>{if(!e.IsSuccess&&!closing)Fail("本地衣橱加载失败。"+e.WebErrorStatus);};
            c.ProcessFailed+=(_,e)=>{
                Program.LogDiagnostic("WebView2.ProcessFailed",$"mode={mode} kind={e.ProcessFailedKind} reason={e.Reason} exit={e.ExitCode}");
                if(cli&&term!=null&&!testing&&e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.BrowserProcessExited){
                    bool rebuild=e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited;
                    recovering=true;
                    Safe(()=>{if(c==browser.CoreWebView2)RecoverTerminal(rebuild);});
                    return;
                }
                if(e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.BrowserProcessExited)
                    Fail("播放进程意外中断，已退出。");
            };
            c.WebMessageReceived+=Message;
            c.Navigate(page);
        }catch(Exception e){Fail("播放组件无法启动，请确认 Microsoft Edge WebView2 Runtime 已安装。\r\n"+e.Message);}
    }
    void Fail(string reason)
    {
        if(done||closing)return;
        if(recovering&&term!=null){Text="绯夜 · 会话仍在运行，按 F5 重建视图";return;}
        done=true;intentionalClose=true;Result=1;chat?.Detach();
        Program.LogDiagnostic("Fail."+mode,reason);
        if(testing&&report!=null)File.WriteAllText(report+".error",reason);
        else MessageBox.Show(reason,"绯夜",MessageBoxButtons.OK,MessageBoxIcon.Information);
        Safe(Close);
    }
    void SyncMusic(bool force=false)
    {
        if(closing||!ready||(testing&&mode!="check-music"))return;
        var tracks=MusicStore.ListTracks(testMusicDir);
        var state=MusicStore.Read(tracks,testMusicCfg);
        bool wants=!closing&&!asleep&&state.playing&&tracks.Length>0&&!string.IsNullOrEmpty(state.current);
        bool master=audioArbiter.Evaluate(wants);
        double position=master?clock.Read(state.current):0;
        string sig=$"{state.playing}|{state.volume}|{state.current}|{state.singleLoop}|{master}|{string.Join("\n",tracks)}";
        if(!force&&sig==lastMusicSignature)return;
        lastMusicSignature=sig;
        Send(new{kind="music",state.playing,state.volume,state.current,state.singleLoop,tracks,master,position});
    }
    void SendWorkspace()
    {
        if(testing||mode!="preview")return;
        var ws=WorkspaceStore.Load(Program.Home);
        Send(new{kind="workspace",ws.current,ws.recent});
    }
    async void ImportSongs(string[] files){
        if(importing){Send(new{kind="toast",text="正在导入，请稍候。"});return;}
        importing=true;
        try{
            var result=await Task.Run(()=>MusicStore.Import(files,testMusicDir,testMusicCfg));
            if(closing)return;
            SyncMusic(true);
            Send(new{kind="toast",text=result.imported>0?$"已处理 {result.imported} 个音频，同内容复用":"未找到受支持的音频文件"});
        }catch(Exception ex){Send(new{kind="toast",text="导入未完成，"+ex.Message});}
        finally{importing=false;}
    }
    void ImportMusicDialog()
    {
        using var picker=new OpenFileDialog{
            Title="导入本地氛围音乐（支持多选）",
            Multiselect=true,
            CheckFileExists=true,
            RestoreDirectory=true,
            Filter="音频文件 (*.mp3;*.flac;*.wav;*.m4a;*.ogg;*.aac;*.opus)|*.mp3;*.flac;*.wav;*.m4a;*.ogg;*.aac;*.opus|所有文件 (*.*)|*.*"
        };
        if(picker.ShowDialog(background?null:this)!=DialogResult.OK)return;
        ImportSongs(picker.FileNames);
    }
    bool HandleMusicMessage(string kind,JsonElement data)
    {
        switch(kind){
            case "musicClock":
                if(audioArbiter.IsMaster&&data.TryGetProperty("seconds",out var pt)&&pt.TryGetDouble(out double seconds)){
                    string song=data.GetProperty("track").GetString()??"";
                    if(song.Length>0)clock.Record(song,seconds);
                }
                return true;
            case "musicFailed":
                if(audioArbiter.IsMaster){
                    var list=MusicStore.ListTracks(testMusicDir);
                    var now=MusicStore.Read(list,testMusicCfg);
                    if(now.current==data.GetProperty("track").GetString()){

                        MusicStore.Save(now with{playing=false},list,true,testMusicCfg);
                        SyncMusic(true);
                        string msg="无法播放当前音乐，请切换曲目或检查文件。";
                        if(background)tray?.ShowBalloonTip(3000,"绯夜",msg,ToolTipIcon.Warning);
                        else Send(new{kind="toast",text=msg});
                    }
                }
                return true;
            case "musicImport":
                if(!testing)ImportMusicDialog();
                if(cli)browser.Focus();
                return true;
            case "musicToggle":
                {var tracks=MusicStore.ListTracks(testMusicDir);
                if(tracks.Length==0){if(!testing)ImportMusicDialog();return true;}
                var cur=MusicStore.Read(tracks,testMusicCfg);
                MusicStore.Save(cur with{playing=!cur.playing},tracks,true,testMusicCfg);
                SyncMusic(true);return true;}
            case "musicVolume":
                if(data.TryGetProperty("value",out var vv)&&vv.TryGetInt32(out var vol)){
                    var tracks=MusicStore.ListTracks(testMusicDir);
                    var cur=MusicStore.Read(tracks,testMusicCfg);
                    MusicStore.Save(cur with{volume=Math.Clamp(vol,0,100)},tracks,true,testMusicCfg);
                    SyncMusic(true);
                }
                return true;
            case "musicSelect":
                if(data.TryGetProperty("track",out var tr)){
                    var tracks=MusicStore.ListTracks(testMusicDir);
                    var cur=MusicStore.Read(tracks,testMusicCfg);
                    MusicStore.Save(cur with{current=tr.GetString()??"",playing=true},tracks,true,testMusicCfg);
                    SyncMusic(true);
                }
                return true;
            case "musicPrev":
                MusicStore.Step(-1,testMusicDir,testMusicCfg);SyncMusic(true);return true;
            case "musicNext":
                MusicStore.Step(1,testMusicDir,testMusicCfg);SyncMusic(true);return true;
            case "musicLoop":
                {var tracks=MusicStore.ListTracks(testMusicDir);
                var cur=MusicStore.Read(tracks,testMusicCfg);
                MusicStore.Save(cur with{singleLoop=!cur.singleLoop},tracks,true,testMusicCfg);
                SyncMusic(true);return true;}
            case "musicRemove":
                {var cur=MusicStore.Read(MusicStore.ListTracks(testMusicDir),testMusicCfg);
                if(!string.IsNullOrEmpty(cur.current)){
                    MusicStore.Remove(cur.current,testMusicDir,testMusicCfg);
                    SyncMusic(true);
                    Send(new{kind="toast",text="已从列表移除："+cur.current});
                }
                return true;}
            default:
                return false;
        }
    }
    void ReceivePreviewDrop(CoreWebView2WebMessageReceivedEventArgs args)
    {
        if(mode!="preview"||!ready||testing)return;
        try{
            var handles=args.AdditionalObjects;
            if(handles==null)return;
            var audioFiles=new List<string>();
            string? folderPick=null;
            foreach(var item in handles){
                if(item is not CoreWebView2File file||string.IsNullOrWhiteSpace(file.Path))continue;
                if(MusicStore.IsAudioFile(file.Path)&&File.Exists(file.Path))audioFiles.Add(file.Path);
                else if(Directory.Exists(file.Path))folderPick??=file.Path;
                else if(File.Exists(file.Path))folderPick??=Path.GetDirectoryName(file.Path);
            }
            if(audioFiles.Count>0){
                ImportSongs(audioFiles.ToArray());
            }
            if(folderPick!=null){
                var ws=WorkspaceStore.Remember(folderPick);
                Send(new{kind="workspace",ws.current,ws.recent});
                if(audioFiles.Count==0)Send(new{kind="toast",text="已切换工作目录："+ws.current});
            }
        }catch{}
    }
    void Message(object? sender,CoreWebView2WebMessageReceivedEventArgs evt)
    {
        if(closing||!string.Equals(evt.Source,page,StringComparison.Ordinal))return;
        try{
            if(sender!=browser.CoreWebView2)return;
            using var doc=JsonDocument.Parse(evt.WebMessageAsJson);
            var data=doc.RootElement;
            if(!data.TryGetProperty("kind",out var key))return;
            string kind=key.GetString()??"";
            try{if(HandleMusicMessage(kind,data))return;}
            catch(IOException ex){Send(new{kind="toast",text=ex.Message});return;}
            if(cli){
                if(kind=="fileDrop"){ReceiveDrop(evt);return;}
                TerminalMessage(kind,data);return;
            }
            if(kind=="previewDrop"){ReceivePreviewDrop(evt);return;}
            if(data.TryGetProperty("settings",out var cfg))settings=cfg.Deserialize<Settings>()?.Normalize()??settings;
            if(background&&kind=="state"&&data.TryGetProperty("failed",out var failure)){
                if(failure.GetBoolean()&&!failedMedia)tray?.ShowBalloonTip(3000,"绯夜","视频加载失败。自动换装将尝试切换到可用造型。",ToolTipIcon.Info);
                failedMedia=failure.GetBoolean();
            }
            if(kind=="ready"&&!ready){
                ready=true;
                if(testing){_ = Check();return;}
                if(background){
                    settings=Program.ReadLatest(mode)??settings;
                    if(mode=="chat"){chat=new(Handle){Strength=Program.ReadStrength(),AllowCodex=settings.codex};InstallChatHooks();}
                    else{desk=new(Handle);if(!desk.Attach()){Fail("当前桌面布局无法安全放置动态壁纸。系统原有壁纸已保留。可使用附带的 MP4 在 Lively 或 Wallpaper Engine 中播放。");return;}}
                    CreateTray();Send(new{kind="settings",settings});
                    SyncMusic(true);
                    follow.Interval=mode=="wall"?700:100;
                    follow.Tick+=(_,_)=>Follow();follow.Start();Follow();
                }else if(mode=="preview"){
                    if(Program.Read("wardrobe") is Settings saved){settings=saved;Send(new{kind="settings",settings});}
                    Send(new{kind="strength",value=Program.ReadStrength()});
                    SendWorkspace();
                    SyncMusic(true);
                    follow.Interval=1100;follow.Tick+=(_,_)=>SendRunning();follow.Start();SendRunning();
                }
            }
            if(kind=="chooseWorkspace"&&mode=="preview"&&!testing){
                var currentWs=WorkspaceStore.Load(Program.Home).current;
                using var picker=new FolderBrowserDialog{Description="选择终端默认工作目录（点击下方 CLI 按钮将直接在此目录打开）",UseDescriptionForTitle=true,InitialDirectory=currentWs,ShowNewFolderButton=true};
                if(picker.ShowDialog(this)==DialogResult.OK){
                    var ws=WorkspaceStore.Remember(picker.SelectedPath);
                    Send(new{kind="workspace",ws.current,ws.recent});
                    Send(new{kind="toast",text="默认工作目录已设为："+ws.current});
                }
            }
            if(kind=="selectWorkspace"&&mode=="preview"&&!testing&&data.TryGetProperty("path",out var wp)){
                var ws=WorkspaceStore.Remember(wp.GetString());
                Send(new{kind="workspace",ws.current,ws.recent});
            }
            if(kind=="save"&&mode=="preview"&&!testing){
                Program.Save("wardrobe",settings);
            }
            if(kind=="strength"&&mode=="preview"&&data.TryGetProperty("value",out var strengthValue)&&strengthValue.TryGetInt32(out var sv)){
                byte clamped=(byte)Math.Clamp(sv,12,55);
                Program.WriteStrength(clamped);
                if(Program.IsRunning("chat"))Program.Signal(Program.StrengthEvent);
            }
            if(kind=="sync"&&mode=="preview"){
                Program.ApplyRunning(settings);
            }
            if(kind=="stop"&&mode=="preview"){
                var stopMode=data.GetProperty("mode").GetString();
                if(stopMode is "chat" or "wall"){
                    Program.Signal(Program.EndEvent(stopMode));Send(new{kind="toast",text=stopMode=="chat"?"已请求退出聊天背景":"已请求退出系统桌面壁纸"});
                }
            }
            if(kind=="launch"&&mode=="preview"&&data.TryGetProperty("mode",out var what)){
                var app=what.GetString()??"";
                if(Program.IsCliMode(app)){
                    string targetDir=WorkspaceStore.Load(Program.Home).current;
                    bool askPicker=data.TryGetProperty("pickDir",out var pd)&&pd.GetBoolean();
                    if(askPicker){
                        using var picker=new FolderBrowserDialog{Description="选择此次终端的工作目录",UseDescriptionForTitle=true,InitialDirectory=targetDir,ShowNewFolderButton=true};
                        if(picker.ShowDialog(this)!=DialogResult.OK)return;
                        targetDir=WorkspaceStore.Require(picker.SelectedPath);
                    }
                    Program.Run(app,settings,WorkspaceStore.Require(targetDir));
                    return;
                }
                if(app=="chat"||app=="wall"){
                    Program.Run(app,settings);
                    Send(new{kind="toast",text=app=="wall"?"正在应用桌面壁纸，绿点亮起后即可查看。":"切换到 ChatGPT 后生效。右键托盘花朵可调整。"});
                }
            }
        }catch(Exception e){
            if(background||testing)Fail(e.Message);else Send(new{kind="toast",text=e.Message});
        }
    }
    void TerminalMessage(string kind,JsonElement data)
    {
        string TextValue()=>data.GetProperty("text").GetString()??"";
        int Cols()=>data.GetProperty("cols").GetInt32();
        int Rows()=>data.GetProperty("rows").GetInt32();
        if(kind=="chooseFiles"&&!testing&&term!=null){
            using var files=new OpenFileDialog{Title="插入本地文件路径",Multiselect=true,CheckFileExists=true,InitialDirectory=cwd,RestoreDirectory=true,Filter="所有文件 (*.*)|*.*"};
            if(files.ShowDialog(this)==DialogResult.OK)PastePaths(files.FileNames);
            browser.Focus();return;
        }
        if(kind=="chooseFolder"&&!testing&&term!=null){
            using var picker=new FolderBrowserDialog{Description="插入本地文件夹路径",UseDescriptionForTitle=true,InitialDirectory=cwd,ShowNewFolderButton=false};
            if(picker.ShowDialog(this)==DialogResult.OK&&!string.IsNullOrWhiteSpace(picker.SelectedPath))PastePaths([picker.SelectedPath]);
            browser.Focus();return;
        }
        if(kind=="launch"&&data.TryGetProperty("mode",out var launchWhat)&&launchWhat.GetString()=="preview"){
            Program.Run("preview");
            return;
        }
        if(kind=="restart"&&term==null&&!testing){
            history.Clear();buffered=0;
            try{
                term=new Terminal();
                term.Start(mode,Cols(),Rows(),cwd,text=>Safe(()=>Relay(text)),exit=>Safe(()=>{
                    term?.Dispose();term=null;
                    Send(new{kind="ended",exit});
                }));
                browser.Focus();
            }catch(Exception e){term?.Dispose();term=null;Send(new{kind="error",text="重启终端失败，"+e.Message});}
            return;
        }
        if(kind=="terminal"){
            if(ptyStarted&&term!=null){
                Send(new{kind="settings",settings});Send(new{kind="cwd",text=cwd});
                SyncMusic(true);
                recovering=false;recoveryTries=0;Text="绯夜 · "+Program.CliDisplayName(mode);
                Send(new{kind="restore",text=string.Concat(history)});
                term.Resize(Math.Max(16,Cols()-1),Rows());
                term.Resize(Cols(),Rows());
                browser.Focus();
                return;
            }
            if(ptyStarted){recovering=false;Send(new{kind="ended",exit=-1});return;}
            ptyStarted=true;ready=true;
            settings=testing?new Settings():Program.LaunchSettings??Program.ReadLatest(mode)??settings;
            Send(new{kind="settings",settings});Send(new{kind="cwd",text=cwd});
            if(!testing){
                SyncMusic(true);
                follow.Interval=1100;
                follow.Tick+=(_,_)=>{musicChanged?.WaitOne(0);SyncMusic();};
                follow.Start();
            }
            if(mode=="check-tty"){Send(new{kind="data",text="终端显示测试\r\n\u001b[32m✓\u001b[0m 中文输入与 ANSI 色彩\r\n› "});_=Check();return;}
            if(mode.StartsWith("check-drop-")){_ = CheckFileDrop(Cols(),Rows());return;}
            try{
                term=new Terminal();
                string command=testing?mode.Replace("check-","test-"):mode;
                term.Start(command,Cols(),Rows(),cwd,text=>Safe(()=>Relay(text)),exit=>Safe(()=>{
                    term?.Dispose();term=null;
                    if(testing){_=CheckTerminal(exit);return;}
                    Send(new{kind="ended",exit});
                }));
                if(!testing)browser.Focus();
            }catch(Exception e){term?.Dispose();term=null;if(testing)Fail(e.ToString());else Send(new{kind="error",text="启动终端失败，"+e.Message});}
            return;
        }
        if(term==null){
            if(kind=="input")Send(new{kind="dropError",text="终端尚未连接，未写入。"});
            return;
        }
        if(kind=="resize")term.Resize(Cols(),Rows());
        if(kind=="input"){
            if(recovering)return;
            if(data.TryGetProperty("ticket",out var req)&&req.TryGetInt32(out int ticket)){
                var connection=term;
                term.Write(TextValue(),ok=>Safe(()=>Send(new{kind="pipeAck",ticket,ok=ok&&term==connection})));
            }else if(!term.Write(TextValue()))Send(new{kind="dropError",text="终端暂时不可写，请检查会话。"});
        }
        if(kind=="copy"&&TextValue().Length>0){
            try{Clipboard.SetText(TextValue());}catch(ExternalException){Send(new{kind="toast",text="剪贴板正被占用，请重试。"});}
        }
        if(kind=="paste"){
            try{
                if(Clipboard.ContainsFileDropList()){PastePaths(Clipboard.GetFileDropList().Cast<string>());return;}
                if(Clipboard.ContainsText()){
                    string paste=Clipboard.GetText();
                    if(paste.Length==0)return;
                    if((paste.Contains('\n')||paste.Contains('\r'))&&MessageBox.Show(this,"剪贴板包含换行，可能一次执行多条命令。继续粘贴吗？","确认多行粘贴",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    Send(new{kind="paste",text=paste});
                    return;
                }
                if(TrySaveClipboardImage() is string imgPath){
                    PastePaths([imgPath],"已粘贴剪贴板截图路径，尚未提交");
                    return;
                }
                Send(new{kind="toast",text="剪贴板中没有可粘贴的文字、文件或截图。"});
            }catch(ExternalException){Send(new{kind="toast",text="无法读取剪贴板，请重试。"});}
        }
    }
    string running="";
    byte lastStrength;
    void SendRunning(){
        long stamp=File.GetLastWriteTimeUtc(Program.PathFor("wardrobe")).Ticks;
        if((wardrobeChanged?.WaitOne(0)==true||stamp!=lastWardrobe)&&Program.Read("wardrobe") is Settings latest){
            lastWardrobe=stamp;
            settings=latest;Send(new{kind="settings",settings});
        }
        var wsStamp=File.GetLastWriteTimeUtc(Program.PathFor("workspace")).Ticks;
        if(workspaceChanged?.WaitOne(0)==true||wsStamp!=lastWorkspace){lastWorkspace=wsStamp;SendWorkspace();}
        musicChanged?.WaitOne(0);
        SyncMusic();
        bool chat=Program.IsRunning("chat"),wall=Program.IsRunning("wall");
        byte strength=Program.ReadStrength();
        if(lastStrength!=strength){lastStrength=strength;Send(new{kind="strength",value=strength});}
        bool wallMounted=false;
        if(wall&&EventWaitHandle.TryOpenExisting(MountedEvent,out var ev)){
            using(ev)wallMounted=ev.WaitOne(0);
        }
        static bool Status(string name){
            if(!EventWaitHandle.TryOpenExisting(name,out var e))return false;
            using(e)return e.WaitOne(0);
        }
        bool chatAttached=chat&&Status(AttachedEvent),chatHidden=chat&&Status(HiddenEvent);
        string key=$"{chat}-{wall}-{wallMounted}-{chatAttached}-{chatHidden}";if(key==running)return;
        running=key;Send(new{kind="running",chat,wall,wallMounted,chatAttached,chatHidden});
    }
    bool? live;
    void SetMedia(bool active){if(live==active)return;live=active;Send(new{kind="visible",value=active});}
    int musicTick;
    void Follow()
    {
        if(closing||!ready)return;
        if(stop?.WaitOne(0)==true){intentionalClose=true;Close();return;}
        if(musicChanged?.WaitOne(0)==true||(++musicTick%8==0))SyncMusic();
        if(chat!=null&&strengthChanged?.WaitOne(0)==true)chat.Strength=Program.ReadStrength();
        if(apply?.WaitOne(0)==true){
            enabled=true;settings=Program.Read(mode)??Program.ReadLatest(mode)??settings;
            if(chat!=null){chat.Strength=Program.ReadStrength();chat.AllowCodex=settings.codex;}
            desk?.SetVisible(true);
            Send(new{kind="settings",settings});
        }
        if(asleep){attached?.Reset();SetMedia(false);return;}
        if(chat!=null){
            chat.Enabled=enabled;
            chat.AllowCodex=settings.codex;
            bool ok=chat.Follow();
            if(ok)attached?.Set();else attached?.Reset();
            if(!enabled)hidden?.Set();else hidden?.Reset();
            if(!ok&&startup.Elapsed.TotalSeconds>15&&!chat.Protected){Fail("窗口恢复保护没有成功启动，未修改聊天窗口。请重新打开。");return;}
            SetMedia(ok);
            if(error!=chat.Error && chat.Error!=null){error=chat.Error;tray?.ShowBalloonTip(4000,"绯夜",chat.Error,ToolTipIcon.Info);}
        }
        if(desk!=null){
            if(!desk.Ready){
                mounted?.Reset();
                if(!desk.Attach()){
                    if(++misses>45){
                        ExplorerLost=Native.FindWindow("Progman",null)==0;
                        intentionalClose=!ExplorerLost;
                        Close();
                    }
                    return;
                }
            }
            misses=0;desk.SetVisible(enabled);
            bool visible=enabled&&desk.Mounted;
            if(visible)mounted?.Set();else mounted?.Reset();
            SetMedia(visible&&!desk.Covered());
        }
    }
    void UpdateSettings(Settings value){
        settings=value.Normalize();
        if(chat!=null)chat.AllowCodex=settings.codex;
        Send(new{kind="settings",settings});
        Program.SaveShared(mode,settings,notifyPreview:true);
    }
    void CreateTray()
    {
        var title=chat!=null?"ChatGPT 背景":"系统桌面";
        var menu=new ContextMenuStrip(){ShowImageMargin=true};
        ToolStripMenuItem Add(string text,Action fn){var item=new ToolStripMenuItem(text);item.Click+=(_,_)=>fn();menu.Items.Add(item);return item;}
        var label=Add("绯夜 · "+title,()=>Program.Run("preview"));label.Font=new Font(label.Font,FontStyle.Bold);
        menu.Items.Add(new ToolStripSeparator());
        var choices=new List<ToolStripMenuItem>();
        foreach(var (id,name) in Program.Outfits)choices.Add(Add(id+"    "+name,()=>UpdateSettings(settings with{look=id,auto=false})));
        var rotate=Add("自动换装",()=>UpdateSettings(settings with{auto=!settings.auto}));
        var pause=Add("暂停",()=>UpdateSettings(settings with{playing=!settings.playing}));
        menu.Items.Add(new ToolStripSeparator());
        var pos=new ToolStripMenuItem("人物位置");menu.Items.Add(pos);
        foreach(var (text,x) in new (string,int)[]{("左侧",21),("居中",50),("右侧",71),("贴右",82)}){
            var item=new ToolStripMenuItem(text);item.Click+=(_,_)=>UpdateSettings(settings with{x=x});pos.DropDownItems.Add(item);
            pos.DropDownOpening+=(_,_)=>item.Checked=Math.Abs(settings.x-x)<=1;
        }
        var scaleMenu=new ToolStripMenuItem("人物比例");menu.Items.Add(scaleMenu);
        foreach(var (text,sz) in new (string,int)[]{("小景 · 85%",85),("标准 · 100%",100),("近景 · 115%",115),("特写 · 125%",125)}){
            var item=new ToolStripMenuItem(text);item.Click+=(_,_)=>UpdateSettings(settings with{size=sz});scaleMenu.DropDownItems.Add(item);
            scaleMenu.DropDownOpening+=(_,_)=>item.Checked=Math.Abs(settings.size-sz)<=2;
        }
        var speedMenu=new ToolStripMenuItem("播放速度");menu.Items.Add(speedMenu);
        foreach(var (text,rt) in new (string,double)[]{("舒缓 · 0.75×",0.75),("正常 · 1.00×",1.0),("轻快 · 1.20×",1.2)}){
            var item=new ToolStripMenuItem(text);item.Click+=(_,_)=>UpdateSettings(settings with{rate=rt});speedMenu.DropDownItems.Add(item);
            speedMenu.DropDownOpening+=(_,_)=>item.Checked=Math.Abs(settings.rate-rt)<=.03;
        }
        var musicMenu=new ToolStripMenuItem("氛围音乐");menu.Items.Add(musicMenu);
        var musicPlayItem=new ToolStripMenuItem("播放音乐");
        musicPlayItem.Click+=(_,_)=>{
            var tracks=MusicStore.ListTracks();
            if(tracks.Length==0){ImportMusicDialog();return;}
            var cur=MusicStore.Read(tracks);
            MusicStore.Save(cur with{playing=!cur.playing},tracks);
            SyncMusic(true);
        };
        var musicNextItem=new ToolStripMenuItem("下一首");
        musicNextItem.Click+=(_,_)=>{MusicStore.Step(1);SyncMusic(true);};
        var musicImportItem=new ToolStripMenuItem("导入本地音乐…");
        musicImportItem.Click+=(_,_)=>ImportMusicDialog();
        musicMenu.DropDownItems.AddRange(new ToolStripItem[]{musicPlayItem,musicNextItem,musicImportItem});
        musicMenu.DropDownOpening+=(_,_)=>{
            var tracks=MusicStore.ListTracks();
            var cur=MusicStore.Read(tracks);
            musicPlayItem.Text=tracks.Length==0?"尚未导入（点击导入）":(cur.playing?"暂停："+cur.current:"播放："+cur.current);
            musicNextItem.Enabled=tracks.Length>1;
        };

        var cliMenu=new ToolStripMenuItem("快捷启动终端");menu.Items.Add(cliMenu);
        foreach(var cliId in Program.CliModes){
            var item=new ToolStripMenuItem(Program.CliDisplayName(cliId));
            item.Click+=(_,_)=>Program.Run(cliId,settings);
            cliMenu.DropDownItems.Add(item);
        }

        ToolStripMenuItem? tog=null,codexToggle=null;
        if(chat!=null){
            var power=new ToolStripMenuItem("壁纸浓度");menu.Items.Add(power);
            foreach(var (name,a) in new (string,byte)[]{("轻淡 · 16%",16),("阅读 · 23%",23),("平衡 · 30%",30),("鲜明 · 38%",38),("浓郁 · 45%",45)}){
                var item=new ToolStripMenuItem(name);item.Click+=(_,_)=>{chat.Strength=a;Program.WriteStrength(a);};
                power.DropDownOpening+=(_,_)=>item.Checked=chat.Strength==a;power.DropDownItems.Add(item);
            }
            codexToggle=Add("同时应用于 Codex 桌面端",()=>{UpdateSettings(settings with{codex=!settings.codex});Follow();});
        }
        tog=Add("暂时隐藏",()=>{enabled=!enabled;Follow();});
        Add("打开衣橱",()=>Program.Run("preview"));
        Add("退出"+title,()=>{intentionalClose=true;Close();});
        menu.Opening+=(_,_)=>{
            int i=0;foreach(var id in Program.Outfits.Keys)choices[i++].Checked=settings.look==id;
            rotate.Checked=settings.auto;pause.Text=settings.playing?"暂停动画":"继续播放";
            tog.Text=enabled?"暂时隐藏":"重新显示";
            if(codexToggle!=null)codexToggle.Checked=settings.codex;
        };
        tray=new(){Text="绯夜 · "+title,Icon=icon,ContextMenuStrip=menu,Visible=true};
        tray.DoubleClick+=(_,_)=>Program.Run("preview");
        tray.ShowBalloonTip(2500,"绯夜 · "+title,chat!=null?"切换到 ChatGPT 后显示。右键此图标可以换装、调整浓度或退出。":"右键此图标可以换装、控制音乐、启动终端或退出。",ToolTipIcon.Info);
    }
    async Task CheckTerminal(int exitCode)
    {
        try{
            var c=browser.CoreWebView2;
            await Task.Delay(600);
            var before=await c.ExecuteScriptAsync("window.feiyeDiagnostic()");
            await c.ExecuteScriptAsync("document.getElementById('layout').click()");
            await Task.Delay(320);
            var after=await c.ExecuteScriptAsync("window.feiyeDiagnostic()");
            await c.ExecuteScriptAsync("document.getElementById('layout').click();scene.patch({playing:true,auto:false,look:'B'});document.getElementById('tadjust').click();document.getElementById('fontUp').click()");
            await Task.Delay(500);
            var panelOpen=await c.ExecuteScriptAsync("!document.getElementById('tpanel').hidden && document.getElementById('tfontV').textContent");
            using var first=JsonDocument.Parse(before);using var second=JsonDocument.Parse(after);
            var ok=exitCode==0&&first.RootElement.GetProperty("version").GetString()?.Length>0
                &&first.RootElement.GetProperty("cols").GetInt32()!=second.RootElement.GetProperty("cols").GetInt32();
            if(report!=null){
               File.WriteAllLines(report,new[]{before,after,"panel="+panelOpen,"ok="+ok});
               using var stream=File.Create(report+".png");
               await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
            }
            await c.ExecuteScriptAsync("document.getElementById('fontDown').click();document.getElementById('tclose').click()");
            Result=ok?0:1;done=true;intentionalClose=true;Close();
        }catch(Exception e){Fail(e.ToString());}
    }
    async Task CheckBackdrop(CoreWebView2 c)
    {
        var log=new List<string>();
        var kind=mode=="check-layer"?"chat":"wall";
        using var single=new Mutex(true,Program.MutexName(kind),out bool free);
        if(!free){Fail("已有同类背景在运行，停止测试。");return;}
        var h=Native.GetForegroundWindow();
        var before=Native.Get(h,Native.EX);
        bool ok=false;
        async Task<double> Time(){
            var t=await c.ExecuteScriptAsync("scene.video.currentTime");
            return double.TryParse(t,System.Globalization.CultureInfo.InvariantCulture,out var value)?value:0;
        }
        await c.ExecuteScriptAsync("scene.patch({playing:true,auto:false,look:'B'})");
        await Task.Delay(650);
        try{
            if(kind=="chat"){
                if(!Native.Chat(h)){Fail("前台没有可测试的 ChatGPT 窗口。");return;}
                chat=new ChatBackdrop(Handle){Strength=23,AllowCodex=false};
                for(var i=0;i<65&&!chat.Protected;i++)await Task.Delay(80);
                log.Add("guard="+chat.Protected);
                if(Native.GetForegroundWindow()!=h||!chat.Follow()){log.Add("attach failed "+chat.Error);return;}
                var order=Native.DirectlyBehind(h,Handle);
                log.Add(Native.Queue(h,Handle));
                var area=Native.Frame(h)==Native.Frame(Handle);
                Native.GetLayeredWindowAttributes(h,out _,out var alpha,out _);
                ok=order&&area&&alpha==196;
                log.Add($"active client attached={chat.Attached} alpha={alpha} actual size={Native.Frame(Handle).Size} position={area} layer order={order}");
            }else{
                desk=new DeskBackdrop(Handle);
                ok=desk.Attach()&&desk.Ready;
                log.Add(desk.Status);
                var p=Native.GetParent(Handle);
                var icon=Native.FindWindowEx(p,0,"SHELLDLL_DefView",null);
                var behind=icon==0||Native.DirectlyBehind(icon,Handle);
                var area=Native.Frame(Handle)==(Screen.PrimaryScreen??Screen.AllScreens[0]).Bounds;
                log.Add($"desktop attached={ok} layer order={behind} bounds={area} visible={Native.IsWindowVisible(Handle)} size={Native.Frame(Handle).Size}");
                ok=ok&&behind&&area;
            }
            var begin=await Time();
            for(int i=0;i<12;i++){await Task.Delay(105);if(chat!=null&&(!chat.Follow()||Native.GetForegroundWindow()!=h)){ok=false;break;}}
            var end=await Time();
            if(chat!=null)log.Add("settled "+Native.Queue(h,Handle));
            var frames=await c.ExecuteScriptAsync("scene.video.getVideoPlaybackQuality().totalVideoFrames");
            log.Add($"playback={begin:F3}..{end:F3} decoded={frames} foreground held={h==Native.GetForegroundWindow()}");
            ok=ok&&end>begin+.2&&h==Native.GetForegroundWindow();
            if(chat!=null&&ok){
                chat.Enabled=false;chat.Follow();SetMedia(false);await Task.Delay(320);
                var off=!Native.IsWindowVisible(Handle)&&Native.Get(h,Native.EX)==before;
                bool frozen=await c.ExecuteScriptAsync("scene.video.paused")=="true";
                chat.Enabled=true;bool resume=chat.Follow();SetMedia(resume);var pausedAt=await Time();
                await Task.Delay(580);
                bool moving=await Time()>pausedAt+.10;
                log.Add($"disable restored={off} pause={frozen} reattach={resume} moving={moving}");
                ok&=off&&frozen&&resume&&moving;
            }
        }finally{
            chat?.Dispose();chat=null;desk?.Dispose();desk=null;
            var restored=Native.Get(h,Native.EX)==before&&Native.GetParent(Handle)==0;
            ok=ok&&restored;log.Add("restored="+restored);log.Add("ok="+ok);
            if(report!=null)File.WriteAllLines(report,log);
            Result=ok?0:1;done=true;intentionalClose=true;Close();
        }
    }
    async Task Check()
    {
        try{
            var c=browser.CoreWebView2;
            if(mode=="check-layer"||mode=="check-wall"){
                await CheckBackdrop(c);return;
            }
            if(mode=="check-motion"){await CheckMotion(c);return;}
            if(mode=="check-stage"){await CheckStage(c);return;}
#if FEIYE_TEST
            if(Suite.Group!=null){await CheckGroup(c);return;}
#endif
            if(mode=="check-music"){await CheckMusic(c);return;}
            if(mode=="check-panel"){
                await Task.Delay(900);
                await c.ExecuteScriptAsync("document.getElementById('adjust').click();scene.patch({look:'H2',auto:false,x:71,size:112,light:100,vignette:70,rate:1.15,codex:true});document.getElementById('strength').value=23;document.getElementById('strength').oninput()");
                await Task.Delay(750);
                var check=await c.ExecuteScriptAsync(@"(()=>{
                 const p=document.getElementById('panel').getBoundingClientRect();
                 return {
                  open:!document.getElementById('panel').hidden,
                  x:scene.state.x,size:scene.state.size,light:scene.state.light,vignette:scene.state.vignette,codex:scene.state.codex,
                  codexChecked:document.getElementById('codexChat').checked,
                  hasAgy:!!document.querySelector('[data-mode=""agy""]'),
                  hasMusic:!!document.getElementById('musicImport'),
                  strength:document.getElementById('strengthV').textContent,
                  sizeText:document.getElementById('sizeV').textContent,
                  vigText:document.getElementById('vignetteV').textContent,
                  fits:p.top>=0&&p.bottom<=innerHeight+1&&p.right<=innerWidth+1
                 };
                })()");
                if(report!=null){
                 File.WriteAllLines(report,new[]{check});
                 using var stream=File.Create(report+".png");
                 await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
                }
                Result=check.Contains("\"open\":true")&&check.Contains("\"fits\":true")&&check.Contains("\"x\":71")&&check.Contains("\"light\":100")&&check.Contains("\"codexChecked\":true")&&check.Contains("\"hasAgy\":true")&&check.Contains("\"hasMusic\":true")?0:1;
                done=true;intentionalClose=true;Close();return;
            }
            if(mode=="check-layout"){
                var data=new List<string>();
                foreach(var sample in new[]{(1260,792,"D"),(1824,1140,"D"),(2560,1600,"B"),(1035,850,"B"),(960,1220,"D"),(1536,960,"H2")}){
                    var (w,h,key)=sample;
                    ClientSize=new Size(w,h);
                    await c.ExecuteScriptAsync($"scene.patch({{look:'{key}',auto:false,playing:false,x:71,light:100}})");
                    await Task.Delay(1050);
                    var check=await c.ExecuteScriptAsync(@"(()=>{
                     const box=k=>document.querySelector(k).getBoundingClientRect();
                     const f=box('footer'), top=box('header'), stage=box('main'), rail=box('#lineup');
                     return {width:innerWidth,height:innerHeight,look:scene.state.look,media:scene.video.readyState,footer:Math.round(f.bottom),rail:Math.round(rail.right),topGap:Math.round(stage.top-top.bottom),bottomGap:Math.round(f.top-stage.bottom),clipped:stage.top<top.bottom-1||f.top<stage.bottom-1||f.bottom>innerHeight+1||rail.right>innerWidth+1};
                    })()");
                    data.Add(check);
                    if(report!=null){using var stream=File.Create(report+"."+w+".png");await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);}
                }
                if(report!=null)File.WriteAllLines(report,data);
                Result=data.Any(x=>x.Contains("\"clipped\":true"))?1:0;done=true;intentionalClose=true;Close();return;
            }
            if(mode=="check-clothes"){
                var results=new List<string>();
                bool ok=true;
                foreach(var id in Program.Outfits.Keys){
                   await c.ExecuteScriptAsync($"document.querySelector('[data-look={id}]').click();scene.patch({{playing:true,auto:false,rate:1}})");
                   await Task.Delay(950);
                   var actual=await c.ExecuteScriptAsync("({id:scene.state.look,t:scene.video.currentTime,w:scene.video.videoWidth,h:scene.video.videoHeight,ready:scene.video.readyState,paused:scene.video.paused,auto:scene.state.auto,layers:document.querySelectorAll('.fy-person').length,stillHidden:scene.video.previousElementSibling.hidden})");
                   using var value=JsonDocument.Parse(actual);var info=value.RootElement;
                   bool pass=info.GetProperty("id").GetString()==id&&info.GetProperty("ready").GetInt32()>=2
                       &&info.GetProperty("t").GetDouble()>.05&&info.GetProperty("stillHidden").GetBoolean()
                       &&!info.GetProperty("paused").GetBoolean()&&!info.GetProperty("auto").GetBoolean();
                   results.Add(actual);ok&=pass;
                }
                await c.ExecuteScriptAsync("document.getElementById('playing').click()");
                await Task.Delay(280);
                var paused=await c.ExecuteScriptAsync("scene.video.paused && !scene.state.playing");
                ok&=paused=="true";results.Add("pause="+paused);
                await c.ExecuteScriptAsync("scene.patch({playing:true,auto:true,rounds:1});scene.video.currentTime=scene.video.duration-.65");
                await Task.Delay(1900);
                var loop=await c.ExecuteScriptAsync("scene.state.look==='B' && scene.video.readyState>=2 && !scene.video.paused");
                ok&=loop=="true";results.Add("rotation="+loop);
                await c.ExecuteScriptAsync("scene.patch({look:'B',playing:true,auto:true,rounds:2,x:71,rate:1,light:100})");
                if(report!=null)File.WriteAllLines(report,results.Append("ok="+ok));
                Result=ok?0:1;done=true;intentionalClose=true;Close();return;
            }
            await Task.Delay(1350);
            async Task<string> Info()=>await c.ExecuteScriptAsync("({time:scene.video.currentTime,ready:scene.video.readyState,look:scene.state.look,width:scene.video.videoWidth,body:document.body.className,terminal:!!document.querySelector('.xterm-screen')})");
            var one=await Info();
            if(report!=null)using(var stream=File.Create(report+".png"))await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
            await Task.Delay(550);var two=await Info();
            await c.ExecuteScriptAsync("scene.patch({look:'H2',auto:false,playing:true})");
            await Task.Delay(1150);var three=await Info();
            if(report!=null)File.WriteAllLines(report,new[]{one,two,three});
            done=true;intentionalClose=true;Close();
        }catch(Exception e){Fail(e.ToString());}
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(!closing){
            if(mode=="wall"&&!intentionalClose&&!testing&&e.CloseReason!=CloseReason.WindowsShutDown){
                if(Native.FindWindow("Progman",null)==0||(desk!=null&&!desk.Mounted))ExplorerLost=true;
            }
            closing=true;
            UninstallChatHooks();
            follow.Stop();watch.Stop();SystemEventsHook(false);
            if(audioArbiter.IsMaster)try{browser.CoreWebView2.IsMuted=true;}catch{}
            audioArbiter.Dispose();clock.Dispose();
            chat?.Dispose();chat=null;desk?.Dispose();desk=null;
            if(tray!=null){tray.Visible=false;tray.ContextMenuStrip?.Dispose();tray.Dispose();}
            attached?.Reset();attached?.Dispose();hidden?.Reset();hidden?.Dispose();
            mounted?.Reset();mounted?.Dispose();
            wardrobeChanged?.Dispose();workspaceChanged?.Dispose();musicChanged?.Dispose();
            stop?.Dispose();apply?.Dispose();strengthChanged?.Dispose();term?.Dispose();term=null;
            if(testMusicDir!=null&&Path.GetDirectoryName(testMusicDir)==Path.TrimEndingDirectorySeparator(Path.GetTempPath())&&Path.GetFileName(testMusicDir).StartsWith("FeiyeMusicTest-")){
                try{Directory.Delete(testMusicDir,true);}catch{}
            }
        }
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing){
        if(disposing){follow.Dispose();watch.Dispose();icon.Dispose();}
        base.Dispose(disposing);
    }
}
