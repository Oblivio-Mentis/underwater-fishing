"""Seat eyes and orbit rims on the mantle, shape the basal webs, and preserve the established FBX structure."""
from pathlib import Path
from math import exp, sin, pi, sqrt
from array import array
from collections import defaultdict
import numpy as np
from mathutils.bvhtree import BVHTree
from Tripo import arm_surface, bow_pleats as base

NAMES=("Nereid_CreatureSkin","Nereid_CreatureDark","Nereid_CreatureEye","Nereid_CreatureGill")
HERE=Path(__file__).resolve().parent
ARCHIVE=HERE/"Anatomy-rest.npz"

def faces(g):
    poly=[]
    for i in base.field(g,b"PolygonVertexIndex").props[0]:
        poly.append(i if i>=0 else ~i)
        if i<0:
            yield poly
            poly=[]

def pieces(n,polys):
    parent=list(range(n))
    def key(i):
        while parent[i]!=i:
            parent[i]=parent[parent[i]];i=parent[i]
        return i
    for poly in polys:
        for i in poly[1:]:parent[key(i)]=key(poly[0])
    groups=defaultdict(list)
    for i in range(n):groups[key(i)].append(i)
    return [np.asarray(g) for g in groups.values()]

def smooth(x):
    x=np.clip(x,0,1)
    return x*x*(3-2*x)

def pressure_body(points):
    """Form the broad bow mantle outside the fixed 19 m feeding corridor (NereidBowProfile03)."""
    past=np.maximum(0,points[:,2]-19)
    ease=smooth(past/8.5)
    fitted=points.copy()
    fitted[:,0]=points[:,0]*(1+.62*ease)
    fitted[:,1]=3.5+(points[:,1]-3.5)*(1+.66*ease)
    fitted[:,2]=points[:,2]+.80*past*past/(past+2.5)
    return fitted

def extend_tentacles(skin, faces):
    """Resize the eight existing arms after fitting the mantle. Keep every attachment fixed."""
    fitted=skin.copy()
    t=np.linspace(0,1,43)
    extension=smooth((t-.12)/.63)
    girth=smooth((t-.12)/.40)
    for indices in pieces(len(skin),faces):
        if len(indices)!=43*18:
            continue
        rings=skin[indices].reshape(43,18,3)
        centers=rings.mean(axis=1)
        reach=(centers-centers[5])*extension[:,None]*np.array([.46,.38,.49])
        section=(rings-centers[:,None,:])*(1+.46*girth[:,None,None])
        fitted[indices]=(centers[:,None,:]+reach[:,None,:]+section).reshape(-1,3)
    return fitted


def fitted_arms(original, polys):
    fitted={name:pressure_body(points) for name,points in original.items()}
    fitted[NAMES[0]]=extend_tentacles(fitted[NAMES[0]],polys[NAMES[0]])
    parts={name:pieces(len(points),polys[name]) for name,points in original.items()}
    with np.load(ARCHIVE) as neutral:
        tags=arm_surface.fit(neutral,fitted,parts)
    return fitted,tags

def prepare(enlarged=True, arm_tags=None):
    root,version,_=base.skin_tree(base.FBX)
    geometry={g.props[1].split(b"\0")[0].decode():g for g in base.field(root,b"Objects").elems if g.id==b"Geometry"}
    neutral=np.load(ARCHIVE)
    result={key:neutral[key].copy() for key in NAMES}
    skin=result[NAMES[0]];shell=skin[:base.RINGS*base.SIDES]
    tripo=base.sculpt()
    stock=base.neutral_rings().reshape(-1,3)
    shell[:]=stock+(tripo-stock)*.65
    polys={name:list(faces(geometry[name])) for name in NAMES}
    # Flatten the dorsal aft point slightly and broaden the chin. Shape six muscular insertions
    # in the same connected hide which already carries the original Tripo-based muscle fields.
    for ring in shell.reshape(base.RINGS,base.SIDES,3):
        centre=ring.mean(axis=0).copy()
        for p in ring:
            x,y,z=p.copy(); side=1 if x>0 else -1
            bulge=exp(-((z-32.0)/4.9)**2)
            p[0]+=side*.47*bulge*smooth((abs(x)-1.)/3)*exp(-((y-4.4)/3)**2)
            p[1]-=.40*smooth((y-8)/2)*bulge
            eye_y=6.51 if side>0 else 6.32
            eye_z=26.43 if side>0 else 26.74
            orbital=sqrt(((y-eye_y)/1.22)**2+((z-eye_z)/2.08)**2)
            seat=.29*exp(-((orbital-.95)/.30)**2)-.24*exp(-(orbital/.58)**2)
            p[0]+=side*seat*smooth((abs(x)-3)/2)
            for yy,zz,width in [(8.65,22.0,1.45),(4.65,23.0,1.1),(1.1,20.9,.9)]:
                depth=exp(-((z-zz)/2.35)**2-((y-yy)/width)**2)*smooth((abs(x)-2.8)/2.0)
                p[0]+=side*.49*depth
    body_polys=[p for p in polys[NAMES[0]] if max(p)<len(shell)]
    tree=BVHTree.FromPolygons(shell.tolist(),body_polys)
    def surface(y,z,sign):
        co,n,_,_=tree.ray_cast((sign*24,y,z),(-sign,0,0))
        if co is None:raise ValueError(f"Outside mantle at {y},{z}")
        normal=np.array(n, dtype=float)
        if normal[0]*sign<0:normal=-normal
        # Limit the normal's yaw to avoid presenting an edge-on iris to a broadside camera.
        normal=normal+np.array([sign*1.4,0.,.24])
        normal/=np.linalg.norm(normal)
        tangent=np.array([0.,0.,1.])-normal*normal[2];tangent/=np.linalg.norm(tangent)
        up=np.cross(tangent,normal)*sign
        return np.asarray(co),normal,up,tangent
    for name in NAMES:
        verts=result[name]
        for ids in pieces(len(verts),polys[name]):
            p=neutral[name][ids]
            c=p.mean(0);side=1 if c[0]>0 else -1
            ocular=(name.endswith('Eye') or
                    (name.endswith('Dark') and len(ids)==160 and abs(c[0])>6 and 21<c[2]<23) or
                    (name.endswith('Skin') and len(ids)==308) or
                    (name.endswith('Gill') and len(ids)==130 and abs(c[0])>6 and 21<c[2]<23))
            if ocular:
                source=np.array([side*7.13,7.34 if side>0 else 7.12,22.21 if side>0 else 22.27])
                dest,n,up,t=surface(6.51 if side>0 else 6.32,26.43 if side>0 else 26.74,side)
                # Two layered eyelids, dark socket, ochre iris and cephalopod horizontal pupil.
                local=p-source
                deep=local[:,0]*side
                vertical=local[:,1]*1.44
                aft=local[:,2]*1.47
                y0=6.51 if side>0 else 6.32
                z0=26.43 if side>0 else 26.74
                if name.endswith('Skin') or name.endswith('Gill'):
                    upper=name.endswith('Skin')
                    count=14 if upper else 10
                    rings=p.reshape(-1,count,3)
                    for j,r in enumerate(rings):
                        v=j/(len(rings)-1)
                        dome=sin(pi*v)**.77
                        y=y0+(.03+.76*dome if upper else -.02-.56*dome)+.18*(v-.5)
                        z=z0+(v-.5)*(3.44 if upper else 3.20)
                        seat,n,up,t=surface(y,z,side)
                        offsets=r-r.mean(0)
                        for k,delta in enumerate(offsets):
                            q=np.array([delta[0]*side,delta[1]])
                            q/=max(np.linalg.norm(q),.0001)
                            gauge=(.07+.21*dome) if upper else (.046+.115*dome)
                            verts[ids[j*count+k]]=seat+n*(-.15+.44*dome+gauge*1.39*q[0])+up*(gauge*q[1])
                elif name.endswith('Dark') and np.ptp(p[:,2])>.5:
                    for k,point in enumerate(p):
                        y=y0+(point[1]-c[1])*1.20
                        z=z0+(point[2]-c[2])*1.16
                        seat,n,up,t=surface(y,z,side)
                        verts[ids[k]]=seat+n*(.055+(point[0]-c[0])*side*.94)
                else:
                    if name.endswith('Dark'):
                        vertical=-(p[:,2]-c[2])*1.16
                        aft=(p[:,1]-c[1])*2.25
                        deep=deep+.12
                    verts[ids]=dest+n*(.26+deep*1.52)[:,None]+up*vertical[:,None]+t*aft[:,None]
            elif name.endswith('Gill') and len(ids)==110 and abs(c[0])>4 and 24<c[2]<31 and c[1]>4:
                # Keep the gill petals behind the eye, seated on the newly expanded side bank.
                z=29.65+(c[2]-25.16)*.92
                y=5.21+.16*(z-30)
                local=p-c
                max_height=max(.01,np.ptp(p[:,1])*.5)
                for k,delta in enumerate(local):
                    yy=y+delta[1]*.86
                    zz=z+delta[2]*.76+.27*delta[1]
                    seat,n,_,_=surface(yy,zz,side)
                    taper=max(0.,1-(delta[1]/max_height)**2)
                    inward=-.069+.105*taper+delta[0]*side*.19*taper
                    verts[ids[k]]=seat+n*inward
            elif name.endswith('Skin') and len(ids)==774:
                rings=p.reshape(-1,18,3);deformed=rings.copy()
                for j,r in enumerate(rings[:9]):
                    weight=1-smooth(j/8)
                    centre=r.mean(0);delta=r-centre
                    # A broad compressed arm collar is tucked into the head; it narrows at the first free bend.
                    deformed[j]=centre+delta*(1+.62*weight)+weight*np.array([-side*2.15,(4.8-centre[1])*.34,.26])
                verts[ids]=deformed.reshape(-1,3)
    if enlarged:
        result,tags=fitted_arms(result,polys)
        if arm_tags is not None:arm_tags.update(tags)
    return root,version,geometry,result,polys

def update_normals(part,points,original,polys):
    vertexfield=base.field(part,b"Vertices")
    mask=np.linalg.norm(original-points,axis=1)>1e-7
    if not np.any(mask):return
    accumulated=np.zeros_like(points);neighbour=mask.copy()
    for poly in polys:
        if np.any(mask[poly]):neighbour[poly]=True
    for poly in polys:
        if not np.any(neighbour[poly]):continue
        pp=points[poly];n=np.cross(pp[1:]-pp[0],np.roll(pp,-1,axis=0)[1:]-pp[0]).sum(axis=0)
        accumulated[poly]+=n
    vertexfield.props[0]=array('d',points.ravel())
    layer=base.field(part,b"LayerElementNormal")
    normals=base.field(layer,b"Normals")
    indices=base.field(layer,b"NormalsIndex")
    direct=np.asarray(normals.props[0]).reshape(-1,3).copy()
    ix=np.asarray(indices.props[0]).copy()
    additions=[]
    for i in np.flatnonzero(neighbour):
        n=accumulated[i];size=np.linalg.norm(n)
        if size<1e-8:continue
        n=n/size;old=ix[i]
        if np.dot(n,direct[old])<0:n=-n
        # FBX may reuse identical normals on opposite attachments; leave other corners intact.
        if (ix==old).sum()>1:
            ix[i]=len(direct)+len(additions);additions.append(n)
        else:direct[old]=n
    if additions:direct=np.vstack((direct,additions))
    normals.props[0]=array('d',direct.ravel());indices.props[0]=array(indices.props[0].typecode,ix)

PIGMENT="Bathyal pigmentation"

def pigment(points):
    x,y,z=points.T
    side=np.where(x<0,-.17,.14)
    length=np.clip((z-17)/23,0,1)
    wave=np.cos(z*1.28+y*.64+np.sin(z*.37+side)*.93+side)
    stripe=smooth((wave-.22)/.63)
    flank=np.clip((abs(x)-1.5)/3,0,1)*np.clip((y+.8)/4,0,1)
    jaw=np.clip((6-y)/6,0,1)
    return np.column_stack((np.clip(stripe*flank*.84+.19*np.clip((y-6)/5,0,1),0,1),
        np.clip(jaw*.8+length**3*.46,0,1),np.clip(.55*stripe*flank+.20*(1-jaw),0,1),np.ones(len(x))))

def colorfield(part):
    return next((e for e in part.elems if e.id==b"LayerElementColor"),None)

def write_pigment(part,values):
    def prop(key,format,value):
        return base.parse_fbx.FBXElem(key,[value],bytearray(format),[])
    current=colorfield(part)
    if current is None:
        # Standard Blender FBX mapping: one direct color per vertex and a corner-to-vertex index.
        indices=base.field(part,b"PolygonVertexIndex").props[0]
        current=prop(b"LayerElementColor",b"I",0)
        current.elems.extend([prop(b"Version",b"I",101),prop(b"Name",b"S",PIGMENT.encode()),
                              prop(b"MappingInformationType",b"S",b"ByPolygonVertex"),
                              prop(b"ReferenceInformationType",b"S",b"IndexToDirect"),
                              prop(b"Colors",b"d",None),
                              prop(b"ColorIndex",b"i",array(indices.typecode,(i if i>=0 else ~i for i in indices)))])
        first_layer=base.field(part,b"Layer")
        first_layer.elems.append(base.parse_fbx.FBXElem(b"LayerElement",[],bytearray(),[
            prop(b"Type",b"S",b"LayerElementColor"),prop(b"TypedIndex",b"I",0)]))
        part.elems.insert(part.elems.index(first_layer),current)
    base.field(current,b"Colors").props[0]=array('d',np.clip(values,0,1).ravel())

def sucker_pigment(count,polys):
    colors=np.ones((count,4))
    # Dark skirt, warm rolled lip and shaded well. The other gill tissue keeps its material tint.
    rings=[(.78,.28,.7),(.35,.76,.14),(.02,1,0),(0,1,0),(.30,.72,.28),(.91,.18,.86),(1,.05,1)]
    for ids in pieces(count,polys):
        if len(ids)==70:
            colors[ids,:3]=np.repeat(rings,10,axis=0)
    return colors

def publish(overrides=None,output=None,paint=None,gill_paint=None):
    tags={}
    root,version,geometry,fitted,polys=prepare(arm_tags=tags)
    for name,points in fitted.items():
        part=geometry[name]
        current=np.asarray(base.field(part,b"Vertices").props[0]).reshape(-1,3)
        target=overrides[name] if overrides is not None else points
        if target.shape!=current.shape:raise ValueError("Preserve vertex count in "+name)
        update_normals(part,target,current,polys[name])
        if name in tags:
            layer=next(e for e in part.elems if e.id==b"LayerElementUV" and base.field(e,b"Name").props[0]==b"Feelers")
            base.field(layer,b"UV").props[0]=array('d',tags[name].ravel())
            corners=base.field(part,b"PolygonVertexIndex").props[0]
            base.field(layer,b"UVIndex").props[0]=array(corners.typecode,(i if i>=0 else ~i for i in corners))
    skin=geometry[NAMES[0]]
    if paint is not None:write_pigment(skin,paint)
    elif colorfield(skin) is None:write_pigment(skin,pigment(fitted[NAMES[0]]))
    gill=geometry[NAMES[3]]
    if gill_paint is not None:write_pigment(gill,gill_paint)
    elif colorfield(gill) is None:write_pigment(gill,sucker_pigment(len(fitted[NAMES[3]]),polys[NAMES[3]]))
    eyes=geometry["Nereid_CreatureEye"]
    if colorfield(eyes) is None:
        neutral=np.load(ARCHIVE)["Nereid_CreatureEye"]
        coordinates=np.ones((len(neutral),4))
        for ids in pieces(len(neutral),polys["Nereid_CreatureEye"]):
            pp=neutral[ids]
            coordinates[ids,0]=(pp[:,2]-pp[:,2].min())/np.ptp(pp[:,2])
            coordinates[ids,1]=(pp[:,1]-pp[:,1].min())/np.ptp(pp[:,1])
        write_pigment(eyes,coordinates)
        base.field(colorfield(eyes),b"Name").props[0]=b"Iris coordinates"
    with base.encode_bin.FBXElem.enable_multithreading_cm():converted=base.encode(root)
    base.encode_bin.write(str(output or base.FBX),converted,version)
    return fitted

def from_scene():
    import bpy
    view=next(s for s in bpy.data.scenes if s.name=="Bow creature - living muscle relief")
    edits={}
    for o in view.objects:
        name=o.get("nereid_anatomy_mesh")
        if not name:continue
        shape=o.data.shape_keys.key_blocks['Fitted bathyal anatomy']
        edits[name]=np.array([tuple(v.co) for v in shape.data])
    if set(edits)!=set(NAMES):raise ValueError("Expected all four fitted creature skin surfaces.")
    skin=next(o for o in view.objects if o.get("nereid_anatomy_mesh")==NAMES[0])
    colors=skin.data.color_attributes.get(PIGMENT)
    if colors is None or colors.domain!="POINT":raise ValueError("Keep the Bathyal pigmentation point color layer.")
    raw=np.empty(len(colors.data)*4,dtype=np.float32)
    colors.data.foreach_get("color",raw)
    gill=next(o for o in view.objects if o.get("nereid_anatomy_mesh")==NAMES[3])
    lining=gill.data.color_attributes.get(PIGMENT)
    gill_paint=None
    if lining is not None and lining.domain=="POINT":
        gill_paint=np.empty((len(lining.data),4),dtype=np.float32)
        lining.data.foreach_get("color",gill_paint.ravel())
    publish(edits,paint=raw.reshape((-1,4)),gill_paint=gill_paint)
