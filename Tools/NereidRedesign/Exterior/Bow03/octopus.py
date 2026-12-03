"""Fit the authored Tripo octopus to the working bow and publish both Unity LODs in Blender.

Use --fit <decoded OBJ> once from the editable exterior .blend. For subsequent
art changes edit the objects in Octopus - bow exterior and use --publish.
"""
import json
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils.bvhtree import BVHTree

HERE = Path(__file__).resolve().parents[1]
ROOT = HERE.parents[2]
sys.path.insert(0, str(HERE))
from Tripo import bow_anatomy
from Tripo.bow_anatomy import smooth

SCENE = "Octopus - bow exterior"
ARCHIVE = "Bow creature - living muscle relief"
SOURCE = HERE / "Nereid-exterior.blend"
NEAR = ROOT / "Assets/_Game/Nereid/Art/Creature/Nereid_BowCreature.fbx"
FAR = ROOT / "Assets/_Game/Nereid/Resources/NereidBowDistance.fbx"
NAMES = ["Nereid_Creature" + part for part in ("Skin", "Gill", "Dark", "Eye", "Ivory")]
SCALE = 78.
# Centre-lines traced on the original Y-up sculpture. The first pair embraces
# the hull. The remaining arms keep their original curl and the web between them.
ARMS = [
    [(-.06,.02),(-.13,.14),(-.21,.25),(-.28,.32),(-.336,.29),(-.325,.226),(-.275,.21)],
    [(.09,.03),(.155,.145),(.223,.217),(.309,.249),(.38,.302),(.35,.38),(.276,.366),(.289,.31)],
    [(.017,.046),(.025,.186),(.012,.29),(.032,.356),(.087,.395),(.042,.475),(-.025,.454),(-.034,.39)],
    [(-.075,-.02),(-.18,.023),(-.316,.088),(-.375,.046),(-.377,-.06),(-.42,-.124),(-.498,-.102)],
    [(.105,-.023),(.21,.006),(.318,.038),(.413,.021),(.462,.093),(.422,.158),(.364,.158),(.35,.108)],
    [(-.064,-.09),(-.153,-.13),(-.247,-.167),(-.289,-.246),(-.253,-.301),(-.198,-.283),(-.197,-.251)],
    [(.117,-.092),(.245,-.133),(.337,-.192),(.416,-.227),(.477,-.195),(.455,-.136),(.398,-.13),(.392,-.165)],
    [(.098,-.127),(.123,-.207),(.157,-.286),(.174,-.37),(.183,-.47)]
]


def obj_geometry(path):
    vertices, faces = [], []
    for line in Path(path).read_text().splitlines():
        if line.startswith("v "):
            vertices.append([float(n) for n in line.split()[1:]])
        elif line.startswith("f "):
            faces.append([int(n)-1 for n in line.split()[1:]])
    return np.array(vertices), np.array(faces)


def distances(xz, path):
    best = np.full(len(xz), np.inf)
    along = np.zeros(len(xz))
    walked = 0.
    for a, b in zip(path[:-1], path[1:]):
        ab = b-a
        u = np.clip(((xz-a)@ab)/(ab@ab), 0, 1)
        d = np.linalg.norm(xz-a-u[:,None]*ab, axis=1)
        take = d<best
        best[take] = d[take]
        along[take] = walked + u[take]*np.linalg.norm(ab)
        walked += np.linalg.norm(ab)
    return best, along/walked


def surface_lanes(vertices, faces):
    """Measure distance along actual skin so neighbouring curls never share bones."""
    import heapq
    edges=np.unique(np.sort(faces[:,[0,1,1,2,2,0]].reshape(-1,2),1),axis=0)
    neighbours=[[] for _ in vertices]
    for (a,b),length in zip(edges,np.linalg.norm(vertices[edges[:,1]]-vertices[edges[:,0]],axis=1)):
        neighbours[a].append((b,length));neighbours[b].append((a,length))
    def propagate(anchors):
        field=np.full(len(vertices),np.inf)
        field[anchors]=0.
        heap=[(0.,int(i)) for i in np.unique(anchors)]
        heapq.heapify(heap)
        while heap:
            d,i=heapq.heappop(heap)
            if d!=field[i]:continue
            for j,step in neighbours[i]:
                new=d+step
                if new<field[j]:
                    field[j]=new
                    heapq.heappush(heap,(new,j))
        return field
    fields=[]
    for arm in ARMS:
        seeds=[]
        for a,b in zip(arm[:-1],arm[1:]):
            for x,z in np.linspace(a,b,6):
                seeds.append(np.argmin(np.sum((vertices-np.array([x,-.168,z]))**2,axis=1)))
        fields.append(propagate(seeds))
    central=(vertices[:,1]>-.073) | ((vertices[:,2]<-.17)&(vertices[:,1]>-.114))
    fields.append(propagate(np.flatnonzero(central)))
    return np.array(fields)



def contact_weights(vertices, faces, lane):
    # Solve a continuous field on the connected skin. The proximal web stays
    # elastic; entire distal arm sections receive one rigid vertical offset.
    edge=np.unique(np.sort(faces[:,[0,1,1,2,2,0]].reshape(-1,2),1),axis=0)
    edges=np.vstack((edge,edge[:,::-1]))
    edges=edges[np.argsort(edges[:,0])]
    a,b=edges.T
    weights=1./np.maximum(.0015,np.linalg.norm(vertices[a]-vertices[b],axis=1))
    start=np.flatnonzero(np.r_[True,a[1:]!=a[:-1]])
    degree=np.add.reduceat(weights,start)
    x,y,z=vertices.T
    radius=np.hypot(x-.024,z+.032)
    mantle=((z<-.15)&(y>-.097))|((y>-.085)&(abs(x-.041)<.16))
    core=mantle|(radius<.095)
    anchors=(radius>.235)&~mantle&((abs(x-.04)>.220)|(z>-.10))
    fixed=core|anchors
    field=np.full(len(x),.70)
    field[anchors]=np.where(lane[anchors]<2,0.,1.)
    for _ in range(500):
        mean=np.add.reduceat(weights*field[b],start)/degree
        field[~fixed]=mean[~fixed]
    return field



def lift_arm(start_pose, vertices, path, progress, influence, side):
    # Transport cross sections along a length-preserving bend. A rotation
    # blended around a single pivot stretches the web and sucker rims.
    way=np.array(path)
    lengths=np.r_[0,np.cumsum(np.linalg.norm(np.diff(way,axis=0),axis=1))]
    lengths/=lengths[-1]
    knots=np.linspace(0,1,65)
    ax=np.interp(knots,lengths,way[:,0])
    az=np.interp(knots,lengths,way[:,1])
    rise=np.interp(knots,[0,.15,.4,.7,1],[-.128,-.155,-.174,-.17,-.16])
    spine=np.column_stack(((.04-ax)*SCALE,-5.7+rise*SCALE,32-az*SCALE))
    def rotate(q,t):
        flex=smooth(t/.25)
        yaw=np.deg2rad(22.*side)*flex
        pitch=np.deg2rad(76. if side>0 else 81.)*flex
        xx=np.cos(yaw)*q[:,0]+np.sin(yaw)*q[:,2]
        zz=-np.sin(yaw)*q[:,0]+np.cos(yaw)*q[:,2]
        return np.column_stack((xx,np.cos(pitch)*q[:,1]-np.sin(pitch)*zz,np.sin(pitch)*q[:,1]+np.cos(pitch)*zz))
    delta=rotate(np.diff(spine,axis=0),(knots[:-1]+knots[1:])*.5)
    new=np.vstack((spine[0],spine[0]+np.cumsum(delta,axis=0)))
    source=np.column_stack([np.interp(progress,knots,axis) for axis in spine.T])
    target=np.column_stack([np.interp(progress,knots,axis) for axis in new.T])
    posed=target+rotate(start_pose-source,progress)
    return (posed-start_pose)*influence[:,None]



def fit_octopus(vertices, faces):
    x,y,z = vertices.T
    result = np.column_stack(((.04-x)*SCALE, -5.7+y*SCALE, 32.-z*SCALE))
    # This layer is optical rather than a physics surface. Oral skin and the
    # lit cheek lead into the darker upper surface.
    top=smooth((y+.20)/.17)
    ventral=1.-top
    colors=np.column_stack((.08+.22*smooth((z+.2)/.4)*top,.12+.53*ventral,.16+.27*top,np.ones(len(x))))
    paths=[distances(vertices[:,[0,2]],np.array(p)) for p in ARMS]
    distance=surface_lanes(vertices,faces)
    lane=distance[:8].argmin(axis=0)
    progress=np.array([p[1] for p in paths])[lane,np.arange(len(y))]
    arm=smooth((-.034-y)/.075)*smooth((.116-distance.min(axis=0))/.075)
    tags=np.column_stack((np.where(arm>.25,lane+1.,0.),progress))
    # Whole rings share the shelf weight, including both rows of suckers.
    # An eye and its orbital tissue move together with the cephalic mass.
    colors[:,3]=contact_weights(vertices,faces,lane)
    base_pose=result.copy()
    for j in (0,1):
        separation=np.min(np.delete(distance,j,axis=0),axis=0)-distance[j]
        stay=smooth((separation+.015)/.04)
        result+=lift_arm(base_pose,vertices,ARMS[j],paths[j][1],stay,1 if j==0 else -1)
    # On the near bank, follow the shelf behind the resting crown instead
    # of pointing a large sucker directly into the approach channel.
    separation=np.min(np.delete(distance,4,axis=0),axis=0)-distance[4]
    turn=np.deg2rad(40.)*smooth((separation+.014)/.036)*smooth(paths[4][1]/.36)
    px,pz=-5.0,33.6
    dx,dz=base_pose[:,0]-px,base_pose[:,2]-pz
    result[:,0]+=(np.cos(turn)-1)*dx+np.sin(turn)*dz
    result[:,2]+=-np.sin(turn)*dx+(np.cos(turn)-1)*dz
    # Full sculpt of the mantle stays broad and round past the orbital neck.
    bulb=smooth((-.145-z)/.20)
    result[:,0]*=1+.22*bulb
    result[:,1]+= .17*bulb*(result[:,1]+4.)
    result[:,2]+= 4.7*bulb
    return result,tags,colors


def mesh_object(scene, name, verts, faces, tags, colors, material):
    mesh=bpy.data.meshes.new(name+" - editable")
    # Keep meshes in native Blender coordinates in the artist scene.
    mesh.from_pydata(np.column_stack((verts[:,0],-verts[:,2],verts[:,1])).tolist(),[],faces)
    mesh.update()
    obj=bpy.data.objects.new(name,mesh)
    scene.collection.objects.link(obj)
    mesh.materials.append(material)
    obj["unity_mesh"]=name
    for polygon in mesh.polygons: polygon.use_smooth=True
    loops=np.empty(len(mesh.loops),dtype=np.int32)
    mesh.loops.foreach_get("vertex_index",loops)
    for layer,values in [("CreatureSurface",(colors[:,:2] if name.endswith("Eye") else np.zeros_like(tags))),("Feelers",tags)]:
        mesh.uv_layers.new(name=layer).data.foreach_set("uv",values[loops].astype("f").ravel())
    attr=mesh.color_attributes.new("Bathyal pigmentation","FLOAT_COLOR","POINT")
    attr.data.foreach_set("color",colors.astype("f").ravel())
    mesh.color_attributes.active_color=attr
    return obj


def trim(vertices,faces,keep,tags,colors):
    valid=faces[keep]
    unique,idx=np.unique(valid,return_inverse=True)
    return vertices[unique],idx.reshape(valid.shape).tolist(),tags[unique],colors[unique]


def archive_part(obj, name):
    key="Recessed oral hooks" if name.endswith("Ivory") else "Fitted bathyal anatomy"
    points=np.array([pt.co[:] for pt in obj.data.shape_keys.key_blocks[key].data])
    faces=[list(p.vertices) for p in obj.data.polygons]
    chosen=np.zeros(len(points),bool)
    if name.endswith("Ivory"): chosen[:]=True
    elif name.endswith("Skin"):
        # The fixed oral cuff overlaps the real octopus between the eyes and
        # the beak. No earlier external arms, mantle or lenses are exported.
        chosen[:15*72]=True
        t=smooth((points[:,2]-21.)/7.)
        points[:,0]*=1.-.39*t
        points[:,1]+=-6.1*t
        points[:,2]+=4.0*t
    else:
        for ids in bow_anatomy.pieces(len(points),faces):
            keep=(name.endswith("Dark") and len(ids)==1368) or (
                name.endswith("Gill") and (len(ids)==144 or (len(ids)==130 and abs(points[ids,0].mean())<4)))
            if keep:chosen[ids]=True
    indices=np.flatnonzero(chosen)
    lut=np.full(len(points),-1)
    lut[indices]=np.arange(len(indices))
    ff=[lut[f].tolist() for f in faces if chosen[f].all()]
    return points[indices],ff


def fit(path):
    archive=bpy.data.scenes[ARCHIVE]
    source={o.name.removeprefix("Archive "):o for o in archive.objects if o.type=="MESH"}
    previous=bpy.data.scenes.get(SCENE)
    if previous:
        for o in list(previous.objects):bpy.data.objects.remove(o,do_unlink=True)
        bpy.data.scenes.remove(previous)
    scene=bpy.data.scenes.new(SCENE)
    bpy.context.window.scene=scene
    raw,faces=obj_geometry(path)
    body,tags,colors=fit_octopus(raw,faces)
    x,y,z=raw.T
    # Remove the two cut-off rear tangs and the generator's rectangular
    # brace under the mantle. Restore the eighth arm from an intact sculpted
    # arm with cups, seated in the original palmar web behind the mantle.
    discarded=(z<-.17)&(y<(-.075+np.maximum(0.,-.20-z)*.12))
    keep=~discarded[faces].any(axis=1)
    original, copied, rt, rc=trim(raw,faces,((tags[faces,0]==6).all(axis=1))&
            ((x[faces]<-.10)&(y[faces]<-.108)).all(axis=1),tags,colors)
    angle=np.deg2rad(70.)
    curve=original[:,[0,2]]-[-.112,-.115]
    original[:,0]=.041+curve[:,0]*np.cos(angle)-curve[:,1]*np.sin(angle)
    original[:,2]=-.139+curve[:,0]*np.sin(angle)+curve[:,1]*np.cos(angle)
    copy_world=np.column_stack(((.04-original[:,0])*SCALE,-5.7+original[:,1]*SCALE,32.-original[:,2]*SCALE))
    rt[:,0]=8;rc[:,3]=.70+.30*smooth((-.145-original[:,2])/.14)
    # Anchor a curved iris inside each existing sculpted eye. Sockets and lids
    # remain contiguous with the face. Both optical surfaces use the head's
    # shelf weight and their peripheral rings enter the orbit.
    source_tree=BVHTree.FromPolygons(raw.tolist(),faces.tolist(),all_triangles=True)
    iris_points=[];iris_faces=[];iris_colors=[]
    for side in (-1,1):
        offset=len(iris_points)
        eye_z,eye_y=(-.092,.014) if side<0 else (-.101,.020)
        for jj,r in enumerate((1.,.90,.62,.24,.0)):
            count=1 if r==0 else 32
            for j in range(count):
                theta=2*np.pi*j/32
                u,v=r*np.cos(theta),r*np.sin(theta)
                zz=eye_z+.028*u
                yy=eye_y+.0145*v-.004*u
                hit=source_tree.ray_cast((.04+side*.145,yy,zz),(-side,0,0))[0]
                if hit is None: raise ValueError("Iris is outside the sculpt")
                xx=hit.x+side*(.0032*(1-r*r)-.00025)
                iris_points.append([(.04-xx)*SCALE,-5.7+yy*SCALE,32.-zz*SCALE])
                iris_colors.append([.5+.5*u,.5+.5*v,0,.70])
                if jj and jj<4:
                    out=offset+(jj-1)*32+j;nxt=offset+(jj-1)*32+(j+1)%32
                    iris_faces.append([out,nxt,nxt+32,out+32])
                if jj==4:
                    for k in range(32):iris_faces.append([offset+96+k,offset+96+(k+1)%32,offset+128])
        for ff in iris_faces:
            if min(ff)<offset:continue
            pp=np.array([iris_points[i] for i in ff])
            if np.cross(pp[1]-pp[0],pp[2]-pp[0])[0]*side>0:ff.reverse()
    for name in NAMES:
        old=source[name]
        old.name="Archive "+name
        if name.endswith("Skin"):
            fixed,ff=archive_part(old,name)
            pts,ff2,rig,paint=trim(body,faces,keep,tags,colors)
            ff+= [(np.asarray(face)+len(fixed)).tolist() for face in ff2]
            ff+=[(np.asarray(face)+len(fixed)+len(pts)).tolist() for face in copied]
            pp=np.vstack((fixed,pts,copy_world))
            rig=np.vstack((np.zeros((len(fixed),2)),rig,rt))
            cuff=np.tile([.15,.59,.22,0.],(len(fixed),1))
            cuff[:,3]=.70*smooth((fixed[:,2]-21)/9.)
            paint=np.vstack((cuff,paint,rc))
        elif name.endswith("Eye"):
            pp,ff=np.array(iris_points),iris_faces
            rig=np.zeros((len(pp),2));paint=np.array(iris_colors)
        else:
            pp,ff=archive_part(old,name)
            rig=np.zeros((len(pp),2))
            paint=np.tile([.15,.52,.19,0],(len(pp),1))
        mesh_object(scene,name,pp,ff,rig,paint,old.data.materials[0])
    # Cap only the small surgery loops. The oral tunnel and the eye inlays
    # intentionally have open shared borders and stay editable.
    skin=next(o for o in scene.objects if o.name==NAMES[0])
    bm=bmesh.new();bm.from_mesh(skin.data)
    edges=[]
    for edge in bm.edges:
        if edge.is_boundary:
            x,y,z=(edge.verts[0].co+edge.verts[1].co)*.5
            if -y>44. and z<-8.8:edges.append(edge)
    if edges:bmesh.ops.holes_fill(bm,edges=edges,sides=0)
    bm.to_mesh(skin.data);bm.free()
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE),compress=True)


def grip_contact_vertices(skin):
    # The eight pressure pads must keep their actual points of contact when
    # their surrounding silhouette is simplified. Both meshes use bow metres.
    from Bow03.hull_grip import receiver_surfaces
    mesh = skin.data
    mesh.calc_loop_triangles()
    triangles = np.array([face.vertices[:] for face in mesh.loop_triangles])
    points = [(v.co.x, v.co.z, -v.co.y) for v in mesh.vertices]
    uv = np.zeros((len(points), 2))
    uv[[loop.vertex_index for loop in mesh.loops]] = [corner.uv[:] for corner in mesh.uv_layers["Feelers"].data]
    contacts = set()
    for arm, (plate, _, metal) in enumerate(receiver_surfaces(), start=1):
        own = np.isclose(uv[:, 0], arm)
        pad = own & (uv[:, 1] > uv[own, 1].max() - .14)
        faces = triangles[pad[triangles].all(axis=1)]
        patch = BVHTree.FromPolygons(points, faces.tolist(), all_triangles=True)
        hits = metal.overlap(patch)
        if not hits:
            raise ValueError(f"Arm {arm} must contact {plate} before exporting its distant mesh")
        for _, face in hits:
            contacts.update(faces[face].tolist())
    return sorted(contacts)


def publish():
    scene=bpy.data.scenes[SCENE]
    bpy.context.window.scene=scene
    bpy.ops.object.select_all(action="DESELECT")
    objects=[o for o in scene.objects if o.get("unity_mesh") in NAMES]
    assert len(objects)==5
    for obj in objects:obj.select_set(True)
    def export(path):
        bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={"MESH"},
            apply_unit_scale=True,apply_scale_options="FBX_SCALE_ALL",bake_space_transform=True,
            axis_forward="-Z",axis_up="Y",mesh_smooth_type="FACE",add_leaf_bones=False,bake_anim=False,colors_type="LINEAR",path_mode="STRIP")
        # Blender assigns .001 suffixes to evaluated LOD mesh datablocks.
        # Unity resolves existing scene mesh references and matches near/far
        # skins by their original subasset names.
        io=bow_anatomy.base
        tree,version=io.parse_fbx.parse(str(path))
        names=set()
        for part in io.field(tree,b"Objects").elems:
            if part.id!=b"Geometry":continue
            label,kind=part.props[1].split(b"\0",1)
            label=label.decode().split(" - editable")[0]
            assert label in NAMES and label not in names
            names.add(label)
            part.props[1]=label.encode()+b"\0"+kind
        assert names==set(NAMES)
        with io.encode_bin.FBXElem.enable_multithreading_cm():out=io.encode(tree)
        io.encode_bin.write(str(path),out,version)
    skin = next(obj for obj in objects if obj["unity_mesh"] == NAMES[0])
    contacts = grip_contact_vertices(skin)
    export(NEAR)
    verts=np.concatenate([np.array([v.co[:] for v in o.data.vertices]) for o in objects])
    points=np.column_stack((verts[:,0],verts[:,2],-verts[:,1]))
    data=json.loads(NEAR.with_suffix(".json").read_text())
    for o in objects:o.data.calc_loop_triangles()
    data.update(mantle_source_task="01a238d6-1fed-7d81-939b-a77e58e4c1bf",design="Entire octopus sculpture with a continuous web, pear-shaped mantle and paired rows of volumetric suckers. Eight arms grip the shoulder plates, lower coamings and keel wear strips on the hull. The original teeth, gullet and oral folds remain inside the pressure collar.",triangles=sum(len(o.data.loop_triangles) for o in objects),unity_bounds_min=points.min(0).tolist(),unity_bounds_max=points.max(0).tolist())
    NEAR.with_suffix(".json").write_text(json.dumps(data,indent=2)+"\n")
    protected = skin.vertex_groups.new(name="Hull contact surfaces")
    protected.add(contacts, 1.0, "REPLACE")
    for obj in objects:
        reduce=obj.modifiers.new("Distance silhouette","DECIMATE")
        if obj == skin:
            reduce.vertex_group = protected.name
            reduce.invert_vertex_group = True
        reduce.ratio=.52 if obj.name.endswith("Eye") else .23
        reduce.use_collapse_triangulate=True
    try:export(FAR)
    finally:
        for obj in objects: obj.modifiers.remove(obj.modifiers[-1])
        skin.vertex_groups.remove(protected)


if __name__=="__main__":
    if "--fit" in sys.argv:
        fit(sys.argv[sys.argv.index("--fit")+1])
        from Bow03.hull_grip import perform
        perform()
        from Bow03.surface_finish import finish
        finish()
        from Bow03.arm_muscles import perform as heal_arms
        heal_arms()
    publish()
