"""Transfer Tripo's continuous mantle sculpture into the animated bow ring topology."""
from pathlib import Path
import sys
import numpy as np
from mathutils.bvhtree import BVHTree
if __name__=="__main__":
    sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from Tripo import bow_pleats

FOLDER=Path(__file__).resolve().parent
SAMPLES=FOLDER/"Bathyal-head-sections.npz"


def extract(obj):
    """Run on the source OBJ emitted by decode.mjs; points use original glTF axes."""
    verts=[];triangles=[]
    for line in Path(obj).read_text().splitlines():
        if line.startswith("v "):verts.append([float(n) for n in line.split()[1:]])
        if line.startswith("f "):triangles.append([int(n)-1 for n in line.split()[1:]])
    tree=BVHTree.FromPolygons(verts,triangles,all_triangles=True)
    rings=bow_pleats.neutral_rings()
    sections=np.zeros_like(rings)
    for i,ring in enumerate(rings):
        u=np.clip((ring[0,2]-19.)/20.5,0,1)
        z=.295-.786*u
        top=tree.ray_cast((0.,1.,z),(0.,-1.,0.))[0]
        bottom=tree.ray_cast((0.,-1.,z),(0.,1.,0.))[0]
        if top is None or bottom is None:raise ValueError(f"Open source at {z}")
        center=np.array([0.,(top.y+bottom.y)*.5,z])
        for j in range(len(ring)):
            angle=2*np.pi*j/len(ring)
            radial=np.array([np.cos(angle),np.sin(angle),0])
            point=tree.ray_cast(center+radial,-radial)[0]
            if point is None:raise ValueError((i,j))
            sections[i,j]=point
    np.savez_compressed(SAMPLES,sections=sections.astype("f4"))


def sculpt(shell, to_model, smooth):
    measured=np.load(SAMPLES)["sections"]
    # A ray can meet the lip of an undercut before its wall. Sculpt the lip
    # into the neighbouring skin over one face instead of a loose sharp spike.
    axial=np.pad(measured,((1,1),(0,0),(0,0)),mode="edge")
    measured=.48*measured+.18*(axial[:-2]+axial[2:])+.08*(np.roll(measured,1,1)+np.roll(measured,-1,1))
    for ring,section in zip(shell.reshape(measured.shape),measured):
        rest_z=ring[0,2]
        u=np.clip((rest_z-19.)/20.5,0,1)
        mix=smooth((u-.015)/.22)
        if mix<=0:continue
        current=to_model(ring)
        # A sloping brow and upward-pointing posterior follow the captured
        # profile. Underneath, the load-bearing skirt bears against the shelf.
        xy=section[:,:2].astype(float)
        xy[:,0]*=115.
        xy[:,1]=xy[:,1]*176.-3.8+12.0*smooth((u-.18)/.77)
        angle=2*np.pi*np.arange(len(ring))/len(ring)
        ventral=smooth((-.22-np.sin(angle))/.67)*smooth((.95-u)/.20)
        xy[:,1]+=ventral*np.minimum(0.,current[:,1]-xy[:,1])
        close=smooth((u-.94)/.06)
        xy=xy.mean(axis=0)+(xy-xy.mean(axis=0))*(1.-.94*close)
        target=current[:,:2]+mix*(xy-current[:,:2])
        # The existing inhale and gill gizmos use this rest frame. Invert
        # its transverse affine transform while retaining the fixed axial key.
        basis=to_model(np.array([[0.,0.,rest_z],[1.,1.,rest_z]]))[:,:2]
        ring[:,:2]=(target-basis[0])/(basis[1]-basis[0])


if __name__=="__main__":
    extract(sys.argv[-1])
