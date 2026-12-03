"""Seat eyes and orbit rims on the mantle, shape the basal webs, and preserve the established FBX structure."""
from pathlib import Path
from math import exp, sin, pi, sqrt
from array import array
from collections import defaultdict
import numpy as np
from mathutils.bvhtree import BVHTree
from Tripo import arm_surface, bow_mantle_transfer, bow_pleats as base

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
    fitted=points.copy()
    fitted[:,0]=points[:,0]*(1+1.02*smooth(past/10.5))
    fitted[:,1]=7.+(points[:,1]-7.)*(1+3.48*smooth((past-.9)/11.))
    fitted[:,2]=points[:,2]+1.49*past*past/(past+2.5)
    # A horizontal dorsal wedge over a loaded ventral skirt. The crest stays
    # above the windows while the underside, not just its extremity, meets the sand.
    fitted[:,1]-=3.2*smooth((fitted[:,2]-35.)/13.)+10.2*smooth((fitted[:,2]-52.)/15.)
    fitted[:,1]-=1.2*smooth((fitted[:,2]-35.)/7.)*(1.-smooth((fitted[:,2]-47.)/7.))
    return fitted

def arm_route(knots):
    result=[]
    q=np.array(knots)
    for i in range(len(q)-1):
        a,b,c,d=q[max(0,i-1)],q[i],q[i+1],q[min(len(q)-1,i+2)]
        for t in np.arange(7)/7:
            result.append(.5*(2*b+(-a+c)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t**3))
    return np.vstack((result,q[-1]))

def extend_tentacles(skin, rest, faces):
    """Resize the eight existing arms after fitting the mantle. Keep every attachment fixed."""
    fitted=skin.copy()
    t=np.linspace(0,1,43)
    # Bow space in metres. Only the dorsal pair embraces the working hull.
    # Three other pairs fan into the sand, with slack between each contact.
    paths=[
        [(8.3,11.7,16.7),(9.6,14.3,7.0),(12.3,12.5,-1.6),(14.2,7.5,-6.8),(13.7,2.1,-6.9),(11.2,3.8,-3.0)],
        [(10.3,-1.1,26.8),(16.0,-7.2,33.4),(21.2,-9.6,44.1),(26.5,-14.5,51.0),(29.2,-20.5,50.4),(24.7,-21.9,43.6)],
        [(6.4,-4.8,23.5),(9.9,-12.1,25.0),(13.1,-18.1,30.5),(17.2,-20.8,30.2),(18.2,-21.9,25.9),(15.5,-21.9,22.9)],
        [(9.9,1.4,32.1),(11.4,-4.1,41.6),(13.2,-8.7,51.6),(17.3,-17.6,58.4),(13.2,-21.8,64.9),(7.7,-21.9,65.6)]]
    arms=[ids for ids in pieces(len(skin),faces) if len(ids)==43*18]
    assert len(arms)==8
    for arm,indices in enumerate(arms):
        rings=rest[indices].reshape(43,18,3)
        centers=rings.mean(axis=1)
        side=np.sign(centers[0,0]);family=arm%4
        knots=np.array(paths[family],dtype=float)*[side,1,1]
        # Break mirror symmetry beyond the shared load-bearing attachment.
        knots[:,2]+=np.linspace(0,side*(3.1 if family else 1.7),len(knots))
        target=arm_route([skin[indices[:18]].mean(axis=0),*knots])
        # A thick basal web continues into a round, muscular upper arm.
        # The last third draws down to a fine tip at the contact curl.
        bulk=(1.68+2.67*smooth(t/.28))*(1-.38*smooth((t-.58)/.40))
        bulk*= (1.,1.16,.92,1.12)[family]
        # Parallel transport prevents wide muscular rings from twisting through
        # one another at the elbow or when the centreline rolls onto the bed.
        for iteration in range(2):
            sections=[]
            lateral=np.array([0.,0.,1.])
            for i in range(43):
                tangent=arm_surface.unit(target[min(42,i+1)]-target[max(0,i-1)])
                lateral=arm_surface.unit(lateral-tangent*lateral.dot(tangent))
                frame=np.column_stack((lateral,np.cross(tangent,lateral),tangent))
                rest_frame=arm_surface.section_frame(rings,centers,i)
                sections.append((rings[i]-centers[i])@rest_frame@frame.T*bulk[i])
            if family and iteration==0:
                bottoms=np.array([section[:,1].min() for section in sections])
                target[:,1]=np.maximum(target[:,1],-22.-bottoms)
        fitted[indices]=(target[:,None,:]+sections).reshape(-1,3)
    return fitted


def fitted_arms(original, polys):
    fitted={name:pressure_body(points) for name,points in original.items()}
    fitted[NAMES[0]]=extend_tentacles(fitted[NAMES[0]],original[NAMES[0]],polys[NAMES[0]])
    parts={name:pieces(len(points),polys[name]) for name,points in original.items()}
    # Keep the original inner passage and the closed rear throat. Their
    # dimensions belong to the industrial feeding corridor inside the collar.
    for name in (NAMES[1],NAMES[3]):
        for ids in parts[name]:
            p=original[name][ids]
            throat=(name==NAMES[1] and len(ids)==1368)
            fold=(name==NAMES[3] and len(ids)==130 and abs(p[:,0].mean())<4)
            if not (throat or fold):continue
            past=np.maximum(0,p[:,2]-19.)
            ease=smooth(past/8.5)
            z=p[:,2]+.80*past*past/(past+2.5)
            fitted[name][ids]=np.column_stack((p[:,0]*(1+.62*ease),
                3.5+(p[:,1]-3.5)*(1+.66*ease)-25.2*smooth((z-30.)/21.),z))
    with np.load(ARCHIVE) as neutral:
        tags=arm_surface.fit(neutral,fitted,parts)
    # The outer mantle meets the visible iron follower (rx 10.46, ry 7.88
    # at z 22.4). Only the outer shell widens; the feeding lumen stays open.
    shell=fitted[NAMES[0]][:base.RINGS*base.SIDES]
    for ring in shell.reshape(base.RINGS,base.SIDES,3):
        z=ring[0,2]
        seat=smooth((z-16.2)/3.7)*(1-smooth((z-22.8)/6.7))
        center=ring.mean(axis=0)
        radial=ring-center
        rx,ry=np.ptp(radial[:,0])*.5,np.ptp(radial[:,1])*.5
        ring[:,0]+=seat*radial[:,0]*max(0.,10.65/rx-1)
        ring[:,1]+=seat*(radial[:,1]*max(0.,7.95/ry-1)+(3.0-center[1]))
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
        rx,ry=np.ptp(ring[:,0])*.5,np.ptp(ring[:,1])*.5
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
            # Two sweeping crests and a softer ventral fold belong to the same
            # continuous hide. They converge towards the posterior, like the
            # muscular masses either side of a cuttlefish's mantle cartilage.
            latitude=np.arctan2((y-centre[1])/ry,abs(x-centre[0])/rx)
            along=smooth((z-20.)/7.)*smooth((39.-z)/5.)
            track=(z-26.)*.030+side*.035
            relief=0.
            for line,gauge,depth in ((.93,.18,.84),(.36,.19,.77),(-.49,.23,.49)):
                d=(latitude-line-track)/gauge
                relief+=depth*(exp(-.65*d*d)-.46*exp(-((d+1.30)/.88)**2))
            normal=arm_surface.unit(np.array([(x-centre[0])/(rx*rx),(y-centre[1])/(ry*ry),0.]))
            p+=normal*along*relief
    bow_mantle_transfer.sculpt(shell,pressure_body,smooth)
    centers=shell.reshape(base.RINGS,base.SIDES,3).mean(axis=1)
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
            if (name.endswith('Skin') and len(ids) in (21,24)) or (name.endswith('Dark') and len(ids)==13):
                # The inherited serrated keel and overlapping plate leaves sat
                # above the skin. Their clearance was amplified by the deep
                # body fit. Embed them inside the new continuous folds.
                for k,point in enumerate(p):
                    axis=np.array([0.,np.interp(point[2],centers[:,2],centers[:,1]),point[2]])
                    ray=arm_surface.unit(point-axis)
                    hit,_,_,_=tree.ray_cast(axis+24*ray,-ray)
                    if hit is None: raise ValueError(f"Unseated mantle fold at {point}")
                    verts[ids[k]]=axis+(np.asarray(hit)-axis)*.54
            elif ocular:
                source=np.array([side*7.13,7.34 if side>0 else 7.12,22.21 if side>0 else 22.27])
                # The eyelids grow directly from the flank. The peripheral
                # edge of the luminous iris lies inside the dermal socket.
                local=p-source
                vertical=local[:,1]*.90
                aft=local[:,2]*2.05
                vertical*=1.-.24*np.abs(aft)/2.
                y0=8.02 if side>0 else 7.86
                z0=29.25 if side>0 else 29.46
                origin=pressure_body(np.array([[0.,y0,z0],[0.,y0+1.,z0]]))
                eye_scale=origin[1,1]-origin[0,1]
                def orbit(height,axial):
                    # Author aperture tilt in model metres. The longitudinal
                    # mantle slope must not tilt the cornea down on one side.
                    z=z0+axial
                    basis=pressure_body(np.array([[0.,0.,z],[0.,1.,z]]))
                    world_y=origin[0,1]+height*eye_scale+.38*(basis[0,2]-origin[0,2])
                    return surface((world_y-basis[0,1])/(basis[1,1]-basis[0,1]),z,side)
                if name.endswith('Skin') or name.endswith('Gill'):
                    upper=name.endswith('Skin')
                    count=14 if upper else 10
                    rings=p.reshape(-1,count,3)
                    for j,r in enumerate(rings):
                        v=j/(len(rings)-1)
                        dome=sin(pi*v)**.77
                        y=(.025+.48*dome if upper else -.025-.43*dome)
                        z=(v-.5)*(4.17 if upper else 4.02)
                        seat,n,up,t=orbit(y,z)
                        offsets=r-r.mean(0)
                        for k,delta in enumerate(offsets):
                            q=np.array([delta[0]*side,delta[1]])
                            q/=max(np.linalg.norm(q),.0001)
                            gauge=(.065+.16*dome) if upper else (.047+.098*dome)
                            verts[ids[j*count+k]]=seat+n*(-.13+.34*dome+gauge*1.72*q[0])+up*(gauge*q[1])
                elif name.endswith('Dark') and np.ptp(p[:,2])>.5:
                    for k,point in enumerate(p):
                        z=(point[2]-c[2])*1.60
                        y=(point[1]-c[1])*.70
                        seat,n,up,t=orbit(y,z)
                        verts[ids[k]]=seat+n*(.035+(point[0]-c[0])*side*.74)
                else:
                    if name.endswith('Dark'):
                        # The shader paints a single narrow pupil. Recess the
                        # archived second pupil beneath the iris and its socket.
                        vertical=-(p[:,2]-c[2])*.30
                        aft=(p[:,1]-c[1])*.55
                    for k in range(len(p)):
                        seat,n,_,_=orbit(vertical[k],aft[k])
                        depth=(-.042,.16,.28,.33)[k//40] if name.endswith('Eye') else -.18
                        verts[ids[k]]=seat+n*depth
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
    accumulated=np.zeros_like(points)
    for poly in polys:
        pp=points[poly];n=np.cross(pp[1:-1]-pp[0],pp[2:]-pp[0]).sum(axis=0)
        accumulated[poly]+=n
    vertexfield.props[0]=array('d',points.ravel())
    layer=base.field(part,b"LayerElementNormal")
    normals=base.field(layer,b"Normals")
    indices=base.field(layer,b"NormalsIndex")
    direct=np.asarray(normals.props[0]).reshape(-1,3).copy()
    ix=np.asarray(indices.props[0]).copy()
    if base.field(layer,b"MappingInformationType").props[0]!=b"ByVertice":
        raise ValueError("Expected smooth vertex normals on bow anatomy")
    # A twisted cup can face in exactly the opposite direction to its archived
    # normal. Follow the actual winding, including the inward-facing oesophagus.
    lengths=np.linalg.norm(accumulated,axis=1)
    result=direct[ix]
    valid=lengths>1.e-10
    result[valid]=accumulated[valid]/lengths[valid,None]
    normals.props[0]=array('d',result.ravel())
    indices.props[0]=array(indices.props[0].typecode,range(len(points)))

PIGMENT="Bathyal pigmentation"

def pigment(points):
    x,y,z=points.T
    side=np.sign(x)
    brow=np.exp(-((z-34.-side*.6)/6.)**2-((y-5.8-.17*(z-34.))/3.1)**2)
    fold=.5+.5*np.cos(z*.27-y*.26+.90*np.sin(z*.11+side*.4))
    stripe=smooth((fold-.28)/.68)
    flank=smooth((abs(x)-1.2)/5.)
    ventral=smooth((4.-y)/18.)
    collar=np.exp(-((z-21.7)/3.3)**2)
    return np.column_stack((np.clip(.18*stripe*flank+.54*brow,0,1),
        np.clip(.57*ventral+.68*collar,0,1),
        np.clip(.13*stripe*flank+.59*brow,0,1),np.ones(len(x))))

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
    # Recess the original ivory denticles just inside the front of the lumen.
    # This leaves the external compression seal entirely muscular.
    ivory=geometry["Nereid_CreatureIvory"]
    old=np.asarray(base.field(ivory,b"Vertices").props[0]).reshape(-1,3)
    if old[:,2].min()<19:
        teeth=old.copy()
        teeth[:,2]+=4.75
        teeth[:,0]*=.90
        teeth[:,1]=3.5+(teeth[:,1]-3.5)*.81
        update_normals(ivory,teeth,old,list(faces(ivory)))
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
