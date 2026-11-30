"""Two physical assemblies for the artist catalog, rendered with the published cast geometry."""
import math
import sys
from pathlib import Path
import bpy
sys.path.insert(0,str(Path(__file__).resolve().parent))
from author import photograph, view

out=Path(bpy.data.filepath).parent
def instance(scene, cast, position, angle=0, scale=1):
    view(bpy.data.collections[cast],scene,position,scale,angle)
    return scene.collection.objects[-1]

def chart():
    scene=bpy.data.scenes.new('Chart wing assembly - inspection render')
    instance(scene,'HelmWing',(0,0,0))
    instance(scene,'SoundingRepeater',(0,.22,1.195))
    for i in [-1,0,1]:
        item=instance(scene,'PressureDial',(i*.30,.145,1.168),scale=.70)
        item.rotation_euler.y=i*.36
    instance(scene,'PilotSeat',(.93,-.83,-.09),angle=math.radians(24))
    photograph(scene,out/'WatchConsole.png',(.18,-.08,.68),(3.1,-6.5,3.0),3.26)

def clamp():
    scene=bpy.data.scenes.new('Reaction clevis assembly - inspection render')
    for angle in (-23,47,133,203):
        item=instance(scene,'ContainmentQuadrant',(0,0,1.6))
        item.rotation_euler.y=-math.radians(angle)
    for side in [-1,1]:
        item=instance(scene,'GraftTrunnion',(side*2.61,.11,1.82))
        item.rotation_euler.y=math.pi if side<0 else 0
        instance(scene,'PressureBay',(side*2.77,.58,1.74))
        if side<0: instance(scene,'PressureDial',(-2.71,-.12,2.53),scale=1.23)
    photograph(scene,out/'ContainmentIronwork.png',(0,0,1.9),(3.1,-10.8,4.2),7.55)

chart()
clamp()
