"""Run in headless Blender. Validate the fitted organism and lumen against the actual stored geometry."""
import sys
from pathlib import Path
from math import cos,sin,pi
import bpy,numpy as np
from mathutils.bvhtree import BVHTree
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from Tripo import bow_anatomy as a

# The previous pressure-body archive remains in the editable book. Published
# geometry comes from the actual full-body octopus and uses its native topology.
if "Octopus - bow exterior" in bpy.data.scenes:
    from Bow03 import octopus
    check_scene=bpy.data.scenes[octopus.SCENE]
    assert set(o.get("unity_mesh") for o in check_scene.objects)==set(octopus.NAMES)
    for path in (octopus.NEAR,octopus.FAR):
        tree,_=a.base.parse_fbx.parse(str(path))
        shapes={g.props[1].split(b"\0")[0].decode():g for g in a.base.field(tree,b"Objects").elems if g.id==b"Geometry"}
        assert set(shapes)==set(octopus.NAMES)
        triangles=sum(sum(len(p)-2 for p in a.faces(shape)) for shape in shapes.values())
        print(path.name, triangles, "triangles; five original Unity mesh subasset names")
        assert triangles<(60000 if path==octopus.NEAR else 16000)
        if path==octopus.NEAR:
            skin=shapes["Nereid_CreatureSkin"]
            arms=next(l for l in skin.elems if l.id==b"LayerElementUV" and a.base.field(l,b"Name").props[0]==b"Feelers")
            tags=np.asarray(a.base.field(arms,b"UV").props[0]).reshape(-1,2)
            assert all((tags[:,0]==i).any() for i in range(1,9))
    # The bulkhead checks below apply independently of creature topology.
else:
    base=a.base
    _,_,geometries,rest,faces=a.prepare(enlarged=False)
    fitted,tags=a.fitted_arms(rest,faces)
    total=0
    for name,mesh in geometries.items():
        points=np.asarray(base.field(mesh,b"Vertices").props[0]).reshape(-1,3)
        total+=sum(len(p)-2 for p in a.faces(mesh))
        if name not in rest:
            assert name.endswith("Ivory") and min(points[:,2])>19
            continue
        art=rest[name]
        expected=fitted[name]
        assert np.max(abs(points-expected))<.00001
        fixed=art[:,2]<=19
        if name in tags:
            fixed &= tags[name][:,0]==0
            layer=next(e for e in mesh.elems if e.id==b"LayerElementUV" and base.field(e,b"Name").props[0]==b"Feelers")
            corner_uv=np.asarray(base.field(layer,b"UV").props[0]).reshape(-1,2)[base.field(layer,b"UVIndex").props[0]]
            corners=np.asarray(base.field(mesh,b"PolygonVertexIndex").props[0])
            assert np.allclose(corner_uv,tags[name][np.where(corners<0,~corners,corners)])
        # Widen only the exterior rings at the iron follower.
        if name.endswith("Skin"): fixed[:37*72]=False
        if fixed.any(): assert np.max(abs(points[fixed]-art[fixed]))<.00001
        if name.endswith("Skin"):
            rings=points[:37*72].reshape(37,72,3)
            seal=rings[np.argmin(abs(rings[:,0,2]-21.5))]
            assert np.ptp(seal[:,0])>20.7 and np.ptp(seal[:,1])>15.5
            arms=[idx for idx in a.pieces(len(points),faces[name]) if len(idx)==43*18]
            grounded=sum(abs(points[idx].reshape(43,18,3)[-4:,:,1].min()+22)<.75 for idx in arms)
            assert len(arms)==8 and grounded==6
            # Contact extends along the ventral skirt as well as the extremities.
            soles=rings[rings[:,:,1].min(axis=1)<-21.4]
            assert len(soles)>=5 and np.ptp(soles[:,0,2])>15
            assert points[:,1].min()>-22.50
            print("Two embraces, six grounded tips, loaded skirt and 360 degree bow seal")
            old=art[:37*72];new=points[:37*72]
            band=(old[:,2]>28)&(old[:,2]<35)
            width=np.ptp(new[band,0])/np.ptp(old[band,0])
            height=np.ptp(new[band,1])/np.ptp(old[band,1])
            reach=(new[:,2].max()-19)/(old[:,2].max()-19)
            assert width>1.98 and height>4.0 and reach>2.25
            print(f"Free mantle width x{width:.2f}, height x{height:.2f}, length beyond the bow station x{reach:.2f}")
        if name.endswith("Eye"):
            for ids in a.pieces(len(points),faces[name]):
                iris=points[ids]
                long_axis=a.arm_surface.unit(np.array([0.,.38,1.]))
                short_axis=np.array([0.,long_axis[2],-long_axis[1]])
                assert np.ptp(iris@long_axis)>8 and np.ptp(iris@long_axis)>2.45*np.ptp(iris@short_axis)
                body=fitted[a.NAMES[0]][:37*72]
                body_faces=[p for p in faces[a.NAMES[0]] if max(p)<len(body)]
                surface=BVHTree.FromPolygons(body.tolist(),body_faces)
                side=np.sign(iris[:,0].mean())
                offsets=[]
                for x,y,z in iris:
                    skin=surface.ray_cast((side*45,y,z),(-side,0,0))[0]
                    assert skin is not None
                    offsets.append(side*(x-skin.x))
                offsets=np.array(offsets).reshape(4,40)
                assert np.all(offsets[0]<0) and np.all(offsets[1:]>0)
                print(f"All 40 iris rim vertices rooted in {side:+.0f} flank; convex iris exposed.")
        source=bpy.data.scenes["Bow creature - living muscle relief"]
        obj=next(o for o in source.objects if o.get("nereid_anatomy_mesh")==name)
        key=obj.data.shape_keys.key_blocks["Fitted bathyal anatomy"]
        coords=np.empty(points.size,dtype=np.float32)
        key.data.foreach_get("co",coords)
        assert np.max(abs(coords.reshape(points.shape)-points))<.00001
    assert total==58964
scene=bpy.data.scenes["Bow load paths and bulkhead packing"]
part=next(o for o in scene.objects if o.get("unity_mesh")=="Split pressure follower and stud circle")
verts=[part.matrix_world@v.co for v in part.data.vertices]
tree=BVHTree.FromPolygons(verts,[tuple(p.vertices) for p in part.data.polygons])
# In Blender the positive pipe axis is -Y. Leave the full nominal radius of the pipe open.
for j in range(48):
    angle=2*pi*j/48
    for radius in (0,.5,.92,1):
        point=(radius*cos(angle),1,radius*sin(angle))
        assert tree.ray_cast(point,(0,-1,0),2)[0] is None
print("192 unobstructed flange rays.")
