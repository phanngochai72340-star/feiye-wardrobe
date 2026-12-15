using Microsoft.Web.WebView2.Core;
using System.Drawing.Imaging;
using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;

namespace Feiye;

internal sealed partial class FeiyeWindow
{
    static string QuoteLocalPath(string path)
    {
        if(string.IsNullOrWhiteSpace(path)||path.Any(char.IsControl)||path.Contains('"')||
           path.IndexOfAny(['\u2028','\u2029'])>=0||!Path.IsPathFullyQualified(path))
            throw new ArgumentException("无法识别该路径。请先将文件保存到本机。");
        var absolute=Path.GetFullPath(path);
        if(absolute.StartsWith(@"\\.\",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请拖入文件或文件夹。");
        if(absolute.IndexOfAny(['$',(char)96])>=0){
            var quoted=absolute.Replace("'","''").Replace("‘","‘‘").Replace("’","’’").Replace("‚","‚‚").Replace("‛","‛‛");
            return "'"+quoted+"'";
        }
        if(absolute.IndexOfAny(['“','”','„','‟'])>=0)
            return "'"+absolute.Replace("'","''").Replace("‘","‘‘").Replace("’","’’").Replace("‚","‚‚").Replace("‛","‛‛")+"'";
        return "\""+absolute+"\"";
    }
    static string SaveClipboardBitmap(Image image,string? targetDir=null)
    {
        string dir=targetDir??Path.Combine(Program.Cache,"clipboard");
        Directory.CreateDirectory(dir);
        try{
            var oldFiles=new DirectoryInfo(dir).GetFiles("clip-*.png").OrderByDescending(f=>f.LastWriteTimeUtc).ToArray();
            var cutoff=DateTime.UtcNow.AddHours(-48);
            for(int i=0;i<oldFiles.Length;i++){
                if(i>=39||oldFiles[i].LastWriteTimeUtc<cutoff){try{oldFiles[i].Delete();}catch{}}
            }
        }catch{}
        string dest=Path.Combine(dir,$"clip-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid().ToString("N")[..4]}.png");
        image.Save(dest,ImageFormat.Png);
        return dest;
    }
    static string? TrySaveClipboardImage()
    {
        try{
            if(Clipboard.ContainsImage()){
                using var img=Clipboard.GetImage();
                if(img!=null)return SaveClipboardBitmap(img);
            }
        }catch{}
        return null;
    }
    void ReceiveDrop(CoreWebView2WebMessageReceivedEventArgs args)
    {
        if(!cli||!ready||term==null){
            Send(new{kind="dropError",text="当前没有可用的终端会话。"});return;
        }
        try{
            var handles=args.AdditionalObjects;
            var paths=new List<string>();
            if(handles!=null){
                foreach(var item in handles){
                    if(item is not CoreWebView2File file||string.IsNullOrWhiteSpace(file.Path))
                        throw new ArgumentException("没有可用的本地路径，请先保存文件，或使用「选文件」。");
                    paths.Add(file.Path);
                }
            }
            PastePaths(paths);
        }catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or COMException or NotImplementedException or NotSupportedException){
            Send(new{kind="dropError",text="此拖放源无法提供本地文件路径，请使用「选文件」。"});
        }
    }
    void PastePaths(IEnumerable<string> selected,string? label=null)
    {
        try{
            string[] paths=selected.Distinct(StringComparer.OrdinalIgnoreCase).Select(QuoteLocalPath).ToArray();
            if(paths.Length==0){Send(new{kind="dropError",text="未找到本地文件。可以用「选文件」插入路径。"});return;}
            Send(new{kind="paths",paths,label});
        }catch(Exception ex) when(ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException){
            Send(new{kind="dropError",text="路径格式不可用，请从资源管理器重新拖入。"});
        }
    }

    async Task CheckFileDrop(int cols,int rows)
    {
        if(report==null)throw new InvalidOperationException("缺少测试结果文件名。");
        var log=new List<string>();
        var core=browser.CoreWebView2;
        var folder=Path.Combine(Path.GetDirectoryName(report)!,"拖放样本 "+mode);
        Directory.CreateDirectory(folder);
        string[] paths=[Path.Combine(folder,"封面 样图 01.png"),Path.Combine(folder,"O'Brien & 测试 [2].txt"),Path.Combine(folder,"文件 $甲 (3).md"),Path.Combine(folder,"资源 文件夹")];
        Directory.CreateDirectory(paths[3]);
        File.Copy(Path.Combine(Program.Site,"media","B.png"),paths[0],true);
        File.WriteAllText(paths[1],"本地测试记录");File.WriteAllText(paths[2],"本地测试记录");
        var output=new StringBuilder();
        var finished=new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        try{
            var rejected=new[]{ "C:\\file\nsubmit", "C:\\file\rsubmit", "bad.txt", "D:\\bad\u001b[2J.txt" }.All(value=>{
                try{QuoteLocalPath(value);return false;}catch(ArgumentException){return true;}
            });
            bool imagePasteReady=false;
            using(var sampleBmp=new Bitmap(24,24)){
                using(var g=Graphics.FromImage(sampleBmp))g.Clear(Color.Crimson);
                string savedClip=SaveClipboardBitmap(sampleBmp,folder);
                string quotedClip=QuoteLocalPath(savedClip);
                imagePasteReady=File.Exists(savedClip)&&new FileInfo(savedClip).Length>40&&quotedClip.EndsWith(".png\"",StringComparison.OrdinalIgnoreCase);
                File.Delete(savedClip);
            }
            term=new Terminal();
            term.Start("test-drop",cols,rows,folder,text=>{
                lock(output)output.Append(text);
                Safe(()=>Send(new{kind="data",text}));
                if(text.Contains("\u001b[6n"))term?.Write("\u001b[1;1R");
            },result=>finished.TrySetResult(result));
            for(int index=0;index<120;index++){
                lock(output){if(output.ToString().Contains("DROP-READY>"))break;}
                await Task.Delay(50);
            }
            lock(output){
                if(!output.ToString().Contains("DROP-READY>")||finished.Task.IsCompleted)
                    throw new IOException("终端回显未就绪，已停止拖放测试。");
            }
            string expected=string.Join(" ",paths.Select(QuoteLocalPath))+" ";
            async Task Drag(string type,string[] selection){
                var data=new{items=Array.Empty<string>(),files=selection,dragOperationsMask=1};
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchDragEvent",JsonSerializer.Serialize(new{type,x=125,y=140,data}));
            }
            await Drag("dragEnter",paths);
            await Drag("dragOver",paths);
            await Task.Delay(180);
            bool prompt=await core.ExecuteScriptAsync("document.body.classList.contains('dropping')")=="true";
            using(var stream=File.Create(report+".drag.png"))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
            await Drag("drop",paths);
            for(int index=0;index<50;index++){
                if(await core.ExecuteScriptAsync($"document.body.dataset.dropped==='{paths.Length}'")=="true")break;
                await Task.Delay(70);
            }
            await Task.Delay(320);
            var readback=await core.ExecuteScriptAsync("({count:document.body.dataset.dropped,prompt:!document.body.classList.contains('dropping'),status:document.getElementById('statusText').textContent})");
            var native=await core.ExecuteScriptAsync($"document.body.dataset.dropped==='{paths.Length}'")=="true";
            bool notSent=!finished.Task.IsCompleted;
            var locationOk=core.Source==page;
            using(var stream=File.Create(report+".png"))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
            term.Write("\r");
            var resultCode=await finished.Task.WaitAsync(TimeSpan.FromSeconds(7));
            await Task.Delay(220);
            string captured;lock(output)captured=output.ToString();
            var clean=System.Text.RegularExpressions.Regex.Replace(captured,@"\x1B\[[0-9;?]*[ -/]*[@-~]|[\r\n]","");
            string token=Convert.ToBase64String(Encoding.UTF8.GetBytes(expected));
            bool correct=clean.Contains(token);
            log.Add("environment "+mode+" external="+browser.AllowExternalDrop+" shell="+Path.GetFileName(Terminal.ResolveShell())+" webview="+core.Environment.BrowserVersionString);
            log.Add("dragHighlight="+prompt+" validFiles="+native+" stayedOnPage="+locationOk+" controlsRejected="+rejected+" imagePasteReady="+imagePasteReady);
            log.Add("noSubmit="+notSent+" exactPathEcho="+correct+" localShellExit="+resultCode);
            log.Add(readback);
            if(!correct)log.Add("echoLength="+clean.Length+" marker="+clean.Contains("DROP-LINE>"));
            var ok=browser.AllowExternalDrop&&prompt&&native&&notSent&&correct&&locationOk&&resultCode==0&&rejected&&imagePasteReady;
            log.Add("ok="+ok);File.WriteAllLines(report,log);
            Result=ok?0:1;done=true;intentionalClose=true;Close();
        }catch(Exception ex){Fail(ex.ToString());}
    }
}
