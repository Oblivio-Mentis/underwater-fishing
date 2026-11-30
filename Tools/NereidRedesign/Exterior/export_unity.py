"""Write editable prefabs and meshes offline; explicit --replace protects manual Unity edits."""
from collections import defaultdict
from dataclasses import dataclass,field
from pathlib import Path
import argparse
import re
import struct
import uuid
from hull_art import production
from hull_forms import MATERIALS, mockup, unit, cross, sub

ROOT=Path(__file__).resolve().parents[3]
DEST=ROOT/"Assets/_Game/Nereid/Redesign/Exterior"
LEGACY=ROOT/"Assets/_Game/Nereid/ShipRebuild/OceanEnvelope"
MESH=(LEGACY/"Meshes/Port bathysphere plating.asset").read_text()
PREF=(LEGACY/"NereidOceanEnvelope.prefab").read_text()
HEAD=PREF.split("--- !u!")[0]
NAMESPACE=uuid.UUID("d24fc0de-f817-42aa-9ba3-3e659426c147")
def material_path(key):
    base=ROOT/"Assets/_Game/Nereid/Generated/Equipment" if key=="tissue" else LEGACY
    return base/"Materials"/(MATERIALS[key][0]+".mat")
PAL={key:re.search(r"guid: (\w+)",Path(str(material_path(key))+".meta").read_text())[1] for key in MATERIALS}
TYPES={1:"GameObject",4:"Transform",33:"MeshFilter",23:"MeshRenderer",64:"MeshCollider"}
TEMPL={t: re.search(r"(?ms)^--- !u!"+str(t)+r" &\d+\n(.*?)(?=^--- !u!|\Z)",PREF)[1] for t in TYPES}

def guid(p): return uuid.uuid5(NAMESPACE,p.relative_to(ROOT).as_posix()).hex
def write(p,s): p.write_text("\n".join(line.rstrip() for line in s.splitlines())+"\n",encoding="utf-8",newline="\n")
def meta(p,kind):
    template={"folder":LEGACY/"Meshes.meta","mesh":LEGACY/"Meshes/Port bathysphere plating.asset.meta",
              "prefab":LEGACY/"NereidOceanEnvelope.prefab.meta","script":ROOT/"Assets/_Game/Nereid/ShipRebuild/Editor/OceanEnvelopeAuthoring.Appendages.cs.meta"}[kind]
    write(Path(str(p)+".meta"),re.sub(r"(?m)^guid: \w+", "guid: "+guid(p),template.read_text()))
def directory(p):
    p.mkdir(parents=True,exist_ok=True)
    if not Path(str(p)+".meta").exists():meta(p,"folder")
def vector(v):return "{"+", ".join(f"{c}: {x:.7g}" for c,x in zip("xyz",v))+"}"
def bounds(pts):
    a,b=list(zip(*pts)),[]
    for axis in a:b.append(((min(axis)+max(axis))*.5,(max(axis)-min(axis))*.5))
    return tuple(zip(*b))
def fieldline(s,name,value):
    return re.sub(r"(?m)^( +)"+name+r":.*$",lambda m:m[1]+name+": "+value,s,count=1)

def geometry(p,asset,pivot=None,slot_order=None):
    all_points=[v for _,tri in p.faces for v in tri]
    box_center,ext=bounds(all_points)
    center=pivot if pivot is not None else (p.pivot or box_center)
    streams=defaultdict(list)
    for swatch,tri in p.faces:
        n=unit(cross(sub(tri[1],tri[0]),sub(tri[2],tri[0])))
        axis=(0,0,1) if abs(n[1])>.87 else (0,1,0)
        tangent=unit(cross(axis,n));bitan=cross(n,tangent)
        for pt in tri:
            loc=sub(pt,center)
            uv=(sum(a*b for a,b in zip(loc,tangent))*.25,sum(a*b for a,b in zip(loc,bitan))*.25)
            streams[swatch].append(struct.pack("<12f",*loc,*n,*tangent,1,*uv))
    vertex_data=bytearray();indices=[];subs=[];count=0
    if slot_order:
        if set(slot_order)!=set(streams):raise ValueError("Keep submesh material slots when updating "+p.name)
        streams={k:streams[k] for k in slot_order}
    for mat,points in streams.items():
        first=count;first_index=len(indices);positions=[];table={}
        for vertex in points:
            if vertex not in table:
                table[vertex]=count;count+=1;vertex_data.extend(vertex);positions.append(struct.unpack_from("<3f",vertex))
            indices.append(table[vertex])
        c,e=bounds(positions)
        subs.extend(["  - serializedVersion: 2",f"    firstByte: {first_index*2}",f"    indexCount: {len(points)}",
                     "    topology: 0","    baseVertex: 0",f"    firstVertex: {first}",f"    vertexCount: {count-first}",
                     "    localAABB:","      m_Center: "+vector(c),"      m_Extent: "+vector(e)])
    assert count<65536
    s=fieldline(MESH,"m_Name",p.name)
    s=re.sub(r"(?ms)^  m_SubMeshes:.*?^  m_Shapes:","  m_SubMeshes:\n"+"\n".join(subs)+"\n  m_Shapes:",s)
    s=fieldline(s,"m_IndexBuffer",struct.pack("<"+"H"*len(indices),*indices).hex())
    s=fieldline(s,"m_VertexCount",str(count));s=fieldline(s,"m_DataSize",str(len(vertex_data)));s=fieldline(s,"_typelessdata",vertex_data.hex())
    s=re.sub(r"(?m)^  m_LocalAABB:\n    m_Center:.*\n    m_Extent:.*","  m_LocalAABB:\n    m_Center: "+vector(sub(box_center,center))+"\n    m_Extent: "+vector(ext),s)
    write(asset,s);meta(asset,"mesh")
    return center,list(streams)

@dataclass
class Node:
    name:str
    parent:object=None
    center:tuple=(0,0,0)
    mesh:str=""
    palette:list=field(default_factory=list)
    solid:bool=False
    children:list=field(default_factory=list)
    index:int=0
    def id(self,t):return self.index*100+t

def prefab(path,parts,marks=False):
    directory(path.parent);meshdir=path.parent/(path.stem+" Meshes");directory(meshdir)
    nodes=[];groups={}
    recorded={}
    if path.exists():
        for idx,name in re.findall(r"(?ms)^--- !u!1 &(\d+)\nGameObject:\n(?:(?!^---).)*?^  m_Name: (.+?)$",path.read_text()):
            if int(idx)%100==1:recorded[name]=int(idx)//100
    def append(name,parent=None,**kwargs):
        # Preserve prefab reference IDs when artists add a module or reorder collections.
        index=recorded.get(name,1 if not parent else int(uuid.uuid5(NAMESPACE,path.stem+"/"+name).hex[:13],16))
        node=Node(name,parent,**kwargs,index=index);nodes.append(node)
        if parent:parent.children.append(node)
        return node
    root=append(path.stem)
    for p in parts:
        if p.group not in groups:groups[p.group]=append(p.group,root)
        asset=meshdir/(p.name+".asset");center,swatches=geometry(p,asset)
        append(p.name,groups[p.group],center=center,mesh=guid(asset),palette=swatches,solid=p.solid)
    if marks:
        group=append("Hull markings",root)
        for s,hand in [(-1,"Port"),(1,"Starboard")]:
            append(hand+" registration",group,center=(s*7.34,1.79,-20.75))
    content=[HEAD]
    for node in nodes:
        types=[1,4]+([33,23] if node.mesh else [])+([64] if node.solid else [])
        for t in types:
            text=TEMPL[t];text=fieldline(text,"m_GameObject","{fileID: "+str(node.id(1))+"}")
            if t==1:
                text=fieldline(text,"m_Name",node.name)
                text=re.sub(r"(?ms)^  m_Component:.*?^  m_Layer:", "  m_Component:\n"+"".join(f"  - component: {{fileID: {node.id(k)}}}\n" for k in types if k!=1)+"  m_Layer:",text)
            elif t==4:
                children="\n"+"".join(f"  - {{fileID: {child.id(4)}}}\n" for child in node.children) if node.children else " []\n"
                text=re.sub(r"(?ms)^  m_Children:.*?^  m_Father:.*?$","  m_Children:"+children+"  m_Father: {fileID: "+str(node.parent.id(4) if node.parent else 0)+"}",text,count=1)
                text=fieldline(text,"m_LocalPosition",vector(node.center))
            elif t==23:
                text=re.sub(r"(?ms)^  m_Materials:.*?^  m_StaticBatchInfo:","  m_Materials:\n"+"".join("  - {fileID: 2100000, guid: "+PAL[swatch]+", type: 2}\n" for swatch in node.palette)+"  m_StaticBatchInfo:",text)
            else:text=fieldline(text,"m_Mesh","{fileID: 4300000, guid: "+node.mesh+", type: 2}")
            content.append(f"--- !u!{t} &{node.id(t)}\n"+text)
    write(path,"".join(content));meta(path,"prefab")

def export():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument("--replace",action="store_true");args=parser.parse_args()
    dest=DEST/"Nereid pressure works.prefab"
    if dest.exists() and not args.replace:parser.error("Native art exists; pass --replace to deliberately replace the authored geometry and prefab.")
    directory(DEST);directory(DEST/"Editor");directory(DEST/"Silhouette studies")
    prefab(dest,production(),True)
    for idx,name in enumerate(["Twin-keel trawler","Portal station","Low towboat"]):
        prefab(DEST/"Silhouette studies"/(name+".prefab"),mockup(idx))
    script=DEST/"Editor/NereidExteriorInstall.cs"
    if script.exists():meta(script,"script")

if __name__=="__main__":export()
