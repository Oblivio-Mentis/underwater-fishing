"""Close and fair the thin Tripo surface at the web and cut arm tips, retaining the pressure cuff."""
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils.bvhtree import BVHTree
from mathutils import Vector

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from Bow03 import octopus


def finish():
    scene=bpy.data.scenes[octopus.SCENE]
    bpy.context.window.scene=scene
    shell=scene.objects['Nereid_CreatureSkin']
    if shell.get("fairing_revision"):
        raise ValueError("Surface already faired")
    old=shell.data
    first=15*72
    old.calc_loop_triangles()
    triangles=np.array([p.vertices[:] for p in old.loop_triangles])
    oldverts=np.array([v.co[:] for v in old.vertices])
    loops=np.array([l.vertex_index for l in old.loops])
    tags=np.zeros((len(oldverts),2))
    tags[loops]=[q.uv[:] for q in old.uv_layers['Feelers'].data]
    colors=np.array([q.color[:] for q in old.color_attributes.active_color.data])
    body_faces=triangles[(triangles>=first).all(axis=1)]
    reference=BVHTree.FromPolygons(oldverts.tolist(),body_faces.tolist(),all_triangles=True)
    bm=bmesh.new()
    bm.from_mesh(old)
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm,geom=list(bm.verts[:first]),context='VERTS')
    bmesh.ops.holes_fill(bm,edges=[e for e in bm.edges if e.is_boundary],sides=0)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    mesh=bpy.data.meshes.new("Web volume")
    bm.to_mesh(mesh)
    bm.free()
    work=bpy.data.objects.new("Closed web volume",mesh)
    scene.collection.objects.link(work)
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active=work
    work.select_set(True)
    mesh.remesh_voxel_size=.17
    mesh.remesh_voxel_adaptivity=0
    bpy.ops.object.voxel_remesh()
    smooth=work.modifiers.new("Round healed edges","SMOOTH")
    smooth.factor=.72
    smooth.iterations=4
    bpy.ops.object.modifier_apply(modifier=smooth.name)
    reduce=work.modifiers.new("Keep muscular planes","DECIMATE")
    reduce.ratio=min(1.,35500./max(len(work.data.polygons)*2,1))
    reduce.use_collapse_triangulate=True
    bpy.ops.object.modifier_apply(modifier=reduce.name)
    baked=work.data
    baked.calc_loop_triangles()
    xyz=np.array([v.co[:] for v in baked.vertices])
    normals=np.array([v.normal[:] for v in baked.vertices])
    rig=np.empty((len(xyz),2))
    paint=np.empty((len(xyz),4))
    for i,point in enumerate(xyz):
        hit,_,facet,_=reference.find_nearest(Vector(point))
        source=body_faces[facet]
        d=np.linalg.norm(oldverts[source]-point,axis=1)
        w=1/np.maximum(d,.0001)**2
        w/=sum(w)
        vote=source[np.argmin(d)]
        rig[i]=tags[vote]
        if np.ptp(tags[source,0])<.001:
            rig[i,1]=w@tags[source,1]
        paint[i]=w@colors[source]
        # Distal pads are fitted to actual metal. Preserve their precise tangent surface.
        t=np.clip((rig[i,1]-.69)/.13,0,1) if rig[i,0]>.5 else 0
        xyz[i]+=(np.array(hit)-point)*t*t*(3-2*t)
    x,y,z=xyz.T
    mask=np.clip((-y-37.6)/4,0,1)*np.clip((z-3)/4,0,1)
    ripples=np.cos(x*.94+(.22*y+.12*z)+.8*np.sin(y*.34))
    xyz+=normals*(mask*(.14*ripples+.055*np.cos(x*1.72-y*.33)))[:,None]
    body=np.concatenate((oldverts[:first],xyz))
    faces=triangles[(triangles<first).all(axis=1)].tolist()+[(np.array(tri.vertices)+first).tolist() for tri in baked.loop_triangles]
    oldmat=old.materials[0]
    name=shell.name
    old.name="Replaced web surface"
    shell.name="Replaced grip mesh"
    replacement=octopus.mesh_object(scene,name,np.column_stack((body[:,0],body[:,2],-body[:,1])),faces,np.vstack((tags[:first],rig)),np.vstack((colors[:first],paint)),oldmat)
    replacement["hull_grip_revision"]=1
    replacement["fairing_revision"]=1
    bpy.data.objects.remove(shell,do_unlink=True)
    bpy.data.objects.remove(work,do_unlink=True)
    # Drape each cornea inside the sculpted orbital crease. The outer margin is buried.
    final_surface=BVHTree.FromPolygons(body.tolist(),faces)
    eyes=scene.objects['Nereid_CreatureEye'].data
    pigment=eyes.color_attributes.active_color.data
    for v in eyes.vertices:
        x,y,z=v.co
        side=1 if x>0 else -1
        color=pigment[v.index].color
        u,w=color[0]*2-1,color[1]*2-1
        # The upper lid overlaps more of the eye at its outer corner.
        yc=(10.43 if side>0 else 10.02)
        z=yc+(z-yc)*.81
        hit=final_surface.ray_cast((18*side,y,z),(-side,0,0))[0]
        if hit is None:raise ValueError("Unseated iris")
        radius=min(1.,u*u+w*w)
        v.co=(hit.x+side*(.10*(1-radius)-.032*radius-.018*max(w,0)),y,z)
    eyes.update()
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(octopus.SOURCE),compress=True)


if __name__=="__main__":
    finish()
    octopus.publish()

