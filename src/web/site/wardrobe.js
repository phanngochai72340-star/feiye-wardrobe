(() => {
'use strict';
const $=id=>document.getElementById(id);
const bridge=window.chrome?.webview;
const query=new URLSearchParams(location.search);
const mode=query.get('mode')||'preview';
const plain=['wall','chat','clean'].includes(mode);
let hideTimer,started=false,previousX=null,syncTimer=null,activeChat=false,activeWall=false,dropTimer=null;
let pendingStrength=false;
let liveSync=query.has('test')?true:Feiye.get('live-sync',true),strength=30;
const defaults={look:'B',x:71,size:100,auto:true,light:100,vignette:45,rate:1,rounds:2,dust:true,codex:false,playing:!matchMedia('(prefers-reduced-motion:reduce)').matches};
const initial={...defaults,...(query.has('test')?{}:Feiye.get('wardrobe',{}))};
if(query.has('look'))initial.look=query.get('look');
if(mode==='chat'&&!Feiye.get('wardrobe',null)){initial.x=81;initial.light=119}
if(mode==='clean')initial.x=50;
const scene=window.scene=Feiye.create($('stage'),initial);
const post=data=>bridge?.postMessage(data);
if(plain){document.body.classList.add('plain');$('ui').hidden=true}
if(!bridge){$('actions').hidden=true;$('workbar').hidden=true;$('offline').hidden=false;$('chatGroup').hidden=true;$('musicGroup').hidden=true;$('musicQuick').hidden=true;$('syncRow').hidden=true}
function toast(text){$('toast').textContent=text;clearTimeout(hideTimer);hideTimer=setTimeout(()=>$('toast').textContent='',3200)}
function focus(active){
 if(active&&previousX===null){previousX=scene.state.x;scene.patch({x:50},'focus')}
 if(!active&&previousX!==null){let restore=previousX;previousX=null;scene.patch({x:restore},'focus')}
 document.body.classList.toggle('clean',active);$('ui').inert=active;
 if(active){panel(false);toast('轻点画面或按 Esc 返回')}
 else $('toast').textContent='';
}
function panel(on){
 const changed=$('panel').hidden===on;
 $('panel').hidden=!on;$('adjust').setAttribute('aria-expanded',String(on));
 document.body.classList.toggle('adjusting',on);
 document.querySelector('main').inert=on;document.querySelector('footer').inert=on;
 if(changed&&on){$('panel').scrollTop=0;$('close').focus({preventScroll:true})}
 if(changed&&!on&&!document.body.classList.contains('clean'))$('adjust').focus({preventScroll:true})
}
function pick(id){scene.patch({look:id,auto:false})}
const choices=[];
Feiye.looks.forEach((l,i)=>{
 let b=document.createElement('button');b.className='choice';b.title=l.id+' · '+l.name+'  ('+(i+1)+')';
 b.dataset.look=l.id;
 b.setAttribute('aria-label',l.id+' '+l.name);b.setAttribute('aria-pressed','false');
 let p=document.createElement('img');p.alt='';p.draggable=false;p.src=Feiye.url(l.id,'png');
 let k=document.createElement('b');k.textContent=l.id;
 b.append(p,k);b.onclick=()=>pick(l.id);
 $('lineup').append(b);choices.push(b)
});
const formats={x:v=>v+'%',size:v=>v+'%',light:v=>v+'%',vignette:v=>v+'%',rate:v=>v.toFixed(2)+'×',rounds:v=>v+' 次'};
for(let k in formats)$(k).oninput=()=>scene.patch({[k]:Number($(k).value)});
$('adjust').onclick=()=>panel($('panel').hidden);
$('close').onclick=()=>panel(false);
$('reset').onclick=()=>{previousX=null;scene.patch(defaults);setStrength(30);toast('已恢复默认画面设置')};
$('dust').onchange=()=>scene.patch({dust:$('dust').checked});
$('codexChat').onchange=()=>scene.patch({codex:$('codexChat').checked});
$('liveSync').checked=liveSync;
$('liveSync').onchange=()=>{liveSync=$('liveSync').checked;clearTimeout(syncTimer);if(!query.has('test'))Feiye.set('live-sync',liveSync);if(liveSync){flushStrength();if(activeChat||activeWall)pushLive(true)}};
function setStrength(val){
 strength=Math.min(55,Math.max(12,Math.round(Number(val)||30)));
 $('strength').value=strength;$('strengthV').textContent=strength+'%';
 document.querySelectorAll('[data-strength]').forEach(b=>b.setAttribute('aria-pressed',String(Number(b.dataset.strength)===strength)));
 if(bridge&&started&&!query.has('test')){pendingStrength=!liveSync;if(liveSync)post({kind:'strength',value:strength})}
}
$('strength').oninput=()=>setStrength($('strength').value);
document.querySelectorAll('[data-strength]').forEach(b=>b.onclick=()=>setStrength(b.dataset.strength));
document.querySelectorAll('[data-x]').forEach(b=>b.onclick=()=>{previousX=null;scene.patch({x:Number(b.dataset.x)})});
setStrength(strength);
$('cycle').onclick=()=>scene.patch({auto:!scene.state.auto});
$('playing').onclick=()=>scene.patch({playing:!scene.state.playing});
$('focus').onclick=e=>{e.stopPropagation();focus(true)};
document.body.onclick=e=>{
 if(plain)return;
 if(document.body.classList.contains('clean'))return focus(false);
 if(!$('panel').contains(e.target)&&!$('adjust').contains(e.target))panel(false)
};
document.querySelectorAll('[data-mode]').forEach(node=>node.addEventListener('click',ev=>{
 if(node.dataset.mode==='chat')flushStrength();
 post({kind:'launch',mode:node.dataset.mode,pickDir:!!ev.shiftKey,settings:{...scene.state,x:previousX??scene.state.x}})
}));
$('workPick').onclick=()=>post({kind:'chooseWorkspace'});
$('workSelect').onchange=()=>{if($('workSelect').value)post({kind:'selectWorkspace',path:$('workSelect').value})};
function renderWorkspace(current,recent){
 const sel=$('workSelect');
 sel.innerHTML='';
 const list=Array.isArray(recent)&&recent.length?recent:(current?[current]:[]);
 for(const dir of list){
  const op=document.createElement('option');
  op.value=dir;
  const parts=dir.replace(/\\+$/,'').split('\\');
  op.textContent=parts.length>2?('…\\'+parts.slice(-2).join('\\')):dir;
  op.title=dir;
  sel.append(op);
 }
 if(current){sel.value=current;sel.title='当前终端默认工作目录：'+current}
}
renderWorkspace('当前用户主目录',['当前用户主目录']);

if(!plain&&bridge){
 const stopDrop=()=>{clearTimeout(dropTimer);document.body.classList.remove('dropping')};
 for(const evName of ['dragenter','dragover']){
  window.addEventListener(evName,ev=>{
   ev.preventDefault();ev.stopPropagation();
   if(!Array.from(ev.dataTransfer?.types||[]).includes('Files'))return;
   ev.dataTransfer.dropEffect='copy';
   document.body.classList.add('dropping');
   clearTimeout(dropTimer);dropTimer=setTimeout(stopDrop,1200);
  },true);
 }
 window.addEventListener('dragleave',ev=>{
  if(!ev.relatedTarget||ev.clientX<=0||ev.clientY<=0||ev.clientX>=innerWidth||ev.clientY>=innerHeight)stopDrop();
 },true);
 window.addEventListener('dragend',stopDrop,true);
 window.addEventListener('drop',ev=>{
  ev.preventDefault();ev.stopImmediatePropagation();stopDrop();
  const files=Array.from(ev.dataTransfer?.files||[]);
  if(files.length&&typeof bridge.postMessageWithAdditionalObjects==='function'){
   bridge.postMessageWithAdditionalObjects({kind:'previewDrop'},files);
  }
 },true);
}

document.querySelectorAll('[data-stop]').forEach(node=>node.addEventListener('click',()=>{
 post({kind:'stop',mode:node.dataset.stop})
}));
$('applyNow').onclick=()=>{pushLive(true);toast('已同步到运行中的背景')};
function flushStrength(){
 if(pendingStrength){pendingStrength=false;post({kind:'strength',value:strength})}
}
function pushLive(immediate=false){
 flushStrength();
 if(!bridge||(!activeChat&&!activeWall)||query.has('test'))return;
 clearTimeout(syncTimer);
 syncTimer=setTimeout(()=>post({kind:'sync',settings:{...scene.state,x:previousX??scene.state.x}}),immediate?0:140);
}
window.addEventListener('keydown',e=>{
 if(plain||e.ctrlKey||e.metaKey||e.altKey)return;
 if(e.key==='Escape'){focus(false);panel(false);return}
 if(['INPUT','SELECT'].includes(e.target.tagName)||e.isComposing)return;
 if(e.code==='KeyF')focus(!document.body.classList.contains('clean'));
 else if(e.key==='ArrowLeft'||e.key==='ArrowRight'){e.preventDefault();scene.patch({auto:false});scene.step(e.key==='ArrowLeft'?-1:1)}
 else if(/^[1-5]$/.test(e.key))pick(Feiye.looks[Number(e.key)-1].id);
 else if(e.key===' '&&e.target.tagName!=='BUTTON'){e.preventDefault();$('playing').click()}
});
function sync(st,failed,reason){
 const index=Feiye.looks.findIndex(l=>l.id===st.look),l=Feiye.looks[index];
 document.documentElement.style.setProperty('--accent',l.tone);
 $('title').textContent=l.name;$('note').textContent=l.note;$('mark').textContent=l.en;
 $('num').textContent='0'+(index+1)+' / 05';
 choices.forEach((b,i)=>{b.classList.toggle('active',index===i);b.setAttribute('aria-pressed',String(index===i))});
 $('playlabel').textContent=st.playing?'暂停':'播放';
 $('playing').setAttribute('aria-label',$('playlabel').textContent);
 $('playpath').setAttribute('d',st.playing?'M8 5V19M16 5V19':'M7 4L19 12L7 20Z');
 $('cycle').setAttribute('aria-pressed',String(st.auto));$('autolabel').textContent=st.auto?'自动换装':'已固定';
 for(let k in formats){$(k).value=st[k];$(k+'V').textContent=formats[k](st[k])}
 document.querySelectorAll('[data-x]').forEach(b=>b.setAttribute('aria-pressed',String(Math.abs(Number(b.dataset.x)-st.x)<=1)));
 $('dust').checked=st.dust;$('codexChat').checked=!!st.codex;
 $('warn').hidden=!failed;$('warn').textContent=failed?'视频暂不可用，当前显示高清定妆图。':'';
 const persisted={...st,x:previousX??st.x};
 if(!plain&&started&&!query.has('test')&&['manual','user'].includes(reason)){
  Feiye.set('wardrobe',persisted);
  post({kind:'save',settings:persisted});
 }
 if(bridge&&started){
  if(plain||reason==='error')post({kind:'state',settings:st,failed});
  if(!plain&&liveSync&&(activeChat||activeWall)&&['manual','user'].includes(reason))pushLive(false)
 }
}
Feiye.bindPanel(scene,$('x'),'leftsubject');
Feiye.bindMusicUI(post,$('musicQuick'));
scene.subscribe(sync);
if(bridge)bridge.addEventListener('message',e=>{
 const m=e.data;
 switch(m.kind){
 case 'toast':toast(m.text);break;
 case 'workspace':renderWorkspace(m.current,m.recent);break;
 case 'music':Feiye.music.apply(m,post);break;
 case 'strength':if(pendingStrength)break;strength=Math.min(55,Math.max(12,Math.round(Number(m.value)||30)));$('strength').value=strength;$('strengthV').textContent=strength+'%';document.querySelectorAll('[data-strength]').forEach(b=>b.setAttribute('aria-pressed',String(Number(b.dataset.strength)===strength)));break;
 case 'running':
  activeChat=!!m.chat;activeWall=!!m.wall;
  for(let key of ['chat','wall']){
   let b=document.querySelector('[data-mode="'+key+'"]');
   const mounted=key==='wall'?m.wallMounted:m.chatAttached;
   b.classList.toggle('running',!!mounted);b.classList.toggle('waiting',!!m[key]&&!mounted);
   b.title=mounted?'正在运行。点击应用当前造型，在「画面」中退出。':
     m[key]?(key==='chat'?(m.chatHidden?'聊天背景已隐藏':'等待匹配的前台窗口'):'壁纸已隐藏或正在连接桌面。点击可重新应用。'):'启动动态背景';
   document.querySelector('[data-stop="'+key+'"]').hidden=!m[key];
  }
  $('running').hidden=!m.wall&&!m.chat;
  break;
 case 'settings':
  if(!plain&&!query.has('test')&&m.settings)Feiye.set('wardrobe',m.settings);
  scene.patch(m.settings,'host');
  break;
 case 'visible':scene.view(m.value);break;
 case 'step':scene.step(m.by||1);break;
 }
});
window.wallpaperPropertyListener={applyUserProperties(p){
 const obj={};if(p.look)obj.look=Feiye.looks[p.look.value]?.id||'B';
 if(p.x)obj.x=p.x.value;if(p.brightness)obj.light=p.brightness.value;if(p.auto)obj.auto=p.auto.value;
 if(p.dust)obj.dust=p.dust.value;scene.patch(obj)
}};
window.wallpaperPlaybackListener={onPlaybackChanged(e){scene.view(!e.isPaused)}};
started=true;post({kind:'ready',settings:scene.state});
})();
