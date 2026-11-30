"""Fabricated roof plant, drive casings, load lips and docking fairlead for the NEREID."""
from math import cos, pi, sin
from hull_forms import Part, add, sub, mul, unit, cross, at, W, H, module, interp

def cast_pan(part, outline, layers, finish):
    """Loft a flanged, sloping bed from its own footprint; y, inset and material vary per tier."""
    cx=sum(p[0] for p in outline)/len(outline)
    cz=sum(p[1] for p in outline)/len(outline)
    rows=[[(cx+(x-cx)*k,y,cz+(z-cz)*k) for x,z in outline] for y,k,_ in layers]
    part.loft(rows,lambda side,station:layers[min(station,len(layers)-1)][2] if station<len(rows)-1 else finish)

def annulus(part, center, axis, outer, inner, depth, finish, wall, sides=14):
    axis=unit(axis)
    a=unit(cross(axis,(0,1,0) if abs(axis[1])<.85 else (0,0,1)))
    b=cross(axis,a)
    def pt(i,r,t):
        angle=2*pi*i/sides
        return add(center,add(mul(axis,t),add(mul(a,r*cos(angle)),mul(b,r*sin(angle)))))
    for i in range(sides):
        j=i+1
        h=add(mul(a,cos(2*pi*(i+.5)/sides)),mul(b,sin(2*pi*(i+.5)/sides)))
        for radius,normal in [(outer,h),(inner,mul(h,-1))]:
            part.face(wall,[pt(i,radius,0),pt(j,radius,0),pt(j,radius,depth),pt(i,radius,depth)],normal)
        for t,n in [(depth,axis),(0,mul(axis,-1))]:
            part.face(finish,[pt(i,outer,t),pt(j,outer,t),pt(j,inner,t),pt(i,inner,t)],n)

def elbow(part, points, radius, color, sides=8):
    rings=[]
    for i,c in enumerate(points):
        tangent=unit(sub(points[min(i+1,len(points)-1)],points[max(0,i-1)]))
        a=unit(cross(tangent,(0,1,0) if abs(tangent[1])<.96 else (1,0,0)))
        b=cross(tangent,a)
        rings.append([add(c,add(mul(a,radius*cos(2*pi*j/sides)),mul(b,radius*sin(2*pi*j/sides)))) for j in range(sides)])
    part.loft(rings,color)

def roof_cell(parts):
    name="Roof plant and inspection"
    # Off-axis seawater intercooler, recessed intake face and pipe connections at opposite ends.
    bed=module(parts,"Seawater intercooler skid",name,True)
    cast_pan(bed,[(-5.70,-16.50),(-4.90,-17.29),(-2.18,-17.02),(-1.88,-16.45),
                  (-1.97,-8.48),(-2.51,-7.85),(-5.07,-8.11),(-5.65,-8.85)],
             [(4.57,1,"keel"),(5.05,1,"iron"),(5.27,.96,"petrol")],"steel")
    body=module(parts,"Intercooler plenum and intake lip",name,True)
    body.section([(-16.71,-3.74,5.25,1.16,.23),(-15.83,-3.72,5.76,1.58,.73),
                  (-14.98,-3.69,5.98,1.55,.98),(-10.67,-3.66,5.94,1.48,.85),
                  (-9.10,-3.64,5.51,1.16,.45),(-8.56,-3.66,5.26,.73,.26)],
                 lambda j,i:"petrol" if j in [1,2,6,7] else "steel" if j in [0,3] else "keel")
    # A dark cast seat under overlapping shutters. Their gaps remain visible at a steep roof angle.
    louvers=module(parts,"Intercooler folded shutter cassette",name)
    outline=[(-4.78,6.91,-14.86),(-2.80,6.91,-14.86),(-2.55,6.82,-14.48),
             (-2.61,6.68,-11.12),(-4.58,6.68,-11.10),(-4.86,6.78,-11.51)]
    louvers.plate(outline,(0,1,0),.045,.03,"seal")
    for i in range(6):
        z=-14.73+i*.56;y=6.97-.031*i
        louvers.plate([(-4.67,y,z),(-2.75,y,z),(-2.68,y+.20,z+.19),(-2.93,y+.24,z+.34),
                       (-4.69,y+.24,z+.34)],(0,1,0),.055,.028,"iron","steel")
    couplers=module(parts,"Bronze return header and service unions",name)
    for x,z_end in [(-4.29,-16.88),(-3.14,-17.38)]:
        path=[(x,5.54,-15.74),(x,5.57,-16.32),(x,5.45,z_end),(x,5.28,z_end-.28),(x,4.93,z_end-.28)]
        elbow(couplers,path,.19,"ochre")
        couplers.tube((x,5.57,-16.16),(x,5.57,-16.34),.258,"iron")
    cap=module(parts,"Dorsal valve chest and dogged access hatch",name,True)
    cast_pan(cap,[(1.65,2.48),(4.91,2.48),(5.56,3.06),(5.45,6.94),(4.80,7.32),(1.75,7.03),(1.35,6.38),(1.31,3.03)],
             [(4.74,1,"keel"),(5.12,.99,"iron"),(5.38,.91,"petrol"),(5.55,.85,"chalk")],"petrol")
    ring=module(parts,"Dorsal access wheel and dog ears",name)
    c=(3.42,5.54,4.93)
    ring.tube(c,add(c,(0,.10,0)),.93,"seal",sides=12)
    annulus(ring,add(c,(0,.09,0)),(0,1,0),.88,.74,.105,"iron","keel")
    ring.tube(add(c,(0,.08,0)),add(c,(0,.16,0)),.696,"petrol",sides=12)
    ring.tube(add(c,(0,.14,0)),add(c,(0,.36,0)),.11,"iron",sides=8)
    annulus(ring,add(c,(0,.33,0)),(0,1,0),.42,.346,.07,"ochre","steel",12)
    for k in range(4):
        a=k*pi/2;d=(cos(a),0,sin(a));ring.beam(add(c,(0,.35,0)),add(add(c,(0,.35,0)),mul(d,.38)),.088,.072,"iron")
        p=add(add(c,(0,.16,0)),mul(d,.91));ring.beam(sub(p,mul(d,.13)),add(p,mul(d,.12)),.12,.09,"ochre")

def cargo_and_glass(parts,sign,side):
    group="Cargo and glazing"
    # The cage must pass through the rectangular hatch and slide below both roof doors.
    skid=module(parts,side+" cargo well guide shoe",group,True)
    x=sign*2.68
    skid.section([(-5.90,x,5.00,.23,.13),(-5.24,x,5.21,.36,.32),(-4.82,x,5.36,.40,.46),
                  (-1.25,x,5.31,.36,.41),(-.65,x,5.13,.29,.28),(-.28,x,5.02,.16,.13)],
                 lambda j,i:"ochre" if j==0 else "iron" if j in [1,7] else "steel")
    for z in [-4.58,-2.5,-1.17]:
        skid.tube((x-sign*.08,5.37,z),(x+sign*.38,5.37,z),.17,"seal",sides=8)
        skid.tube((x+sign*.35,5.37,z),(x+sign*.42,5.37,z),.135,"iron",sides=8)
    frame=module(parts,side+" tapered window knees and glazing stops",group,True)
    for z in [-7.85,-.62,4.50,8.13]:
        x=sign*(at(z,W)+.16)
        # Keep the broad bay clear above the eyeline: narrow tapered end frames at real bay seams only.
        for y0,y1,d0,d1 in [(.42,.98,.42,.13),(3.43,4.26,.13,.44)]:
            yz=[(y0,z-d0),(y0,z+d0),(y1,z+d1),(y1,z-d1)]
            frame.plate([(x,y,t) for y,t in yz],(sign,0,0),.24,.095,"steel","keel")
        for y in [.65,3.75]:
            frame.tube((x,y,z),(x+sign*.3,y,z),.108,"iron",sides=6)

def drives(parts,side,hand):
    g="Drive thrust bearings";x=side*8.45
    pod=module(parts,hand+" serviceable thrust bearing pod",g,True)
    pod.section([(-38.83,x,1.53,.62,.24),(-37.88,x,1.99,1.04,.70),(-36.64,x,2.13,1.13,.82),
                 (-34.91,x,2.03,1.01,.81),(-33.27,x,1.88,.79,.49),(-32.83,x,1.71,.42,.19)],
                 lambda j,i:"petrol" if j in [0,1,7] else "iron" if j==2 else "steel")
    face=module(parts,hand+" gearbox oil inspection and ribs",g)
    # Raised oval inspection casting with a replaceable cover. Transverse stiffeners terminate in the shell.
    face.tube((x,2.63,-36.36),(x,2.92,-36.36),.65,"seal",sides=10)
    face.tube((x,2.91,-36.36),(x,3.02,-36.36),.59,"ochre",sides=10)
    face.tube((x,3.02,-36.36),(x,3.08,-36.36),.21,"iron",sides=8)
    for z in [-37.72,-34.87]:
        face.beam((x-side*.92,2.30,z),(x-side*.64,2.82,z),.18,.20,"iron")
        face.beam((x+side*.92,2.30,z),(x+side*.64,2.82,z),.18,.20,"iron")
    feed=module(parts,hand+" drive feed manifold",g)
    for h in [0,.46]:
        path=[(x+side*.72,2.10,-34.64+h),(x+side*1.05,2.04,-34.40+h),(x+side*1.27,1.67,-33.89+h),
              (x+side*1.27,.69,-33.66+h),(x+side*1.02,.40,-33.36+h)]
        elbow(feed,path,.14,"ochre" if h==0 else "iron")

def shield_service(parts,sign,hand):
    g="Shield generator carriers";x=sign*7.09
    case=module(parts,hand+" induction carrier and armored feeder",g,True)
    # Carry loads around the actual three powered emitter faces; leave their glazing and optical cones open.
    for z in [-4.73,-2.00,.73]:
        for k in [-1,1]:
            zz=z+k*.61
            yz=[(.43,zz-.11),(.43,zz+.13),(.19,zz+.22),(-.42,zz+.13),(-.53,zz-.09),(-.28,zz-.17)]
            case.plate([(x,y,t) for y,t in yz],(sign,0,0),.23,.07,"petrol","iron")
            case.tube((x,-.24,zz),(x+sign*.25,-.24,zz),.09,"ochre",sides=6)
    runner=module(parts,hand+" induction bus and couplings",g)
    path=[(sign*6.78,.28,-6.14),(x,.42,-5.80),(x,.49,-4.33),(x,.49,.92),(sign*6.98,.36,1.67)]
    elbow(runner,path,.128,"seal")
    for z in [-5.21,-3.15,-.42,.94]:
        runner.tube((x,.49,z-.10),(x,.49,z+.10),.17,"iron",sides=8)

def docking(parts):
    g="Starboard docking portal"
    frame=module(parts,"Starboard pressure door storm lintel",g,True)
    outline=[(7.29,2.62,-16.43),(7.29,2.62,-15.72),(7.29,2.99,-15.23),(7.29,2.99,-12.78),
             (7.29,2.56,-12.27),(7.29,2.56,-11.59),(7.29,3.46,-11.68),(7.29,3.85,-12.34),
             (7.29,3.85,-15.96),(7.29,3.48,-16.43)]
    for a,b,c,d in [(0,1,8,9),(1,2,8,8),(2,3,7,8),(3,4,7,7),(4,5,6,7)]:
        indices=list(dict.fromkeys([a,b,c,d]))
        frame.plate([outline[i] for i in indices],(1,0,0),.60,.09,"petrol","iron")
    for z in [-16.23,-11.77]:
        frame.beam((7.57,2.70,z),(7.56,.03,z),.31,.29,"steel")
        frame.beam((7.55,.34,z),(7.89,-.37,z),.42,.33,"ochre")
    marker=module(parts,"Starboard forked amber approach optic",g)
    # Asymmetrical fork and broad warm lenses can be distinguished from the teal shield from open water.
    for sign,z in [(-1,-15.76),(1,-12.19)]:
        path=[(7.93,3.04,z+sign*.28),(7.98,3.31,z),(7.98,3.39,z-sign*.61)]
        for a,b in zip(path,path[1:]):marker.beam(a,b,.18,.18,"lamp")
        marker.tube((7.70,.83,z+sign*.36),(7.88,.83,z+sign*.36),.19,"keel",sides=10)
        marker.tube((7.89,.83,z+sign*.36),(7.97,.83,z+sign*.36),.12,"lamp",sides=10)

def revision_parts():
    parts=[]
    roof_cell(parts)
    docking(parts)
    for sign,hand in [(-1,"Port"),(1,"Starboard")]:
        cargo_and_glass(parts,sign,hand);drives(parts,sign,hand);shield_service(parts,sign,hand)
    return parts

if __name__=="__main__":
    from export_unity import DEST,prefab
    prefab(DEST/"Industrial exterior refit.prefab",revision_parts())
