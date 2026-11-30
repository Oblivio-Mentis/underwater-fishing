"""Shape the existing FBX skin in place. All five meshes keep their object IDs, UVs and rig topology."""
from array import array
from pathlib import Path
from math import atan2, cos, pi, sin, sqrt
import json
import zlib
import numpy as np
from mathutils.bvhtree import BVHTree
from io_scene_fbx import parse_fbx, encode_bin

FOLDER=Path(__file__).resolve().parent
SKIN="Nereid_CreatureSkin"
FBX=FOLDER.parents[3]/"Assets/_Game/Nereid/Art/Creature/Nereid_BowCreature.fbx"
REST=FOLDER/"Bow-rest-rings.bin"
RINGS=37
SIDES=72

def skin_tree(path):
    root,version=parse_fbx.parse(str(path))
    container=next(e for e in root.elems if e.id==b"Objects")
    target=next(e for e in container.elems if e.id==b"Geometry" and e.props[1].split(b"\0")[0]==SKIN.encode())
    return root,version,target

def field(node,name):
    return next(e for e in node.elems if e.id==name)

def neutral_rings():
    return np.frombuffer(zlib.decompress(REST.read_bytes()),dtype="<f8").reshape((RINGS,SIDES,3))

def xfade(t):
    t=max(0.,min(1.,t))
    return t*t*(3-2*t)

def sculpt():
    rings=neutral_rings()
    changed=rings.copy()
    data=json.loads((FOLDER/"Mantle-levels.json").read_text())["close"]
    tree=BVHTree.FromPolygons(data["vertices"],data["triangles"],all_triangles=True)
    # Surface position is read directly from the folded +Z flank of the generated sculpture.
    # Three overlapping longitudinal extents allow the bands to peel away at different depths.
    patches=[(21.1,34.1,-.63,.30,1.09),(23.3,37.8,-.04,.32,1.40),(22.0,36.9,.61,.31,1.13)]
    for i,ring in enumerate(rings):
        center=ring.mean(axis=0)
        rx=(ring[:,0].max()-ring[:,0].min())*.5
        ry=(ring[:,1].max()-ring[:,1].min())*.5
        for j,(x,y,z) in enumerate(ring):
            side=1 if x>=0 else -1
            angle=atan2((y-center[1])/ry,abs(x-center[0])/rx)
            lift=0.
            for lane,(z0,z1,latitude,width,strength) in enumerate(patches):
                u=(z-z0-(.25*lane if side<0 else 0))/(z1-z0)
                if not 0<u<1:continue
                line=latitude + .19*sin(pi*u) - .33*(u-.45) + .13*sin(2*pi*u+lane*.68)
                s=(angle-line)/(width*(.79+.21*sin(pi*u)))
                if abs(s)>=1:continue
                cast=tree.ray_cast((-.415+.73*u,.032+.28*s,1),(0,0,-1))[0]
                if cast is None:continue
                # Long belly, rolled lip and a shallow pinched seam. Only uplift the native hide.
                arc=(1-s*s)**1.3*(1+.42*s)
                axial=xfade(u/.22)*xfade((1-u)/.19)
                ridge=max(0.,min(1.2,(cast.z-.08)/.18))
                lift+=strength*axial*arc*(.42+.69*ridge)
            direction=np.array([(x-center[0])/(rx*rx),(y-center[1])/(ry*ry),0.])
            length=np.linalg.norm(direction)
            if lift>0 and length>0:changed[i,j]+=direction*(lift/length)
    return changed.reshape((-1,3))

def encode(node):
    result=encode_bin.FBXElem(node.id)
    kinds={'B':'bool','C':'char','Y':'int16','I':'int32','L':'int64','F':'float32','D':'float64',
           'R':'bytes','S':'string','i':'int32_array','l':'int64_array','f':'float32_array','d':'float64_array','b':'bool_array','c':'byte_array'}
    for typ,item in zip(node.props_type,node.props):
        getattr(result,"add_"+kinds[chr(typ)])(item)
    result.elems=[encode(e) for e in node.elems]
    return result

def publish(points,path=FBX):
    root,version,skin=skin_tree(path)
    vertices=field(skin,b"Vertices")
    orig=np.asarray(vertices.props[0]).reshape(-1,3)
    fitted=orig.copy()
    fitted[:len(points)]=points
    # Neighbouring vertex normals are reconstructed only on the body, avoiding all feeler and arm seams.
    norms=np.zeros_like(fitted)
    poly=[]
    for index in field(skin,b"PolygonVertexIndex").props[0]:
        poly.append(index if index>=0 else ~index)
        if index>=0:continue
        if max(poly)<len(points):
            v=fitted[poly]
            normal=np.cross(v[1:]-v[0],np.roll(v,-1,axis=0)[1:]-v[0]).sum(axis=0)
            norms[poly]+=normal
        poly=[]
    layer=field(skin,b"LayerElementNormal");norm_field=field(layer,b"Normals");ix=field(layer,b"NormalsIndex")
    if field(layer,b"MappingInformationType").props[0]!=b"ByVertice":raise ValueError("Unexpected surface-normal mapping.")
    # The mantle normals in the source FBX use private entries for each ring vertex.
    indices=list(ix.props[0]);slots=indices[:len(points)]
    if len(set(slots))!=len(slots) or set(slots)&set(indices[len(points):]):raise ValueError("Unexpected shared skin normals.")
    data=np.asarray(norm_field.props[0]).reshape(-1,3).copy()
    for i,d in enumerate(norms[:len(points)]):
        length=np.linalg.norm(d)
        if length>1e-7:data[slots[i]]=d/length
    vertices.props[0]=array('d',fitted.ravel())
    norm_field.props[0]=array('d',data.ravel())
    # Keep the FBX link table, imported node names, transforms, material slots and UV2 intact.
    with encode_bin.FBXElem.enable_multithreading_cm():converted=encode(root)
    encode_bin.write(str(path),converted,version)
    delta=np.linalg.norm(points-neutral_rings().reshape(-1,3),axis=1)
    print(f"Attached muscle relief: {sum(delta>.001)} skin vertices; maximum {delta.max():.2f} m; topology unchanged.")

def add_to_source():
    import bpy
    previous=bpy.context.window.scene
    scene=bpy.data.scenes.new("Bow creature - living muscle relief")
    bpy.context.window.scene=scene
    try:
        bpy.ops.import_scene.fbx(filepath=str(FBX),use_custom_normals=False)
        skin=next(o for o in scene.objects if o.name==SKIN)
        skin["nereid_bow_skin"]=True
        basis=skin.shape_key_add(name="Unfolded mantle")
        shaped=skin.shape_key_add(name="Attached muscle pleats")
        raw=neutral_rings().reshape(-1,3)
        for i,(a,b) in enumerate(zip(raw,sculpt())):
            basis.data[i].co=a
            shaped.data[i].co=b
        shaped.value=1
        swatches={"Skin":(.24,.080,.123),"Dark":(.055,.075,.11),"Gill":(.29,.08,.12),"Ivory":(.51,.39,.27),"Eye":(.94,.30,.06)}
        for obj in scene.objects:
            if obj.type!="MESH":continue
            for mat in obj.data.materials:
                for end,color in swatches.items():
                    if mat.name.startswith("Nereid_Creature"+end):mat.diffuse_color=(*color,1)
    finally:bpy.context.window.scene=previous

def publish_source():
    import bpy
    objs=[o for o in bpy.data.objects if o.get("nereid_bow_skin")]
    if len(objs)!=1:raise ValueError("Expected a single authored bow skin.")
    skin=objs[0]
    points=np.array([tuple(v.co) for v in skin.data.shape_keys.key_blocks["Attached muscle pleats"].data][:RINGS*SIDES])
    publish(points)

if __name__=="__main__":
    publish(sculpt())

