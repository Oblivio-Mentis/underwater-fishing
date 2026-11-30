"""Blender 5: --background --python source.py -- --build, --inspect or --publish.

--build recreates the editable master; --publish reads the SAVED master and publishes
its named meshes and all object transforms as stable native Unity prefabs and mesh assets.
"""
import sys
sys.dont_write_bytecode=True
from pathlib import Path
import re
import bpy
from mathutils import Vector
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))
from forms import Part
import plant,crew,companion,tower,export_unity as unity

DEST=unity.ROOT/"Assets/_Game/Nereid/Redesign/Revision02/Mill"
SOURCE=HERE/"Nereid catch works.blend"
MODELS={"Catch conveyor cassette":plant.lane,"Replaceable belt flight":plant.flight,
        "Two lane separation head":plant.press,"Split pressure spout":plant.inlet,
        "Fraction inspection tray":plant.tray,"Crew dressing tackle":crew.locker,
        "Inspection bench tooling":crew.service,"Emergency air cradle":crew.bottles,
        "Raised separation portal":tower.head,"Open gravity distributor":tower.distributor,
        "Personal dressing canopy":crew.crew_hood,"Quilted berth alcove":companion.headboard,
        "Deck supply vendor trim":crew.vendor,"Companion watch berth":companion.bedding}
PAINT={"blue":("Petrol marine enamel",(.12,.30,.34)),"iron":("Atlantic blue pressure steel",(.23,.34,.39)),
       "frame":("Graphite forged frames",(.085,.13,.155)),"rubber":("Reinforced hose rubber",(.068,.078,.085)),
       "ochre":("Faded safety ochre",(.82,.48,.135)),"alloy":("Machined titanium",(.47,.56,.58)),
       "ivory":("Ivory ceramic panels",(.68,.70,.62)),"cyan":("Process key cyan",(.12,.68,.76)),
       "warm":("Amber work light",(1,.63,.27)),"rust":("Rooted graft tissue",(.40,.13,.085)),
       "cloth":("Salt linen",(.62,.52,.37)),"canvas":("Berth canvas",(.37,.205,.12))}
def materials():
    paint={}
    for key,(name,swatch) in PAINT.items():
        mat=bpy.data.materials.new(name)
        mat.diffuse_color=(*swatch,1);mat["nereid_swatch"]=key;paint[key]=mat
    return paint

def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    first=bpy.context.scene
    paint=materials()
    for i,(name,builder) in enumerate(MODELS.items()):
        scene=first if i==0 else bpy.data.scenes.new(name);scene.name=name
        groups={}
        for p in builder():
            collection=groups.get(p.group)
            if not collection:
                collection=bpy.data.collections.new(p.group);scene.collection.children.link(collection);groups[p.group]=collection
            center=p.pivot or unity.bounds([v for _,tri in p.faces for v in tri])[0]
            at=Vector((center[0],-center[2],center[1]));coords=[];indices=[];table={};swatches=[]
            for key,tri in p.faces:
                row=[]
                for x,y,z in tri:
                    v=(x,-z,y)
                    if v not in table:table[v]=len(coords);coords.append(Vector(v)-at)
                    row.append(table[v])
                indices.append(row)
                if key not in swatches:swatches.append(key)
            mesh=bpy.data.meshes.new(p.name);mesh.from_pydata(coords,[],indices)
            for key in swatches:mesh.materials.append(paint[key])
            for face,(key,_) in zip(mesh.polygons,p.faces):face.material_index=swatches.index(key)
            mesh.update();obj=bpy.data.objects.new(p.name,mesh);collection.objects.link(obj);obj.location=at
            obj["unity_name"]=p.name;obj["unity_group"]=p.group;obj["functional_origin"]=p.pivot is not None
        scene.world=bpy.data.worlds.new(name+" environment")
    bpy.context.window.scene=first
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type=="VIEW_3D":
                area.spaces.active.shading.color_type="MATERIAL"
                area.spaces.active.overlay.show_floor=False
                area.spaces.active.region_3d.view_distance=4.1
                area.spaces.active.region_3d.view_location=(0,1.22,-.035)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE),compress=True)

def unwrap(p):
    return (p.x,p.z,-p.y)

def sync(publish):
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE))
    if publish:
        unity.directory(DEST);unity.directory(DEST/"Materials")
        allm={m.stem:m for m in (unity.ROOT/"Assets/_Game/Nereid").rglob("*.mat")}
        for key,(name,color) in PAINT.items():
            if key in ("cloth","canvas"):
                template=allm["Matte graphite deck"];mat=DEST/"Materials"/(name+".mat")
                txt=template.read_text().replace("m_Name: Matte graphite deck","m_Name: "+name)
                txt=re.sub(r"_BaseColor: .*",f"_BaseColor: {{r: {color[0]}, g: {color[1]}, b: {color[2]}, a: 1}}",txt)
                txt=txt.replace("_Metallic: 0.19","_Metallic: 0").replace("_Smoothness: 0.28","_Smoothness: 0.13")
                unity.write(mat,txt)
                unity.write(Path(str(mat)+".meta"),re.sub(r"(?m)^guid: \w+","guid: "+unity.guid(mat),Path(str(template)+".meta").read_text()))
            else:mat=allm[name]
            unity.PAL[key]=re.search(r"guid: (\w+)",Path(str(mat)+".meta").read_text())[1]
    for name in MODELS:
        scene=bpy.data.scenes[name];bpy.context.window.scene=scene;dg=bpy.context.evaluated_depsgraph_get();parts=[]
        for orig in scene.objects:
            if orig.type!="MESH":continue
            obj=orig.evaluated_get(dg);m=obj.to_mesh()
            try:
                p=Part(orig.get("unity_name",orig.name),orig.get("unity_group",orig.users_collection[0].name),
                       pivot=unwrap(obj.matrix_world.translation))
                m.calc_loop_triangles()
                for tri in m.loop_triangles:
                    key=m.materials[tri.material_index]["nereid_swatch"]
                    p.faces.append((key,[unwrap(obj.matrix_world@m.vertices[j].co) for j in tri.vertices]))
                assert p.faces,name+": empty "+p.name
                parts.append(p)
            finally:obj.to_mesh_clear()
        print("CHECKED",name,len(parts),"independent components",sum(len(p.faces) for p in parts),"triangles")
        if publish:unity.prefab(DEST/(name+".prefab"),parts)
    if publish:
        for cs in DEST.rglob("*.cs"):
            unity.directory(cs.parent)
            if not Path(str(cs)+".meta").exists():unity.meta(cs,"script")
if __name__=="__main__":
    if "--build" in sys.argv:build()
    if "--publish" in sys.argv or "--inspect" in sys.argv:sync("--publish" in sys.argv)
