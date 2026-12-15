"""Offline release checks. Read-only video measurements, full stream decode, packaging and CRC test."""
from pathlib import Path
import sys, json, subprocess as sp, os, hashlib, zipfile, tempfile, time, re
import numpy as np
base=Path(__file__).resolve().parents[2]
stage='--stage' in sys.argv
dest=base/'升级'/'待发布' if stage else base/'成品'
preview=(base/'升级'/'宽屏21' if stage else base)/'绯夜·流畅预览.mp4'
data=dest/'Feiye'/'media'
desk=dest/'绯夜·五套轮换_2560×1600.mp4'
keys=['B','H2','A','D','E']
results=[]
def sha(f):
 with f.open('rb') as fp: return hashlib.file_digest(fp,'sha256').hexdigest()
def examine(file,size):
 assert file.stat().st_size>120000
 probe=json.loads(sp.check_output(['ffprobe','-v','error','-show_entries','stream=codec_type,codec_name,width,height,r_frame_rate,avg_frame_rate,duration,nb_frames,pix_fmt,color_range,color_space,color_transfer,color_primaries','-of','json',str(file)]))
 assert len(probe['streams'])==1,probe
 s=probe['streams'][0]
 assert s['codec_type']=='video' and s['codec_name']=='h264' and s['pix_fmt']=='yuv420p' and s['r_frame_rate']==s['avg_frame_rate']=='60/1',s
 assert s['color_range']=='tv' and all(s[k]=='bt709' for k in ('color_space','color_transfer','color_primaries')),s
 fps=int(s['r_frame_rate'].split('/')[0])
 assert (s['width'],s['height'])==size,s
 n=int(s['nb_frames'])
 assert n==(970 if file in (desk,preview) else 212) and abs(float(s['duration'])-n/fps)<.005
 # Downsample in the decoder for reproducible measures of motion, exposure and seam continuity.
 buf=sp.check_output(['ffmpeg','-hide_banner','-v','error','-xerror','-threads','5','-i',str(file),'-vf','scale=144:144:flags=area,format=gray','-fps_mode','passthrough','-f','rawvideo','-'])
 assert len(buf)==n*144*144,(file.name,len(buf),n)
 g=np.frombuffer(buf,dtype=np.uint8).reshape(n,-1)
 def mad(a,b):return float(np.abs(a.astype(np.int16)-b).mean())
 seam=mad(g[0],g[-1])
 movement=max(mad(g[0],x) for x in g[1::5])
 lum=g.mean(axis=1)
 maxjump=float(np.abs(np.diff(lum)).max())
 print(file.name,'frames',n,'fps',fps,'duration',round(n/fps,2),'seam',round(seam,3),'variation',round(movement,2),'lightstep',round(maxjump,2),flush=True)
 assert seam<2.6 and movement>2.25 and lum.min()>6 and maxjump<5.0,(file,seam,movement,lum.min(),maxjump)
 results.append((file.name,size,n,fps,round(n/fps,2),round(seam,3),round(movement,3),round(maxjump,3)))
 return n
assert {p.stem for p in data.iterdir()}==set(keys)
assert len(list(data.glob('*.mp4')))==len(list(data.glob('*.png')))==5
for key in keys:
 assert sha(data/(key+'.png'))==sha(base/'样图'/(key+'.png'))
assert sha(data/'H2.png')=='f49bdaeda6a45d9df5d854e10254be0157ae074fd1b77cfa0bf828eb508623ef'
for js in [dest/'Feiye'/'scene.js',*list((dest/'Feiye'/'site').glob('*.js'))]:
 sp.run(['node','--check',str(js)],check=True)
assert re.findall(r"\{id:'(\w+)'",(dest/'Feiye'/'scene.js').read_text(encoding='utf-8'))==keys
frames=sum(examine(data/(k+'.mp4'),(1024,1536)) for k in keys)
if '--portraits' in sys.argv:sys.exit(0)
fade=round(0.30*results[0][3])
assert examine(desk,(2560,1600))==frames-5*fade
assert examine(preview,(1280,800))==frames-5*fade
for key,name in zip(keys,['黑天鹅','玄金夜宴','午夜来信','翡翠夜曲','绯红']):
 assert examine(dest/'单套壁纸'/f'{key} · {name}.mp4',(2560,1600))==212
assert sha(dest/'绯夜.exe')==sha(base/'制作'/'软件'/'dist'/'Feiye.exe')
assert not [p for p in dest.rglob('*') if p.is_dir() and not any(p.iterdir())],'empty folders in release'
if stage:sys.exit(0)
lines=['# 绯夜成片核验','',f'所有文件均完成全片解码，H.264、每秒 {results[0][3]} 帧、无音轨。H2 与用户选图的 SHA-256 一致。','','| 文件 | 尺寸 | 帧数 | 帧率 | 时长（秒） | 首尾亮度差 | 最大画面变化 | 最大相邻平均亮度变化 |','|---|---:|---:|---:|---:|---:|---:|---:|']
for name,size,n,fps,d,seam,mv,jump in results:
 lines.append(f'| {name} | {size[0]} × {size[1]} | {n} | {fps} | {d:.2f} | {seam:.3f} | {mv:.3f} | {jump:.3f} |')
lines.extend(['','将各帧缩至 144 × 144 灰度后测量，范围为 0 至 255。首尾亮度差是最后一帧与第一帧逐像素绝对差的平均值。最大画面变化从每隔五帧的抽样中取与首帧差别最大的一项。最后一列为相邻帧平均灰度差的最大值。','',
'H2 原图 SHA-256 为 '+'\x60'+sha(data/'H2.png')+'\x60。'])
(base/'制作'/'验收.md').write_text('\n'.join(lines)+'\n',encoding='utf-8')
if '--package' in sys.argv:
 archive=base/'绯夜·Windows桌面版.zip'
 files=[p for p in dest.rglob('*') if p.is_file()]
 assert set(p.suffix.lower() for p in files).issubset({'.txt','.mp4','.png','.exe','.css','.html','.js','.cmd','.md'}),[p.name for p in files]
 assert len(list(dest.rglob('*.exe')))==1 and len(list(dest.rglob('*.cmd')))==6
 hashes={p:sha(p) for p in files}
 temp=archive.with_suffix('.tmp.zip')
 with zipfile.ZipFile(temp,'w') as z:
  for p in sorted(files):
   comp=zipfile.ZIP_STORED if p.suffix.lower() in ['.png','.mp4','.exe'] else zipfile.ZIP_DEFLATED
   z.write(p,arcname='绯夜/'+p.relative_to(dest).as_posix(),compress_type=comp)
 with zipfile.ZipFile(temp) as z:
  assert len(z.namelist())==len(files)
  assert z.testzip() is None
  for p in files:
   with z.open('绯夜/'+p.relative_to(dest).as_posix()) as fp:assert hashlib.file_digest(fp,'sha256').hexdigest()==hashes[p]
 temp.replace(archive)
 manifest=base/'制作'/'SHA256.txt'
 manifest.write_text(sha(archive)+'  '+archive.name+'\n'+''.join(hashes[p]+'  '+p.relative_to(base).as_posix()+'\n' for p in sorted(files)),encoding='utf-8')
 print('zip checked',archive.name,archive.stat().st_size,sha(archive),len(files))

