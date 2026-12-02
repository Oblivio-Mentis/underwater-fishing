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
    fit_orbits(scene,final_surface=BVHTree.FromPolygons(body.tolist(),faces))
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(octopus.SOURCE),compress=True)


def fit_orbits(scene, final_surface=None):
    """Fit the cornea and fleshy limbus from inside the nearest arm on each flank."""
    if final_surface is None:
        mesh=scene.objects['Nereid_CreatureSkin'].data
        final_surface=BVHTree.FromPolygons([v.co[:] for v in mesh.vertices],[q.vertices[:] for q in mesh.polygons])
    old=scene.objects['Nereid_CreatureEye']
    material=old.data.materials[0]
    name=old.name
    old.data.name="Previous iris"
    old.name="Previous iris"
    verts,faces,uv=[],[],[]
    loops=64
    # The outer sutural edge is buried. The wet limbus rises from the socket and
    # rolls gently down onto an uninterrupted sheet of cornea over the iris.
    sockets=((-1,-34.565,11.38),(1,-33.969,11.04))
    for side,cy,cz in sockets:
        first=len(verts)
        for ring,r in enumerate((1.27,1.14,1.035,.96,.885,.79,.64,.41,.19,0.)):
            n=loops if r else 1
            for j in range(n):
                theta=2*np.pi*j/loops
                u,v=r*np.cos(theta),r*np.sin(theta)
                y=cy+1.473*u-.377*v
                z=cz+.455*u+.607*v
                scan=7.06 if side<0 else 6.58
                hit=final_surface.ray_cast((scan*side,y,z),(-side,0,0))[0]
                if hit is None or side*hit.x<3.6:
                    raise ValueError(f"Ocular socket absent on flank {side} ({y:.2f},{z:.2f})")
                # The upper lip is broader. Its shadow crosses the upper pole of the lens.
                height=np.interp(r,[0,.64,.79,.885,.96,1.035,1.14,1.27],[.216,.164,.128,.124,.175,.203,.167,-.09])
                height+=(.065+.06*v)*np.exp(-((r-1.04)/.125)**2)
                verts.append((hit.x+side*height,z,-y))
                uv.append((.5+.5*u,.5+.5*v))
                if not ring:continue
                if r:
                    a=first+(ring-1)*loops+j
                    b=first+(ring-1)*loops+(j+1)%loops
                    face=[a,b,b+loops,a+loops]
                    faces.append(face if side>0 else face[::-1])
                else:
                    for k in range(loops):
                        a=first+(ring-1)*loops+k
                        b=first+(ring-1)*loops+(k+1)%loops
                        face=[a,b,len(verts)-1]
                        faces.append(face if side>0 else face[::-1])
    points=np.array(verts)
    paint=np.column_stack((np.clip(uv,0,1),np.zeros((len(verts),2))))
    iris=octopus.mesh_object(scene,name,points,faces,np.zeros((len(verts),2)),paint,material)
    # mesh_object assigns colors to the inlay. The cuff deliberately extends
    # beyond the UV disc so the shader can distinguish raised lid from lens.
    idx=np.array([l.vertex_index for l in iris.data.loops])
    iris.data.uv_layers[0].data.foreach_set("uv",np.asarray(uv)[idx].astype("f").ravel())
    bpy.data.objects.remove(old,do_unlink=True)


if __name__=="__main__":
    if "--orbits-only" in sys.argv:
        fit_orbits(bpy.data.scenes[octopus.SCENE])
        bpy.context.preferences.filepaths.save_version=0
        bpy.ops.wm.save_as_mainfile(filepath=str(octopus.SOURCE),compress=True)
    else:
        finish()
    octopus.publish()

