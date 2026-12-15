"""Upgrade post-processing pipeline: Real-ESRGAN x4plus + edge tone lock + cyclic RIFE optical-flow loop."""
from pathlib import Path
import argparse, os, re, shutil, subprocess as sp, sys, time

tools = Path(__file__).resolve().parent
sys.path.insert(0, str(tools / 'analysis'))
import cv2
import numpy as np

base = tools.parent
project = base.parent
raw_root = base / '原片'
out_media = project / '成品' / 'Feiye' / 'media'
stage_media = base / '待发布' / 'Feiye' / 'media'
esr = project / '制作' / '引擎' / 'esr'
rife = project / '制作' / '引擎' / 'rife'


def status(label, msg):
    print(time.strftime('%H:%M:%S'), label, msg, flush=True)


def run(args, log_path):
    with open(log_path, 'a', encoding='utf-8') as f:
        proc = sp.run(
            [str(a) for a in args],
            stdout=f,
            stderr=sp.STDOUT,
            creationflags=sp.CREATE_NO_WINDOW | sp.BELOW_NORMAL_PRIORITY_CLASS,
        )
    if proc.returncode:
        raise RuntimeError(Path(log_path).read_text(errors='ignore')[-1000:])


def ff(log_path, *args):
    run(['ffmpeg', '-nostdin', '-hide_banner', '-v', 'error', '-y', '-filter_complex_threads', '4', '-threads', '4', *args], log_path)


def complete(folder, count):
    return len([p for p in Path(folder).glob('*.png') if p.stat().st_size > 20000]) == count


def edge_mean(img):
    margin = max(8, img.shape[1] // 32)
    top = max(6, img.shape[0] // 64)
    strips = np.concatenate([
        img[:, :margin].reshape(-1, 3),
        img[:, -margin:].reshape(-1, 3),
        img[:top, margin:-margin].reshape(-1, 3),
    ], axis=0)
    return strips.mean(axis=0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('label', help='Source folder/avi name in 升级/原片, e.g. B_v2')
    ap.add_argument('--scale', type=int, default=1024)
    ap.add_argument('--fps', type=int, default=60, choices=[30, 60])
    ap.add_argument('--blend-raw', type=float, default=0.22)
    ap.add_argument('--tone-lock', type=float, default=0.85, help='Strength of studio-edge tone stabilization')
    ap.add_argument('--crf', type=int, default=14)
    ap.add_argument('--install', action='store_true')
    ap.add_argument('--tag', default='')
    a = ap.parse_args()

    assert re.fullmatch(r'(B|A|D|E|H2)_[a-zA-Z0-9_]+', a.label)
    outfit = a.label.split('_')[0]
    src_dir = raw_root / a.label
    src_avi = raw_root / (a.label + '.avi')
    job = base / '渲染' / (a.label + (f'_{a.tag}' if a.tag else f'_f{a.fps}'))
    job.mkdir(parents=True, exist_ok=True)
    os.chdir(job)
    for k in ['raw', 'up', 'hq', 'stab', 'rife1', 'rife2', 'timeline']:
        Path(k).mkdir(exist_ok=True)

    # 1. Gather lossless source frames
    if src_dir.is_dir() and len(list(src_dir.glob('img*.png'))) >= 49:
        pngs = sorted(src_dir.glob('img*.png'))
        n = len(pngs)
        if not complete('raw', n):
            for i, p in enumerate(pngs, 1):
                dst = Path('raw') / f'{i:05d}.png'
                if dst.exists():
                    dst.unlink()
                os.link(p, dst)
    else:
        assert src_avi.is_file(), src_avi
        n = int(sp.check_output([
            'ffprobe', '-v', 'error', '-select_streams', 'v:0',
            '-show_entries', 'stream=nb_frames', '-of', 'default=nw=1:nk=1', str(src_avi),
        ]).decode().strip())
        if not complete('raw', n):
            ff('ffmpeg.log', '-i', src_avi, '-vf', 'format=rgb24', '-compression_level', '2', 'raw/%05d.png')
    assert complete('raw', n)

    # 2. Real-ESRGAN x4plus upscale + high-res Lanczos blend to 1024x1536
    if not complete('up', n):
        status(a.label, f'Real-ESRGAN x4plus ({n} frames)...')
        run([esr / 'realesrgan-ncnn-vulkan.exe', '-i', 'raw', '-o', 'up', '-n', 'realesrgan-x4plus', '-m', esr / 'models', '-s', '4', '-g', '0', '-t', '192', '-j', '1:1:2', '-f', 'png'], 'esr.log')
    assert complete('up', n)

    w_raw = round(a.blend_raw, 3)
    w_hi = round(1.0 - w_raw, 3)
    if not complete('hq', n):
        status(a.label, f'Blending to {a.scale}px width ({w_raw}/{w_hi})...')
        filt = f'[0:v]scale={a.scale}:-2:flags=lanczos,format=gbrp[ref];[1:v]scale={a.scale}:-2:flags=lanczos,format=gbrp[hi];[ref][hi]blend=all_expr={w_raw}*A+{w_hi}*B,format=rgb24'
        ff('ffmpeg.log', '-i', 'raw/%05d.png', '-i', 'up/%05d.png', '-filter_complex', filt, '-compression_level', '1', 'hq/%05d.png')
    assert complete('hq', n)

    # 3. Studio-edge global tone stabilization + cyclic endpoint wrap (0..n-1, plus copy of 0 as frame n+1)
    if not complete('stab', n + 1):
        status(a.label, 'Stabilizing studio edge luminance & creating cyclic sequence...')
        hq_files = sorted(Path('hq').glob('*.png'))
        imgs = [cv2.imread(str(p)) for p in hq_files]
        ref_edge = edge_mean(imgs[0].astype(np.float32))
        edges = np.array([edge_mean(im.astype(np.float32)) for im in imgs])
        deltas = (ref_edge - edges) * a.tone_lock
        deltas[0] = 0.0
        deltas[-1] = (ref_edge - edges[-1])
        corrected = []
        for i, im in enumerate(imgs):
            corr = np.clip(im.astype(np.float32) + deltas[i][None, None, :], 0, 255).astype(np.uint8)
            corrected.append(corr)
        # Gently converge final source frame halfway toward frame 0 before cyclic RIFE wrap
        corrected[-1] = np.clip(0.5 * corrected[-1].astype(np.float32) + 0.5 * corrected[0].astype(np.float32), 0, 255).astype(np.uint8)
        for i, corr in enumerate(corrected):
            cv2.imwrite(str(Path('stab') / f'{i + 1:05d}.png'), corr, [cv2.IMWRITE_PNG_COMPRESSION, 1])
        shutil.copyfile(Path('stab') / '00001.png', Path('stab') / f'{n + 1:05d}.png')
    assert complete('stab', n + 1)

    # 4. RIFE v4.6 clean 2x pass -> (optional second 2x pass for 60fps)
    m1 = 2 * (n + 1)
    if not complete('rife1', m1):
        status(a.label, f'RIFE pass 1 (2x on {n + 1} frames)...')
        run([rife / 'rife-ncnn-vulkan.exe', '-i', 'stab', '-o', 'rife1', '-m', rife / 'rife-v4.6', '-n', str(m1), '-g', '0', '-j', '2:1:2', '-f', '%05d.png'], 'rife.log')
    assert complete('rife1', m1)
    pass1 = sorted(Path('rife1').glob('*.png'))[: 2 * n + 1]

    if a.fps == 60:
        in2 = Path('rife1_in')
        in2.mkdir(exist_ok=True)
        for i, p in enumerate(pass1, 1):
            dst = in2 / f'{i:05d}.png'
            if dst.exists():
                dst.unlink()
            os.link(p, dst)
        m2 = 2 * len(pass1)
        if not complete('rife2', m2):
            status(a.label, f'RIFE pass 2 (2x on {len(pass1)} frames -> 60fps)...')
            run([rife / 'rife-ncnn-vulkan.exe', '-i', 'rife1_in', '-o', 'rife2', '-m', rife / 'rife-v4.6', '-n', str(m2), '-g', '0', '-j', '2:1:2', '-f', '%05d.png'], 'rife.log')
        assert complete('rife2', m2)
        timeline = sorted(Path('rife2').glob('*.png'))[: 4 * n]
    else:
        timeline = pass1[: 2 * n]

    for p in Path('timeline').glob('*.png'):
        p.unlink()
    for k, src_p in enumerate(timeline, 1):
        os.link(src_p, Path('timeline') / f'{k:05d}.png')

    dest = job / f'{outfit}.mp4'
    status(a.label, f'Encoding {len(timeline)} frames @ {a.fps}fps CRF {a.crf}...')
    ff(
        'ffmpeg.log',
        '-framerate', str(a.fps),
        '-i', 'timeline/%05d.png',
        '-frames:v', str(len(timeline)),
        '-an',
        '-vf', 'scale=out_color_matrix=bt709:out_range=tv,format=yuv420p',
        '-colorspace', 'bt709',
        '-color_primaries', 'bt709',
        '-color_trc', 'bt709',
        '-c:v', 'libx264',
        '-preset', 'slow',
        '-tune', 'film',
        '-crf', str(a.crf),
        '-g', str(a.fps * 2),
        '-movflags', '+faststart',
        '-map_metadata', '-1',
        dest,
    )
    ff('ffmpeg.log', '-i', dest, '-vf', f"select=not(mod(n\\,{max(1, len(timeline)//8)})),scale=230:-2,tile=4x2", '-frames:v', '1', '-q:v', '2', 'overview.jpg')
    status(a.label, f'Done {dest} ({len(timeline)} frames, {dest.stat().st_size} bytes)')

    if a.install:
        stage_media.mkdir(parents=True, exist_ok=True)
        out_media.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(dest, stage_media / f'{outfit}.mp4')
        shutil.copyfile(dest, out_media / f'{outfit}.mp4')
        status(a.label, 'Installed to 待发布 and 成品')


if __name__ == '__main__':
    main()
