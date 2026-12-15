"""Download public inference weights and release binaries, resume on interruption, verify SHA-256."""
import requests, concurrent.futures as futures, sys, json, re, os, time, hashlib, pathlib, threading, zipfile, random
base=pathlib.Path(__file__).resolve().parents[1]
root=base/'模型'
bin=base/'引擎'
for p in (root,bin): p.mkdir(exist_ok=True)
models={
"high":("jayn7/WAN2.2-I2V_A14B-DISTILL-LIGHTX2V-4STEP-GGUF","high_noise_260412/wan2.2_i2v_A14b_high_noise_lightx2v_4step_720p_260412-Q4_K_S.gguf","high.gguf"),
"low":("jayn7/WAN2.2-I2V_A14B-DISTILL-LIGHTX2V-4STEP-GGUF","low_noise_260412/wan2.2_i2v_A14b_low_noise_lightx2v_4step_720p_260412-Q4_K_S.gguf","low.gguf"),
"v21":("Comfy-Org/Wan_2.2_ComfyUI_Repackaged","split_files/vae/wan_2.1_vae.safetensors","wan21.safetensors"),
"umt5":("city96/umt5-xxl-encoder-gguf","umt5-xxl-encoder-Q4_K_M.gguf","umt5.gguf"),
"vae":("QuantStack/Wan2.2-TI2V-5B-GGUF","VAE/Wan2.2_VAE.safetensors","wan22.safetensors"),
"wan":("QuantStack/Wan2.2-TI2V-5B-GGUF","Wan2.2-TI2V-5B-Q5_0.gguf","wan5.gguf"),
"fast":("Green-Sky/FastWan2.2-TI2V-5B-FullAttn-GGUF","FastWan2.2-TI2V-5B-q6_k.gguf","fast.gguf")}
lock=threading.RLock()
def checked_get(url):
 for trial in range(6):
  try:
   r=requests.get(url,timeout=25)
   r.raise_for_status()
   return r.json()
  except Exception as e:
   print(url.split('?')[0],type(e).__name__,flush=True)
   if trial==5: raise
   time.sleep(trial+1)
def download(name,url,path,size,digest):
 if not digest or len(digest)!=64: raise ValueError('missing sha256')
 def valid(f):return f.is_file() and f.stat().st_size==size and hashlib.file_digest(f.open('rb'),'sha256').hexdigest().lower()==digest.lower()
 if valid(path):print(name,'verified',flush=True);return
 tmp=path.with_suffix(path.suffix+'.part')
 record=path.with_suffix('.parts.json')
 partSize=8*1024*1024
 done=set()
 if tmp.exists() and record.exists():
  prev=json.loads(record.read_text())
  if prev['sha']==digest and prev['length']==partSize:done=set(prev['done'])
 if not tmp.exists() or tmp.stat().st_size!=size:
  with tmp.open('wb') as f:f.truncate(size)
  done=set()
 parts=(size+partSize-1)//partSize
 start=time.monotonic()
 init=len(done)
 print(name,round(size/1e9,2),'GB',parts,'parts',init,'already done',flush=True)
 def get(i):
  if i in done:return
  lo=i*partSize;hi=min(lo+partSize,size)-1
  for t in range(8):
   try:
    hdr={'Range':f'bytes={lo}-{hi}','Accept-Encoding':'identity'}
    with requests.get(url,stream=True,headers=hdr,timeout=(14,40)) as r:
     if r.status_code!=206 or r.headers.get('content-range','').lower()!=f'bytes {lo}-{hi}/{size}': raise ValueError(f'{r.status_code} {r.headers.get("content-range","")}')
     with tmp.open('r+b') as f:
      f.seek(lo)
      for buf in r.iter_content(262144):f.write(buf)
      if f.tell()!=hi+1:raise IOError('bad length')
    with lock:
     done.add(i)
     rec=record.with_suffix('.writing')
     rec.write_text(json.dumps(dict(sha=digest,length=partSize,done=sorted(done))))
     rec.replace(record)
     if len(done)%12==0 or len(done)==parts or len(done)==init+1:print(name,len(done),'/',parts,round(((len(done)-init)*partSize)/1e6/(time.monotonic()-start),2),'MB/s',flush=True)
    return
   except Exception as e:
    if t<2 or t==7:print(name,i,type(e).__name__,str(e)[:60] if type(e)==ValueError else '',flush=True)
    if t==7:raise RuntimeError(name+f' part {i} failed') from None
    time.sleep(1.7*(t+1)+random.random())
 with futures.ThreadPoolExecutor(max_workers=5) as jobs:
  for result in jobs.map(get,range(parts)):pass
 if not valid(tmp):raise IOError(f'{name} failed integrity check')
 tmp.replace(path)
 record.unlink(missing_ok=True)
 print(name,'SHA256 OK',digest,flush=True)
def run(name):
 if name in ('cuda','rt','vulkan'):
  release=checked_get('https://api.github.com/repos/leejet/stable-diffusion.cpp/releases/latest')
  tail={'cuda':'-bin-win-cuda12-x64.zip','rt':'-bin-win-cu12-x64.zip','vulkan':'-bin-win-vulkan-x64.zip'}[name]
  file=next(x for x in release['assets'] if x['name'].endswith(tail))
  target=bin/file['name']
  download(name,file['browser_download_url'],target,file['size'],file['digest'].split(':')[-1])
  out=bin/('vulkan' if name=='vulkan' else 'cuda')
  out.mkdir(exist_ok=True)
  with zipfile.ZipFile(target) as z:
   for ent in z.infolist():
    dest=out/pathlib.PurePosixPath(ent.filename).name
    if not ent.is_dir() and dest.suffix.lower() in ('.exe','.dll','.txt','.md','.lib','.h'):
     with z.open(ent) as source, dest.open('wb') as f:
      import shutil
      shutil.copyfileobj(source,f)
  return
 repo,f,filename=models[name]
 data=checked_get('https://huggingface.co/api/models/'+repo+'?blobs=true')
 obj=next(x for x in data['siblings'] if x['rfilename']==f)
 download(name,f'https://huggingface.co/{repo}/resolve/main/{f}',root/filename,obj['size'],obj['lfs']['sha256'])
if __name__=='__main__':
 pending=[]
 for item in sys.argv[1:]:
  try:run(item)
  except Exception as e:print('ERROR',item,type(e).__name__,str(e)[:120],flush=True);pending.append(item)
 if pending:sys.exit(1)
