"""Bake the distant bow silhouette from the published close FBX in headless Blender."""
import pathlib
import bpy
import bmesh
import numpy as np
from mathutils.bvhtree import BVHTree

ROOT = pathlib.Path(__file__).resolve().parents[4]
NEAR = ROOT / "Assets/_Game/Nereid/Art/Creature/Nereid_BowCreature.fbx"
FAR = ROOT / "Assets/_Game/Nereid/Resources/NereidBowDistance.fbx"

bpy.ops.object.select_all(action="SELECT")
bpy.ops.object.delete(use_global=False)
bpy.ops.import_scene.fbx(filepath=str(NEAR), use_anim=False, colors_type="LINEAR")

# Preserve the arm outline and the orbital profile; mouths of individual suckers
# occupy a fraction of a pixel at the cross-fade distance.
ratio = {"Skin": .30, "Dark": .13, "Gill": .24, "Eye": .33, "Ivory": .16}
total_near = total_far = 0
for obj in list(bpy.context.scene.objects):
    name = obj.name.removeprefix("Nereid_Creature")
    mesh = obj.data
    mesh.calc_loop_triangles()
    total_near += len(mesh.loop_triangles)
    if name in ("Skin","Dark"):
        # The close source retains the retired scute islands inside the mantle
        # so existing editable shape keys keep their indices. Those buried
        # surfaces consume distance triangles without contributing a silhouette.
        bm=bmesh.new()
        bm.from_mesh(mesh)
        remaining=set(bm.verts)
        hidden=[]
        while remaining:
            island=[remaining.pop()]
            for vertex in island:
                for edge in vertex.link_edges:
                    neighbour=edge.other_vert(vertex)
                    if neighbour in remaining:
                        remaining.remove(neighbour)
                        island.append(neighbour)
            if len(island) in ((21,24) if name=="Skin" else (13,)):
                hidden.extend(island)
        assert len(hidden)==(1050 if name=="Skin" else 546)
        bmesh.ops.delete(bm,geom=hidden,context="VERTS")
        bm.to_mesh(mesh)
        bm.free()
    original = [v.co.copy() for v in mesh.vertices]
    transform = obj.matrix_world.copy()
    active_uv = [layer.name for layer in mesh.uv_layers]
    active_color = [layer.name for layer in mesh.color_attributes]
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    # Keep one mesh budget per detached cup. Decimating the entire lining
    # at once would spend all its triangles on the throat and erase tiny cups.
    object_name = obj.name
    if name == "Gill":
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.mesh.separate(type="LOOSE")
        bpy.ops.object.mode_set(mode="OBJECT")
    islands = list(bpy.context.selected_objects)
    for island in islands:
        bpy.context.view_layer.objects.active = island
        modifier = island.modifiers.new("Distance silhouette", "DECIMATE")
        modifier.ratio = ratio[name]
        modifier.use_collapse_triangulate = True
        if name == "Gill":
            # A broad lip or tall slit needs more triangles than a distal cup.
            # Test the actual island before spending more of the silhouette budget.
            for candidate in (ratio[name],.32,.42,.55,.70):
                modifier.ratio=candidate
                reduced=island.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
                hull=BVHTree.FromPolygons([v.co for v in reduced.vertices],[p.vertices[:] for p in reduced.polygons])
                deviations=[hull.find_nearest(v.co)[3] for v in island.data.vertices]
                if max(deviations)<.85 and np.quantile(deviations,.95)<.29:
                    break
        bpy.ops.object.modifier_apply(modifier=modifier.name)
    bpy.context.view_layer.objects.active = obj
    if len(islands)>1:
        bpy.ops.object.join()
    assert obj.name == object_name
    mesh = obj.data
    mesh.calc_loop_triangles()
    total_far += len(mesh.loop_triangles)
    tree = BVHTree.FromPolygons([v.co for v in mesh.vertices], [p.vertices[:] for p in mesh.polygons])
    distances = [tree.find_nearest(p)[3] for p in original]
    assert np.quantile(distances, .95) < .20 and max(distances) < .90, (name,round(np.quantile(distances,.95),3),max(distances))
    assert active_uv == [layer.name for layer in mesh.uv_layers]
    assert active_color == [layer.name for layer in mesh.color_attributes]
    assert obj.matrix_world == transform
    print(name,len(mesh.loop_triangles),"triangles; max silhouette deviation",round(max(distances),3),"m")

assert total_far < total_near*.28
bpy.ops.object.select_all(action="SELECT")
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
bpy.ops.export_scene.fbx(filepath=str(FAR), use_selection=True, object_types={"MESH"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
    axis_forward="-Z",axis_up="Y", mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False,
    colors_type="LINEAR", path_mode="STRIP")
print("DISTANCE LOD", total_near, "->", total_far)
