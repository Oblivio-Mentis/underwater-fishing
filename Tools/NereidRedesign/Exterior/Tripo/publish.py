"""Publish six existing near meshes and one editor-only, six-section distance proxy."""
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from hull_forms import Part, sub
from hull_art import exposed_mantle
from export_unity import geometry, DEST

def export_far(parts):
    mesh=Part("Mantle distance proxies","Editor")
    palette=[]
    for part in parts:
        key=part.name
        palette.append(key)
        for _,tri in part.faces:
            mesh.faces.append((key,tuple(sub(point,part.pivot) for point in tri)))
    geometry(mesh, DEST/"Editor/Mantle distance proxies.asset", (0,0,0), palette)

if __name__=="__main__":
    for level in ["close","far"]:
        parts=[]
        exposed_mantle(parts,level)
        if level=="far":
            export_far(parts)
        else:
            for part in parts:
                geometry(part,DEST/"Nereid pressure works Meshes"/(part.name+".asset"),part.pivot,["tissue"])

