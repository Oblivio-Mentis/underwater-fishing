"""Reduce the decoded sculpture in Blender while preserving the grooves on both flanks."""
import sys
from pathlib import Path
import bpy
import bmesh
from collections import Counter
import json

HERE = Path(__file__).resolve().parent

def reduce(source, target):
    vertices = []
    faces = []
    for line in source.read_text(encoding="utf-8-sig").splitlines():
        words = line.split()
        if words and words[0] == "v":
            vertices.append(tuple(map(float, words[1:4])))
        if words and words[0] == "f":
            faces.append(tuple(int(k)-1 for k in words[1:4]))
    mesh = bpy.data.meshes.new("Graft source")
    mesh.from_pydata(vertices, [], faces)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=0.00001)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("Relief master", mesh)
    bpy.context.collection.objects.link(obj)
    modifier = obj.modifiers.new("Silhouette and furrows", 'DECIMATE')
    modifier.ratio = target / len(mesh.polygons)
    modifier.use_collapse_triangulate = True
    evaluated = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    reduced = evaluated.to_mesh()
    reduced.calc_loop_triangles()
    points = [[round(c, 6) for c in vertex.co] for vertex in reduced.vertices]
    triangles = [list(tri.vertices) for tri in reduced.loop_triangles]
    uses = Counter(tuple(sorted((t[i], t[(i+1)%3]))) for t in triangles for i in range(3))
    print(f"GLB {len(vertices)} vertices, {len(faces)} triangles -> {len(points)}, {len(triangles)}; edge incidence {Counter(uses.values())}")
    evaluated.to_mesh_clear()
    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.meshes.remove(mesh)
    return {"vertices": points, "triangles": triangles}

if __name__ == "__main__":
    source = Path(sys.argv[sys.argv.index("--")+1])
    levels = {name: reduce(source, target) for name, target in [("close", 820), ("far", 164)]}
    # Only the editor uses the small reduced source. No file loading or procedural remesh in play.
    (HERE/"Mantle-levels.json").write_text(json.dumps(levels,separators=(",",":")) + "\n", encoding="utf-8")

