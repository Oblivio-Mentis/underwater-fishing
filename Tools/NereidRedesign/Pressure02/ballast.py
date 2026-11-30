"""Blender authoring source. Run with --build for the first master or open the saved .blend and export with --publish."""
import bpy, math, sys
from pathlib import Path
from mathutils import Vector
SOURCE=Path(__file__).resolve().parent
TARGET=SOURCE.parents[2]/'Assets/_Game/Nereid/Redesign/Revision02/Pressure'
TAU=math.tau

def make_mesh(name,vertices,faces,stock):
    mesh=bpy.data.meshes.new(name);mesh.from_pydata(vertices,[],faces);mesh.update()
    obj=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(obj)
    mesh.materials.append(bpy.data.materials[stock]);return obj

def cast(name,profile,n,stock):
    # A closed, hollow section revolved around the bore. Inner radii form a real passage.
    points=[(radius*math.cos(TAU*i/n),radius*math.sin(TAU*i/n),z) for radius,z in profile for i in range(n)]
    faces=[(k*n+i,k*n+(i+1)%n,((k+1)%len(profile))*n+(i+1)%n,((k+1)%len(profile))*n+i) for k in range(len(profile)) for i in range(n)]
    return make_mesh(name,points,faces,stock)

def plate(name,xy,bottom,top,stock):
    n=len(xy);pts=[(x,y,z) for z in (bottom,top) for x,y in xy]
    faces=[tuple(reversed(range(n))),tuple(range(n,2*n))]+[(i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n)]
    return make_mesh(name,pts,faces,stock)

def outline(w,h,ch):
    return [(-w+ch,-h),(w-ch,-h),(w,-h+ch),(w,h-ch),(w-ch,h),(-w+ch,h),(-w,h-ch),(-w,-h+ch)]

def rotated_part(name,xy,bottom,top,angle,stock):
    obj=plate(name,xy,bottom,top,stock);obj.rotation_euler.z=angle;return obj

def finish(obj,width):
    bevel=obj.modifiers.new('Rolled edges','BEVEL');bevel.width=width;bevel.segments=1
    normal=obj.modifiers.new('Flat cast faces','WEIGHTED_NORMAL');normal.keep_sharp=True

def collar(intake):
    large=.40 if intake else .31
    cast('Bolt circle backing',[(large,-.31),(large,-.284),(large-.021,-.263),(.146,-.263),(.146,-.32),(large-.02,-.32)],16,'Blue enamel')
    cast('Cast iron volute' if intake else 'Tapered wet manifold',[(large*.85,-.28),(large*.82,-.206),(.224,-.147),(.196,-.09),(.185,-.01),(.166,0),(.126,0),(.124,-.24),(.15,-.28)],14,'Graphite casting')
    cast('Stepped bronze gland',[(.196,-.074),(.205,-.06),(.205,-.027),(.19,-.012),(.14,-.012),(.14,-.066)],16,'Bronze')
    cast('Pressure seal',[(.19,-.014),(.19,.007),(.181,.013),(.126,.013),(.126,-.014)],20,'Seal')
    cast('Machined mouth',[(.183,.01),(.194,.021),(.194,.043),(.182,.05),(.132,.05),(.122,.04),(.122,-.009)],20,'Machined edge')
    for i in range(6):
        a=TAU*(i+.5)/6;rad=large*.87
        xy=[(rad+.024*math.cos(TAU*j/6),.024*math.sin(TAU*j/6)) for j in range(6)]
        rotated_part('Captive head %02d'%i,xy,-.265,-.24,a,'Machined edge')
    for i in range(3):
        a=i*TAU/3
        tongue=[(.178,-.027),(.267,-.041),(.284,-.031),(.284,.031),(.267,.041),(.178,.027)]
        lug=rotated_part('Gland locking ear %02d'%i,tongue,-.19,-.046,a,'Blue enamel')
        finish(lug,.009)
    if intake:
        for i in (-2,-1,0,1,2):
            x=i*.041;length=math.sqrt(.123**2-x*x)
            bar=plate('Debris screen %02d'%(i+2),[(x-.006,-length),(x+.009,-length),(x+.009,length),(x-.006,length)],-.005,.025,'Machined edge')
    else:
        for i in range(4):
            rotated_part('Internal guide vane %02d'%i,[(.06,-.003),(.126,-.008),(.126,.008),(.06,.003)],-.107,-.039,i*TAU/4,'Bronze')

def publish():
    for assembly in ('Fill diffuser','Drain strainer'):
        collection=bpy.data.collections[assembly]
        bpy.ops.object.select_all(action='DESELECT')
        for obj in collection.objects:obj.select_set(True)
        bpy.ops.export_scene.fbx(filepath=str(TARGET/(assembly+'.fbx')),use_selection=True,object_types={'MESH'},add_leaf_bones=False,bake_anim=False,use_mesh_modifiers=True,axis_forward='-Z',axis_up='Y',mesh_smooth_type='FACE')

if '--build' in sys.argv:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for name,color in {'Blue enamel':(.085,.21,.24),'Graphite casting':(.10,.15,.16),'Machined edge':(.45,.53,.51),'Bronze':(.60,.34,.10),'Seal':(.042,.049,.046)}.items():
        mat=bpy.data.materials.new(name);mat.diffuse_color=(*color,1)
    for label,intake in [('Fill diffuser',False),('Drain strainer',True)]:
        coll=bpy.data.collections.new(label);bpy.context.scene.collection.children.link(coll)
        previous=set(bpy.context.scene.objects);collar(intake)
        for obj in set(bpy.context.scene.objects)-previous:
            for owner in list(obj.users_collection):owner.objects.unlink(obj)
            coll.objects.link(obj)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'Ballast castings.blend'))
if '--build' in sys.argv or '--publish' in sys.argv:publish()
