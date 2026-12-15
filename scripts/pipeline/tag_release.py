"""统一视频色彩标记，并整理五套独立横屏壁纸。不重新编码。"""
from pathlib import Path
import subprocess as sp
import json,os
base=Path(__file__).resolve().parents[1]
stage=base/'待发布'
wide=base/'宽屏21'
portraits=stage/'Feiye'/'media'
separate=stage/'单套壁纸'
separate.mkdir(exist_ok=True)
def tag(src,dest):
    temp=dest.with_suffix('.709.tmp.mp4')
    cmd=['ffmpeg','-nostdin','-v','error','-y','-i',src,'-map','0:v:0','-an','-c:v','copy',
         '-bsf:v','h264_metadata=video_full_range_flag=0:colour_primaries=1:transfer_characteristics=1:matrix_coefficients=1',
         '-color_range','tv','-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709','-movflags','+faststart+write_colr',temp]
    sp.run(cmd,check=True)
    s=json.loads(sp.check_output(['ffprobe','-v','error','-show_streams','-of','json',temp]))['streams'][0]
    assert s['color_range']=='tv' and all(s.get(k)=='bt709' for k in ('color_space','color_transfer','color_primaries')),s
    assert int(s['nb_frames']) in (212,970) and s['avg_frame_rate']=='60/1'
    os.replace(temp,dest)
    print(dest.name, s['nb_frames'], dest.stat().st_size)
for key,name in [('B','黑天鹅'),('H2','玄金夜宴'),('A','午夜来信'),('D','翡翠夜曲'),('E','绯红')]:
    p=portraits/(key+'.mp4')
    tag(p,p)
    tag(wide/(key+'.mp4'),separate/f'{key} · {name}.mp4')
for p in [stage/'绯夜·五套轮换_2560×1600.mp4',wide/'绯夜·流畅预览.mp4']:
    tag(p,p)
