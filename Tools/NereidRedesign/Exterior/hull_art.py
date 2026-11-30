"""Manufacturing units of the twin-keel NEREID trawler. Unity vessel-local metres."""
from hull_forms import *
from pathlib import Path
import json

def clipped_panel(p,s,z0,z1,y0,y1,out,skin,thick=.18):
    cut=min(.52,(z1-z0)*.16,(y1-y0)*.25)
    path=[(z0,y0+cut),(z0+cut,y0),(z1-cut,y0),(z1,y0+cut),
          (z1,y1-cut),(z1-cut,y1),(z0+cut,y1),(z0,y1-cut)]
    p.plate([(s*(at(z,W)+out),y,z) for z,y in path],(s,0,0),thick,.15,skin,"keel")

def side_hull(parts,s,hand):
    g=hand+" pressure strake"
    for index,(z0,z1,lo,hi,color) in enumerate([
            (-34.7,-30.6,.42,2.89,"steel"),(-30.48,-25.87,-.44,3.42,"petrol"),
            (-25.74,-20.82,-.78,3.56,"chalk"),(-20.68,-16.10,-.74,3.62,"chalk"),
            (-15.97,-12.02,-.48,3.67,"petrol"),(-11.90,-8.13,-.44,3.74,"chalk")]):
        if s>0 and index==4: continue   # access to the starboard moon door
        p=module(parts,hand+" pressure jacket "+str(index+1),g,True)
        clipped_panel(p,s,z0,z1,lo,hi,.12,color,.32)
        for z in [z0+.7,z1-.70]:
            x=s*(at(z,W)+.47)
            p.tube((x-s*.02,lo+.36,z),(x+s*.066,lo+.36,z),.135,"iron",sides=6)
    # The panoramic glass runs uninterrupted; its crown and sill belong to separate lifting sections.
    for i,(z0,z1) in enumerate([(-7.99,-.62),(-.47,4.38),(4.62,8.12)]):
        p=module(parts,hand+" observation coaming "+str(i+1),g,True)
        clipped_panel(p,s,z0,z1,3.78,4.67,.00,"chalk",.39)
        clipped_panel(p,s,z0,z1,.00,.64,.00,"petrol",.28)
        z=z0+.53; p.beam((s*(at(z,W)+.40),4.20,z),(s*(at(z+.62,W)+.40),4.20,z+.62),.085,.14,"ochre")
    p=module(parts,hand+" dock registry plate",g)
    # Straight signboard and its studs provide a planar ground for live, editable lettering.
    x=s*7.19; z0,z1=-24.7,-16.8
    xy=[(z0,.65),(z0+.42,.26),(z1-.35,.26),(z1,.61),(z1,2.82),(z1-.32,3.10),(z0+.95,3.10),(z0,2.23)]
    p.plate([(x,y,z) for z,y in xy],(s,0,0),.12,.15,"petrol","seal")
    p.beam((x+s*.14,.63,z0+.52),(x+s*.14,.63,z1-.54),.04,.095,"ochre")
    for z in [z0+.39,z1-.38]:
        p.tube((x,.94,z),(x+s*.15,.94,z),.087,"iron",sides=6)
    # Outward sloping armoured ribs visually tie broadside to chine, away from the docking door.
    ribs=module(parts,hand+" fitted chine straps",g)
    for z in [-29.97,-25.85,-16.36,-11.76]:
        x=at(z,W); ribs.beam((s*(x+.45),.06,z),(s*(x*.80),-2.19,z-.78),.40,.39,"steel")

def machinery(parts,s,hand):
    g=hand+" propulsion cradle"; cx=s*8.45; cy=.05
    p=module(parts,hand+" flared waterjet bell",g,True)
    p.collar(cx,cy,-40.66,-39.86,2.05,1.97,.77,"chalk",steps=16,edge="steel")
    p.collar(cx,cy,-39.89,-38.52,1.88,1.83,.79,"ochre",steps=16,edge="petrol")
    p.collar(cx,cy,-40.69,-40.60,1.66,1.59,.927,"iron",steps=16)
    for angle in [16,104,196,284]:
        th=angle*pi/180
        p.tube((cx+cos(th)*1.79,cy+sin(th)*1.73,-40.66),(cx+cos(th)*1.79,cy+sin(th)*1.73,-40.76),.12,"iron",sides=6)
    def ax(z):return interp(8.45,6.78,max(0,min(1,(z+35.2)/16.2)))
    fair=module(parts,hand+" canted nacelle shoulders",g,True)
    for up in [-1,1]:
        fair.section([(z,s*ax(z),cy+up*y,w,h) for z,y,w,h in
            [(-39.87,1.65,1.01,.21),(-37.12,1.77,1.25,.38),(-32.48,1.66,1.46,.42),
             (-27.27,1.24,1.18,.34),(-22.04,.75,.93,.32),(-19.02,.35,.46,.18)]],
             lambda side,i:"chalk" if up==1 and side in [0,1,7] else "petrol" if up==1 else "keel")
    p=module(parts,hand+" drive gearbox cheek",g,True)
    for z0,z1,mat in [(-38.45,-33.72,"ochre"),(-33.50,-28.95,"petrol"),(-28.78,-24.56,"steel")]:
        def px(z):return s*(ax(z)+interp(1.70,1.09,(z+38.45)/14))
        p.plate([(px(z),y,z) for z,y in [(z0,.35),(z0+.68,-.87),(z1-.73,-1.14),(z1,-.44),(z1,.83),(z0+.52,1.10)]],(s,0,0),.27,.17,mat,"keel")
    p=module(parts,hand+" cast drive outriggers",g,True)
    for z,mat in [(-35.2,"chalk"),(-30.5,"steel")]:
        p.beam((s*3.12,2.62,z+1.53),(s*8.48,.72,z-.85),1.45,1.12,mat)
        p.beam((s*4.10,-1.0,z+1.80),(s*8.31,-.46,z-.56),.57,.67,"keel")
    p=module(parts,hand+" gearbox heat sink",g)
    for i in range(5):
        z=-32.89+i*.52;x=s*(ax(z)+1.82)
        p.beam((x,-.45,z),(x,.57,z+.43),.18,.15,"iron")
    g=hand+" trim and landing gear"
    p=module(parts,hand+" variable trim bottle",g,True)
    p.section([(z,s*x,y,w,h) for z,x,y,w,h in
        [(-26.61,6.5,-1.31,.57,.59),(-25.17,7.04,-1.59,1.14,1.07),
         (-23.76,7.30,-1.61,1.25,1.15),(-18.38,7.43,-1.61,1.22,1.12),
         (-16.64,7.14,-1.42,.89,.80),(-15.98,6.84,-1.14,.44,.42)]],
         lambda j,i:"chalk" if j in [0,1,7] else "petrol" if j in [2,6] else "keel")
    for i,z in enumerate([-24.4,-19.13]):
        p=module(parts,hand+" ballast saddle "+str(i+1),g)
        p.collar(s*(7.24 if i==0 else 7.42),-1.61,z-.20,z+.20,1.36,1.26,.86,"iron",steps=12,edge="steel")
        p.beam((s*5.92,-1.01,z),(s*7.29,-2.56,z),.52,.51,"ochre")
    for index,(stations,mat) in enumerate([
          ([(-33.30,4.8,-2.0,.65,.30),(-30.3,5.45,-3.61,1.05,.55),(-25.3,5.72,-4.86,1.51,.64),
            (-15.4,5.43,-5.0,1.33,.64),(-9.24,4.79,-4.88,1.20,.52),(-7.16,4.40,-4.30,.74,.38)],"keel"),
          ([(3.12,4.23,-4.17,.72,.37),(4.46,4.74,-4.28,.96,.48),(6.78,4.99,-3.53,.87,.45),(9.24,4.39,-2.11,.39,.19)],"petrol")]):
        p=module(parts,hand+" landing runner "+str(index+1),g,True)
        p.section([(z,s*x,y,w,h) for z,x,y,w,h in stations],lambda j,i:"steel" if j in [1,2,6,7] else mat)
    p=module(parts,hand+" keel suspension arms",g,True)
    for z in [-25.5,-12.4,4.85]:
        p.beam((s*at(z,W)*.91,-1.78,z),(s*(5.45 if z<0 else 4.82),-4.61,z-.74),.79,.78,"petrol")
        p.beam((s*at(z,W)*.92,-1.75,z+.47),(s*(5.47 if z<0 else 4.82),-4.45,z-.36),.17,.15,"ochre")

def command(parts):
    g="Pilot house and sonar"
    p=module(parts,"Floating bridge visor",g,True)
    p.section([(-32.97,0,7.73,2.78,.26),(-31.67,0,8.15,5.0,.41),(-29.48,0,8.62,6.13,.51),
               (-24.63,0,8.57,6.01,.59),(-21.84,0,7.92,5.38,.50),(-18.67,0,6.69,3.67,.39),
               (-16.28,0,5.61,1.88,.38)],lambda j,i:"chalk" if j in [0,1,7] else "keel" if j in [3,4,5] else "petrol")
    mast=module(parts,"Raked sounding tower",g,True)
    mast.section([(-30.10,0,8.86,.92,.27),(-28.5,0,9.37,1.4,.93),(-26.86,0,10.12,1.43,1.53),
                  (-25.17,0,10.36,1.31,1.81),(-23.63,0,9.94,1.06,1.45),(-21.8,0,8.23,.67,.42)],
                  lambda j,i:"ochre" if i in [2,3] and j in [2,6] else "petrol" if j in [1,2,6,7] else "steel")
    head=module(parts,"Transverse hydrophone array",g,True)
    head.section([(-27.19,0,11.79,1.68,.38),(-26.39,0,12.02,2.41,.43),(-24.82,0,12.04,2.47,.43),
                  (-24.23,0,11.89,2.04,.36)],lambda j,i:"chalk" if j in [0,1,7] else "keel")
    slots=module(parts,"Bridge visor awning and hydrophone comb",g)
    for s in [-1,1]:
        for i in range(5):
            z=-26.69+i*.43;slots.tube((s*2.22,11.88,z),(s*2.49,11.88,z),.10,"iron",sides=6)
        slots.beam((s*5.72,8.20,-29.33),(s*5.73,8.20,-25.47),.14,.22,"ochre")
        slots.beam((s*3.32,7.79,-32.53),(s*4.60,7.96,-31.75),.16,.18,"lamp")
        slots.beam((s*2.13,8.95,-28.85),(s*2.13,9.16,-25.11),.37,.32,"steel")
    hatch=module(parts,"Dorsal cooling gallery",g,True)
    hatch.section([(-22.56,0,8.49,2.24,.28),(-21.46,0,8.21,3.12,.41),(-18.46,0,7.08,2.87,.44),(-17.10,0,6.54,1.94,.28)],"steel")
    for i in range(7):
        z=-21.44+i*.50;y=8.71-i*.18
        hatch.beam((-2.12,y,z),(2.12,y,z),.20,.20,"iron")

def containment(parts):
    g="Kraken suspension cradle"
    for i,(start,stop) in enumerate([(5,65),(74,108),(116,172),(183,237),(246,289),(298,353)]):
        p=module(parts,"Cast gland sector "+str(i+1),g,True)
        p.collar(0,1.43,10.05,11.17,5.37,4.03,.84,"ochre",start,stop,5,"petrol")
        p.collar(0,1.43,11.18,11.47,5.23,3.94,.86,"iron",start+1,stop-1,5,"steel")
        p.collar(0,1.43,11.43,11.76,4.77,3.63,.89,"seal",start+2,stop-2,5)
        for deg in [start+6,stop-6]:
            a=deg*pi/180;x=5.05*cos(a);y=1.43+3.78*sin(a)
            p.tube((x,y,11.44),(x,y,11.60),.16,"keel",sides=6)
    for s in [-1,1]:
        hand="Port" if s<0 else "Starboard";p=module(parts,hand+" organ load fork",g,True)
        for level in [-1,1]:
            points=[(s*6.57,1.44+level*2.46,7.59),(s*5.68,1.44+level*2.52,9.85),(s*4.53,1.44+level*1.86,11.39),(s*3.78,1.44+level*1.56,12.61)]
            for j,(a,b) in enumerate(zip(points,points[1:])):p.beam(a,b,.74-.10*j,.73-.10*j,"chalk" if j==0 else "petrol")
            for j,a in enumerate(points[1:3]):
                p.tube(add(a,(-.34,0,0)),add(a,(.34,0,0)),.39-j*.05,"ochre",sides=8)
        hose=module(parts,hand+" tissue perfusion trunk",g)
        for level in [-1,1]:
            points=[(s*6.42,1.6+level*1.43,7.95),(s*6.33,1.57+level*1.7,9.2),(s*5.43,1.59+level*1.71,10.61),(s*5.06,1.59+level*1.38,11.37),(s*4.61,1.55+level*1.19,11.92)]
            for a,b in zip(points,points[1:]):hose.tube(a,b,.164,"seal")
            a,b=points[2:4];hose.tube(vlerp(a,b,.10),vlerp(a,b,.32),.20,"iron")

def dock(parts):
    g="Wet lock and lifting equipment"
    gate=module(parts,"Starboard lock crash frame",g,True)
    for z in [-16.13,-11.86]:
        gate.beam((7.16,-.46,z),(7.23,2.81,z),.56,.46,"petrol")
        gate.beam((7.23,1.38,z),(7.23,2.40,z),.61,.50,"ochre")
    gate.beam((7.15,2.90,-16.27),(7.15,2.90,-11.73),.51,.45,"chalk")
    foot=module(parts,"Davit foundation plates",g)
    # Below the articulated kingpost; no rail crosses the existing suspension cable or deck walk.
    for z in [-9.91,-7.77]:
        foot.beam((2.49,5.05,z),(4.90,5.05,z),.28,.23,"steel")
        for x in [2.66,4.68]:
            foot.tube((x,5.09,z),(x,5.24,z),.13,"ochre",sides=6)
    lights=module(parts,"Paired worklight steel housings",g)
    for s in [-1,1]:
        for z in [-8.57,7.84]:
            x=s*(at(z,W)+.54)
            lights.beam((x-s*.41,4.32,z),(x,4.21,z),.44,.40,"steel")
            lights.tube((x,4.21,z),(x+s*.09,4.17,z),.143,"lamp")

# Six existing attachment transforms in the pressure-works prefab. All levels use these sockets.
MANTLE_SOCKETS = [
    (5, (3.7488535, 2.0552141, 11.8962001)), (61, (1.5264111, 4.0173282, 12.0073689)),
    (120, (-2.1095981, 3.6130837, 12.0286574)), (180, (-3.723768, 1.5110166, 11.97063)),
    (243, (-1.6135802, -1.1671432, 11.950768)), (301, (1.9944345, -.9213648, 11.9034134))
]
MANTLE_FORMERS = [
    (9.52,5.41,3.80,.34), (10.69,5.06,3.71,.47), (11.61,4.69,3.55,.54),
    (12.31,4.20,3.36,.55), (13.22,3.60,2.88,.48), (13.91,2.91,2.54,.45), (14.39,2.10,1.91,.32)
]

def exposed_mantle(parts, detail="close"):
    data = json.loads((Path(__file__).parent/"Tripo/Mantle-levels.json").read_text())[detail]
    for index, (azimuth, pivot) in enumerate(MANTLE_SOCKETS):
        part = module(parts, "Outer mantle lobe "+str(index+1), "Kraken suspension cradle", True)
        part.pivot = pivot
        points = []
        for x, y, height in data["vertices"]:
            # The flat cut at -X beds into the clamp. The carved flank (+Z) faces out.
            u = max(0., min(1., x+.5))
            pos = 6*u
            section = min(5, int(pos))
            z, rx, ry, width = vlerp(MANTLE_FORMERS[section], MANTLE_FORMERS[section+1], pos-section)
            latitude = y/.438964844
            az = azimuth*pi/180 + .1*sin(index*.81+pos*.89) + pos*.027
            az += latitude*width + .038*sin(pi*u)*cos(index*1.72)
            radius = .951 + .23*height/.302124023 + .018*sin(2*pi*u+index*.77)
            x=cos(az)*rx*radius
            y=1.43+sin(az)*ry*radius
            z+=.12*latitude*sin(index+pos*.87)
            # The holding metal and the entry cut stay on the vessel. The exposed distal
            # portion follows the enlarged mantle in the same anatomical frame as its carrier.
            past=max(0.,2*z-19.)
            u=min(1.,past/8.5);ease=u*u*(3-2*u)
            points.append((x*(1+.62*ease),1.75+(y-1.75)*(1+.66*ease),z+.40*past*past/(past+2.5)))
        for a,b,c in data["triangles"]:
            # X/azimuth/radius reverses handedness. Preserve the cut-in fold normals.
            part.faces.append(("tissue", (points[a],points[c],points[b])))

def upper_skin(parts,s,hand):
    p=module(parts,hand+" shoulder shell leaves",hand+" pressure strake",True)
    def roof(x,z):
        bot,top=at(z,L),at(z,H);sill=max(-.31,bot+(top-bot)*.29)
        brow=sill+(top-sill)*.76
        return brow+(top-brow)*sqrt(max(0,1-(abs(x)/at(z,W))**2))
    def lid(z0,z1,a,b,mat):
        width=at((z0+z1)/2,W);x0=s*width*a;x1=s*width*b
        corner=.44 if z1-z0>3 else .25;step=s*.28
        outline=[(x0,z0+corner),(x0+step,z0),(x1-step,z0+.28),(x1,z0+corner+.28),
                 (x1,z1-.63),(x1-step,z1-.15),(x0+step,z1),(x0,z1-.38)]
        p.plate([(x,roof(x,z)+.028,z) for x,z in outline],(0,1,0),.20,.18,mat,"steel")
    for z0,z1,mat in [(-15.73,-10.53,"petrol"),(-10.34,-6.22,"steel"),
                       (-5.92,-.68,"petrol"),(-.27,4.47,"chalk"),(4.73,8.41,"petrol")]:
        if s>0 and z0==-10.34:continue
        lid(z0,z1,.52,.91,mat)
    gallery=module(parts,hand+" aft shoulder induction",hand+" pressure strake",True)
    for i in range(4):
        z=-15.18+i*.85;x=s*4.79;y=roof(x,z)+.32
        gallery.beam((x-s*.72,y+.12,z+.24),(x+s*.82,y-.19,z),.26,.21,"iron")
    p=module(parts,hand+" keel wear strips",hand+" trim and landing gear")
    for z0,z1 in [(-29.54,-24.13),(-23.88,-16.32),(-16.09,-8.08),(3.20,7.59)]:
        row=[]
        for z in [z0,(z0+z1)*.5,z1]:
            w=at(z,W);low=at(z,L);row.append((z,s*w*.37,low+.18,.21,.17))
        p.section(row,"steel")

def production():
    parts=[]
    for s in [-1,1]:
        hand="Port" if s<0 else "Starboard"
        side_hull(parts,s,hand);machinery(parts,s,hand)
    command(parts); containment(parts); dock(parts)
    exposed_mantle(parts)
    for s in [-1,1]:upper_skin(parts,s,"Port" if s<0 else "Starboard")
    return parts
