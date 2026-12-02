"""Construct the editable source file, or publish changes from the active .blend's meshes."""
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bpy
import bmesh
import re
import struct
from mathutils import Vector,Quaternion
from hull_forms import *
from hull_art import production, exposed_mantle
from industrial_refit import revision_parts
from Bow03 import pressure_fittings
from export_unity import ROOT, DEST, LEGACY, PREF, geometry, bounds, material_path

HERE=Path(__file__).resolve().parent
def to_blender(v):return (v[0],-v[2],v[1])
def to_unity(v):return (v.x,v.z,-v.y)

def material(name,color):
    mat=bpy.data.materials.new(name);mat.diffuse_color=(*color,1);mat.use_nodes=True
    bs=mat.node_tree.nodes.get("Principled BSDF");bs.inputs["Base Color"].default_value=(*color,1)
    bs.inputs["Metallic"].default_value=.34;bs.inputs["Roughness"].default_value=.49
    return mat

def populate_mesh(part,collection,materials,publish=False):
    mesh=bpy.data.meshes.new(part.name);obj=bpy.data.objects.new(part.name,mesh);collection.objects.link(obj)
    pivot,_=bounds([v for _,tri in part.faces for v in tri])
    pivot=part.pivot or pivot
    obj.location=to_blender(pivot)
    faces=[];points=[];indices={};swatches=[];face_colors=[]
    for swatch,tri in part.faces:
        face=[]
        if swatch not in swatches:
            swatches.append(swatch);mesh.materials.append(materials[swatch])
        for v in tri:
            key=tuple(round(c,7) for c in v)
            if key not in indices:indices[key]=len(points);points.append(to_blender(sub(v,pivot)))
            face.append(indices[key])
        faces.append(face);face_colors.append(swatches.index(swatch))
    mesh.from_pydata(points,[],faces);mesh.polygons.foreach_set("material_index",face_colors)
    mesh.validate();mesh.update()
    if publish:
        bm=bmesh.new();bm.from_mesh(mesh)
        bmesh.ops.dissolve_limit(bm,angle_limit=.00015,use_dissolve_boundaries=False,verts=list(bm.verts),edges=list(bm.edges),delimit={'MATERIAL'})
        bm.to_mesh(mesh);bm.free()
        obj["unity_mesh"]=part.name;obj["unity_pivot"]=pivot;obj["unity_submeshes"]="|".join(swatches)
    return obj

def context_parts():
    folders={re.search(r"guid: (\w+)",p.read_text())[1]:p.with_suffix("") for p in (LEGACY/"Meshes").glob("*.asset.meta")}
    mats={re.search(r"guid: (\w+)",p.read_text())[1]:p.with_suffix("").stem for p in (LEGACY/"Materials").glob("*.mat.meta")}
    objects={int(i):(int(t),block) for t,i,block in re.findall(r"(?ms)^--- !u!(\d+) &(\d+)\n(.*?)(?=^--- !u!|\Z)",PREF)}
    for typ,b in objects.values():
        if typ!=1:continue
        name=re.search(r"m_Name: (.+)",b)[1]
        if "designation" in name or name=="Folded command sensor blade":continue
        comps={objects[int(v)][0]:objects[int(v)][1] for v in re.findall(r"  - component: {fileID: (\d+)}",b)}
        if 33 not in comps or 23 not in comps:continue
        key=re.search(r"guid: (\w+)",comps[33])[1]
        if key not in folders:continue   # live searchlight volume belongs to the defense system
        mesh=folders[key].read_text()
        material_guids=re.findall(r"guid: (\w+)",comps[23].split("m_Materials:")[1].split("m_StaticBatchInfo:")[0])
        vertices=bytes.fromhex(re.search(r"_typelessdata: (\w+)",mesh)[1])
        count=int(re.search(r"m_VertexCount: (\d+)",mesh)[1]);stride=len(vertices)//count
        def values(field):return tuple(float(k) for k in re.findall(r"[xyzw]: ([^,}]+)",re.search(field+r": (.+)",comps[4])[1]))
        pos=Vector(values("m_LocalPosition"));scale=Vector(values("m_LocalScale"));x,y,z,w=values("m_LocalRotation");rot=Quaternion((w,x,y,z))
        pts=[tuple(pos+rot@(Vector(struct.unpack_from("<3f",vertices,n*stride))*scale)) for n in range(count)]
        ix=bytes.fromhex(re.search(r"m_IndexBuffer: (\w+)",mesh)[1])
        part=Part(name,"Existing pressure envelope")
        for m,(offset,n) in enumerate(re.findall(r"firstByte: (\d+)\s+indexCount: (\d+)",mesh)):
            for (a,b,c) in struct.iter_unpack("<HHH",ix[int(offset):int(offset)+int(n)*2]):
                part.faces.append((mats[material_guids[m]],(pts[a],pts[b],pts[c])))
        yield part

def folder(scene,name):
    c=bpy.data.collections.new(name);scene.collection.children.link(c);return c

def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    main=bpy.context.scene;main.name="NEREID вЂ” twin-keel pressure works"
    coatings={}
    tendon=DEST/"Saddle tendon.mat"
    for path in [*(LEGACY/"Materials").glob("*.mat"),tendon]:
        values=re.search(r"_BaseColor: {r: ([^,]+), g: ([^,]+), b: ([^,]+)",path.read_text())
        coatings[path.stem]=material(path.stem,[float(s) for s in values.groups()])
    shader=coatings[tendon.stem].node_tree.nodes.get("Principled BSDF")
    shader.inputs["Metallic"].default_value=0
    shader.inputs["Roughness"].default_value=.79
    swatches={key:coatings[tendon.stem if key=="tissue" else name] for key,(name,_) in MATERIALS.items()}
    for key,m in swatches.items():m["nereid_swatch"]=key
    groups={}
    for p in production():
        if p.group not in groups:groups[p.group]=folder(main,p.group)
        populate_mesh(p,groups[p.group],swatches,True)
    for p in revision_parts():
        if p.group not in groups:groups[p.group]=folder(main,p.group)
        obj=populate_mesh(p,groups[p.group],swatches,True)
        obj["unity_mesh_folder"]="Industrial exterior refit Meshes"
    lab=bpy.data.scenes.new("Bow load paths and bulkhead packing")
    for label,kit in [("Mantle reaction forks",pressure_fittings.saddle()),("Bulkhead packing gland",pressure_fittings.gland())]:
        parts_collection=folder(lab,label)
        for part in kit:
            obj=populate_mesh(part,parts_collection,swatches,True)
            obj["unity_mesh_folder"]=label+" Meshes"
    proxies=bpy.data.scenes.new("Mantle - distance proxies")
    group=folder(proxies,"Sculpture reductions")
    parts=[]
    exposed_mantle(parts, "far")
    for part in parts:
        obj=populate_mesh(part,group,swatches)
        obj["mantle_proxy"]=part.name
        obj["unity_pivot"]=part.pivot
    context=folder(main,"Reference вЂ” existing envelope and drives")
    for p in context_parts():populate_mesh(p,context,coatings).hide_select=True
    for idx,title in enumerate(["Twin-keel trawler","Portal station","Low towboat"]):
        sc=bpy.data.scenes.new("Study вЂ” "+title);g=folder(sc,title)
        for p in mockup(idx):populate_mesh(p,g,swatches)
    from Tripo.bow_pleats import add_to_source
    add_to_source()
    main.unit_settings.system='METRIC'
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type=='VIEW_3D':
                space=area.spaces.active;space.overlay.show_overlays=False
                space.region_3d.view_distance=61;space.region_3d.view_location=(0,13,2)
                space.region_3d.view_rotation=Vector((-.92,-.77,-.42)).to_track_quat('-Z','Y')
                space.shading.color_type='MATERIAL';space.shading.show_shadows=True;space.shading.show_cavity=True;space.shading.cavity_type='WORLD'
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/"Nereid-exterior.blend"),compress=True)

def publish(check_only=False):
    if not bpy.data.filepath:raise RuntimeError("Open the edited source .blend first.")
    pending=[]
    for obj in bpy.context.scene.objects:
        if "unity_mesh" not in obj:continue
        title=obj["unity_mesh"]
        directory=obj.get("unity_mesh_folder","Nereid pressure works Meshes")
        if directory in ("Nereid pressure works Meshes","Industrial exterior refit Meshes"):
            base=DEST/directory
        elif directory in ("Bulkhead packing gland Meshes","Mantle reaction forks Meshes"):
            base=pressure_fittings.TARGET/directory
        else:raise ValueError(directory)
        asset=base/(title+".asset")
        if asset.parent!=base or not asset.is_file():raise ValueError(title)
        part=Part(title,"Source edits");deps=bpy.context.evaluated_depsgraph_get();evaluated=obj.evaluated_get(deps)
        mesh=evaluated.to_mesh()
        try:
            mesh.calc_loop_triangles()
            for tri in mesh.loop_triangles:
                slot=mesh.materials[tri.material_index]["nereid_swatch"]
                part.faces.append((slot,tuple(to_unity(evaluated.matrix_world@mesh.vertices[j].co) for j in tri.vertices)))
        finally:evaluated.to_mesh_clear()
        order=obj["unity_submeshes"].split("|")
        if {m for m,_ in part.faces}!=set(order):raise ValueError("Edited submesh palette changed in "+title+"; assign material overrides in Unity.")
        pending.append((part,asset,tuple(obj["unity_pivot"]),order))
    if not pending:raise ValueError("Select the main source scene with editable exterior meshes.")
    if check_only:
        import export_unity
        files={}
        export_unity.write=lambda path,data:files.update({path:data})
        for part,asset,pivot,order in pending:
            geometry(part,asset,pivot,order)
            data=files[asset]
            counts=[int(n) for n in re.findall(r"indexCount: (\d+)",data)]
            if sum(counts)!=len(part.faces)*3 or len(counts)!=len(order):raise AssertionError(part.name)
        print(f"Verified mesh encoding and material slots for {len(pending)} edited objects.")
        return
    for part,asset,pivot,order in pending:geometry(part,asset,pivot,order)
    print(f"Published {len(pending)} meshes; transforms, prefab overrides and material slots preserved.")

def publish_proxies():
    from Tripo.publish import export_far
    parents=[scene for scene in bpy.data.scenes if any("mantle_proxy" in obj for obj in scene.objects)]
    if len(parents)!=1:raise ValueError("Expected exactly one distance proxy scene.")
    previous=bpy.context.window.scene
    try:
        bpy.context.window.scene=parents[0]
        parts=[]
        for obj in sorted(parents[0].objects,key=lambda item:item.get("mantle_proxy","")):
            if "mantle_proxy" not in obj:continue
            part=Part(obj["mantle_proxy"], "Distance");part.pivot=tuple(obj["unity_pivot"])
            evaluated=obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
            mesh=evaluated.to_mesh()
            try:
                mesh.calc_loop_triangles()
                for tri in mesh.loop_triangles:
                    part.faces.append(("tissue",tuple(to_unity(evaluated.matrix_world@mesh.vertices[i].co) for i in tri.vertices)))
            finally:evaluated.to_mesh_clear()
            parts.append(part)
        if [p.name for p in parts]!=[f"Outer mantle lobe {i}" for i in range(1,7)]:
            raise ValueError("Keep the six numbered mantle proxy slots in the source.")
        export_far(parts)
        print("Published 6 mantle distance proxies.")
    finally:bpy.context.window.scene=previous

if __name__=="__main__":
    if "--publish-bow-skin" in sys.argv:
        from Bow03.octopus import publish as publish_octopus
        publish_octopus()
    elif "--publish-mantle-proxies" in sys.argv:publish_proxies()
    elif "--check-publish" in sys.argv:publish(True)
    elif "--publish-edits" in sys.argv:publish()
    else:build()
