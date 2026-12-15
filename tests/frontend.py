"""使用真实前端和隔离消息桥，不操作桌面会话。"""
import io,wave,time
from pathlib import Path
from playwright.sync_api import sync_playwright
root=Path(__file__).resolve().parents[1]
site=root/'src/web'
out=root/'tests'/'artifacts'
out.mkdir(parents=True,exist_ok=True)
data=io.BytesIO()
with wave.open(data,'wb') as w:
    w.setnchannels(1);w.setsampwidth(2);w.setframerate(22050);w.writeframes(bytes(22050*2*20))
def audio(route):
    body=data.getvalue() if 'good' in route.request.url else b''
    r=route.request.headers.get('range')
    if r and body:
        start=int(r.split('=')[1].split('-')[0])
        route.fulfill(status=206,content_type='audio/wav',headers={'Accept-Ranges':'bytes','Content-Range':f'bytes {start}-{len(body)-1}/{len(body)}'},body=body[start:])
    else:route.fulfill(status=200,content_type='audio/wav',headers={'Accept-Ranges':'bytes'},body=body)
def wait(pg,exp,sec=5):
    end=time.monotonic()+sec
    while time.monotonic()<end:
        if pg.evaluate(exp):return
        pg.wait_for_timeout(60)
    raise AssertionError(exp)
with sync_playwright() as pw:
    b=pw.chromium.launch(channel='msedge',headless=True,args=['--autoplay-policy=no-user-gesture-required','--mute-audio'])
    ctx=b.new_context(viewport={'width':960,'height':600})
    ctx.route('https://music.feiye.invalid/**',audio)
    ctx.add_init_script("""window.messages=[];window.chrome=window.chrome||{};window.chrome.webview={postMessage:m=>messages.push(m),addEventListener:(k,f)=>{window.receive=m=>f({data:m})}}""")
    errors=[]
    def page(url):
        p=ctx.new_page()
        p.on('pageerror',lambda e:errors.append(str(e)))
        p.goto((site/url.split('?')[0]).as_uri()+'?'+url.split('?')[1],wait_until='networkidle')
        return p
    a=page('index.html?mode=preview')
    t=page('site/terminal.html?mode=agy')
    for name,pg,sel in [('衣橱',a,'#actions button,#workPick,#workSelect,.transport button,.choice,nav button'),('终端',t,'#bar button')]:
        for w,h in [(418,287),(434,320),(480,360),(534,367),(600,400),(640,440),(690,567),(800,550),(960,600),(1280,800)]:
            pg.set_viewport_size({'width':w,'height':h})
            pg.wait_for_timeout(100)
            bad=pg.evaluate("""s=>[...document.querySelectorAll(s)].flatMap(el=>{
            let r=el.getBoundingClientRect(),x=r.x+r.width/2,y=r.y+r.height/2;
            if(r.width&&r.height&&(r.left<0||r.right>innerWidth+.5||r.top<0||r.bottom>innerHeight+.5||!el.contains(document.elementFromPoint(x,y))))return [[el.id||el.dataset.mode||el.dataset.look,r.right,r.bottom]];return []})""",sel)
            print(name,w,h,bad)
            if w in [418,534,1280]:pg.screenshot(path=out/f'v232-{name}-{w}.png')
            assert not bad
    a.evaluate("""()=>{receive({kind:'running',wall:true,wallMounted:true,chat:true,chatAttached:false});document.querySelector('#adjust').click();document.querySelector('#liveSync').click();messages=[];let el=document.querySelector('#strength');el.value=39;el.dispatchEvent(new Event('input'))}""")
    assert a.evaluate("messages.length===0&&document.querySelector('[data-mode=chat]').classList.contains('waiting')")
    a.evaluate("document.querySelector('#applyNow').click()")
    wait(a,"messages.some(m=>m.kind==='strength'&&m.value===39)&&messages.some(m=>m.kind==='sync')")
    a.evaluate("receive({kind:'running',chat:true,chatAttached:true})")
    assert a.evaluate("document.querySelector('[data-mode=chat]').classList.contains('running')")
    print('状态及浓度同步 通过')
    t.evaluate("()=>{messages=[];receive({kind:'restore',text:'恢复测试\\x1b[6n'})}")
    t.wait_for_timeout(350)
    assert t.evaluate("!messages.some(m=>m.kind==='input')")
    print('终端恢复无输入回送 通过')
    def send(pg,master,pos=0,name='good.wav'):
        pg.evaluate('m=>receive(m)',dict(kind='music',master=master,playing=True,volume=25,current=name,tracks=[name],position=pos))
    send(t,False);send(a,True)
    wait(a,'Feiye.music.audio.currentTime>3')
    pos=a.evaluate("messages.filter(m=>m.kind==='musicClock').at(-1).seconds")
    at=a.evaluate('Feiye.music.audio.currentTime')
    a.close()
    send(t,True,pos)
    wait(t,'Feiye.music.audio.currentTime>0.1')
    resumed=t.evaluate('Feiye.music.audio.currentTime')
    print('旧窗',at,'秒，保存',pos,'秒，新窗',resumed,'秒')
    assert abs(resumed-at)<.3
    send(t,True,0,'bad.ogg')
    wait(t,"messages.some(m=>m.kind==='musicFailed')")
    assert t.evaluate("!Feiye.music.state.playing&&document.querySelector('#musicToggle').textContent==='播放'")
    print('坏音轨复位 通过')
    ctx.route('**/H2.mp4',lambda route:route.abort())
    x=page('index.html?mode=wall')
    x.evaluate("scene.patch({look:'B',auto:true,rounds:1,playing:true,rate:1.25})")
    wait(x,"scene.info.look==='H2'&&scene.info.failed",7)
    x.evaluate("scene.view(false)")
    x.wait_for_timeout(3200)
    assert x.evaluate("scene.info.look==='H2'")
    x.evaluate("scene.view(true)")
    wait(x,"scene.info.look==='A'&&!scene.info.failed&&scene.video.currentTime>0",6)
    print('坏视频 B → H2 定妆图 → 隐藏暂停 → 显示 → A 通过')
    x.evaluate("scene.patch({auto:false,look:'H2'})")
    x.wait_for_timeout(3900)
    assert x.evaluate("scene.info.look==='H2'&&scene.info.failed")
    ctx.unroute('**/H2.mp4')
    x.evaluate("scene.patch({look:'H2'})")
    wait(x,"scene.info.look==='H2'&&!scene.info.failed")
    print('固定造型与手动重试 通过')
    b.close()
    assert not errors,errors
    print('ok=True')
