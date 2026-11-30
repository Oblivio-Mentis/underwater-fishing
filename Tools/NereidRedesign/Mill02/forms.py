"""Small convex sheet-metal and turned-part library, in Unity local metres."""
from pathlib import Path
from math import pi, sin, cos
import sys
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Exterior"))
from hull_forms import Part, add, sub, mul, unit, vlerp, cross, dot


def part(parts, name, group, pivot=None):
    obj=Part(name,group,pivot=pivot)
    parts.append(obj)
    return obj


def body(p, center, size, paint="blue", bevel=.14):
    x,y,z=center; w,h,d=(v*.5 for v in size)
    # Eight folded longitudinal edges and two inset return faces.
    def ring(at,scale):
        a=w*scale; b=h*scale; c=min(a,b)*bevel
        return [(x+dx,y+dy,at) for dx,dy in
                [(-a+c,-b),(a-c,-b),(a,-b+c),(a,b-c),(a-c,b),(-a+c,b),(-a,b-c),(-a,-b+c)]]
    lip=min(w,h,d)*bevel*.5
    p.loft([ring(z-d,.93),ring(z-d+lip,1),ring(z+d-lip,1),ring(z+d,.93)],paint)


def panel(p, coords, axis, level, thickness, paint, edge="frame"):
    # Coordinates for X are (z,y), for Z (x,y), for Y (x,z).
    def pt(a,b):
        return (level,b,a) if axis=="X" else (a,b,level) if axis=="Z" else (a,level,b)
    normal={"X":(1,0,0),"Z":(0,0,1),"Y":(0,1,0)}[axis]
    if thickness<0: normal=mul(normal,-1)
    p.plate([pt(a,b) for a,b in coords],normal,abs(thickness),min(.014,abs(thickness)*.6),paint,edge)


def tube(p,a,b,r,mat,r2=None,sides=10):
    p.tube(a,b,r,mat,r2,sides)


def disc(p, center, axis, stages, sides=12):
    for (d,r,mat),(d2,r2,_) in zip(stages,stages[1:]):
        p.tube(add(center,mul(axis,d)),add(center,mul(axis,d2)),r,mat,r2,sides)


def loop(p,center,axis,rx,ry,width,bore,mat,sides=12):
    ax=unit(axis);u=unit(cross((0,1,0) if abs(ax[1])<.8 else (1,0,0),ax));v=cross(ax,u)
    def pt(i,k,d):
        t=2*pi*i/sides
        return add(center,add(mul(ax,d),add(mul(u,rx*cos(t)*k),mul(v,ry*sin(t)*k))))
    for i in range(sides):
        j=(i+1)%sides
        for d in [-width*.5,width*.5]:
            p.face(mat,[pt(i,1,d),pt(j,1,d),pt(j,bore,d),pt(i,bore,d)],mul(ax,1 if d>0 else -1))
        for k in [1,bore]:
            p.face(mat,[pt(i,k,-width*.5),pt(j,k,-width*.5),pt(j,k,width*.5),pt(i,k,width*.5)],
                   mul(sub(pt(i,1,0),center),1 if k==1 else -1))


def pipe(p, points,r,paint):
    for a,b in zip(points,points[1:]):p.tube(a,b,r,paint,sides=8)


def gauge(p,x,y,z,r=.10):
    disc(p,(x,y,z),(0,0,1),[(0,r,"frame"),(.028,r,"alloy"),(.038,r*.84,"ivory"),(.040,r*.84,"ivory")],12)
    for i in range(7):
        t=(-.8+i*.27)*pi
        p.beam((x+cos(t)*r*.62,y+sin(t)*r*.62,z+.043),(x+cos(t)*r*.76,y+sin(t)*r*.76,z+.043),
               .007,.008,"frame")
    p.beam((x,y,z+.046),(x-r*.48,y+r*.34,z+.046),.012,.010,"rust")
