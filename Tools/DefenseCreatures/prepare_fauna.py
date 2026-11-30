"""Blender batch step. Input is a decoded Tripo GLB, output is consumed by FaunaBake."""
import json
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector


def rounded(values):
    return [round(float(value), 6) for value in values]


def straighten_eel(data):
    # Tripo's neutral eel makes a U-turn. Express the skin and its joints along the
    # spine's arc length so the in-game travelling wave starts from a neutral rest pose.
    names = [n.split("::")[-1] for n in data["names"]]
    def point(row, i):
        return Vector(row[i*3:i*3+3])
    order = ["Head_0"] + [f"Spine_{i}" for i in range(7)] + ["Tail_0"]
    line = [point(data["pivots"], names.index(n)) for n in order]
    vertices = [point(data["mesh"]["xyz"], i) for i in range(len(data["mesh"]["xyz"])//3)]
    tip = max(vertices, key=lambda v:v.x)
    last = line[-1]
    for t in (.35, .70, 1):
        x = last.x + (tip.x-last.x)*t
        ring = [v for v in vertices if abs(v.x-x)<.017 and v.z<0]
        line.append(sum(ring,Vector())/len(ring) if ring else tip.copy())
    spans = []
    length = 0
    for a,b in zip(line,line[1:]):
        back = (b-a).normalized()
        right = Vector((0,1,0)).cross(-back).normalized()
        up = (-back).cross(right).normalized()
        spans.append((a,back,(b-a).length,length,right,up))
        length += (b-a).length
    def straight(v):
        def project(s):
            a,back,extent,_,_,_=s
            t=max(0,min(extent,(v-a).dot(back)))
            return (v-a-back*t).length_squared
        a,back,extent,along,right,up = min(spans,key=project)
        delta=v-a
        return (delta.dot(right), delta.dot(up), -along-delta.dot(back)), (right,up,-back)
    for row in (data["mesh"],data["lod"]):
        for i in range(len(row["xyz"])//3):
            dest, axes = straight(point(row["xyz"],i))
            normal=point(row["normals"],i)
            row["xyz"][i*3:i*3+3]=rounded(dest)
            row["normals"][i*3:i*3+3]=rounded(normal.dot(axis) for axis in axes)
    data["pivots"]=sum((rounded(straight(point(data["pivots"],i))[0]) for i in range(len(names))),[])
    # Extend Tripo's single terminal caudal joint through the uncurled last third.
    tail=names.index("Tail_0")
    start=-data["pivots"][tail*3+2]
    parent=tail
    for u in (.40,.80):
        data["names"].append("Caudal extension "+str(len(data["names"])))
        data["parents"].append(parent)
        data["pivots"].extend([0,0,-(start+(length-start)*u)])
        parent=len(data["names"])-1
    row=data["mesh"]
    for i in range(len(row["xyz"])//3):
        travel=max(0,-row["xyz"][i*3+2]-start)/max(.001,length-start)
        if travel<=0:continue
        stage=min(2,travel/.4)
        indices=[tail,parent-1,parent]
        a=int(stage)
        row["joints"][i*4:i*4+4]=[indices[a],indices[min(2,a+1)],0,0]
        row["weights"][i*4:i*4+4]=[1-(stage-a),stage-a,0,0]


def geometry(obj, armature, axes, make_skin):
    mesh = obj.data
    mesh.calc_loop_triangles()
    uv_layer = mesh.uv_layers.active.data
    coordinates, normals, uv, weights, joints, faces = [], [], [], [], [], []
    indices = {}
    bones = list(armature.data.bones)
    bone_indices = {bone.name: i for i, bone in enumerate(bones)}
    normal_matrix = obj.matrix_world.to_3x3().inverted().transposed()
    for face in mesh.loop_triangles:
        # Converting right-handed Blender to left-handed Unity reverses winding.
        for corner in reversed(face.loops):
            loop = mesh.loops[corner]
            v = mesh.vertices[loop.vertex_index]
            n = normal_matrix @ mesh.corner_normals[corner].vector
            texcoord = rounded(uv_layer[corner].uv)
            key = (v.index, *texcoord, *rounded(n))
            if key not in indices:
                indices[key] = len(coordinates) // 3
                coordinates.extend(rounded(axes(obj.matrix_world @ v.co)))
                normals.extend(rounded(axes(n.normalized())))
                uv.extend(texcoord)
                if make_skin:
                    influences = [(g.weight, bone_indices[obj.vertex_groups[g.group].name])
                                  for g in v.groups if obj.vertex_groups[g.group].name in bone_indices and g.weight > 0]
                    influences = sorted(influences, reverse=True)[:4] or [(1, 0)]
                    total = sum(w for w, _ in influences)
                    influences += [(0, 0)] * (4-len(influences))
                    weights.extend(rounded(w / total for w, _ in influences))
                    joints.extend(i for _, i in influences)
            faces.append(indices[key])
    return dict(xyz=coordinates, normals=normals, uv=uv, weights=weights, joints=joints, faces=faces)


def convert(path, destination, species):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(path))
    arm = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
    obj = next(o for o in bpy.context.scene.objects if o.type == 'MESH' and o.find_armature() == arm)
    bones = list(arm.data.bones)
    # The aquatic solver normally places the animal facing Blender +Y. Recover the
    # horizontal heading from its spine so slightly yawed source meshes face forward.
    head = next((b for b in bones if b.name.endswith('Spine_0')), None)
    tail = next((b for b in bones if b.name.endswith('Tail_2')), None)
    forward = Vector((0, 1, 0))
    if head and tail:
        direction = arm.matrix_world.to_3x3() @ (head.head_local - tail.head_local)
        direction.z = 0
        if direction.length > .1:
            forward = direction.normalized()
    up = Vector((0, 0, 1))
    right = forward.cross(up)
    def axes(v):
        x, y, z = v.dot(right), v.dot(up), v.dot(forward)
        # The solver's "Tail" can point toward the anatomical head. These orientations
        # were reviewed against the painted eyes, mouth and tail for this particular cast.
        if species in {"Needlefish", "Lanternfish", "Bristlefish", "Sailray", "Remora", "SilverShoal", "RiftShoal", "DeepShoal"}:
            return (-x, y, -z)
        if species == "Abductor":
            return (x, z, -y)  # the source squid hangs vertically from its mantle
        return (x, y, z)
    folder = destination / species
    folder.mkdir(parents=True, exist_ok=True)
    data = dict(species=species, names=[b.name for b in bones],
                parents=[bones.index(b.parent) if b.parent else -1 for b in bones],
                pivots=sum((rounded(axes(arm.matrix_world @ b.head_local)) for b in bones), []),
                mesh=geometry(obj, arm, axes, True))
    low = obj.copy()
    low.data = obj.data.copy()
    bpy.context.collection.objects.link(low)
    low.modifiers.clear()
    # glTF stores separate vertices across UV charts and hard normals. Collapse
    # on a welded copy; decimating the charts independently leaves loose triangles.
    joined = bmesh.new()
    try:
        joined.from_mesh(low.data)
        bmesh.ops.remove_doubles(joined, verts=list(joined.verts), dist=0.000001)
        joined.to_mesh(low.data)
    finally:
        joined.free()
    lod = low.modifiers.new('Shoal silhouette', 'DECIMATE')
    # Hundreds of these can share one draw in the far swarm.
    lod.ratio = min(1, 176 / max(1, len(low.data.polygons)))
    bpy.context.view_layer.objects.active = low
    bpy.ops.object.modifier_apply(modifier=lod.name)
    data['lod'] = geometry(low, arm, axes, False)
    if species == 'NetEel':
        straighten_eel(data)
    for image in bpy.data.images:
        if not image.packed_file:
            continue
        role = next((r for r in ('Color', 'NormalGL', 'ORM') if image.name.startswith(r)), None)
        if role:
            raw = image.packed_file.data
            (folder / (role + ('.png' if raw[:4] == b'\x89PNG' else '.jpg'))).write_bytes(raw)
    (folder / 'mesh.json').write_text(json.dumps(data, separators=(',', ':')), encoding='utf8')
    print(f'{species}: {len(data["mesh"]["faces"])//3} triangles, {len(bones)} joints, forward {forward[:]}')


if __name__ == '__main__':
    model, folder, species = sys.argv[sys.argv.index('--') + 1:]
    convert(Path(model), Path(folder), species)
