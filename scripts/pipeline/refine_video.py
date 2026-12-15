"""在无损视频时间线上做循环时域滤波，保留当前帧的人脸运动、遮挡和表情。"""
from pathlib import Path
import sys, os, subprocess as sp, argparse
tools = Path(__file__).resolve().parent
sys.path.insert(0, str(tools/'analysis'))
import cv2 as cv
import numpy as np
cv.setNumThreads(3)
root=tools.parent
keys=['B','H2','A','D','E']
parser=argparse.ArgumentParser()
parser.add_argument('keys',nargs='+',choices=keys)
parser.add_argument('--run',default='steady')
args=parser.parse_args()
assert args.run.isidentifier()
out=root/'渲染'/args.run
out.mkdir(exist_ok=True)
# 框内包含五套造型的完整头部运动范围。边缘按余弦衰减，避免形成接缝。
region=np.s_[96:496,336:720]
Y,X=np.indices((400,384),dtype=np.float32)
edge=np.minimum(np.minimum(X,383-X),np.minimum(Y,399-Y))
window=(.5-.5*np.cos(np.pi*np.minimum(1,edge/56))).astype(np.float32)
grid=np.dstack([X,Y])
flow=cv.DISOpticalFlow_create(cv.DISOPTICAL_FLOW_PRESET_FAST)
flow.setFinestScale(0)
flow.setVariationalRefinementIterations(2)
def render(key):
    src=root/'渲染'/(key+'_v2_final60')/'timeline'
    length=len(list(src.glob('*.png')))
    assert length==212
    video=cv.VideoCapture(str(src/'%05d.png'),cv.CAP_IMAGES)
    assert video.isOpened()
    # 只缓存一轮头部裁切。所有运动估计都基于已经生成的视频，首尾共用邻帧。
    crops=[]
    for _ in range(length):
        ok,bgr=video.read()
        assert ok and bgr.shape==(1536,1024,3)
        crops.append(cv.cvtColor(bgr[region],cv.COLOR_BGR2GRAY))
    video.release()
    target=out/(key+'.mp4')
    temp=out/(key+'.part.mp4')
    command=['ffmpeg','-v','error','-y','-nostdin','-f','rawvideo','-pix_fmt','bgr24','-s','1024x1536',
        '-r','60','-i','pipe:0','-vf','scale=out_color_matrix=bt709:out_range=tv,format=yuv420p',
        '-color_primaries','bt709','-color_trc','bt709','-colorspace','bt709','-c:v','libx264',
        '-preset','slow','-tune','film','-crf','13','-threads','5','-g','106','-movflags','+faststart',
        '-an','-map_metadata','-1',str(temp)]
    video=cv.VideoCapture(str(src/'%05d.png'),cv.CAP_IMAGES)
    with sp.Popen(command,stdin=sp.PIPE,creationflags=sp.CREATE_NO_WINDOW|sp.BELOW_NORMAL_PRIORITY_CLASS) as enc:
        for i,g in enumerate(crops):
            ok,frame=video.read()
            assert ok
            lum=g.astype('f')
            weight=np.full(g.shape,1.25 if i%4==0 else 1.0,'f')
            accum=weight*lum
            for d in (-6,-4,-2,2,4,6):
                j=(i+d)%length
                neighbor=crops[j]
                mv=flow.calc(g,neighbor,None)
                # 仅可信的相邻纹理参与滤波。快速遮挡、眼睑和镜框交错时优先保留当下帧。
                matched=cv.remap(neighbor,grid+mv,None,cv.INTER_CUBIC,borderMode=cv.BORDER_REFLECT).astype('f')
                diff=matched-lum
                err=cv.boxFilter(diff*diff,-1,(5,5))
                score=(1.24 if j%4==0 else 1.0)*{2:1,4:.76,6:.42}[abs(d)]
                conf=score/(1+err/150+(diff/26)**2)
                weight+=conf
                accum+=matched*conf
            clean=accum/weight
            # 平衡原始帧和插帧的局部对比。只处理亮度，限制锐化引起的明暗边。
            detail=clean-cv.GaussianBlur(clean,(5,5),.92)
            amount=(.015,.159,.105,.115)[i%4]+{'D':.025,'A':.07}.get(key,0.)
            diff=(clean-lum+np.clip(detail*amount,-4,4))*window
            frame[region]=np.clip(np.rint(frame[region].astype('f')+diff[:,:,None]),0,255).astype('uint8')
            enc.stdin.write(memoryview(frame))
            if i%53==0:print(key,i,length,flush=True)
    video.release()
    if enc.returncode: raise RuntimeError(enc.returncode)
    os.replace(temp,target)
    print(key,target.stat().st_size,flush=True)
    sp.run([sys.executable,str(tools/'inspect_motion.py'),args.run,str(out),key,'--refresh'],check=True,stdout=sp.DEVNULL)
for key in args.keys:render(key)
