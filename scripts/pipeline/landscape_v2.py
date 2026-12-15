"""离线导出 60 帧宽屏视频，保留边缘光晕，在失焦时交接造型。"""
from pathlib import Path
from fractions import Fraction
import json, os, subprocess as sp, sys

tools = Path(__file__).resolve().parent
base = tools.parent
project = base.parent
dst = base / '宽屏21'
dst.mkdir(exist_ok=True)
delivery = base/'待发布'
src = delivery / 'Feiye' / 'media'
os.chdir(dst)

palette = {
    'B': ([12, 12, 22], [37, 27, 63], [65, 29, 57], 0.092),
    'H2': ([13, 11, 16], [67, 43, 29], [43, 36, 40], 0.066),
    'A': ([11, 14, 23], [28, 38, 59], [49, 45, 66], 0.096),
    'D': ([9, 17, 21], [53, 40, 27], [22, 61, 61], 0.12),
    'E': ([14, 11, 19], [37, 29, 51], [59, 25, 40], 0.12),
}

codec = [
    '-c:v', 'libx264', '-preset', 'fast', '-crf', '14', '-threads', '8',
    '-pix_fmt', 'yuv420p', '-colorspace', 'bt709', '-color_trc', 'bt709',
    '-color_primaries', 'bt709', '-g', '120', '-an', '-movflags', '+faststart',
    '-map_metadata', '-1',
]


def ff(*args):
    sp.run(
        ['ffmpeg', '-hide_banner', '-nostdin', '-v', 'error', '-y', '-threads', '4', '-filter_complex_threads', '6', *map(str, args)],
        check=True,
        creationflags=sp.CREATE_NO_WINDOW | sp.BELOW_NORMAL_PRIORITY_CLASS,
    )


def probe(path):
    return json.loads(
        sp.check_output(['ffprobe', '-v', 'error', '-select_streams', 'v:0', '-show_entries', 'stream=width,height,r_frame_rate,nb_frames', '-of', 'json', str(path)])
    )['streams'][0]


def count(file):
    return int(probe(file)['nb_frames'])


def prepare(key):
    video = src / f'{key}.mp4'
    info = probe(video)
    M = int(info['nb_frames'])
    fps = Fraction(info['r_frame_rate'])
    assert fps == 60 and M == 212
    dark, left, right, mask = palette[key]

    def color(i):
        a = 'exp(-3.0*pow((X/W-.53)/.58,2)-2.2*pow((Y/H-.40)/.86,2))'
        b = 'exp(-3.2*pow((X/W-.87)/.50,2)-2.7*pow((Y/H-.37)/1.02,2))'
        return f'{dark[i]}+{left[i]-dark[i]}*{a}+{right[i]-dark[i]}*{b}'

    glow = ':'.join(f"{k}='{color(i)}'" for i, k in enumerate(['r', 'g', 'b']))
    x = 1280
    leftwidth = 160
    W = 1068
    alpha = f'clip(min(X,W-1-X)/(W*{mask}),0,1)'
    edge = 'clip((abs(X/W-.708)-.17)/.215,0,1)'
    graph = (
        f"nullsrc=s=320x200:r={fps},trim=end_frame=1,format=gbrp,geq={glow},scale=320:200:out_color_matrix=bt709,format=yuv420p[lit];"
        f"nullsrc=s=320x200:r={fps},trim=end_frame=1,format=gray,geq=lum='st(0,{edge});255*(1-ld(0)*ld(0)*(3-2*ld(0)))'[mix];"
        f"nullsrc=s={W}x2:r={fps},trim=end_frame=1,format=gray,geq=lum='st(0,{alpha});255*ld(0)*ld(0)*(3-2*ld(0))',scale={W}:1600[edge];"
        "[0:v]setpts=PTS-STARTPTS,format=yuv420p,split=4[p][cl][cc][cr];"
        f"[cl]crop=36:ih:0:0,scale={leftwidth}:200[ll];"
        "[cc]scale=134:200[center];"
        "[cr]crop=36:ih:iw-36:0,scale=26:200[rr];"
        "[ll][center][rr]hstack=3,gblur=sigma=5:steps=2,format=yuv420p[washed];"
        "[washed][mix]alphamerge[soft];"
        f"[lit]loop=loop=-1:size=1:start=0,setpts=N/({fps}*TB)[canvas];"
        "[canvas][soft]overlay=shortest=1,scale=2560:1600:flags=bicubic,format=yuv420p[room];"
        f"[p]scale={W}:1600:flags=lanczos,setsar=1,format=yuv420p[p0];"
        "[p0][edge]alphamerge[front];"
        f"[room][front]overlay=x={x}:y=0:shortest=1,setsar=1,format=yuv420p[master]"
    )
    path = f'{key}.mp4'
    print('landscape', key, M, f'{fps}fps', flush=True)
    ff('-i', video, '-filter_complex', graph, '-map', '[master]', '-frames:v', M, *codec, path)
    assert count(path) == M
    ff('-ss', '0.19', '-i', path, '-vf', 'scale=1280:800:flags=lanczos', '-frames:v', '1', '-q:v', '2', f'{key}-review.jpg')


def join(trial=False):
    names = list(palette) if not trial else ['H2', 'D', 'E']
    args = []
    filters = []
    durations = []
    fps = int(Fraction(probe(f'{names[0]}.mp4')['r_frame_rate']))
    assert fps==60
    n = round(0.30 * fps)
    # 保留 18 帧转场的总节奏。只有中间 6 帧的失焦画面交叠。
    cross = 6
    trim = (n-cross)//2
    for i, key in enumerate(names + [names[0]]):
        args += ['-threads', '2', '-i', f'{key}.mp4']
        m = count(f'{key}.mp4')
        lo = n if i == 0 else trim
        hi = n if i == len(names) else m-trim
        scale = 'scale=960:600:flags=lanczos,' if trial else ''
        # 在两个原始片段内分别拉开焦距，再混合环境光，避免叠出两套五官。
        ramp=[]
        for t,sigma in [(0,1.2),(1,2.8),(2,5),(3,9),(4,15),(5,22),(6,30),(7,32)]:
            active=f'lte(n,{n-1-t})+gte(n,{m-n+t})'
            ramp.append(f"gblur=sigma={sigma}:steps=2:enable='{active}'")
        blur=','.join(ramp)
        filters.append(f'[{i}:v]{blur},trim=start_frame={lo}:end_frame={hi},settb=1/{fps},setpts=N,{scale}format=yuv444p[clip{i}]')
        durations.append(hi - lo)
    frames = durations[0]
    current = 'clip0'
    for i in range(1, len(durations)):
        filters.append(f'[{current}][clip{i}]xfade=transition=fade:duration={cross / fps}:offset={(frames - cross) / fps:.8f}[trans{i}]')
        current = f'trans{i}'
        frames += durations[i] - cross
    filters.append(f'[{current}]format=yuv420p,setsar=1[show]')
    file = (delivery / '绯夜·五套轮换_2560×1600.mp4') if not trial else dst / 'join-test.mp4'
    ff(*args, '-filter_complex', ';'.join(filters), '-map', '[show]', '-frames:v', frames, *codec, file)
    print('actual', count(file), 'expected', frames, flush=True)
    assert count(file) == frames
    if trial:
        return
    print(file, frames, flush=True)
    ff('-i', file, '-vf', 'scale=1280:800:flags=lanczos', '-r', fps, '-an', '-c:v', 'libx264', '-threads', '6', '-crf', '17', '-movflags', '+faststart', dst / '绯夜·流畅预览.mp4')


if __name__ == '__main__':
    for k in sys.argv[1:]:
        if k == 'join':
            join()
        elif k == 'testjoin':
            join(True)
        elif k in palette:
            prepare(k)
        else:
            raise ValueError(k)
