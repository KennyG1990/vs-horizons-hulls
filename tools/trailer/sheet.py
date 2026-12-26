"""A sheet of stills from every clip in a folder: sheet.py FOLDER OUT [names...]"""
import sys,subprocess,glob,os; from PIL import Image, ImageDraw
d,out,*want=sys.argv[1:]; fs=[f for f in sorted(glob.glob(d+"/*.mp4"),key=os.path.getmtime) if not want or os.path.basename(f)[:-4] in want]; rows=[]
for f in fs:
    r=subprocess.run(["ffprobe","-v","error","-show_entries","format=duration","-of","csv=p=0",f],capture_output=True,text=True).stdout.strip()
    if not r or r=="N/A": continue
    L=float(r); ims=[]
    for k in (.08,.5,.92):
        o="run/film/_t.png"; subprocess.run(["ffmpeg","-y","-loglevel","error","-ss",str(L*k),"-i",f,"-frames:v","1","-vf","scale=420:-2",o]); ims.append(Image.open(o).convert("RGB"))
    rows.append((os.path.basename(f)[:-4]+f" {L:.1f}s",ims))
H=235; im=Image.new("RGB",(1260,H*len(rows)))
for i,(n,ims) in enumerate(rows):
    for k,q in enumerate(ims): im.paste(q,(k*420,i*H))
    ImageDraw.Draw(im).text((8,i*H+6),n,fill=(255,255,0))
im.save(out); print(im.size,[n for n,_ in rows])
