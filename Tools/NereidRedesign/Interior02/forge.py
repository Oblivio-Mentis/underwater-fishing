"""Editable, metre-scale cast and folded industrial components. Blender Z up, -Y front."""
import math
import bpy
import bmesh
from mathutils import Vector

SURFACES = {
    'BilgeSteel': ('26363c', .72, .37), 'EnamelAtlantic': ('45606b', .32, .39),
    'CastEdge': ('80908f', .68, .32), 'LampBone': ('c3c1a4', .21, .45),
    'BootRubber': ('373633', .04, .63), 'HandleOchre': ('bb8841', .43, .39),
    'GaugeGlaze': ('214855', .28, .17), 'SignalAmber': ('ffd18b', .05, .34),
    'SignalIce': ('addeeb', .04, .30), 'IndicatorVermilion': ('ad5546', .21, .50),
    'MarkingIvory': ('d8d3b7', .18, .47), 'ShadowBore': ('19262c', .30, .52)
}

def init_palette():
    for name, (hexcode, metal, roughness) in SURFACES.items():
        rgb = [int(hexcode[i:i+2], 16) / 255 for i in (0, 2, 4)]
        rgba = tuple(((v + .055) / 1.055) ** 2.4 if v > .04045 else v / 12.92 for v in rgb) + (1,)
        mat = bpy.data.materials.new(name)
        mat.diffuse_color = rgba
        mat.use_nodes = True
        shader = mat.node_tree.nodes.get('Principled BSDF')
        shader.inputs['Base Color'].default_value = rgba
        shader.inputs['Metallic'].default_value = metal
        shader.inputs['Roughness'].default_value = roughness
        if name in ('SignalIce', 'SignalAmber'):
            shader.inputs['Emission Color'].default_value = rgba
            shader.inputs['Emission Strength'].default_value = .92
        mat.metallic, mat.roughness = metal, roughness

def clipped(w, h, c):
    x, y = w / 2, h / 2
    c = min(x * .9, y * .9, c)
    return [(-x+c,-y),(x-c,-y),(x,-y+c),(x,y-c),(x-c,y),(-x+c,y),(-x,y-c),(-x,-y+c)]

def section(c, a, b, loop):
    return [Vector(c) + Vector(a)*x + Vector(b)*y for x,y in loop]

X,Y,Z = (1,0,0),(0,1,0),(0,0,1)

class Part:
    def __init__(self, owner, name, edge=.006):
        self.owner, self.name, self.edge = owner, name, edge
        self.v, self.faces, self.materials, self.indices = [], [], [], []

    def ring(self, points):
        result = list(range(len(self.v), len(self.v)+len(points)))
        self.v.extend([tuple(v) for v in points])
        return result

    def face(self, vertices, mat):
        if mat not in self.materials:
            self.materials.append(mat)
        self.faces.append(tuple(vertices))
        self.indices.append(self.materials.index(mat))

    def rows(self, rings, mat, cap=True, closed=False, bands=None):
        rows = [self.ring(ring) for ring in rings]
        for i in range(len(rows) if closed else len(rows)-1):
            a, b = rows[i], rows[(i+1)%len(rows)]
            for j in range(len(a)):
                k = (j+1)%len(a)
                self.face((a[j],a[k],b[k],b[j]), bands[i] if bands else mat)
        if cap and not closed:
            self.face(rows[0][::-1],mat)
            self.face(rows[-1],mat)

    def extrude(self, mat, c, a, b, outline, depth):
        normal = Vector(a).cross(Vector(b)).normalized()*(depth/2)
        self.rows([section(Vector(c)-normal,a,b,outline), section(Vector(c)+normal,a,b,outline)],mat)

    def plate(self, mat, c, w, h, depth, axes=(X,Z), chamfer=.04):
        self.extrude(mat,c,*axes,clipped(w,h,chamfer),depth)

    def frame(self, mat, c, w, h, iw, ih, depth, axes=(X,Z), chamfer=.075):
        a,b=axes
        n=Vector(a).cross(Vector(b)).normalized()*(depth/2)
        out,inn=clipped(w,h,chamfer),clipped(iw,ih,chamfer*.75)
        self.rows([section(Vector(c)-n,a,b,out),section(Vector(c)+n,a,b,out),
                   section(Vector(c)+n,a,b,inn),section(Vector(c)-n,a,b,inn)],mat,False,True)

    def turn(self, mat, start, end, profile, sides=12, bore=0):
        start,end=Vector(start),Vector(end)
        axis=end-start
        d=axis.normalized()
        a=d.cross(Vector((0,0,1)) if abs(d.z)<.95 else Vector((0,1,0))).normalized()
        b=d.cross(a)
        contours=[(t,r) for t,r in profile]
        if bore:
            contours.extend([(contours[-1][0],bore),(contours[0][0],bore)])
        rings=[section(start+axis*t,a,b,[(r*math.cos(j*math.tau/sides),r*math.sin(j*math.tau/sides)) for j in range(sides)]) for t,r in contours]
        self.rows(rings,mat,not bore,bool(bore))

    def pin(self,mat,p,q,r,sides=10):
        self.turn(mat,p,q,[(0,r),(1,r)],sides)

    def beam(self,mat,p,q,width,depth):
        p,q=Vector(p),Vector(q)
        d=(q-p).normalized()
        a=d.cross(Vector(Z) if abs(d.z)<.95 else Vector(Y)).normalized()
        b=d.cross(a)
        loop=clipped(width,depth,min(width,depth)*.14)
        self.rows([section(p,a,b,loop),section(q,a,b,loop)],mat)

    def tube(self,mat,points,r,sides=8):
        points=[Vector(p) for p in points]
        rings=[]
        last=None
        for i,p in enumerate(points):
            d=(points[min(i+1,len(points)-1)]-points[max(i-1,0)]).normalized()
            a=d.cross(Vector(Z) if abs(d.z)<.93 else Vector(Y)).normalized() if last is None else (last-d*last.dot(d)).normalized()
            b=d.cross(a)
            rings.append(section(p,a,b,[(r*math.cos(j*math.tau/sides),r*math.sin(j*math.tau/sides)) for j in range(sides)]))
            last=a
        self.rows(rings,mat)

    def made(self):
        mesh=bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.v,[],self.faces)
        mesh.materials.clear()
        for n in self.materials: mesh.materials.append(bpy.data.materials[n])
        for face,idx in zip(mesh.polygons,self.indices): face.material_index=idx
        bm=bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        obj=bpy.data.objects.new(self.name,mesh)
        self.owner.objects.link(obj)
        low=Vector(tuple(min(v.co[i] for v in mesh.vertices) for i in range(3)))
        high=Vector(tuple(max(v.co[i] for v in mesh.vertices) for i in range(3)))
        pivot=(low+high)*.5
        for vertex in mesh.vertices: vertex.co-=pivot
        obj.location=pivot
        if self.edge:
            bevel=obj.modifiers.new('Manufactured edge','BEVEL')
            bevel.width=self.edge
            bevel.segments=1
            bevel.limit_method='ANGLE'
            bevel.angle_limit=math.radians(52)
            bevel.harden_normals=True
            weight=obj.modifiers.new('Panel normals','WEIGHTED_NORMAL')
            weight.keep_sharp=True
        return obj

def module(name):
    col=bpy.data.collections.new(name)
    for key,pos in [('Origin',(0,0,0)),('FaceDatum',(0,-.25,0)),('UpDatum',(0,0,.25))]:
        obj=bpy.data.objects.new(name+'_'+key,None)
        obj.location=pos
        obj.empty_display_size=.028
        col.objects.link(obj)
    return col

def bolts(part, points, radius, mat='CastEdge', d=(0,-1,0)):
    for p in points:
        p=Vector(p)
        part.pin(mat,p,p+Vector(d)*radius*.60,radius,6)
