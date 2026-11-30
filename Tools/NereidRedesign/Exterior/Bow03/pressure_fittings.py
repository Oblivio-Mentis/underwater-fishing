"""Author the serviceable bow straps and open pipe wall packing in normalized vessel coordinates."""
from pathlib import Path
import sys
from math import cos,pi,sin
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from hull_forms import Part,module
from industrial_refit import annulus
from export_unity import ROOT,prefab

TARGET=ROOT/"Assets/_Game/Nereid/Redesign/Revision03/Bow"
def gland():
    parts=[]
    gland=module(parts,"Split pressure follower and stud circle","Pressure gland")
    gland.pivot=(0,0,0)
    annulus(gland,(0,0,-.25),(0,0,1),1.36,1.026,.245,"keel","iron",20)
    annulus(gland,(0,0,-.016),(0,0,1),1.32,1.026,.102,"steel","iron",20)
    annulus(gland,(0,0,.075),(0,0,1),1.12,1.026,.12,"seal","seal",20)
    for i in range(8):
        angle=(i+.5)*2*pi/8
        x,y=1.216*cos(angle),1.216*sin(angle)
        gland.tube((x,y,.069),(x,y,.154),.074,"iron",sides=6)
    return parts

def saddle():
    parts=[]
    for side in [-1,1]:
        hand="Port" if side<0 else "Starboard"
        bridge=module(parts,hand+" tapered reaction forks","Four cheek load paths")
        for yy,sign in [(3.2,1),(.30,-1)]:
            base=(side*5.95,yy,9.76)
            knuckle=(side*5.73,yy+sign*.18,10.67)
            toe=(side*5.11,yy+sign*.63,12.20)
            bridge.beam(base,knuckle,.35,.29,"steel")
            bridge.beam(knuckle,toe,.29,.22,"iron")
            bridge.tube((side*5.91,yy,9.83),(side*6.19,yy,9.83),.29,"keel",sides=10)
            bridge.tube((side*6.17,yy,9.83),(side*6.32,yy,9.83),.173,"ochre",sides=6)
            bridge.tube((side*4.77,toe[1],toe[2]),(side*5.22,toe[1],toe[2]),.32,"keel",sides=10)
            bridge.tube((side*5.15,toe[1],toe[2]),(side*5.26,toe[1],toe[2]),.20,"iron",sides=8)
    return parts

if __name__=="__main__":
    prefab(TARGET/"Bulkhead packing gland.prefab",gland())
    prefab(TARGET/"Mantle reaction forks.prefab",saddle())
