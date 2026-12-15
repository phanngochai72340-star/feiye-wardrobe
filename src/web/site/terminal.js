(() => {
'use strict';
const $=id=>document.getElementById(id);
const channel=window.chrome?.webview;
const post=m=>channel?.postMessage(m);
const q=new URLSearchParams(location.search);
const rawMode=q.get('mode');
const kind=(rawMode==='claude'||rawMode==='agy')?rawMode:'codex';
$('name').textContent=kind==='claude'?'Claude Code':kind==='agy'?'Antigravity CLI':'Codex CLI';
const testing=q.has('test');
const opts=testing?{}:Feiye.get('wardrobe',{});
const ttyOpts=testing?{}:Feiye.get('tty-scene-'+kind,Feiye.get('tty-scene',{}));
const ttyDefaults={x:84,size:100,light:94,vignette:45,rate:1,dust:true};
function mergeTerminalScene(base){
 return {...base,x:ttyOpts.x??84,light:ttyOpts.light??94,...ttyOpts};
}
const scene=window.scene=Feiye.create($('bg'),mergeTerminalScene(opts));
let fontSize=testing?16:Feiye.get('font-size',16),space=testing?true:Feiye.get('space',true),shade=testing?1:Feiye.get('dim',1);
let canInput=false,dragTimer;
let started=false,timeout=null,pending=false,panelReady=false;
const term=new Terminal({
  cursorBlink:true,cursorStyle:'bar',scrollback:10000,allowTransparency:true,allowProposedApi:true,
  fontFamily:'"Cascadia Mono", Consolas, "Microsoft YaHei UI", monospace',fontSize,lineHeight:1.18,
  windowsPty:{backend:'conpty',buildNumber:22621},rightClickSelectsWord:false,
  theme:{background:'#00000000',foreground:'#f5f3f9',cursor:'#ffd3e9',cursorAccent:'#221725',
   selectionBackground:'#c495b680',black:'#272337',red:'#ffa0a3',green:'#8de2b4',yellow:'#ffdf97',blue:'#91bfff',magenta:'#e3acfc',
   cyan:'#85d9ee',white:'#ebe6ee',brightBlack:'#a6a2b7',brightRed:'#ffb5b5',brightGreen:'#b7f2d5',brightYellow:'#ffe5ae',brightBlue:'#bed9ff',brightMagenta:'#ffd0f3',brightCyan:'#aff8ff',brightWhite:'#ffffff'}
});
const fit=new FitAddon.FitAddon();term.loadAddon(fit);
const unicode=new Unicode11Addon.Unicode11Addon();term.loadAddon(unicode);term.unicode.activeVersion='11';
term.open($('tty'));term.focus();
if(q.get('test')==='1'){
 window.feiyeDiagnostic=()=>{
  const b=term.buffer.active;
  let output='';for(let i=0;i<b.length;i++)output+=b.getLine(i)?.translateToString(true)+'\n';
  return {cols:term.cols,rows:term.rows,version:output.match(/\d+\.\d+\.\d+/)?.[0]||'',look:scene.state.look,media:scene.video.readyState};
 };
}
function notice(text,keep=false,canRestart=false){clearTimeout(timeout);$('status').hidden=false;$('statusText').textContent=text;$('trestart').hidden=!canRestart;if(!keep)timeout=setTimeout(()=>$('status').hidden=true,2400)}
function stopDrop(){
 clearTimeout(dragTimer);document.body.classList.remove('dropping');
}
function captureDrag(event){
 event.preventDefault();event.stopPropagation();
 let files=Array.from(event.dataTransfer?.types||[]).includes('Files');
 if(!files||!canInput){if(event.dataTransfer)event.dataTransfer.dropEffect='none';stopDrop();return}
 event.dataTransfer.dropEffect='copy';document.body.classList.add('dropping');
 clearTimeout(dragTimer);dragTimer=setTimeout(stopDrop,1200)
}
for(const type of ['dragenter','dragover'])window.addEventListener(type,captureDrag,true);
window.addEventListener('dragleave',event=>{
 if(!event.relatedTarget||event.clientX<=0||event.clientY<=0||event.clientX>=innerWidth||event.clientY>=innerHeight)stopDrop()
},true);
window.addEventListener('dragend',stopDrop,true);
window.addEventListener('drop',event=>{
 event.preventDefault();event.stopImmediatePropagation();stopDrop();
 if(!canInput)return;
 const files=Array.from(event.dataTransfer?.files||[]);
 if(!files.length){notice('请从资源管理器拖入本地文件，或使用「选文件」。');return}
 try{
  if(typeof channel?.postMessageWithAdditionalObjects!=='function')throw new Error('file bridge');
  channel.postMessageWithAdditionalObjects({kind:'fileDrop'},files)
 }catch{notice('当前拖放源不支持获取路径，请使用「选文件」。')}
},true);
let seq=0,pasteTicket=0;
const receipts=new Map();
function insertPaths(paths,customLabel){
 if(!canInput||!Array.isArray(paths)||!paths.length)return;
 if(paths.some(path=>typeof path!=='string'||/[\x00-\x1f\x7f\u2028\u2029]/u.test(path))){notice('路径中含有控制字符，已取消。');return}
 if(!$('tpanel').hidden)setPanel(false);
 const ticket=++seq;
 receipts.set(ticket,{label:customLabel,count:paths.length,timer:setTimeout(()=>{
    if(receipts.delete(ticket))notice('未收到终端写入确认，请检查输入区后再试')
 },3500)});
 pasteTicket=ticket;
 try{term.paste(paths.join(' ')+' ')}finally{pasteTicket=0}
 term.focus();

}
document.addEventListener('keydown',event=>{
 if(event.key==='Escape'&&!$('tpanel').hidden&&!event.isComposing){event.preventDefault();event.stopImmediatePropagation();setPanel(false)}
},true)
function setPanel(on){$('tpanel').hidden=!on;$('tadjust').setAttribute('aria-expanded',String(on));if(!on)term.focus()}
function setFont(next){
 fontSize=Math.min(28,Math.max(11,Math.round(Number(next)||16)));
 term.options.fontSize=fontSize;if(!q.has('test'))Feiye.set('font-size',fontSize);
 $('tfont').value=fontSize;$('tfontV').textContent=fontSize+'px';
 measure();
}
function measure(){
 const cols=Math.ceil(69*fontSize*.574)+26;
 let pad=space?Math.min(innerWidth*.33,innerHeight*.416,Math.max(0,innerWidth-cols)):12;
 document.body.style.setProperty('--pad',pad+'px');
 document.body.style.setProperty('--shade',String((pad<120?[.50,.68,.82]:[.02,.18,.46])[shade]));
 $('layout').textContent=space?'全宽':'留白';
 $('layout').title=space?'铺满终端':'为人物留白';
 if(!pending)requestAnimationFrame(()=>{pending=false;fit.fit()});
 pending=true
}
measure();new ResizeObserver(measure).observe(document.body);
term.onResize(({cols,rows})=>{if(started)post({kind:'resize',cols,rows})});
let replaying=false;
term.onData(text=>{if(!replaying)post({kind:'input',text,ticket:pasteTicket||undefined})});
term.onBinary(bytes=>{if(!replaying)post({kind:'input',text:bytes})});
function clip(){
 if(term.hasSelection())post({kind:'copy',text:term.getSelection()})
}
term.attachCustomKeyEventHandler(e=>{
 if(e.type!=='keydown')return true;
 if(e.isComposing||e.keyCode===229)return true;
 if(e.key==='Escape'&&!$('tpanel').hidden){e.preventDefault();setPanel(false);return false}
 if(e.ctrlKey&&!e.altKey){
  if((e.code==='KeyC'&&term.hasSelection())||(e.shiftKey&&e.code==='KeyC')){
   e.preventDefault();clip();term.clearSelection();return false
  }
  if(e.code==='KeyV'){e.preventDefault();post({kind:'paste'});return false}
  if(['Equal','Minus','Digit0','NumpadAdd','NumpadSubtract'].includes(e.code)){
   e.preventDefault();setFont(e.code==='Digit0'?16:fontSize+(['Equal','NumpadAdd'].includes(e.code)?1:-1));return false
  }
 }
 return true
});
$('tty').addEventListener('contextmenu',ev=>{
 ev.preventDefault();if(term.hasSelection()){clip();term.clearSelection()}else post({kind:'paste'});term.focus()
},true);
function control(id,fn){$(id).onclick=()=>{fn();term.focus()}}
control('chooseFiles',()=>{if(canInput)post({kind:'chooseFiles'})});
control('chooseFolder',()=>{if(canInput)post({kind:'chooseFolder'})});
control('layout',()=>{space=!space;if(!testing)Feiye.set('space',space);measure()});
control('dim',()=>{shade=(shade+1)%3;if(!testing)Feiye.set('dim',shade);measure()});
control('look',()=>scene.patch({auto:!scene.state.auto}));
control('prev',()=>{scene.patch({auto:false});scene.step(-1)});
control('next',()=>{scene.patch({auto:false});scene.step(1)});
control('pause',()=>scene.patch({playing:!scene.state.playing}));
$('tadjust').onclick=()=>setPanel($('tpanel').hidden);
$('tclose').onclick=()=>setPanel(false);
$('tfont').oninput=()=>setFont($('tfont').value);
$('fontDown').onclick=()=>setFont(fontSize-1);
$('fontUp').onclick=()=>setFont(fontSize+1);
const tmap={tx:['x',v=>v+'%'],tsize:['size',v=>v+'%'],tlight:['light',v=>v+'%'],tvig:['vignette',v=>v+'%'],trate:['rate',v=>v.toFixed(2)+'×']};
for(let id in tmap){let [prop]=tmap[id];$(id).oninput=()=>scene.patch({[prop]:Number($(id).value)})}
document.querySelectorAll('[data-tx]').forEach(b=>b.onclick=()=>{scene.patch({x:Number(b.dataset.tx)});measure()});
$('tdust').onchange=()=>scene.patch({dust:$('tdust').checked});
$('twardrobe').onclick=()=>post({kind:'launch',mode:'preview'});
$('treset').onclick=()=>{setFont(16);space=true;shade=1;if(!testing){Feiye.set('space',space);Feiye.set('dim',shade)}scene.patch(ttyDefaults);measure()};
$('trestart').onclick=()=>{if(!started)return;canInput=true;$('chooseFiles').disabled=false;$('chooseFolder').disabled=false;$('status').hidden=true;$('trestart').hidden=true;term.writeln('\r\n\x1b[90m── 正在重新启动会话 ──\x1b[0m');post({kind:'restart',cols:term.cols,rows:term.rows});term.focus()};
document.addEventListener('pointerdown',e=>{if(!$('tpanel').hidden&&!$('tpanel').contains(e.target)&&!$('tadjust').contains(e.target)&&!$('tmusic').contains(e.target))setPanel(false)});
setFont(fontSize);
panelReady=true;
Feiye.bindPanel(scene,$('tx'),'left',measure);
Feiye.bindMusicUI(post,$('tmusic'));
scene.subscribe(s=>{
 const l=Feiye.looks.find(t=>t.id===s.look);$('look').textContent=l.name+(s.auto?' ↻':'');$('pause').textContent=s.playing?'暂停':'播放';
 document.body.style.setProperty('--tint',l.tone)
 if(panelReady){
  for(let id in tmap){let [prop,fmt]=tmap[id];$(id).value=s[prop];$(id+'V').textContent=fmt(s[prop])}
  $('tdust').checked=s.dust;
  document.querySelectorAll('[data-tx]').forEach(b=>b.setAttribute('aria-pressed',String(Math.abs(Number(b.dataset.tx)-s.x)<=1)));
  if(!testing&&started){
   const saved={x:s.x,size:s.size,light:s.light,vignette:s.vignette,rate:s.rate,dust:s.dust};
   Object.assign(ttyOpts,saved);
   Feiye.set('tty-scene-'+kind,saved);
  }
 }
});
if(channel){
 channel.addEventListener('message',e=>{
  let m=e.data;
  if(m.kind==='pipeAck'){
   const entry=receipts.get(m.ticket);if(!entry)return;
   receipts.delete(m.ticket);clearTimeout(entry.timer);
   if(!m.ok){if(canInput)notice('写入终端失败，请检查会话');return}
   if(testing)document.body.dataset.dropped=String(entry.count);
   notice(entry.label||('已写入终端通道 '+entry.count+' 个路径，尚未提交'));
  }
  if(m.kind==='restore'){
    replaying=true;term.options.disableStdin=true;
    term.write(m.text,()=>{replaying=false;term.options.disableStdin=false;notice('视图已恢复，保留最近的输出');term.focus()})
  }
  if(m.kind==='data')term.write(m.text);
  if(m.kind==='music')Feiye.music.apply(m,post);
  if(m.kind==='settings'){scene.patch(mergeTerminalScene(m.settings||{}),'host');measure()}
  if(m.kind==='cwd'){$('cwd').textContent=m.text;$('cwd').title=m.text}
  if(m.kind==='paste')term.paste(m.text);
  if(m.kind==='paths')insertPaths(m.paths,m.label);
  if(m.kind==='dropError'&&canInput)notice(m.text);
  if(m.kind==='visible')scene.view(m.value);
  if(m.kind==='toast')notice(m.text);
  if(m.kind==='ended'||m.kind==='error'){receipts.forEach(v=>clearTimeout(v.timer));receipts.clear();canInput=false;$('chooseFiles').disabled=true;$('chooseFolder').disabled=true}
  if(m.kind==='ended')notice('会话已结束'+(typeof m.exit==='number'?'（退出码 '+m.exit+'）':'')+'。',true,true);
  if(m.kind==='error')notice(m.text,true,true);
 });
 document.fonts.ready.then(()=>requestAnimationFrame(()=>{
   fit.fit();started=true;canInput=true;post({kind:'terminal',cols:term.cols,rows:term.rows});term.focus()
 }))
} else notice('请通过绯夜的终端入口启动真实会话。',true)
})();
