"""App icon (Dot Board signature: gold wrap + orange seal in a gold ring on stone).

    python make_icon.py        (needs Pillow)

Writes Assets/Art/AppIcon.png (1024, legacy + round) and AppIconBack.png / AppIconFore.png
(432 px adaptive layers; the foreground stays inside the 66% safe zone).
    python make_icon.py <dir>  writes them to <dir> instead, plus preview.png
"""
import sys
from PIL import Image, ImageDraw, ImageFilter, ImageChops
import os
G=os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT=sys.argv[1] if len(sys.argv) > 1 else os.path.join(G, 'Assets', 'Art')
NAVY=(23,30,39); GOLD=(217,169,58); GOLD2=(201,161,90); ORANGE=(242,106,33)
stone=Image.open(G+'/Assets/Resources/UI/stone.png').convert('RGB')
wrap=Image.open(G+'/Assets/Resources/UI/logo_wrap.png').convert('RGBA')

def background(n):
    bg=stone.resize((n,n)).convert('RGB')
    bg=Image.blend(Image.new('RGB',(n,n),NAVY),bg,0.55)
    glow=Image.new('L',(n,n),0); d=ImageDraw.Draw(glow)
    d.ellipse((n*0.18,n*0.14,n*0.82,n*0.78),fill=255)
    glow=glow.filter(ImageFilter.GaussianBlur(n*0.12))
    warm=Image.new('RGB',(n,n),(70,48,22))
    return Image.composite(warm,bg,glow.point(lambda v:int(v*0.55)))

def bold_wrap(h):
    w=wrap.resize((int(wrap.width*h/wrap.height),h),Image.LANCZOS)
    px=w.load(); W,H=w.size
    gold_a=Image.new('L',(W,H),0); or_a=Image.new('L',(W,H),0)
    ga=gold_a.load(); oa=or_a.load()
    for y in range(H):
        for x in range(W):
            r,g,b,al=px[x,y]
            if al<20: continue
            if r>180 and g<150 and b<110: oa[x,y]=al          # the orange seal
            else: ga[x,y]=al
    k=max(3,(h//120)|1)
    ga2=gold_a.filter(ImageFilter.MaxFilter(k)).filter(ImageFilter.GaussianBlur(0.6))
    oa2=or_a.filter(ImageFilter.MaxFilter(3))
    out=Image.new('RGBA',(W,H),(0,0,0,0))
    out.alpha_composite(Image.merge('RGBA',(*Image.new('RGB',(W,H),(232,184,78)).split(),ga2)))
    out.alpha_composite(Image.merge('RGBA',(*Image.new('RGB',(W,H),ORANGE).split(),oa2)))
    return out

def foreground(n, scale):
    fg=Image.new('RGBA',(n,n),(0,0,0,0)); d=ImageDraw.Draw(fg)
    R=n*0.5*scale; c=n/2; lw=max(2,int(n*0.022))
    d.ellipse((c-R,c-R,c+R,c+R),outline=GOLD,width=lw)          # gold ring (coin rim)
    d.ellipse((c-R+lw*1.8,c-R+lw*1.8,c+R-lw*1.8,c+R-lw*1.8),outline=GOLD2+(110,),width=max(1,lw//3))
    wr=bold_wrap(int(R*1.62))
    fg.alpha_composite(wr,(int(c-wr.width/2),int(c-wr.height/2+R*0.02)))
    return fg

# legacy / round: full icon 1024
n=1024
icon=background(n).convert('RGBA'); icon.alpha_composite(foreground(n,0.80))
icon.convert('RGB').save(OUT+'/AppIcon.png')
# adaptive: 432 layers (safe zone = inner 66%)
background(432).save(OUT+'/AppIconBack.png')
foreground(432,0.60).save(OUT+'/AppIconFore.png')
# preview: launcher sizes + circle mask
prev=Image.new('RGB',(900,320),(240,240,240))
for i,s in enumerate([192,96,48]):
    im=icon.resize((s,s),Image.LANCZOS)
    m=Image.new('L',(s,s),0); ImageDraw.Draw(m).ellipse((0,0,s,s),fill=255)
    prev.paste(im,(20+i*230,20),m)
a=Image.open(OUT+'/AppIconBack.png').convert('RGBA'); a.alpha_composite(Image.open(OUT+'/AppIconFore.png'))
a=a.resize((260,260)); m=Image.new('L',(260,260),0); ImageDraw.Draw(m).rounded_rectangle((26,26,234,234),radius=60,fill=255)
prev.paste(a,(620,20),m)
if len(sys.argv) > 1: prev.save(OUT+'/preview.png')  # preview only when writing to a scratch folder
