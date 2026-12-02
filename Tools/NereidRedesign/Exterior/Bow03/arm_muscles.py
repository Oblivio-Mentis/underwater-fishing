"""Repair the excavated chin arm locally and merge its muscle cushion into the original sculpture.
World coordinates below are the real imported Unity bow frame. Distal pads are retained."""
from pathlib import Path
import math
import sys

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from Bow03 import octopus
from Bow03.hull_grip import smooth

# Anatomical stations traced through the centres of intact cross sections. Trailing fields
# describe transverse width and ventral depth. The last station lies inside the curled tip.
CHIN=np.array([
    (.15,1.0,1.3,30.8,.78,.85),(.195,3.0,.38,31.9,1.32,1.30),
    (.25,5.63,-.88,32.20,1.64,1.40),(.30,6.32,-1.62,31.38,1.65,1.41),
    (.37,6.78,-3.22,29.8,1.56,1.41),(.45,7.34,-4.47,27.7,1.44,1.33),
    (.54,7.89,-5.96,25.55,1.32,1.27),(.62,8.05,-7.21,23.48,1.23,1.17),
    (.71,7.54,-8.40,20.63,1.13,1.08),(.81,6.60,-9.20,17.35,1.00,1.04),
    (.89,5.31,-8.88,15.10,.86,.86),(.95,4.55,-9.25,13.69,.67,.67),
    (1.,4.18,-10.54,11.98,.40,.48),(1.015,4.17,-10.88,11.64,.075,.09)])
UPPER_TWO=np.array([
    (.23,7.96,8.63,23.53,.32,.28),(.29,9.12,9.99,23.13,1.41,.84),
    (.36,10.16,11.03,21.65,1.56,1.0),(.46,11.77,11.86,19.37,1.47,.96),
    (.55,13.16,11.97,16.85,1.33,.87),(.61,12.58,11.57,15.05,1.23,.75),
    (.69,10.98,10.91,13.25,.84,.62),(.74,10.61,10.80,12.15,.24,.21)])
UPPER_SEVEN=np.array([
    (.25,8.04,5.11,29.01,.36,.33),(.33,10.36,8.24,30.32,1.55,1.15),
    (.41,11.18,10.35,29.59,1.51,1.06),(.50,11.79,11.57,27.65,1.43,.97),
    (.57,11.43,12.37,26.61,1.30,.86),(.63,10.48,12.39,25.37,1.02,.72),
    (.68,9.53,12.14,23.90,.69,.57),(.72,8.92,11.70,22.64,.16,.17)])


def sections(stations,lane):
    ts=np.linspace(stations[0,0],stations[-1,0],129 if lane==8 else 77)
    span=np.diff(stations[:,0])
    derivatives=np.gradient(stations[:,1:],stations[:,0],axis=0)
    idx=np.clip(np.searchsorted(stations[:,0],ts)-1,0,len(stations)-2)
    u=((ts-stations[idx,0])/span[idx])[:,None]
    data=(2*u**3-3*u*u+1)*stations[idx,1:]+(-2*u**3+3*u*u)*stations[idx+1,1:]
    data+=(u**3-2*u*u+u)*derivatives[idx]*span[idx,None]+(u**3-u*u)*derivatives[idx+1]*span[idx,None]
    center=data[:,:3]
    tangent=np.gradient(center,axis=0);tangent/=np.linalg.norm(tangent,axis=1)[:,None]
    # The ventral cup rows lie on the plate-facing side of each arm.
    underside=np.array([.16,1,.26]) if lane==8 else np.array([-.10,-1,.16])
    vent=underside-(tangent@underside)[:,None]*tangent
    vent/=np.linalg.norm(vent,axis=1)[:,None]
    transverse=np.cross(tangent,vent)
    return ts,center,vent,transverse,data[:,3:],np.r_[0,np.cumsum(np.linalg.norm(np.diff(center,axis=0),axis=1))]


def make_form(scene,lane,section,material):
    ts,centers,vent,across,radii,length=section
    points,faces,rig,colors=[],[],[],[]
    sides=52
    for ring,(t,c,a,b,rr,walk) in enumerate(zip(ts,centers,vent,across,radii,length)):
        for edge in range(sides):
            angle=2*math.pi*edge/sides
            # Paired closed-bottom pockets and muscular rims cut directly into the continuous tissue.
            row=min((-.51,.51),key=lambda q:abs((angle-q+np.pi)%(2*np.pi)-np.pi))
            cross=(angle-row+np.pi)%(2*np.pi)-np.pi
            phase=walk/(.81 if lane==8 else .94)+(.32 if row<0 else 0)
            axial=abs((phase+.5)%1-.5)
            bowl=((cross/.247)**2+(axial/.323)**2)**.5
            pads=.105*np.exp(-((bowl-.94)/.32)**2)-.14*np.exp(-(bowl/.65)**2)
            ridge=.017*np.cos(5*angle+.3*np.sin(walk*.6))+.015*np.cos(3*angle+walk*.57)
            r=1+pads+ridge
            point=c+(a*np.cos(angle)*rr[1]+b*np.sin(angle)*rr[0])*r
            points.append([-point[0],point[1],point[2]])
            rig.append((lane,min(1,t)))
            pigment=.50+.5*math.cos(angle)
            colors.append((.22+.25*pigment,.14+.41*pigment+.18*np.exp(-((bowl-.91)/.31)**2),.12+.62*np.exp(-(bowl/.65)**2),0))
            if ring:
                prev=(ring-1)*sides;now=ring*sides
                faces.append((prev+edge,prev+(edge+1)%sides,now+(edge+1)%sides,now+edge))
    faces.append(tuple(reversed(range(sides))))
    faces.append(tuple(range((len(ts)-1)*sides,len(ts)*sides)))
    obj=octopus.mesh_object(scene,f"Temporary muscle core {lane}",np.array(points),faces,np.array(rig),np.array(colors),material)
    # mesh_object maps native authoring to Blender; world-to-authoring includes a handedness change.
    import bmesh
    bm=bmesh.new();bm.from_mesh(obj.data);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(obj.data);bm.free()
    # Keep the shallow cup relief and discard redundant coplanar lattice vertices
    # before union. The final FBX must stay inside the existing vessel LOD budgets.
    bpy.context.view_layer.objects.active=obj
    dec=obj.modifiers.new("Retain only muscle curvature","DECIMATE")
    dec.ratio=.202
    dec.use_collapse_triangulate=True
    bpy.ops.object.modifier_apply(modifier=dec.name)
    return obj


def perform():
    scene=bpy.data.scenes[octopus.SCENE];bpy.context.window.scene=scene
    shell=scene.objects["Nereid_CreatureSkin"]
    if shell.get("arm_muscle_revision"):raise ValueError("Arm patches are already fitted")
    mesh=shell.data
    xyz=np.array([(-v.co.x,v.co.z,-v.co.y) for v in mesh.vertices])
    loops=np.array([l.vertex_index for l in mesh.loops]);uv=np.zeros((len(xyz),2))
    uv[loops]=[q.uv[:] for q in mesh.uv_layers['Feelers'].data]
    work=[]
    for lane,stations in ((8,CHIN),(2,UPPER_TWO),(7,UPPER_SEVEN)):
        section=sections(stations,lane)
        ts,c,n,b,rr,_=section
        # Bring spikes and torn strips under the new outer dermis, with a soft transition
        # into the original shoulder at either end. Original steel-contact pads stay pinned.
        nearest=np.full(len(xyz),np.inf);idx=np.zeros(len(xyz),dtype=int)
        for k,pos in enumerate(c):
            dist=np.sum((xyz-pos)**2,axis=1);take=dist<nearest
            idx[take]=k;nearest[take]=dist[take]
        t=ts[idx]
        delta=xyz-c[idx];vn=np.sum(delta*n[idx],axis=1);vb=np.sum(delta*b[idx],axis=1)
        radius=np.sqrt((vn/rr[idx,1])**2+(vb/rr[idx,0])**2)
        proximal=smooth((t-ts[0])/(.080 if lane==8 else .063))
        distal=smooth((ts[-1]-t)/(.08 if lane==8 else .064))
        mask=(uv[:,0]==lane)&(nearest<13.)&(np.abs(uv[:,1]-t)<.17)
        if lane==8:
            distal=np.maximum(distal,.55*smooth((1.016-t)/.03))
            # Upper surface of the distal chin pad is physically in contact with keel steel.
            pad=smooth((t-.805)/.064)*smooth((vn/rr[idx,1]-.30)/.37)
            distal*=1-pad
        blend=mask*proximal*distal
        clamp=np.minimum(1,.79/np.maximum(radius,.10))
        xyz+=(n[idx]*vn[:,None]+b[idx]*vb[:,None])*((clamp-1)*blend)[:,None]
        work.append(make_form(scene,lane,section,mesh.materials[0]))
    mesh.vertices.foreach_set('co',np.column_stack((-xyz[:,0],-xyz[:,2],xyz[:,1])).astype('f').ravel())
    mesh.update()
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active=shell
    shell.select_set(True)
    for obj in work:
        modifier=shell.modifiers.new("Heal muscle into original skin","BOOLEAN")
        modifier.operation='UNION'
        modifier.solver='EXACT'
        modifier.object=obj
        bpy.ops.object.modifier_apply(modifier=modifier.name)
        bpy.data.objects.remove(obj,do_unlink=True)
    shell["arm_muscle_revision"]=1
    shell.data.name="Nereid_CreatureSkin - editable"
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(octopus.SOURCE),compress=True)


if __name__=="__main__":
    perform()
    octopus.publish()

