"""Offline QA in Blender, using the authored meshes and the retained pressure envelope."""
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from hull_art import production
from industrial_refit import revision_parts
from blender_source import to_blender

def check_clearance():
    solid={p.name for p in production()+revision_parts() if p.solid}
    scene=bpy.context.scene;vertices=[];polys=[]
    for obj in scene.objects:
        if obj.get("unity_mesh") not in solid:continue
        mesh=obj.data;offset=len(vertices);vertices.extend(obj.matrix_world@v.co for v in mesh.vertices)
        polys.extend([tuple(i+offset for i in p.vertices) for p in mesh.polygons])
    tree=BVHTree.FromPolygons(vertices,polys)
    paths={}
    def add(key,a,b):paths.setdefault(key,[]).append((a,b))
    def seq(a,b,n):return [a+(b-a)*i/(n-1) for i in range(n)]
    for z in seq(-15.65,-12.35,13):
        for y in seq(-.12,2.25,9):add("starboard docking hatch",(5.95,y,z),(11,y,z))
    for s in [-1,1]:
        for z in seq(-7.6,4.1,32)+seq(4.97,7.78,11):
            for y in seq(1.10,3.31,9):add("saloon sight lines",(s*5.97,y,z),(s*11,y,z))
        for z in seq(-30.22,-25,14):
            for y in seq(5.59,6.86,6):add("bridge sight lines",(s*4.6,y,z),(s*11,y,z))
        for x in seq(-.70,.70,6):
            for y in seq(-.70,.70,6):add("annular impeller",(s*8.45+x,y,-41.30),(s*8.45+x,y,-38.37))
    for z in seq(-6.56,2.55,22):
        for x in seq(-5.65,5.65,17):add("stock well and shield",(x,-6.0,z),(x,-.32,z))
    for x in seq(-1.32,1.32,9):
        for y in seq(.41,2.62,8):add("Kraken feed corridor",(x,y,7.59),(x,y,13.91))
    for x in seq(-1.42,1.42,12):
        for z in seq(-4.39,-1.61,12):add("recovery cage shaft",(x,4.67,z),(x,10,z))
    for sign in [-1,1]:
        for z in [-4.73,-2,.73]:
            for dz in [-.22,0,.22]:
                for dy in [-.11,0,.11]:add("shield lens aperture",(sign*7.11,-.24+dy,z+dz),(sign*9,-.24+dy,z+dz))
    for name,paths_for_part in paths.items():
        hits=[]
        for a,b in paths_for_part:
            start=Vector(to_blender(a));delta=Vector(to_blender(b))-start
            point,_,_,_=tree.ray_cast(start,delta.normalized(),delta.length)
            if point is not None:hits.append((a,b,tuple(point)))
        if hits:raise AssertionError(f"{name}: {len(hits)}/{len(paths_for_part)} blocked, first {hits[0]}")
        print(f"{name}: {len(paths_for_part)} clear segments")

def render_views(dest):
    dest.mkdir(parents=True,exist_ok=True)
    scene=bpy.context.scene
    # The Blender source offers a reproducible studio-light inspection independent of Unity engine lighting.
    scene.render.engine='BLENDER_WORKBENCH'
    sh=scene.display.shading;sh.light='STUDIO';sh.color_type='MATERIAL';sh.show_shadows=True
    sh.show_cavity=True;sh.cavity_type='WORLD';sh.cavity_ridge_factor=1.3;sh.cavity_valley_factor=1.3
    sh.background_type='WORLD';scene.world=scene.world or bpy.data.worlds.new('Drydock')
    scene.world.color=(.029,.052,.067);scene.view_settings.view_transform='Standard'
    scene.render.image_settings.file_format='PNG';scene.render.resolution_x=1024;scene.render.resolution_y=550;scene.render.resolution_percentage=100
    data=bpy.data.cameras.new("Drydock lens");data.type='ORTHO';cam=bpy.data.objects.new("Review camera",data);scene.collection.objects.link(cam);scene.camera=cam
    for title,look,scale in [('stern',(1,.50,-1.10),54),('bow',(-.82,.42,.99),51),('starboard',(1,.055,-.065),58),
                             ('keel',(-.35,-1,-.51),58),('deck',(.12,1,-.10),61)]:
        target=Vector(to_blender((0,2,-13.0)));direction=Vector(to_blender(look)).normalized()
        cam.location=target+direction*90;cam.rotation_euler=(-direction).to_track_quat('-Z','Y').to_euler()
        if title=='deck':cam.rotation_euler.rotate_axis('Z',1.57)
        rotation=cam.rotation_euler.to_quaternion();right=rotation@Vector((1,0,0));up=rotation@Vector((0,1,0))
        projected=[obj.matrix_world@v.co-target for obj in scene.objects if obj.type=='MESH' for v in obj.data.vertices]
        xs=[v.dot(right) for v in projected];ys=[v.dot(up) for v in projected]
        cam.location+=right*((min(xs)+max(xs))*.5)+up*((min(ys)+max(ys))*.5)
        data.ortho_scale=1.10*max(max(xs)-min(xs),(max(ys)-min(ys))*scene.render.resolution_x/scene.render.resolution_y)
        scene.render.filepath=str(dest/(title+'.png'));bpy.ops.render.render(write_still=True)

if __name__=="__main__":
    check_clearance()
    if "--render" in sys.argv:render_views(Path(sys.argv[sys.argv.index("--render")+1]))
