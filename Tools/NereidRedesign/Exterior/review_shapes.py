"""Draw orthographic plates from the editable mesh geometry (not concept painting)."""
from pathlib import Path
import sys
from PIL import Image,ImageDraw,ImageFont
from hull_forms import MATERIALS,average,sub,dot,unit,cross,mockup

def render(parts,size,eye,headroom=0):
    aim=(0,2,-13);front=unit(eye);right=unit(cross((0,1,0),front));up=unit(cross(front,right))
    items=[];xy=[]
    for part in parts:
        for mat,tri in part.faces:
            ps=[(dot(sub(p,aim),right),-dot(sub(p,aim),up)) for p in tri];xy+=ps
            n=unit(cross(sub(tri[1],tri[0]),sub(tri[2],tri[0])))
            if dot(n,front)<-.04:continue
            light=max(.23,.50+dot(n,unit((.43,.90,-.38)))*.49)
            rgb=MATERIALS[mat][1]
            color=tuple(int(min(1,k*(light if mat!="lamp" else 1.08)) *255) for k in rgb)
            items.append((dot(average(tri),front),ps,color))
    w,h=size;xx,yy=zip(*xy);scale=min((w-22)/(max(xx)-min(xx)),(h-19-headroom)/(max(yy)-min(yy)))
    cx=(min(xx)+max(xx))*.5;cy=(min(yy)+max(yy))*.5
    image=Image.new('RGB',(w*2,h*2),(14,29,36));dr=ImageDraw.Draw(image)
    for _,points,color in sorted(items,key=lambda e:e[0]):
        dr.polygon([((w*.5+(x-cx)*scale)*2,(h*.5+(y-cy)*scale)*2) for x,y in points],fill=color)
    return image.resize((w,h),Image.Resampling.LANCZOS)
def font(pt):
    try:return ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf",pt)
    except OSError:return ImageFont.load_default()
def variants():
    labels=[("Двухкильный траулер","Два привода, утопленная грузовая бухта, центральная рубка."),
            ("Портальная станция","Широкие понтоны и высокий внешний портал."),
            ("Низкий буксир","Удлинённый командный козырёк и боковые опоры.")]
    page=Image.new('RGB',(1200,690),(14,29,36));draw=ImageDraw.Draw(page)
    for k,(title,caption) in enumerate(labels):
        parts=mockup(k);row=k*230
        page.paste(render(parts,(550,184),(.80,.44,-.90)),(0,row))
        page.paste(render(parts,(555,180),(1,.14,.04)),(596,row))
        draw.text((25,row+182),title,font=font(21),fill=(232,194,132));draw.text((598,row+182),caption,font=font(16),fill=(179,198,200))
        draw.line((24,row+224,1171,row+224),fill=(45,65,68))
    return page
if __name__=="__main__":
    if "--renders" in sys.argv:
        inputs=Path(sys.argv[sys.argv.index("--renders")+1])
        page=Image.new("RGB",(1400,890),(25,40,47));draw=ImageDraw.Draw(page)
        for i,(name,label) in enumerate([("bow","Нос · подвеска живой мантии"),("stern","Корма · раздельные водомёты"),
                                          ("starboard","Правый борт · шлюз и скулы"),("keel","Киль · открытая грузовая бухта")]):
            x=(i%2)*700;y=(i//2)*445
            frame=Image.open(inputs/(name+".png")).convert("RGB").resize((700,376),Image.Resampling.LANCZOS)
            page.paste(frame,(x,y));draw.text((x+18,y+391),label,font=font(22),fill=(226,191,133))
        page.save(Path(__file__).with_name("Exterior-views.jpg"),quality=91)
    else:variants().save(Path(__file__).with_name("Silhouette-study.jpg"),quality=91)
