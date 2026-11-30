"""Editable hard-surface construction for the NEREID external refit, in vessel metres."""
from dataclasses import dataclass, field
from math import sin, cos, pi, sqrt

MATERIALS = {
    "chalk": ("Oxidised pressure plate", (.66, .67, .59)),
    "petrol": ("Weathered petrol enamel", (.20, .40, .41)),
    "steel": ("Heat-treated hull steel", (.30, .39, .43)),
    "keel": ("Keel bituminous coat", (.16, .21, .23)),
    "iron": ("Brushed clamp steel", (.56, .61, .60)),
    "ochre": ("Faded safety ochre", (.93, .56, .18)),
    "seal": ("Recessed acoustic rubber", (.089, .12, .13)),
    "lamp": ("Amber flood lens", (1, .65, .26)),
    "tissue": ("Rooted graft tissue", (.29, .12, .19)),
}

def add(a,b): return tuple(x+y for x,y in zip(a,b))
def sub(a,b): return tuple(x-y for x,y in zip(a,b))
def mul(a,f): return tuple(x*f for x in a)
def dot(a,b): return sum(x*y for x,y in zip(a,b))
def cross(a,b): return (a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0])
def unit(v):
    length=sqrt(dot(v,v))
    return mul(v,1/length) if length>1e-9 else (0,1,0)
def average(pts): return tuple(sum(d)/len(pts) for d in zip(*pts))
def interp(a,b,t): return a+(b-a)*t
def vlerp(a,b,t): return add(a,mul(sub(b,a),t))

@dataclass
class Part:
    name: str
    group: str
    solid: bool = False
    faces: list = field(default_factory=list)
    pivot: tuple = None

    def face(self,mat,pts,hint):
        pts=list(pts)
        if dot(cross(sub(pts[1],pts[0]),sub(pts[2],pts[0])),hint)<0: pts.reverse()
        # Faces are convex panels; separate normals retain their rolled plate breaks.
        for j in range(1,len(pts)-1):
            tri=(pts[0],pts[j],pts[j+1])
            if dot(cross(sub(tri[1],tri[0]),sub(tri[2],tri[0])),cross(sub(tri[1],tri[0]),sub(tri[2],tri[0])))>1e-11:
                self.faces.append((mat,tri))

    def loft(self,rows,mat, caps=True):
        centers=[average(r) for r in rows]
        for i,(a,b) in enumerate(zip(rows,rows[1:])):
            for j in range(len(a)):
                k=(j+1)%len(a);q=[a[j],a[k],b[k],b[j]]
                self.face(mat(j,i) if callable(mat) else mat,q,sub(average(q),vlerp(centers[i],centers[i+1],.5)))
        if caps:
            self.face(mat(0,0) if callable(mat) else mat,rows[0],sub(centers[0],centers[1]))
            self.face(mat(0,len(rows)-2) if callable(mat) else mat,rows[-1],sub(centers[-1],centers[-2]))

    def section(self,stations,mat):
        # Chamfered pressure-vessel section; width, crown and keel can change independently per station.
        outline=[(-.68,1),(.68,1),(1,.48),(1,-.46),(.70,-1),(-.70,-1),(-1,-.46),(-1,.48)]
        self.loft([[(x+w*a,y+h*b,z) for a,b in outline] for z,x,y,w,h in stations],mat)

    def tube(self,a,b,r,mat,r2=None,sides=8):
        if r2 is None:r2=r
        axis=unit(sub(b,a)); ortho=unit(cross(axis,(0,1,0) if abs(axis[1])<.88 else (1,0,0))); up=unit(cross(axis,ortho))
        self.loft([[add(c,add(mul(ortho,k*cos(2*pi*i/sides)),mul(up,k*sin(2*pi*i/sides)))) for i in range(sides)] for c,k in [(a,r),(b,r2)]],mat)

    def beam(self,a,b,w,h,mat):
        axis=unit(sub(b,a)); right=unit(cross((0,1,0) if abs(axis[1])<.93 else (1,0,0),axis)); up=unit(cross(axis,right))
        cut=.24
        shape=[(-1+cut,1),(1-cut,1),(1,1-cut),(1,-1+cut),(1-cut,-1),(-1+cut,-1),(-1,-1+cut),(-1,1-cut)]
        self.loft([[add(c,add(mul(right,w*x/2),mul(up,h*y/2))) for x,y in shape] for c in [a,b]],mat)

    def plate(self,outline,normal,thickness,bevel,mat,edge=None):
        central=average(outline);off=mul(unit(normal),thickness);rim=[]
        for p in outline:
            inset=mul(unit(sub(central,p)),min(bevel,sqrt(dot(sub(central,p),sub(central,p)))*.33))
            rim.append(add(add(p,off),inset))
        mid=[add(p,mul(off,.69)) for p in outline]
        self.face(mat,rim,normal);self.face(edge or mat,outline,mul(normal,-1))
        for i in range(len(outline)):
            j=(i+1)%len(outline);hint=sub(vlerp(outline[i],outline[j],.5),central)
            self.face(edge or mat,[outline[j],outline[i],mid[i],mid[j]],hint)
            self.face(mat,[mid[i],mid[j],rim[j],rim[i]],add(hint,normal))

    def collar(self,cx,cy,z0,z1,rx,ry,bore,mat,start=0,stop=360,steps=16,edge=None):
        def point(angle,rad,z):
            t=angle*pi/180;return (cx+rx*rad*cos(t),cy+ry*rad*sin(t),z)
        for i in range(steps):
            a=interp(start,stop,i/steps);b=interp(start,stop,(i+1)/steps)
            h=(cos((a+b)*pi/360),sin((a+b)*pi/360),0)
            def ring(z,r):return(point(a,r,z),point(b,r,z))
            for r,n in [(1,h),(bore,mul(h,-1))]:
                u,v=ring(z0,r);w,x=ring(z1,r);self.face(edge or mat,[u,v,x,w],n)
            for z,n in [(z0,(0,0,-1)),(z1,(0,0,1))]:
                u,v=ring(z,1);w,x=ring(z,bore);self.face(mat,[u,v,x,w],n)
        if stop-start<359:
            for a,sign in [(start,-1),(stop,1)]:
                u=a*pi/180
                self.face(edge or mat,[point(a,bore,z0),point(a,1,z0),point(a,1,z1),point(a,bore,z1)],(-sin(u)*sign,cos(u)*sign,0))

Z=(-39.2,-37.2,-34.3,-30.5,-26.4,-22,-17.1,-13,-7.4,-1,4.4,8.05,10.45,12.55,13.1)
W=(.09,2.10,3.91,5.24,6.13,6.45,6.78,6.92,7.10,7.13,7.02,6.64,4.88,2.18,.12)
L=(1.72,.21,-1.78,-3.03,-3.84,-4.25,-4.54,-4.70,-4.88,-5.02,-4.71,-4.14,-2.86,-.68,1.09)
H=(1.91,2.97,4.06,4.72,4.73,4.80,5.12,5.22,5.15,5.20,5.31,5.21,4.69,3.03,1.42)
def at(z,tab):
    for i in range(len(Z)-1):
        if z<Z[i+1]:return interp(tab[i],tab[i+1],max(0,(z-Z[i])/(Z[i+1]-Z[i])))
    return tab[-1]

def module(parts,name,group,solid=False):
    p=Part(name,group,solid);parts.append(p);return p

def mockup(choice):
    p=[]
    m=module(p,"Sealed pressure compartments","Pressure boundary")
    # Leave the protected stock well open on all three variants.
    for a,b in [(-38,-6.72),(2.72,12.86)]:
        stations=sorted(set([a,b]+[z for z in Z if a<z<b]))
        m.section([(z,0,(at(z,H)+at(z,L))/2,at(z,W),(at(z,H)-at(z,L))/2) for z in stations],"steel")
    m.section([(-6.72,0,2.46,6.98,2.56),(2.72,0,2.49,7.0,2.53)],"steel")
    bridge=module(p,"Glazed bridge envelope","Command")
    bridge.section([(-32.4,0,6.96,1.80,.60),(-30.6,0,6.60,5.3,1.40),(-25.0,0,6.45,5.82,1.60),(-18.1,0,5.52,3.55,.72)],"petrol")
    for sign in (-1,1):
        hand="Port" if sign<0 else "Starboard"
        pump=module(p,hand+" vector-drive envelope","Machinery")
        if choice==0:
            pump.section([(-41.5,sign*8.55,.24,1.92,1.70),(-35.6,sign*8.45,.12,2.22,1.91),(-26,sign*7.95,-.8,1.58,1.53),(-18.2,sign*6.80,-1.13,.60,.71)],"ochre")
            pump.beam((sign*3.5,3.1,-33),(sign*8.5,.1,-36.3),1.35,1.1,"chalk")
            pump.section([(-31,sign*5.40,-3.46,1.8,.63),(-23,sign*5.6,-5.25,1.95,.58),(-9.5,sign*5.4,-5.25,1.24,.64),(-7.22,sign*4.65,-4.16,.78,.41)],"keel")
        elif choice==1:
            pump.section([(-37.8,sign*10.7,-1.1,2.00,1.75),(-27.2,sign*10,-1.38,2.34,2.03),(-15,sign*8.3,-.94,1.73,1.72),(-8.6,sign*7,-1.0,.4,.4)],"ochre")
            pump.beam((sign*2.6,3.8,-29),(sign*10.4,-1.22,-30),1.90,1.45,"chalk")
        else:
            pump.section([(-40.1,sign*6.6,1,1.6,1.34),(-34,sign*7.1,.6,2.2,1.83),(-21.1,sign*6.50,-1.69,1.02,1.22)],"ochre")
            pump.beam((sign*6.0,-.9,-23),(sign*9.1,-3.83,-13.1),1.25,1.52,"chalk")
    crown=module(p,"Control silhouette","Command")
    if choice==0:
        crown.section([(-31.9,0,8.4,3.9,.37),(-29.4,0,8.8,6.1,.56),(-23.2,0,8.3,5.54,.60),(-19.2,0,6.3,2,.42)],"chalk")
        crown.section([(-29.8,0,8.68,.94,.26),(-27.7,0,10.2,1.15,1.48),(-24.8,0,10.5,1.08,1.88),(-22.3,0,8.69,.68,.66)],"petrol")
    elif choice==1:
        crown.beam((-5.95,4.8,-19),(-4.45,11.3,-18.6),1.45,1.45,"petrol")
        crown.beam((5.95,4.8,-19),(4.45,11.3,-18.6),1.45,1.45,"petrol")
        crown.beam((-4.45,11.3,-18.6),(4.45,11.3,-18.6),1.6,1.15,"chalk")
    else:
        crown.section([(-33.9,0,7.4,2.7,.42),(-27.5,0,8.8,5.90,.64),(-15.7,0,7.9,4.2,.37),(-11.8,0,5.8,2,.28)],"chalk")
    graft=module(p,"Organ suspension collar","Containment")
    graft.collar(0,1.5,10.1,11.6,5.14,4.20,.79,"ochre",steps=12)
    return p
