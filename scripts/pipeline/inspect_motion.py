"""Measure temporal consistency of a rendered portrait, with no changes to the video."""
from pathlib import Path
import argparse, sys, os, math, json
tools=Path(__file__).resolve().parent
sys.path.insert(0,str(tools/'analysis'))
import numpy as np
import cv2
import mediapipe as mp
from mediapipe.tasks import python
from mediapipe.tasks.python import vision
from scipy.ndimage import gaussian_filter1d
cv2.setNumThreads(2)
work=tools.parent
root=work.parent
default_names=['B','H2','A','D','E']
args=argparse.ArgumentParser()
args.add_argument('group')
args.add_argument('path')
args.add_argument('names',nargs='*')
args.add_argument('--stride',type=int,default=1)
args.add_argument('--size',type=int,default=256)
args.add_argument('--max',type=int,default=0)
args.add_argument('--refresh',action='store_true')
opt=args.parse_args()
report=work/'记录'/opt.group
report.mkdir(parents=True,exist_ok=True)
stills=work/'对比'/opt.group
stills.mkdir(parents=True,exist_ok=True)
def pct(data,p):
 return round(float(np.percentile(data,p)),4)
def stdev(data):
 return round(float(np.std(data)),4)
def highpass(pts,bw):
 return pts-gaussian_filter1d(pts,bw,axis=0,mode='nearest')
def records(face, detector):
 prediction=detector.detect(mp.Image(image_format=mp.ImageFormat.SRGB,data=face))
 if len(prediction.face_landmarks)!=1:return None
 mesh=np.array([(p.x*face.shape[1],p.y*face.shape[0]) for p in prediction.face_landmarks[0]],np.float32)
 return mesh
def run(path,key,detector):
 cache=report/(key+'.npz')
 meta=report/(key+'.json')
 if meta.exists() and cache.is_file() and path.stat().st_mtime<cache.stat().st_mtime and not opt.refresh:
  print(key,meta.read_text(encoding='utf-8'),flush=True);return
 video=cv2.VideoCapture(str(path))
 valid=video.isOpened()
 assert valid,path
 fps=video.get(cv2.CAP_PROP_FPS)/opt.stride
 size=opt.size
 points=[];motion=[];exposure=[];face_luma=[];sharpness=[];gaze=[];mosaics=[];errors=[];diffs=[];stable=[];shape=[];eye=[];align=[]
 prev=None
 frame_no=0
 count=0
 box=[0,0,0,0]
 while True:
  ok,frame=video.read()
  if not ok:break
  frame_no+=1
  if (frame_no-1)%opt.stride:continue
  if opt.max and count>=opt.max:break
  count+=1
  height,width=frame.shape[:2]
  ll=round(width*.11);rr=round(width*.89);bb=round(height*.45)
  detect=cv2.cvtColor(frame[:bb,ll:rr],cv2.COLOR_BGR2RGB)
  if detect.shape[1]>800:detect=cv2.resize(detect,(800,round(800*bb/(rr-ll))),interpolation=cv2.INTER_AREA)
  mesh=records(detect,detector)
  if mesh is None:
   errors.append(frame_no-1)
   if not points:continue
   mesh=points[-1]
  else:
   mesh[:,0]=mesh[:,0]*(rr-ll)/detect.shape[1]+ll
   mesh[:,1]=mesh[:,1]*bb/detect.shape[0]
  points.append(mesh)
  l=mesh[[33,133,159,145]].mean(axis=0)
  r=mesh[[362,263,386,374]].mean(axis=0)
  d=float(np.linalg.norm(r-l))
  center=(l+r)/2
  angle=math.degrees(math.atan2(r[1]-l[1],r[0]-l[0]))
  tr=cv2.getRotationMatrix2D(tuple(float(x) for x in center),angle,size*.365/d)
  tr[:,2]+=[size*.5-center[0],size*.405-center[1]]
  align.append(tr)
  fixed=mesh@tr[:,:2].T+tr[:,2]
  face=cv2.warpAffine(frame,tr,(size,size),flags=cv2.INTER_LINEAR,borderMode=cv2.BORDER_REPLICATE)
  gray=cv2.cvtColor(face,cv2.COLOR_BGR2GRAY)
  stable.append(fixed)
  shape.append([center[0]/width,center[1]/width,d/width,angle])
  eye.append([np.linalg.norm(fixed[159]-fixed[145]),np.linalg.norm(fixed[386]-fixed[374]),np.linalg.norm(fixed[13]-fixed[14]),np.linalg.norm(fixed[61]-fixed[291])])
  face_luma.append(gray[int(size*.24):int(size*.84),int(size*.18):int(size*.82)].mean())
  exposure.append(cv2.resize(frame,(96,144),interpolation=cv2.INTER_AREA).mean())
  focus=gray[int(size*.28):int(size*.84),int(size*.14):int(size*.86)]
  sharpness.append(cv2.Laplacian(focus,cv2.CV_32F).var())
  motion.append(cv2.resize(gray,(144,144),interpolation=cv2.INTER_AREA))
  if prev is not None:
   diffs.append(np.abs(gray.astype(np.float32)-prev).mean())
  prev=gray
 video.release()
 assert len(points)>10,(key,count,errors)
 raw=np.stack(points)
 canonical=np.stack(stable)
 values=np.array(shape)
 eyes=np.array(eye)
 motion=np.stack(motion)
 gray=motion.astype(np.float32)
 standardized=gray-gray.mean(axis=(1,2),keepdims=True)
 eyeindices=[33,133,159,145,153,155,246,263,362,386,374,380,382,466]
 lips=[0,13,14,17,61,291,78,308,82,312,87,317]
 contour=[1,6,10,33,152,127,356,234,454,263,61,291,168,98,327,199]+eyeindices+lips
 def jitter(arr):
  return np.sqrt(np.mean(highpass(arr,max(.8,fps/14))**2,axis=tuple(range(1,arr.ndim))))
 jface=jitter(canonical[:,contour])
 jeyes=jitter(canonical[:,eyeindices])
 jmouth=jitter(canonical[:,lips])
 sharp=np.array(sharpness)
 br=np.array(face_luma)
 resid=np.abs(highpass(standardized,max(.8,fps/15)))
 eyelid=resid[:,50:69,29:116].mean(axis=(1,2))
 texture=resid[:,36:124,30:114].mean(axis=(1,2))
 dmp=np.abs(np.diff(standardized,axis=0)).mean(axis=(1,2))
 coords=np.diff(values[:,:2],axis=0)*1024
 fl=np.linalg.norm(coords,axis=1)
 corr=round(float(np.abs(gray[1:len(gray)//2]-gray[:-(len(gray)//2):-1]).mean()),3) if len(gray)>4 and not len(gray)%2 else None
 results=dict(look=key,frames=frame_no,fps=round(fps,3),dimensions=[width,height],lostFaces=len(errors),firstMiss=errors[:3],nosePos=values[:,0].mean().round(3),
   faceFlickerP95=pct(texture,95),eyeFlickerP95=pct(eyelid,95),faceFlickerMedian=pct(texture,50),faceFlickerMax=pct(texture,100),
   landmarkJitterP95=pct(jface,95),eyeJitterP95=pct(jeyes,95),lipJitterP95=pct(jmouth,95),
   sharpnessMedian=pct(sharp,50),sharpnessP05=pct(sharp,5),deltaExposure95=pct(np.abs(np.diff(br)),95),
   exposureRange=round(float(br.max()-br.min()),2),interocularMedian=pct(values[:,2]*width,50),
   headTravel=round(float(np.ptp(values[:,0])*1024),2),headTilt=round(float(np.ptp(values[:,3])),2),
   faceDeltaP95=pct(dmp,95),faceSeam=round(float(np.mean(np.abs(standardized[0]-standardized[-1]))),3),
   faceMotionMin=pct(fl,5),faceMotionP95=pct(fl,95),backtrackError=corr,
   worstTexture=(np.argsort(texture)[-8:][::-1]*opt.stride).tolist(),worstJitter=(np.argsort(jface)[-8:][::-1]*opt.stride).tolist(),
   blinkFrames=(np.argsort(eyes[:,0]+eyes[:,1])[:6]*opt.stride).tolist())
 np.savez_compressed(cache,mesh=raw,fixed=canonical,shape=values,eyes=eyes,texture=texture,light=br,align=align,motion=motion,sharp=sharp,fps=fps,frame=[width,height])
 meta.write_text(json.dumps(results,ensure_ascii=False,indent=1),encoding='utf-8')
 print(json.dumps(results,ensure_ascii=False),flush=True)
def main():
 options=vision.FaceLandmarkerOptions(base_options=python.BaseOptions(model_asset_buffer=(tools/'face_landmarker.task').read_bytes()),min_face_detection_confidence=.25,min_face_presence_confidence=.4,output_face_blendshapes=False)
 with vision.FaceLandmarker.create_from_options(options) as detector:
  for name in opt.names or default_names:
   filename=Path(opt.path)/(name if '.' in name else name+'.mp4')
   run(filename,filename.stem,detector)
if __name__=='__main__':main()

