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

def skin_preview(mat,gill=False):
    """Expose FBX pigment as three labelled mixing controls in Blender's Material Preview."""
    mat.use_nodes=True
    nodes=mat.node_tree.nodes
    link=mat.node_tree.links.new
    surface=nodes.get("Principled BSDF")
    surface.location=(480,160)
    surface.inputs["Roughness"].default_value=.85
    attr=nodes.new("ShaderNodeVertexColor");attr.layer_name="Bathyal pigmentation"
    attr.label="Bathyal pigmentation";attr.location=(-780,160)
    split=nodes.new("ShaderNodeSeparateColor");split.location=(-560,160)
    link(attr.outputs["Color"],split.inputs["Color"])
    def mix(label,location,amount,channel,base,tissue):
        node=nodes.new("ShaderNodeMixRGB");node.label=label;node.location=location
        weight=nodes.new("ShaderNodeMath");weight.operation='MULTIPLY'
        weight.location=(location[0]-180,location[1]+140)
        weight.inputs[1].default_value=amount
        link(channel,weight.inputs[0]);link(weight.outputs[0],node.inputs[0])
        if isinstance(base,tuple):node.inputs[1].default_value=(*base,1)
        else:link(base,node.inputs[1])
        node.inputs[2].default_value=(*tissue,1)
        return node.outputs["Color"]
    base=(.296,.219,.248) if gill else (.218,.260,.281)
    exposed=(.425,.322,.337) if gill else (.336,.244,.269)
    dark=(.155,.133,.16) if gill else (.126,.157,.186)
    ventral=mix("Ventral tissue",(-210,80),.79,split.outputs["Green"],base,exposed)
    band=mix("Flank markings",(75,200),.94,split.outputs["Red"],ventral,dark)
    link(band,surface.inputs["Base Color"])

def add_to_source():
    import bpy
    previous=bpy.context.window.scene
    scene=bpy.data.scenes.new("Bow creature - living muscle relief")
    bpy.context.window.scene=scene
    try:
        bpy.ops.import_scene.fbx(filepath=str(FBX),use_custom_normals=False,colors_type="LINEAR")
        from Tripo import bow_anatomy
        _,_,geometries,original,faces=bow_anatomy.prepare(enlarged=False)
        fitted,tags=bow_anatomy.fitted_arms(original,faces)
        rest=np.load(bow_anatomy.ARCHIVE)
        for obj in scene.objects:
            if obj.name not in fitted:continue
            if obj.name in tags:
                uv=obj.data.uv_layers["Feelers"]
                for loop in obj.data.loops:
                    uv.data[loop.index].uv=tags[obj.name][loop.vertex_index]
            if obj.name in (SKIN,bow_anatomy.NAMES[3]):
                layers=obj.data.color_attributes
                old=layers.get(bow_anatomy.PIGMENT)
                if old is not None:layers.remove(old)
                colors=layers.new(bow_anatomy.PIGMENT,'FLOAT_COLOR','POINT')
                native=bow_anatomy.colorfield(geometries[obj.name])
                if native:source=field(native,b"Colors").props[0]
                elif obj.name==SKIN:source=bow_anatomy.pigment(fitted[SKIN]).ravel()
                else:source=bow_anatomy.sucker_pigment(len(fitted[obj.name]),faces[obj.name]).ravel()
                colors.data.foreach_set("color",np.asarray(source,dtype=np.float32))
                layers.active_color=colors
            obj["nereid_anatomy_mesh"]=obj.name
            basis=obj.shape_key_add(name="Revision 01 rest")
            earlier=obj.shape_key_add(name="Revision 02 anatomy")
            for i,p in enumerate(original[obj.name]):earlier.data[i].co=p
            sculpted=obj.shape_key_add(name="Fitted bathyal anatomy")
            for i,(p,q) in enumerate(zip(rest[obj.name],fitted[obj.name])):
                basis.data[i].co=p
                sculpted.data[i].co=q
            sculpted.value=1
        swatches={"Skin":(.218,.260,.281),"Dark":(.145,.173,.198),"Gill":(.296,.219,.248),"Ivory":(.55,.57,.46),"Eye":(.77,.85,.86)}
        for obj in scene.objects:
            if obj.type!="MESH":continue
            for mat in obj.data.materials:
                for end,color in swatches.items():
                    if mat.name.startswith("Nereid_Creature"+end):
                        mat.diffuse_color=(*color,1)
                        if end in ("Skin","Gill"):skin_preview(mat,gill=end=="Gill")
    finally:bpy.context.window.scene=previous

def publish_source():
    from Tripo import bow_anatomy
    bow_anatomy.from_scene()

if __name__=="__main__":
    raise SystemExit("Use blender_source.py --publish-bow-skin with the edited source file.")

