from pathlib import Path
import argparse, os, time, sys, subprocess as sp, math, json, re, shutil
base=Path(__file__).resolve().parents[1]
project=base.parent
models=project/'制作'/'模型'
runner=project/'制作'/'引擎'/'cuda'/'sd-cli.exe'
dst=base/'原片'
dst.mkdir(exist_ok=True)
os.chdir(dst)
motion={
'B':'The woman in an embroidered black velvet evening dress and long satin opera gloves looks straight into the lens with both eyes. She does a gentle, clearly visible slow dance in place, shifts her weight from one hip to the other and back in a flowing rhythm, lifts one shoulder, inclines her head slightly to the side with a faint knowing smile, then eases back to the starting pose. Her raised black-gloved fingertips gently brush the hair at her ear. Her long hair moves softly in the breeze. Two dangling ruby earrings swing delicately. Her other hand remains by her thigh. ',
'H2':'A smiling woman with dimples in a black cheongsam embroidered with a golden dragon and a black feather stole. She sways gracefully in a slow dance. Her hips and shoulders gently shift from left to right and back. She keeps one hand gently near the long dangling golden earring and the other resting on the softly moving feather stole. She slightly tilts her head with playful warmth and smiles with her eyes while keeping her sweet dimpled smile steady without exaggerating her mouth, then settles back into the original pose. Loose bangs stir gently. ',
'A':'An elegant woman with thin silver rimless eyeglasses resting low on her nose, a fitted white silk shirt, and a black leather skirt. Looking over the top of the glasses, both eyes clearly above the upper lens edge without the frame crossing her eyes, she playfully adjusts her black tie just a little with her fingers and lets it glide back into place. Her other hand stays behind her back. She sways her shoulders gently and transfers her weight between her hips, keeping a soft composed smile, then returns naturally to her initial pose. The silver eyeglasses, shirt collar and tie remain intact. ',
'D':'She is wearing a fitted emerald-green silk qipao with magnolia embroidery, jade earrings, and her dark hair pinned up. She holds the same graceful three-quarter stance, turning her face gently towards the viewer while keeping direct eye contact. Her hand rests softly on her waist, the other hangs gracefully at her side. She slowly rolls a shoulder, shifts her weight and sways her hips, giving a subtle knowing smile as her long jade earrings swing before returning smoothly to the first pose. A few tendrils of hair dance softly around her temples. ',
'E':'The elegant woman wears a wine-red draped silk evening dress with a ruby necklace and ruby earrings. She gently sways to a slow rhythm, smoothly shifting her weight from side to side and back. Her shoulder rolls softly and her chin stays level, keeping her warm gaze directed straight at the lens without looking downward. She gives a faint alluring closed-mouth smile. Her hands stay relaxed as in the original pose. The tips of her long softly curled dark hair flutter freely and the silk catches the light as she eases back into her initial pose. '}
start='A single continuous realistic luxury fashion portrait on a locked-off tripod. The same beautiful adult Chinese woman in the reference holds warm direct eye contact with the viewer. '
end='At most one smooth symmetrical blink with clean eyelids and realistic eyelashes, never half-open or asymmetrical. Smooth soft continuous movement. Natural facial anatomy, consistent facial features, clear symmetric pupils and detailed irises with tiny catchlights, natural skin texture. Composed expression without mouth distortion, constant soft studio lighting and exposure, static dark seamless backdrop, fixed composition from the crown of her head to her thighs. A seamless loop.'
parser=argparse.ArgumentParser()
parser.add_argument('keys',nargs='+')
parser.add_argument('--w',type=int,default=544)
parser.add_argument('--frames',type=int,default=65)
parser.add_argument('--seed',type=int,default=5801)
parser.add_argument('--ver',default='test')
parser.add_argument('--tile',type=int,default=256)
parser.add_argument('--mem',type=float,default=2.0)
parser.add_argument('--vram',type=float,default=5.0)
parser.add_argument('--sample',default='euler')
parser.add_argument('--sigmas',default=None)
parser.add_argument('--shift',type=float,default=5)
parser.add_argument('--steps',type=int,default=4)
parser.add_argument('--one',action='store_true')
parser.add_argument('--wait',action='store_true')
parser.add_argument('--positive',default=None)
parser.add_argument('--sage',action='store_true')
parser.add_argument('--no-prefetch',action='store_true')
parser.add_argument('--lossless',action='store_true')
opt=parser.parse_args()
assert re.fullmatch(r'[a-zA-Z0-9_]+',opt.ver)
assert opt.w%32==0 and (opt.frames-1)%4==0
for filename in ['high.gguf','low.gguf','umt5.gguf','wan21.safetensors']:
 source=models/filename
 if opt.wait:
  deadline=time.time()+7200
  while not source.is_file() and time.time()<deadline:time.sleep(6)
 assert source.is_file(),source
 if not (dst/filename).is_file():os.link(source,dst/filename)
for index,key in enumerate(opt.keys):
 label=key+'_'+opt.ver
 file=dst/(label+'.avi')
 if file.exists() and (dst/(label+'.jpg')).is_file():continue
 initial=key+'.png'
 if not Path(initial).is_file():shutil.copyfile(project/'样图'/initial,dst/initial)
 prompt=start+motion[key]+end if not opt.positive else opt.positive
 seed=opt.seed+list(motion).index(key)*76
 outfile=label+'.avi'
 if opt.lossless:
  Path(label).mkdir(exist_ok=True)
  outfile=label+'/img%05d.png'
 args=['-M','vid_gen','--diffusion-model','low.gguf','--high-noise-diffusion-model','high.gguf','--t5xxl','umt5.gguf','--vae','wan21.safetensors','-i',initial]
 if not opt.one:args+=['--end-img',initial]
 args+=['-p',prompt,'--cfg-scale','1','--sampling-method',opt.sample,'--steps',str(opt.steps//2),'--high-noise-steps',str(opt.steps-opt.steps//2),'--flow-shift',str(opt.shift),'-W',str(opt.w),'-H',str(opt.w*3//2),'--video-frames',str(opt.frames),'--fps','16','--vae-tiling','--vae-tile-size',f'{opt.tile}x{opt.tile}','--vae-tile-overlap','0.20','--params-backend','disk','--max-vram',str(opt.vram),'--max-ram',str(opt.mem),'-t','5','-o',outfile,'-s',str(seed),'--compression-quality','100']
 if opt.sage:args+=['--sage-attn']
 else:args+=['--flash-attn','off,diffusion=on']
 if opt.sigmas:args+=['--sigmas',opt.sigmas]
 if opt.no_prefetch:args+=['--disable-prefetch']
 (dst/(label+'.json')).write_text(json.dumps(args,ensure_ascii=False,indent=1),encoding='utf-8')
 print('Starting',label,time.ctime(),flush=True)
 with open(label+'.log','wb') as log:
  task=sp.Popen([str(runner)]+args,stdout=log,stderr=sp.STDOUT,creationflags=sp.CREATE_NO_WINDOW|sp.BELOW_NORMAL_PRIORITY_CLASS)
  status=task.wait()
 if opt.lossless and status==0:
  sp.run(['ffmpeg','-v','error','-y','-framerate','16','-start_number','0','-i',outfile,'-vcodec','ffv1','-level','3','-pix_fmt','bgr0','-threads','5',str(file)],check=True)
 if status or not file.is_file():
  print('ERROR',label,status,flush=True);sys.exit(1)
 print('Complete',label,file.stat().st_size,time.ctime(),flush=True)
 for batch,filtergraph in [('',f'fps=12/{opt.frames/16},scale=218:-2,tile=6x2'),('-face',f'fps=12/{opt.frames/16},crop=iw*0.395:ih*0.263:iw*0.298:ih*0.045,scale=286:286:flags=lanczos,tile=4x3')]:
  sp.run(['ffmpeg','-v','error','-y','-threads','4','-i',str(file),'-vf',filtergraph,'-frames:v','1','-q:v','1',label+batch+'.jpg'],check=True)

