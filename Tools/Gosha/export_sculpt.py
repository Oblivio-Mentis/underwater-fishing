"""Blender: open Gosha.blend, edit the meshes/vertex paint, then run this file.
Each mesh is in its existing Unity joint space. Keep the rig number and origin. Or reposition the matching joint on the Unity prefab."""
import re
import struct
from pathlib import Path

import bpy

ROOT = Path(bpy.data.filepath).resolve().parents[2]
DEST = ROOT / "Assets/_Game/Data/ExpeditionModels"


def unity(v):
    return v.x, v.z, -v.y


def bounds(values):
    def field(triple):
        return "{" + ", ".join(f"{axis}: {value:.8g}" for axis, value in zip("xyz", triple)) + "}"
    low = [min(v[i] for v in values) for i in range(3)]
    high = [max(v[i] for v in values) for i in range(3)]
    return field([(a+b)/2 for a,b in zip(low,high)]), field([(b-a)/2 for a,b in zip(low,high)])


def export(obj, mesh_template):
    filename = obj["unity_mesh"]
    mesh = obj.data
    if obj.scale[:] != (1, 1, 1) or max(abs(angle) for angle in obj.rotation_euler) > .00001:
        raise ValueError(f"{obj.name}: apply rotation and scale before export.")
    positions = [unity(vertex.co) for vertex in mesh.vertices]
    paint = mesh.color_attributes["Pigment"].data
    mesh.calc_loop_triangles()
    indices = [i for triangle in mesh.loop_triangles for i in triangle.vertices]
    vertices = b"".join(struct.pack("<10f", *position, *unity(vertex.normal), *paint[i].color)
                        for i, (vertex, position) in enumerate(zip(mesh.vertices, positions)))
    center, extent = bounds(positions)
    path = DEST / (filename+".asset")
    data = path.read_text(encoding="utf-8") if path.exists() else mesh_template
    fields = {"m_Name": filename, "vertexCount": len(positions), "indexCount": len(indices),
              "m_VertexCount": len(positions), "m_Center": center, "m_Extent": extent,
              "m_IndexBuffer": struct.pack(f"<{len(indices)}H", *indices).hex(),
              "_typelessdata": vertices.hex(), "m_DataSize": len(vertices)}
    for name,value in fields.items():
        data = re.sub(rf"(?m)^( +{name}: ).*$", lambda m: m[1]+str(value), data)
    path.write_text(data, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    template = (DEST / "Gosha rig 01 Shieldback.asset").read_text(encoding="utf-8")
    sources = [obj for obj in bpy.context.scene.objects if "unity_mesh" in obj]
    for obj in sources:
        export(obj, template)
    print(f"Exported {len(sources)} Gosha parts into {DEST}")
