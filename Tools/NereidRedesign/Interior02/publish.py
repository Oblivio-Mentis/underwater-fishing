"""Publish selected components of the loaded artist .blend; no procedural rebuild."""
import argparse
import json
import sys
from pathlib import Path
import bpy

def publish_one(col, dst):
    scene=bpy.data.scenes.get(col.name)
    if not scene:
        raise RuntimeError('Missing module scene '+col.name)
    bpy.context.window.scene=scene
    bpy.ops.object.select_all(action='DESELECT')
    for obj in col.objects:
        obj.select_set(True)
    meshes=[o for o in col.objects if o.type=='MESH']
    if not meshes: raise ValueError('Empty module '+col.name)
    bpy.context.view_layer.objects.active=meshes[0]
    dst.mkdir(parents=True,exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=str(dst/(col.name+'.fbx')), use_selection=True,
        object_types={'MESH','EMPTY'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=True, axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
        use_mesh_modifiers=True, bake_anim=False, add_leaf_bones=False, use_triangles=True,
        use_custom_props=False, use_tspace=False, path_mode='STRIP')
    graph=bpy.context.evaluated_depsgraph_get()
    triangles=0
    for obj in meshes:
        mesh=obj.evaluated_get(graph).data
        mesh.calc_loop_triangles()
        triangles+=len(mesh.loop_triangles)
    return {'module':col.name,'parts':[o.name for o in meshes],'triangles':triangles,
            'palette':sorted({slot.name for o in meshes for slot in o.material_slots})}

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('--output',required=True)
    parser.add_argument('--module')
    parser.add_argument('--catalog')
    parser.add_argument('--proof',action='store_true')
    args=parser.parse_args(sys.argv[sys.argv.index('--')+1:])
    dst=Path(args.output)
    cols=sorted((c for c in bpy.data.collections if bpy.data.scenes.get(c.name) and (not args.module or c.name==args.module)),key=lambda c:c.name)
    if not cols: raise RuntimeError('No matching modules in artist master.')
    if args.proof:
        if dst.suffix or any(dst.rglob('*.meta')) or 'Assets' in dst.parts: raise ValueError('Proof uses a private external directory')
        dst.mkdir(parents=True,exist_ok=True)
        col=bpy.data.collections['PressureVise']
        baseline=publish_one(col,dst/'Before')
        jaw=col.objects['FixedJaw'].data
        for vertex in jaw.vertices:
            vertex.co.y*=1.48
        jaw.update()
        bpy.context.preferences.filepaths.save_version=0
        bpy.ops.wm.save_as_mainfile(filepath=str(dst/'ViseWithWideJaw.blend'),compress=True)
        modified=publish_one(col,dst/'After')
        (dst/'proof.json').write_text(json.dumps({'operation':'Widen both sides of the fixed jaw at its original pivot by 48 percent','before':baseline,'after':modified},indent=2))
        return
    data=[publish_one(c,dst) for c in cols]
    if args.catalog: Path(args.catalog).write_text(json.dumps(data,indent=2)+'\n')

if __name__=='__main__': main()
