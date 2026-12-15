(() => {
'use strict';
const looks = [
 {id:'B',name:'黑天鹅',en:'Velvet',note:'黑丝绒与一滴红宝石，藏在紫色的光里。',tone:'#f2bfd6',bg:'#110f1c',rim:'#593052',halo:'#463567',fade:10},
 {id:'H2',name:'玄金夜宴',en:'Gilt',note:'金凤垂在耳边，笑起来有两个浅浅的酒窝。',tone:'#f0cb9a',bg:'#151014',rim:'#432f2c',halo:'#715037',fade:7},
 {id:'A',name:'午夜来信',en:'Midnight',note:'松一松领带，越过镜框看你一眼。',tone:'#c6d9ff',bg:'#0c101b',rim:'#383654',halo:'#293f66',fade:10},
 {id:'D',name:'翡翠夜曲',en:'Jade',note:'玉兰绣在裙上，耳边一抹翡翠映着灯。',tone:'#afe6d4',bg:'#0c1518',rim:'#1d4642',halo:'#574b3a',fade:13},
 {id:'E',name:'绯红',en:'Garnet',note:'酒红色的缎面，随脚步泛起一道柔光。',tone:'#f4b2bd',bg:'#110d16',rim:'#492532',halo:'#393246',fade:13}
];
const clamp=(number,min,max)=>Math.min(Math.max(number,min),max);
const valid=key=>looks.some(look=>look.id===key);
const preference=matchMedia('(prefers-reduced-motion: reduce)');
const base=new URL('.',document.currentScript.src).href;
const url=(id,ext)=>base+'media/'+id+'.'+ext;
const get=(key,fallback)=>{try{return JSON.parse(localStorage.getItem('feiye-'+key))??fallback}catch{return fallback}};
const set=(key,value)=>{try{localStorage.setItem('feiye-'+key,JSON.stringify(value))}catch{}};
const defaults={look:'B',auto:true,playing:!preference.matches,x:71,size:100,light:100,vignette:45,dust:true,codex:false,rate:1,rounds:2};
const limits={x:[12,88],size:[75,128],light:[35,140],vignette:[0,100],rate:[.5,1.25],rounds:[1,8]};
function normalize(current,change){
 const result={...current};
 for(const key of Object.keys(defaults)){
   const value=change?.[key];
   if(typeof value!==typeof defaults[key])continue;
   if(key==='look'&&!valid(value))continue;
   if(typeof value==='number'){
     if(!Number.isFinite(value))continue;
     result[key]=clamp(key==='rate'?value:Math.round(value),...limits[key]);
   }else result[key]=value;
 }
 return result
}
function create(el,opts={}){
 let state=normalize(defaults,opts);
 let current=null,pending=null,queued=null,cycles=0,tick=0,active=true,shown=!document.hidden;
 const unavailable=new Set();let recoveryTimer=0,stallTime=0,stallAt=0;
 let failed=false,oldFade=null,transition=0,viewTimer=0,dustMade=false;
 const listeners=new Set();
 const publish=(reason='media')=>listeners.forEach(fn=>fn({...state},failed,reason));
 const shouldPlay=()=>state.playing&&active&&shown;
 const motion=()=>shouldPlay()&&!preference.matches;
 const node=(type,cls)=>{const item=document.createElement(type);item.className=cls;return item};
 const haze=node('div','fy-haze'),wash=node('canvas','fy-wash'),dust=node('div','fy-dust'),veil=node('div','fy-veil');
 el.classList.add('fy-stage');
 wash.width=192;wash.height=96;
 const paint=wash.getContext('2d',{alpha:false});
 function mix(media){
   const width=media.videoWidth||media.naturalWidth,height=media.videoHeight||media.naturalHeight;
   if(!width||!height||!paint)return;
   const sample=Math.max(4,Math.round(width*.034));
   try{
     paint.drawImage(media,0,0,sample,height,0,0,64,96);
     paint.drawImage(media,0,0,width,height,64,0,64,96);
     paint.drawImage(media,width-sample,0,sample,height,128,0,64,96);
     wash.classList.add('filled');
   }catch{wash.classList.remove('filled')}
 }
 function populateDust(){
   if(dustMade)return;
   dustMade=true;
   let seed=714;
   const random=()=>{seed=(seed*16807)%2147483647;return seed/2147483647};
   for(let index=0;index<20;index++){
     const point=node('i','');
     point.style.cssText='--r:'+(1+random()*2.5)+'px;--t:'+(13+random()*23)+'s;--dx:'+((random()-.5)*12)+'vw;--s:'+(-34*random())+'s;--a:'+(random()*.31+.08)+';left:'+(random()*100)+'%;top:'+(10+random()*95)+'%;';
     dust.append(point)
   }
 }
 el.append(haze,wash,dust,veil);
 function theme(id){
   const look=looks.find(item=>item.id===id);
   for(const [key,value] of Object.entries({bg:look.bg,rim:look.rim,halo:look.halo,tone:look.tone,edge:look.fade+'%'}))el.style.setProperty('--'+key,value);
 }
 function layout(){
   const box=el.getBoundingClientRect(),ratio=box.width/Math.max(1,box.height);
   const scale=Math.min(state.size/100,Math.max(.75,ratio*1.93));
   const inset=Math.min(.5,scale*.286/Math.max(ratio,.1));
   const position=clamp(state.x/100,inset,1-inset);
   el.style.setProperty('--x',(position*100).toFixed(3)+'%');
   el.style.setProperty('--size',(scale*100).toFixed(2)+'%');
   el.style.setProperty('--light',String(state.light/100));
   el.style.setProperty('--vig',String(state.vignette/100));
   el.classList.toggle('fy-small',scale<.999);
   el.classList.toggle('fy-dark',!state.dust);
   if(state.dust&&!preference.matches)populateDust();
 }
 function retire(slot){
   if(!slot||slot.retired)return;
   slot.retired=true;clearTimeout(slot.failTimer);slot.root.remove();
   slot.video.pause();slot.video.removeAttribute('src');slot.video.load();
   slot.still.removeAttribute('src')
 }
 function retry(slot){
   if(slot.retired||slot!==current||!shouldPlay()||slot.video.error)return;
   slot.video.play().catch(error=>{
     if(!slot.retired&&slot===current&&shouldPlay()&&error.name!=='AbortError')fallback(slot)
   })
 }
 function playback(){
   el.classList.toggle('fy-pause',!shouldPlay());
   clearTimeout(recoveryTimer);
   if(current?.broken&&state.auto&&shouldPlay()&&!pending){
     const failedSlot=current;
     recoveryTimer=setTimeout(()=>{
       if(current!==failedSlot||pending||!shouldPlay()||!state.auto||!current.broken)return;
       for(let n=1;n<=looks.length;n++){
         const id=neighbor(n);
         if(!unavailable.has(id)){change(id,'rotation');return}
       }
       publish('error')
     },Math.max(1500,3500/state.rate))
   }
   if(!current)return;
   const video=current.video;
   if(video.playbackRate!==state.rate)video.playbackRate=state.rate;
   if(!shouldPlay()||current.warming){video.pause();return}
   if(video.paused&&!current.broken)retry(current)
 }
 function stopFade(){
   transition++;
   oldFade?.cancel();oldFade=null;
   current?.root.getAnimations().forEach(animation=>animation.cancel());
   veil.getAnimations().forEach(animation=>animation.cancel());
 }
 function replace(slot){
   if(slot.retired||pending!==slot)return;
   const previous=current;
   current=slot;pending=null;cycles=0;tick=0;
   if(!previous){
     // 首次布局时先呈现首帧。字体、缩略图和舞台合成就绪后再启动视频时钟。
     slot.warming=true;
     const begin=()=>{
       if(!slot.warming)return;
       slot.warming=false;
       if(current===slot&&!slot.retired)playback()
     };
     const warm=()=>{
       if(slot.retired||!slot.warming)return;
       const thumbs=[...document.querySelectorAll('#lineup img')];
       Promise.allSettled([document.fonts.ready,...thumbs.map(p=>p.decode())])
         .then(()=>requestAnimationFrame(()=>requestAnimationFrame(begin)))
     };
     slot.video.addEventListener('loadeddata',warm,{once:true});
     setTimeout(begin,450)
   }
   if(previous&&previous!==slot)retire(previous);
   theme(slot.id);failed=slot.broken;
   if(!slot.root.isConnected)el.insertBefore(slot.root,dust);
   if(slot.ready&&!slot.broken){
     slot.still.hidden=true;slot.video.classList.add('ready');mix(slot.video);
   }else if(slot.still.complete)mix(slot.still);
   slot.root.classList.add('on');
   if(previous&&motion())slot.root.animate([softFocus,sharp],{duration:175,easing:'ease-out'});
   playback();publish('media')
 }
 // 两侧在相同亮度和轻微失焦处交接。任何时刻都只合成一张脸。
 const sharp={opacity:1,filter:'brightness(var(--light)) blur(0px)'};
 const softFocus={opacity:.74,filter:'brightness(var(--light)) blur(4px)'};
 function commit(slot){
   if(slot.retired||slot!==pending||slot.staging)return;
   slot.staging=true;
   if(!current||!motion()){replace(slot);return}
   stopFade();
   const epoch=transition;
   veil.animate([{opacity:0},{opacity:.07,offset:.39},{opacity:0}],{duration:285,easing:'ease-in-out'});
   oldFade=current.root.animate([sharp,softFocus],{duration:110,easing:'ease-in',fill:'forwards'});
   oldFade.finished.then(()=>{if(epoch===transition){oldFade=null;replace(slot)}}).catch(()=>{});
   setTimeout(()=>{if(epoch===transition&&pending===slot)replace(slot)},230)
 }
 function fallback(slot){
   if(slot.retired||slot.broken)return;
   unavailable.add(slot.id);slot.broken=true;clearTimeout(slot.failTimer);slot.video.pause();
   slot.video.classList.remove('ready');
   slot.still.hidden=false;slot.still.src=url(slot.id,'png');
   const show=()=>{
     if(slot.retired||!slot.broken)return;
     slot.posterReady=true;
     if(slot===pending&&slot.still.naturalWidth)commit(slot);
     else if(slot===pending){
       retire(slot);pending=null;state.look=current.id;failed=true;current.video.loop=true;playback();publish('error')
     }
   };
   slot.still.decode().then(show,show);
   if(slot===current){failed=true;playback();publish('error')}
 }
 function build(id){
   const root=node('div','fy-person'),still=node('img',''),video=node('video','');
   root.dataset.id=id;
   still.alt='';still.draggable=false;still.decoding='async';still.hidden=true;
   video.muted=true;video.defaultMuted=true;video.playsInline=true;video.preload='auto';video.loop=true;
   video.disablePictureInPicture=true;video.disableRemotePlayback=true;video.setAttribute('aria-hidden','true');
   video.playbackRate=state.rate;
   root.append(still,video);
   const slot={root,still,video,id,ready:false,broken:false,retired:false,staging:false,failTimer:0};
   still.addEventListener('load',()=>{if(!slot.retired&&slot===current&&!still.hidden)mix(still)});
   video.addEventListener('loadeddata',()=>{
     if(slot.retired)return;
     unavailable.delete(id);slot.ready=true;clearTimeout(slot.failTimer);slot.broken=false;
     if(slot===pending)commit(slot);
     else if(slot===current){still.hidden=true;video.classList.add('ready');mix(video);failed=false;playback();publish('media')}
   });
   video.addEventListener('error',()=>fallback(slot));
   video.addEventListener('ended',()=>{
     if(slot!==current||pending||slot.retired||slot.broken)return;
     if(state.auto&&shouldPlay())step(1,'rotation');
     else {video.loop=true;playback()}
   });
   video.addEventListener('timeupdate',()=>{
     if(slot!==current||slot.retired||pending||!state.auto||!shouldPlay()||slot.broken)return;
     const time=video.currentTime;
     if(tick>video.duration*.72&&time<video.duration*.28)cycles++;
     tick=time;
     if(cycles>=state.rounds){step(1,'rotation');return}
     if(cycles===state.rounds-1&&video.duration-time<1.15*state.rate){
       if(!queued)queued=build(neighbor(1));
       // 在最后一轮播放到末尾时直接切换，避免先回到第一帧再切走。
       if(queued.ready)video.loop=false;
     }
   });
   slot.failTimer=setTimeout(()=>{if(!slot.ready)fallback(slot)},8000);
   video.src=url(id,'mp4');video.load();
   return slot
 }
 function change(id,reason='manual'){
   if(!valid(id))return;
   if(reason==='manual'||reason==='user')unavailable.delete(id);
   if(pending?.id===id)return;
   stopFade();
   if(pending){retire(pending);pending=null}
   state.look=id;cycles=0;tick=0;
   if(current?.id===id&&!current.broken){retire(queued);queued=null;current.video.loop=true;playback();publish(reason);return}
   if(queued&&queued.id!==id){retire(queued);queued=null}
   const slot=queued||build(id);
   queued=null;pending=slot;
   if(!current){
     theme(id);slot.still.src=url(id,'png');slot.still.hidden=false;
     replace(slot)
   }else if(slot.broken&&slot.posterReady&&!slot.still.naturalWidth){
     retire(slot);pending=null;state.look=current.id;failed=true;current.video.loop=true;playback();publish('error');return
   }else if(slot.broken?slot.posterReady:slot.ready)commit(slot);
   publish(reason)
 }
 function neighbor(delta){return looks[(looks.findIndex(look=>look.id===state.look)+delta+looks.length)%looks.length].id}
 function step(delta,reason='manual'){change(neighbor(delta),reason)}
 function patch(data,reason='user'){
   const next=normalize(state,data);
   const changed=Object.keys(defaults).filter(key=>next[key]!==state[key]);
   if(!changed.length){if(current?.broken&&data.look===state.look)change(state.look,reason);return}
   if(changed.includes('auto')||changed.includes('rounds')){
     cycles=0;tick=0;retire(queued);queued=null;
     if(current)current.video.loop=true
   }
   state=next;
   if(changed.some(key=>['x','size','light','vignette','dust'].includes(key)))layout();
   if(changed.includes('look')){change(next.look,reason);return}
   if(!state.playing&&pending?.staging){stopFade();replace(pending)}
   playback();publish(reason)
 }
 function view(value){
   active=Boolean(value);
   if(!shouldPlay()&&pending?.staging){stopFade();replace(pending)}
   playback()
 }
 const observer=new ResizeObserver(()=>{cancelAnimationFrame(viewTimer);viewTimer=requestAnimationFrame(layout)});
 observer.observe(el);
 document.addEventListener('visibilitychange',()=>{shown=!document.hidden;view(active)});
 preference.addEventListener('change',layout);
 // 视频时钟长时间不前进时走同一静图降级逻辑。
 let observed=null;
 setInterval(()=>{
   const now=performance.now();
   if(!current||!shouldPlay()||pending||current.broken||current.warming||observed!==current||
      current.video.seeking||current.video.currentTime!==stallTime){
     observed=current;stallAt=now;stallTime=current?.video.currentTime||0;return
   }
   if(now-stallAt>8000)fallback(current)
 },1500);
 layout();change(state.look,'start');
 return {change,step,patch,view,subscribe:fn=>{listeners.add(fn);fn({...state},failed,'initial');return ()=>listeners.delete(fn)},
  get state(){return {...state}},get video(){return current?.video},
  get info(){return {look:current?.id,pending:pending?.id,queued:queued?.id,cycles,failed,visible:active,shown}}}
}
// 拖动位置滑杆时保持面板原位，松开后才切换到人物另一侧。
function bindPanel(scene,slider,sideClass,afterMove){
 let dragging=false;
 const side=()=>{
   if(dragging)return;
   document.body.classList.toggle('centered',Math.abs(scene.state.x-50)<9);
   const left=scene.state.x<50;
   if(left===document.body.classList.contains(sideClass))return;
   document.body.classList.toggle(sideClass,left);afterMove?.()
 };
 const finish=()=>{if(dragging){dragging=false;side()}};
 slider.addEventListener('pointerdown',()=>{dragging=true});
 for(const event of ['pointerup','pointercancel','blur'])window.addEventListener(event,finish);
 const rates=[...document.querySelectorAll('[data-rate]')];
 rates.forEach(b=>b.onclick=()=>scene.patch({rate:Number(b.dataset.rate)}));
 scene.subscribe(s=>{
   side();
   rates.forEach(b=>b.setAttribute('aria-pressed',String(Math.abs(s.rate-Number(b.dataset.rate))<.001)))
 })
}
// 全局共享氛围音乐播放器（仅当宿主授予 master 音频权时输出声音，防止多窗口叠音）。
const music=(()=>{
 const audio=new Audio();
 audio.preload='auto';
 let info={playing:false,volume:45,current:'',singleLoop:false,tracks:[],master:false};
 let loaded='',epoch=0,send=null,clockTimer=null;
 function sendPosition(){
   if(info.master&&info.playing&&!audio.paused&&audio.readyState>=2)
     send?.({kind:'musicClock',track:info.current,seconds:audio.currentTime})
 }
 window.addEventListener('pagehide',sendPosition);
 const subs=new Set();
 const emit=()=>subs.forEach(fn=>fn({...info,tracks:[...(info.tracks||[])]}));
 function apply(m,post){
   const prev=info;
   send=post;
   info={
     playing:!!m.playing,
     volume:clamp(Math.round(Number(m.volume??45)),0,100),
     current:String(m.current||''),
     singleLoop:!!m.singleLoop,
     tracks:Array.isArray(m.tracks)?m.tracks:[],
     master:!!m.master
   };
   audio.volume=info.volume/100;
   audio.loop=info.singleLoop||info.tracks.length<=1;
   audio.onended=()=>{if(info.master&&info.playing&&!audio.loop)post?.({kind:'musicNext'})};
   if(info.master&&info.playing&&info.current){
     if(!clockTimer)clockTimer=setInterval(sendPosition,120);
     const target='https://music.feiye.invalid/'+encodeURIComponent(info.current);
     if(loaded!==target||!prev.master||!prev.playing||audio.error){
       const token=++epoch;
       const fail=()=>{
         if(token!==epoch||!info.master||!info.playing)return;
         epoch++;info.playing=false;loaded='';audio.pause();emit();
         post?.({kind:'musicFailed',track:info.current})
       };
       audio.onerror=fail;
       const play=()=>{
         if(token!==epoch)return;
         const resume=Number(m.position)||0;
         if(resume>0&&Number.isFinite(audio.duration))audio.currentTime=resume%audio.duration;
         audio.play().catch(e=>{if(e.name!=='AbortError')fail()})
       };
       audio.onloadedmetadata=null;
       if(loaded!==target||audio.error){loaded=target;audio.src=target}
       if(audio.readyState>=1)play();
       else audio.onloadedmetadata=play
     }
   }else{
     epoch++;clearInterval(clockTimer);clockTimer=null;
     audio.onloadedmetadata=null;audio.onerror=null;
     if(!audio.paused)audio.pause();
   }
   emit()
 }
 return {audio,apply,get state(){return {...info}},subscribe:fn=>{subs.add(fn);fn({...info,tracks:[...(info.tracks||[])]});return ()=>subs.delete(fn)}}
})();
function bindMusicUI(post,quickBtn){
 const $=id=>document.getElementById(id);
 const sel=$('musicTrack'),vol=$('musicVol'),volV=$('musicVolV'),tog=$('musicToggle'),prev=$('musicPrev'),next=$('musicNext'),loop=$('musicLoop'),imp=$('musicImport'),rem=$('musicRemove');
 if(!sel)return;
 imp.onclick=()=>post?.({kind:'musicImport'});
 tog.onclick=()=>post?.({kind:'musicToggle'});
 prev.onclick=()=>post?.({kind:'musicPrev'});
 next.onclick=()=>post?.({kind:'musicNext'});
 loop.onclick=()=>post?.({kind:'musicLoop'});
 rem.onclick=()=>post?.({kind:'musicRemove'});
 sel.onchange=()=>{if(sel.value)post?.({kind:'musicSelect',track:sel.value})};
 vol.oninput=()=>{volV.textContent=vol.value+'%';post?.({kind:'musicVolume',value:Number(vol.value)})};
 if(quickBtn)quickBtn.onclick=()=>post?.({kind:'musicToggle'});
 music.subscribe(m=>{
   const has=m.tracks.length>0;
   sel.innerHTML='';
   if(!has){
     const op=document.createElement('option');op.value='';op.textContent='未导入音乐（点右侧导入）';sel.append(op);
   }else{
     for(const name of m.tracks){
       const op=document.createElement('option');op.value=name;op.textContent=name.replace(/\.[^.]+$/,'');sel.append(op);
     }
     sel.value=m.current||m.tracks[0];
   }
   sel.disabled=!has;prev.disabled=m.tracks.length<2;next.disabled=m.tracks.length<2;rem.disabled=!has;
   tog.textContent=!has?'导入播放':(m.playing?'暂停':'播放');
   tog.setAttribute('aria-pressed',String(has&&m.playing));
   loop.textContent=m.singleLoop?'单曲':'列表';
   loop.setAttribute('aria-pressed',String(m.singleLoop));
   vol.value=m.volume;volV.textContent=m.volume+'%';
   if(quickBtn){
     quickBtn.classList.toggle('on',has&&m.playing);
     quickBtn.title=!has?'氛围音乐（点击导入本地音频）':((m.playing?'正在播放：':'已暂停：')+m.current);
   }
 });
}
window.Feiye={looks,create,get,set,url,normalize,defaults,bindPanel,music,bindMusicUI};
})();
