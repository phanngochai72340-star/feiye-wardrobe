using Microsoft.Web.WebView2.Core;
using System.Text.Json;

namespace Feiye;
internal sealed partial class FeiyeWindow
{
    async Task CheckMotion(CoreWebView2 core)
    {
        var messages=new List<string>();
        bool ok=true;
        await core.ExecuteScriptAsync("""
             window.framesSeen = {ticks:0,overlaps:0,errors:0,blank:0,swaps:0,minOpacity:1};
             let lastLook;
             const monitor=()=>{
                const roots=[...document.querySelectorAll('.fy-person')].filter(element=>{
                    const image=element.querySelector('img'),clip=element.querySelector('video');
                    const opacity=+getComputedStyle(element).opacity;
                    if(opacity<=.02)return false;
                    if(!clip.classList.contains('ready')&&image.naturalWidth===0)return false;
                    framesSeen.minOpacity=Math.min(framesSeen.minOpacity,opacity);
                    return true
                });
                if(!lastLook&&!roots.length){requestAnimationFrame(monitor);return}
                if(roots.length){
                  const id=roots[0].dataset.id;
                  if(lastLook&&id!==lastLook)framesSeen.swaps++;
                  lastLook=id
                }
                if(roots.length>1)framesSeen.overlaps++;
                if(!roots.length)framesSeen.blank++;
                framesSeen.ticks++;
                if(scene.info.failed)framesSeen.errors++;
                requestAnimationFrame(monitor)
             };
             monitor();
             """);
        foreach(string id in Program.Outfits.Keys){
            await core.ExecuteScriptAsync($"scene.patch({{look:'{id}',auto:false,playing:true,rate:1}})");
            bool visible=false;
            for(int attempt=0;attempt<70;attempt++){
                await Task.Delay(80);
                string status=await core.ExecuteScriptAsync($"scene.info.look==='{id}' && !scene.info.pending && scene.video.readyState>=2 && scene.video.currentTime>.1");
                if(status=="true"){visible=true;break;}
            }
            if(!visible){ok=false;messages.Add(id+" 载入失败");continue;}
            await core.ExecuteScriptAsync("""
                (()=>{
                const activeVideo=scene.video;
                const stats=window.stats={gaps:[],wraps:0,previous:null,base:activeVideo.getVideoPlaybackQuality()};
                let lastMedia;
                function track(now,meta){
                  if(scene.video!==activeVideo)return;
                  if(stats.previous!==null)stats.gaps.push(now-stats.previous);
                  if(lastMedia>meta.mediaTime+.5)stats.wraps++;
                  lastMedia=meta.mediaTime;
                  stats.previous=now;
                  activeVideo.requestVideoFrameCallback(track)
                }
                activeVideo.requestVideoFrameCallback(track);
                })()
                """);
            // 跑完一次自然循环。排除启动和手动跳转带来的计数偏差。
            await Task.Delay(4200);
            string sample=await core.ExecuteScriptAsync("""
                (()=>{
                  let video=scene.video, {totalVideoFrames,droppedVideoFrames}=video.getVideoPlaybackQuality();
                  const gaps=stats.gaps.sort((left,right)=>left-right);
                  return {id:scene.info.look,width:video.videoWidth,height:video.videoHeight,
                      duration:+video.duration.toFixed(3),frames:totalVideoFrames-stats.base.totalVideoFrames,
                      drops:droppedVideoFrames-stats.base.droppedVideoFrames,
                      maxGapMs:Math.round(gaps.at(-1)||0),
                      presented:gaps.length,medianMs:Math.round(gaps[Math.floor(gaps.length*.5)]||0),
                      p95Ms:Math.round(gaps[Math.floor(gaps.length*.95)]||0),wraps:stats.wraps,
                      playing:!video.paused&&video.currentTime>0,still:video.previousElementSibling.hidden,
                      nodes:document.querySelectorAll('.fy-person').length}
                })()
                """);
            using var result=JsonDocument.Parse(sample);
            var value=result.RootElement;
            ok&=value.GetProperty("id").GetString()==id&&value.GetProperty("playing").GetBoolean()&&
                value.GetProperty("still").GetBoolean()&&value.GetProperty("nodes").GetInt32()==1&&value.GetProperty("wraps").GetInt32()>=1&&
                value.GetProperty("presented").GetInt32()>100&&value.GetProperty("p95Ms").GetDouble()<45&&
                value.GetProperty("maxGapMs").GetDouble()<200;
            messages.Add(sample);
        }
        await core.ExecuteScriptAsync("""
            for (let index=0;index<28;index++){
              setTimeout(()=>scene.change(Feiye.looks[index%5].id),18*index)
            }
            """);
        await Task.Delay(1450);
        var rapid=await core.ExecuteScriptAsync("({...framesSeen,look:scene.info.look,nodes:document.querySelectorAll('video').length})");
        using var burst=JsonDocument.Parse(rapid);
        var record=burst.RootElement;
        ok&=record.GetProperty("look").GetString()=="A"&&record.GetProperty("nodes").GetInt32()==1
           &&record.GetProperty("overlaps").GetInt32()==0&&record.GetProperty("errors").GetInt32()==0
           &&record.GetProperty("blank").GetInt32()==0&&record.GetProperty("swaps").GetInt32()>=5
           &&record.GetProperty("minOpacity").GetDouble()>=.70;
        messages.Add(rapid);
        await core.ExecuteScriptAsync("scene.view(false)");
        await Task.Delay(250);
        await core.ExecuteScriptAsync("window.freeze=scene.video.currentTime");
        await Task.Delay(520);
        string paused=await core.ExecuteScriptAsync("scene.video.paused&&Math.abs(scene.video.currentTime-window.freeze)<.02");
        await core.ExecuteScriptAsync("scene.view(true)");
        await Task.Delay(500);
        string resumed=await core.ExecuteScriptAsync("!scene.video.paused&&Math.abs(scene.video.currentTime-window.freeze)>.1");
        messages.Add($"freeze={paused} resume={resumed}");ok&=paused=="true"&&resumed=="true";
        if(report!=null)File.WriteAllLines(report,messages.Append("ok="+ok));
        Result=ok?0:1;done=true;Close();
    }
    async Task CheckStage(CoreWebView2 core)
    {
        var data=new List<string>();
        bool ok=true;
        Send(new{kind="running",chat=true,wall=true,wallMounted=true});
        await core.ExecuteScriptAsync("document.getElementById('adjust').click()");
        foreach(var (width,height,position,scale,key) in new[]{
            (1440,900,71,100,"B"),(1520,950,50,112,"H2"),(1320,810,20,82,"E"),(1035,850,82,128,"A"),(960,1220,71,100,"D"),
            (800,550,81,120,"B"),(900,600,50,125,"H2"),(2560,1600,81,115,"A")}){
            ClientSize=new Size(width,height);
            await core.ExecuteScriptAsync($"scene.patch({{look:'{key}',playing:false,auto:false,x:{position},size:{scale}}})");
            await Task.Delay(630);
            var details=await core.ExecuteScriptAsync("""
              (()=>{
                const panel=document.getElementById('panel'), box=panel.getBoundingClientRect();
                const person=scene.video.getBoundingClientRect();
                const eyeX=person.left+person.width*.5,eyeY=person.top+person.height*.18;
                const outside=eyeX<box.left || eyeX>box.right || eyeY<box.top || eyeY>box.bottom;
                const last=panel.querySelector('[data-stop="wall"]');
                const valid=box.x>=0&&box.top>=0&&box.right<=innerWidth+.5&&box.bottom<=innerHeight+.5;
                const original=panel.scrollTop;
                panel.scrollTop=panel.scrollHeight;
                const reachable=last.getBoundingClientRect().bottom<=box.bottom+1;
                panel.scrollTop=original;
                return {width:innerWidth,height:innerHeight,id:scene.info.look,clear:outside,fit:valid,
                  correctTop:person.top>=-1,overflow:panel.scrollHeight-panel.clientHeight,reachable,active:!panel.hidden}
              })()
              """);
            data.Add(details);
            using var result=JsonDocument.Parse(details);
            foreach(var keyName in new[]{"clear","fit","correctTop","reachable","active"})ok&=result.RootElement.GetProperty(keyName).GetBoolean();
            if(report!=null){
              using var stream=File.Create(report+"."+width+".png");
              await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
            }
        }
        var controls=await core.ExecuteScriptAsync("""
          (()=>{
             const slider=document.getElementById('x'),panel=document.getElementById('panel');
             const left=()=>panel.getBoundingClientRect().left;
             const before=left();
             slider.dispatchEvent(new PointerEvent('pointerdown',{bubbles:true}));
             slider.value=22;slider.dispatchEvent(new Event('input'));
             const pinned=left()===before;
             slider.dispatchEvent(new PointerEvent('pointerup',{bubbles:true}));
             const moved=left()>innerWidth/2&&scene.state.x===22;
             const speeds=[...panel.querySelectorAll('[data-rate]')];
             return pinned&&moved&&speeds.length===3&&speeds.every(b=>{
                b.click();
                return b.getAttribute('aria-pressed')==='true'&&scene.video.playbackRate===Number(b.dataset.rate)
             })
          })()
          """);
        data.Add("positionAndRate="+controls);
        ok&=controls=="true";
        if(report!=null)File.WriteAllLines(report,data.Append("ok="+ok));
        done=true;intentionalClose=true;Result=ok?0:1;Close();
    }
    static void WriteSilentWav(string path,int durationMs=650)
    {
        int sampleRate=22050,samples=sampleRate*durationMs/1000,dataBytes=samples*2;
        using var fs=File.Create(path);
        using var bw=new BinaryWriter(fs);
        bw.Write("RIFF"u8);bw.Write(36+dataBytes);bw.Write("WAVEfmt "u8);
        bw.Write(16);bw.Write((short)1);bw.Write((short)1);
        bw.Write(sampleRate);bw.Write(sampleRate*2);bw.Write((short)2);bw.Write((short)16);
        bw.Write("data"u8);bw.Write(dataBytes);
        for(int i=0;i<samples;i++)bw.Write((short)0);
    }
    async Task CheckMusic(CoreWebView2 core)
    {
        var log=new List<string>();
        string srcDir=Path.Combine(testMusicDir!,"import_src");
        Directory.CreateDirectory(srcDir);
        string wav1=Path.Combine(srcDir,"夜曲_01.wav"),wav2=Path.Combine(srcDir,"星尘_02.wav");
        WriteSilentWav(wav1,4000);WriteSilentWav(wav2,4500);
        var (count,st1,tracks1)=MusicStore.Import([wav1,wav2],testMusicDir,testMusicCfg);
        await core.ExecuteScriptAsync("document.getElementById('adjust').click()");
        SyncMusic(true);
        await Task.Delay(650);
        string probe1=await core.ExecuteScriptAsync("""
            (()=>{
              const a=Feiye.music.audio;
              return {count:document.getElementById('musicTrack').options.length,
                      track:document.getElementById('musicTrack').value,
                      ready:a.readyState,paused:a.paused,vol:Math.round(a.volume*100)};
            })()
            """);
        log.Add($"imported={count} tracks={string.Join(",",tracks1)} master={audioArbiter.IsMaster}");
        log.Add("play1="+probe1);
        // Mutex 对同一线程可重入，必须在另一线程模拟“第二个窗口”。
        string testMutexName=@"Local\Feiye.AudioMaster.Test."+Environment.ProcessId;
        bool secondBlocked=await Task.Run(()=>{using var other=new AudioArbiter(true,testMutexName);return !other.Evaluate(true);});
        await core.ExecuteScriptAsync("document.getElementById('musicNext').click();document.getElementById('musicVol').value=25;document.getElementById('musicVol').dispatchEvent(new Event('input'))");
        await Task.Delay(550);
        string probe2=await core.ExecuteScriptAsync("""
            (()=>{
              const a=Feiye.music.audio;
              return {track:document.getElementById('musicTrack').value,paused:a.paused,vol:Math.round(a.volume*100)};
            })()
            """);
        log.Add($"dedupSecondBlocked={secondBlocked} play2={probe2}");
        audioArbiter.Release();
        bool handoffSucceeded=await Task.Run(()=>{using var other=new AudioArbiter(true,testMutexName);bool got=other.Evaluate(true);other.Release();return got;});
        SyncMusic(true);
        await Task.Delay(250);
        log.Add($"handoffSucceeded={handoffSucceeded} reclaimedMaster={audioArbiter.IsMaster}");
        using var d1=JsonDocument.Parse(probe1);using var d2=JsonDocument.Parse(probe2);
        bool ok=count==2&&audioArbiter.IsMaster&&secondBlocked&&handoffSucceeded
            &&d1.RootElement.GetProperty("count").GetInt32()==2
            &&!d1.RootElement.GetProperty("paused").GetBoolean()
            &&d2.RootElement.GetProperty("track").GetString()=="星尘_02.wav"
            &&d2.RootElement.GetProperty("vol").GetInt32()==25;
        log.Add("ok="+ok);
        if(report!=null){
            File.WriteAllLines(report,log);
            using var stream=File.Create(report+".png");
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
        }
        done=true;intentionalClose=true;Result=ok?0:1;Close();
    }
}
