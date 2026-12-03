"""Restage the connected Tripo sculpture in the bow frame. Published meshes are
editable in the Octopus scene. Coordinates and guide curves below use Unity metres.
Run once on the pre-grip source, then publish using octopus.py as usual."""
import heapq
import sys
from pathlib import Path
import bpy
import numpy as np
from mathutils.geometry import interpolate_bezier
from mathutils import Vector

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from Bow03 import octopus

# Measured centrelines of the original eight sculpted arms, including the curled tips.
SOURCE=[
 [(6,-18,31),(10,-16,25),(11,-9,20),(11.5,-4,18),(14,2.4,16),(19.8,5.2,16.1),(23,3.8,17),(23,-3.3,19.5)],
 [(-3,-17,30),(-7,-15,23),(-11,-7,19.4),(-16,-1.7,18.3),(-20,2.3,18.5),(-19,7,17),(-15,8,15.7),(-10,3,16.6)],
 [(1,-18,29),(1.2,-18,22),(1.35,-18,13.3),(0,-18,8),(-4.6,-19.2,3),(-3.4,-20.4,-3.1),(1,-20.4,-5.7),(6.5,-19.5,-1)],
 [(8,-18,34),(14,-19,31),(22,-17,27),(29,-14.5,26.8),(33,-13,30.5),(33,-12,35.8),(37,-11.2,40),(41,-11.2,38.9)],
 [(-6,-18,33),(-13,-18.2,35),(-21,-20.5,42.5),(-28,-20,46.6),(-33,-20,44.5),(-33.5,-20.2,40.5),(-28,-20,37)],
 [(8,-18,38),(11,-18.7,39.4),(15,-20,41),(17.9,-20.2,41.7),(21,-19.8,43.6),(23,-19,45)],
 [(-8,-18,37),(-14,-19,41),(-21,-19.7,43.8),(-26,-20,45.6),(-30,-20,45.2),(-33,-20,43),(-30,-20,42.9)],
 [(.15,-18.3,41),(1.4,-19,46),(1,-19.8,49),(-.1,-19.8,52.4),(-3.8,-19.5,58.4),(-8,-19.3,59.8),(-11.2,-19.3,56.9),(-10.7,-19.4,51.8)]
]

# All targets are on metal, on the crown, sill, cheek saddles or under the forefoot.
# The z axis points out of the mouth. The crew's panoramic glazing is kept clear.
GRIPS=[
 ("Starboard shoulder plate",[(10,7,24),(12.3,10.6,20),(12.5,11.0,15),(10.9,11.1,11.3),(8.2,10.95,10.1),(6.8,10.75,11.7)],(0,1,0)),
 ("Port shoulder plate",[(-8,8.6,24),(-11.3,11.5,20.8),(-12.2,11.5,15),(-10.6,11.35,10.0),(-8.1,10.88,7.2),(-6.3,10.76,8.9)],(0,1,0)),
 ("Lower forefoot",[(1.7,1.3,25.1),(2.3,-4.0,23),(3.8,-6.8,19.7),(4.5,-8.65,16),(3.3,-9.0,14.4),(1.7,-9.1,15.1)],(0,-1,0)),
 ("Starboard lower coaming",[(11,5.4,27),(14.6,4.4,24.3),(15.1,1.9,20.2),(14.25,.25,16.0),(14.6,.33,12),(14.45,.54,9.3)],(1,0,0)),
 ("Port lower coaming",[(-9.7,5.7,27),(-14,4.7,25),(-15.3,1.8,21),(-14.55,.18,16.6),(-14.6,.30,11.7),(-14.8,.61,10.2)],(-1,0,0)),
 ("Starboard bow clamp",[(9.1,9.9,31),(11.4,13,28.8),(10.7,14.1,25.8),(8.9,12.7,22.4),(7.7,10.25,19.7),(8.4,9.74,18.7)],(0,1,0)),
 ("Port bow clamp",[(-9.5,9.1,30.8),(-12.2,11.6,28),(-10.7,13.2,25.5),(-7.3,12.1,21.5),(-6.8,10.2,19),(-7.3,9.75,18.3)],(0,1,0)),
 ("Port chin and keel",[(-2.8,1.3,31.2),(-6.0,-2.0,30),(-8.2,-5.0,26.4),(-8.5,-7.3,22),(-6.8,-8,17.4),(-5.4,-8.65,15.5)],(0,-1,0))
]
def smooth(t):
 t=np.clip(t,0,1);return t*t*(3-2*t)
def unit(v):
 return v/np.maximum(np.linalg.norm(v,axis=-1,keepdims=True),.00001)
def body_pose(p):
 x,y,z=(p-[0,-17.5,33]).T
 ang=np.deg2rad(28.)
 return np.column_stack((x*.78,(y*np.cos(ang)-z*np.sin(ang))*.75+4.0,(y*np.sin(ang)+z*np.cos(ang))*.71+25.8))

def spline(points):
 p=list(map(Vector,points));result=[]
 for i,(a,b) in enumerate(zip(p[:-1],p[1:])):
  c1=a+(b-p[max(i-1,0)])/6
  c2=b-(p[min(i+2,len(p)-1)]-a)/6
  result+=interpolate_bezier(a,c1,c2,b,9)[:-1]
 result.append(p[-1]);return np.array(result)

def station(curve,p):
 a,b=curve[:-1],curve[1:];lengths=np.linalg.norm(b-a,axis=1);walk=np.r_[0,np.cumsum(lengths)]
 best=np.full(len(p),1e9);along=np.zeros(len(p))
 for j,ab in enumerate(b-a):
  t=np.clip(np.sum((p-a[j])*ab,axis=1)/(ab@ab),0,1)
  d=((p-a[j]-t[:,None]*ab)**2).sum(1)
  take=d<best;best[take]=d[take];along[take]=walk[j]+t[take]*lengths[j]
 return along/walk[-1]

def frame(curve,t,up):
 length=np.r_[0,np.cumsum(np.linalg.norm(np.diff(curve,axis=0),axis=1))];length/=length[-1]
 along=unit(np.gradient(curve,axis=0))
 # Transport cross sections through reversals without flipping when a tangent is vertical.
 norms=np.zeros_like(curve);preferred=np.array(up);ref=preferred.copy()
 for j,tangent in enumerate(along):
  projected=ref-tangent*(ref@tangent)
  if np.linalg.norm(projected)<.01:
   alt=np.array([.63,.13,.75]);projected=alt-tangent*(alt@tangent)
  ref=unit(projected);norms[j]=ref
 def sample(arr):return np.column_stack([np.interp(t,length,arr[:,i]) for i in range(3)])
 tangent=unit(sample(along));norm=unit(sample(norms))
 return sample(curve),tangent,norm,unit(np.cross(tangent,norm))

def skin_fields(p,faces,tags,first):
 # Soft ownership along the connected web. Euclidean nearest arm alone transfers
 # a raised sucker to its neighbour where two curled arms pass in silhouette.
 edge=np.unique(np.sort(faces[:,[0,1,1,2,2,0]].reshape(-1,2),1),axis=0)
 adj=[[] for _ in p]
 for (a,b),length in zip(edge,np.linalg.norm(p[edge[:,0]]-p[edge[:,1]],axis=1)):
  adj[a].append((b,length));adj[b].append((a,length))
 def spread(seeds):
  dist=np.full(len(p),1e4);dist[seeds]=0
  queue=[(0,i) for i in seeds];heapq.heapify(queue)
  while queue:
   d,i=heapq.heappop(queue)
   if d!=dist[i]:continue
   for j,step in adj[i]:
    v=d+step
    if v<dist[j]:dist[j]=v;heapq.heappush(queue,(v,j))
  return dist
 groups=[]
 for index,curve in enumerate(SOURCE):
  points=spline(curve)
  near=np.min([np.sum((p-q)**2,axis=1) for q in points],axis=0)
  seeds=(tags[:,0]==index+1)|((tags[:,0]==0)&(near<4))
  seeds[:first]=False;groups.append(spread(np.flatnonzero(seeds)))
 core=(tags[:,0]<.5)&(((p[:,1]>-10.5)&(abs(p[:,0])<11))|((p[:,2]>47)&(p[:,1]>-16)&(abs(p[:,0])<12)))
 core[:first]=True
 groups.append(spread(np.flatnonzero(core)))
 d=np.array(groups);w=np.exp(-np.minimum((d-d.min(axis=0))/1.15,30))
 # A disconnected cup or surgical cap inherits the nearest anatomical neighbour.
 orphan=d.min(axis=0)>6
 if orphan.any():
  known=np.flatnonzero(~orphan)
  for v in np.flatnonzero(orphan):
   anchor=known[np.argmin(np.sum((p[known]-p[v])**2,axis=1))]
   w[:,v]=w[:,anchor]
 return w/w.sum(axis=0)

def relax_pose(p,target,faces,first):
 # Constrained as-rigid-as-possible relaxation preserves the cup cavities and
 # removes discontinuities where an arm folds over itself in the original GLB.
 edge=np.unique(np.sort(faces[:,[0,1,1,2,2,0]].reshape(-1,2),1),axis=0)
 edges=np.vstack((edge,edge[:,::-1]));edges=edges[np.argsort(edges[:,0])];a,b=edges.T
 start=np.flatnonzero(np.r_[True,a[1:]!=a[:-1]])
 if len(start)!=len(p):raise ValueError("Isolated vertex in the sculpture")
 original=p[a]-p[b];length=np.linalg.norm(original,axis=1)
 weight=1/np.maximum(length,.20);degree=np.add.reduceat(weight,start)
 strength=np.full(len(p),.024);strength[:first]=8
 # Sparse anchors keep the orbit, mantle and collar rigid. Gelatinous web between the arms stays soft.
 head=(p[:,1]>-9)&(abs(p[:,0])<10)
 strength[head]=1.4
 pin=degree*strength
 def adjacency(v):return np.add.reduceat(weight[:,None]*v[b],start)
 def mv(v):return (degree+pin)[:,None]*v-adjacency(v)
 new=target.copy()
 for it in range(5):
  edges_now=new[a]-new[b]
  cov=np.add.reduceat((weight[:,None,None]*edges_now[:,:,None])*original[:,None,:],start)
  u,_,vh=np.linalg.svd(cov)
  det=np.linalg.det(u@vh)
  u[:,:,-1]*=np.where(det<0,-1.,1.)[:,None]
  rot=u@vh
  desired=np.einsum("ijk,ik->ij",.5*(rot[a]+rot[b]),original)*.75
  rhs=np.add.reduceat(weight[:,None]*desired,start)+pin[:,None]*target
  resid=rhs-mv(new);z=resid/(degree+pin)[:,None];direction=z.copy()
  rz=np.sum(resid*z,axis=0)
  for step in range(65):
   md=mv(direction);alpha=rz/np.maximum(np.sum(direction*md,axis=0),1e-14)
   new+=direction*alpha;resid-=md*alpha
   z=resid/(degree+pin)[:,None];now=np.sum(resid*z,axis=0)
   if max(now)<1e-10:break
   direction=z+direction*(now/np.maximum(rz,1e-14));rz=now
 new[:first]=target[:first]
 return new

def receiver_surfaces():
 from mathutils.bvhtree import BVHTree
 from mathutils import Matrix
 hull=next(scene for scene in bpy.data.scenes if "twin-keel pressure works" in scene.name)
 receivers=[
  ("Starboard shoulder shell leaves",(8.3,10.4,11.4)),("Port shoulder shell leaves",(-8.1,10.5,8.0)),
  ("Starboard keel wear strips",(4.8,-9.3,14.4)),("Starboard observation coaming 3",(13.9,.55,10.3)),
  ("Port observation coaming 3",(-13.9,.5,10.1)),("Starboard shoulder shell leaves",(8.3,10.0,16.3)),
  ("Port shoulder shell leaves",(-8.5,10.0,16.1)),("Port keel wear strips",(-5.0,-9.3,14.6))]
 for name,local in receivers:
  steel=next(obj for obj in hull.objects if obj.name==name)
  scale=Matrix.LocRotScale(steel.location,steel.rotation_euler,steel.scale)
  vv=np.array([scale@v.co for v in steel.data.vertices])
  verts=2*np.column_stack((vv[:,0],vv[:,2],-vv[:,1]))
  surface=BVHTree.FromPolygons(verts.tolist(),[p.vertices[:] for p in steel.data.polygons])
  yield name,local,surface

def seat_pads(points,tags):
 for i,(name,local,surface) in enumerate(receiver_surfaces()):
  steel_point=np.array(surface.find_nearest(local)[0]);normal=np.array(GRIPS[i][2])
  take=tags[:,0]==i+1;t=tags[:,1];end=t[take].max()
  pad=take&(t>end-.14)&(t<end-.015)
  center=np.median(points[pad],axis=0);coord=np.quantile(points[pad]@normal,.095)
  correction=steel_point-center
  correction+=normal*(center@normal-coord+.025)
  # Import triangulation opens a 22 mm gap under the eighth pad on the narrow keel runner.
  if i==7:correction+=np.array([0,.09,-.014])
  points[take]+=smooth((t[take]-end+.52)/.38)[:,None]*correction
  print("Receiver",i+1,name,"vessel-local",np.round(steel_point*.5,2),"pad normal",normal)

def perform():
 scene=bpy.data.scenes[octopus.SCENE];bpy.context.window.scene=scene
 skin=next(o for o in scene.objects if o.name.endswith('Skin'))
 if skin.get("hull_grip_revision"):raise ValueError("Hull grip already applied. Edit the sculpt directly.")
 for obj in scene.objects:
  m=obj.data;a=np.array([v.co[:] for v in m.vertices]);p=np.column_stack((a[:,0],a[:,2],-a[:,1]))
  if obj.name.endswith("Eye"):new=body_pose(p)
  elif obj!=skin:continue
  else:
   m.calc_loop_triangles();faces=np.array([tri.vertices[:] for tri in m.loop_triangles]);first=15*72
   uv=m.uv_layers['Feelers'];loops=np.array([l.vertex_index for l in m.loops]);tags=np.zeros((len(p),2));tags[loops]=[q.uv[:] for q in uv.data]
   w=skin_fields(p,faces,tags,first)
   new=body_pose(p);delta=np.zeros_like(p)
   for i,(old,(_,grip,outward)) in enumerate(zip(SOURCE,GRIPS)):
    src=spline(old)
    dest=spline([body_pose(np.array(old[:1]))[0],*grip])
    t=station(src,p)
    before,t0,n0,b0=frame(src,t,[0,1,0]); after,t1,n1,b1=frame(dest,t,outward)
    offset=p-before
    # The aboral material faces the water. Suckers and ventral muscle face the plating.
    scale=.78-.18*smooth(t)
    travel=(t1*np.sum(offset*t0,axis=1)[:,None]+n1*np.sum(offset*n0,axis=1)[:,None]+b1*np.sum(offset*b0,axis=1)[:,None])
    target=after+travel*scale[:,None]
    weight=w[i]*smooth((t+.015)/.32);delta+=(target-new)*weight[:,None]
    take=w[i]>.57
    tags[take,0]=i+1;tags[take,1]=t[take]
   new+=delta
   cuff=p[:first];blend=smooth((cuff[:,2]-19.3)/12.1)[:,None];new[:first]=cuff+(body_pose(cuff)-cuff)*blend
   # The first ten oral rings are fixed inside the existing metal collar. The final
   # five previously dropped onto the shelf; now the cuff rolls into the palmar web.
   rings=new[:first].reshape(15,72,3);seal=p[:first].reshape(15,72,3)[9]
   center=(seal.min(0)+seal.max(0))*.5
   for k in range(10,15):
    u=(k-9)/5
    rim=seal-center;rim[:,0]*=1-.62*smooth(u);rim[:,1]*=1-.61*smooth(u)
    rings[k]=rim+np.array([center[0],center[1]+u*1.55,center[2]+u*9.15])
   new=relax_pose(p,new,faces,first)
   seat_pads(new,tags)
   uv.data.foreach_set("uv",tags[loops].astype("f").ravel())
   color=m.color_attributes.active_color;paint=np.empty(len(p)*4,dtype='f');color.data.foreach_get("color",paint);paint=paint.reshape(-1,4)
   paint[:,3]=0.;color.data.foreach_set("color",paint.ravel())
   skin["hull_grip_revision"]=1
  m.vertices.foreach_set('co',np.column_stack((new[:,0],-new[:,2],new[:,1])).astype('f').ravel());m.update()
 bpy.context.preferences.filepaths.save_version=0
 bpy.ops.wm.save_as_mainfile(filepath=str(octopus.SOURCE),compress=True)

if __name__=="__main__":
 perform();octopus.publish()
