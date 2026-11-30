"""Explicit bootstrap only. The published artist master is edited directly afterward."""
import os
import sys
from pathlib import Path
import argparse
import bpy
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).resolve().parent))
import forge
from sample_kit import samples

def prepare(col):
    scene=bpy.data.scenes.new(col.name)
    scene.collection.children.link(col)
    return scene

def view(col, parent, pos, scale=1, angle=0):
    obj=bpy.data.objects.new(col.name+' on bench',None)
    obj.instance_type='COLLECTION'
    obj.instance_collection=col
    parent.collection.objects.link(obj)
    obj.location=pos
    obj.scale=(scale,)*3
    obj.rotation_euler.z=angle

def photograph(scene, path, target, camera, width):
    bpy.context.window.scene=scene
    scene.render.engine='CYCLES'
    scene.cycles.samples=10
    scene.cycles.use_denoising=True
    scene.world=bpy.data.worlds.new('Studio - '+scene.name)
    scene.world.use_nodes=True
    scene.world.node_tree.nodes['Background'].inputs[0].default_value=(.17,.19,.21,1)
    scene.world.node_tree.nodes['Background'].inputs[1].default_value=.60
    for i,(pos,power,size,tint) in enumerate([((-3,-4,7),750,5,(1,.89,.74)),((5,1,5),740,5,(.70,.87,1)),((1,-5,1),150,4,(.80,.88,1))]):
        light=bpy.data.lights.new('Softbox '+str(i),'AREA')
        light.energy=power
        light.shape='DISK'
        light.size=size
        light.color=tint
        obj=bpy.data.objects.new(light.name,light)
        scene.collection.objects.link(obj)
        obj.location=pos
        obj.rotation_euler=(Vector(target)-obj.location).to_track_quat('-Z','Y').to_euler()
    cam=bpy.data.cameras.new('Inspection camera')
    obj=bpy.data.objects.new('Inspection camera',cam)
    scene.collection.objects.link(obj)
    obj.location=camera
    obj.rotation_euler=(Vector(target)-obj.location).to_track_quat('-Z','Y').to_euler()
    cam.type='ORTHO'
    cam.ortho_scale=width
    scene.camera=obj
    scene.render.resolution_x,scene.render.resolution_y=1240,800
    scene.render.resolution_percentage=100
    scene.render.image_settings.file_format='PNG'
    scene.render.filepath=str(path)
    bpy.ops.render.render(write_still=True)

def run():
    parser=argparse.ArgumentParser()
    parser.add_argument('--kit-only',action='store_true')
    parser.add_argument('--output',required=True)
    parser.add_argument('--factory',action='store_true')
    opt=parser.parse_args(sys.argv[sys.argv.index('--')+1:])
    out=Path(opt.output)
    source=out/('CastSamples.blend' if opt.kit_only else 'NereidMachinery.blend')
    if source.exists() and not opt.factory:
        raise RuntimeError('Existing artist master at '+str(source))
    out.mkdir(exist_ok=True,parents=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    forge.init_palette()
    kit=samples()
    for col in kit: prepare(col)
    scene=bpy.context.scene
    scene.name='00 - Foundry sample bench'
    positions=[(-1.46,.0,.89),(-.13,.0,1.15),(.94,-.1,.03),(-.44,0,.27),(1.26,0,.89),(.33,-.13,.79),(-1.50,.05,.0)]
    for col,pos in zip(kit,positions): view(col,scene,pos)
    if opt.kit_only:
        photograph(scene,out/'FoundrySamples.png',(-.22,0,.53),(2.8,-8.5,4.1),4.7)
    else:
        import machinery
        heroes=machinery.equipment()
        for col in heroes: prepare(col)
        hero_scene=bpy.data.scenes.new('01 - Inspect the calibration equipment')
        for col,pos in zip([heroes[0],heroes[1],heroes[2],heroes[3],kit[1],kit[5]],
                           [(0,0,0),(.77,-.1,.9),(-.44,-.01,.9),(-2.02,.43,.0),(-.43,.39,1.55),(.63,.39,1.46)]):
            view(col,hero_scene,pos)
        photograph(hero_scene,out/'CalibrationEquipment.png',(-.33,0,.83),(3.3,-7.2,3.5),5.08)
    bpy.context.window.scene=scene
    bpy.ops.wm.save_as_mainfile(filepath=str(source),compress=True)

if __name__=='__main__': run()
