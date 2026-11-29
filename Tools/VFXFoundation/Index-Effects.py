"""Rebuild the review inventory from Unity GUIDs, de-serialized component types and source call sites."""
import csv
import re
import subprocess
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ASSETS = ROOT / "Assets"
OUT = ROOT / "Docs/ArtDirection/VFX-Foundation-01"
# Unity writes local resources after import. Inventory the assets available in a clean checkout.
def tracked_assets():
    paths=subprocess.check_output(["git","ls-files","-z","--","Assets"],cwd=ROOT).decode("utf-8").split("\0")
    return sorted(ROOT/path for path in paths if path and (ROOT/path).is_file())

FILES = tracked_assets()
GAME = ROOT / "Assets/_Game"
SHADERS = {".shader", ".hlsl", ".shadergraph", ".vfx", ".compute", ".vfxoperator", ".vfxblock"}
EFFECT_API = re.compile(r"\b(ParticleSystem(?:Renderer)?|TrailRenderer|LineRenderer|VisualEffect|Volume|Bloom|Vignette|WaterFx|MaterialPropertyBlock|AudioListener|Light|BakeMesh|CameraImpulse|DeformSpine|RenderMeshInstanced|GraphicsBuffer)\b")
CLASS_IDS = {"96":"TrailRenderer", "108":"Light", "120":"LineRenderer", "198":"ParticleSystem", "199":"ParticleSystemRenderer", "2058629509":"VisualEffect"}
GUID = re.compile(r"guid: ([0-9a-f]{32})")
by_name, guids, shader_references = defaultdict(list), {}, defaultdict(list)

def relative(path):
    return path.relative_to(ROOT).as_posix()

def read(path):
    return path.read_text(encoding="utf-8-sig",errors="replace")

def save(name, fields, rows):
    with (OUT/name).open("w",encoding="utf-8",newline="") as stream:
        writer=csv.writer(stream,lineterminator="\n")
        writer.writerow(fields)
        writer.writerows(rows)

def role(path):
    if "Editor" in path.parts: return "editor"
    if "Trial" in path.stem or "Showcase" in path.parts or "FoundationCapture" in path.name or path.stem in {"DefenseWaterAudit","FishingFrameTrial","FishingRecorder"} or "Qa" in path.stem: return "QA / preview"
    return "player"

def resolve(name):
    found=by_name[name]
    if not found: raise ValueError(f"Resource or script missing: {name}")
    # Art resources have priority over a matching class or a namespace in a vendor package.
    return min(found,key=lambda p:(not p.is_relative_to(GAME),"/VFX/" not in p.as_posix(),p.suffix==".cs",len(p.parts),relative(p)))

def main():
    OUT.mkdir(exist_ok=True,parents=True)
    shader_files=[p for p in FILES if p.suffix.lower() in SHADERS]
    for p in FILES:
        if p.suffix==".meta": continue
        by_name[p.name].append(p)
        if p.stem!=p.name: by_name[p.stem].append(p)
        if p.suffix in SHADERS or p.suffix in {".mat",".prefab",".asset",".cs",".png",".fbx",".glb"}:
            meta=Path(str(p)+".meta")
            if meta.exists():
                m=GUID.search(read(meta))
                if m:guids[m[1]]=p
    all_refs=defaultdict(set)
    serial=[]
    for p in FILES:
        if p.suffix not in {".mat",".prefab",".unity",".asset",".shadergraph",".vfx"}:continue
        # Binary source models and dependencies are inventoried through importer GUIDs.
        with p.open("rb") as inp: sig=inp.read(16)
        if b"\x00" in sig:continue
        src=read(p)
        for g in set(GUID.findall(src)):
            if g in guids:
                all_refs[p].add(guids[g])
                if guids[g].suffix in SHADERS:shader_references[guids[g]].append(relative(p))
        if not p.is_relative_to(GAME) or p.suffix not in {".prefab",".unity"}:continue
        # Resolve owner names even for disabled GameObjects and prefab overrides.
        blocks=re.split(r"(?m)^--- !u!",src)[1:]
        objs={}
        parsed=[]
        for b in blocks:
            first,_,data=b.partition("\n")
            hdr=re.match(r"(\d+) &(-?\d+)",first)
            if not hdr:continue
            typ,local=hdr.groups()
            if typ=="1":
                n=re.search(r"(?m)^  m_Name: (.*)",data)
                if n:objs[local]=n[1]
            elif typ in CLASS_IDS or typ=="114":
                parsed.append((typ,local,data))
        for typ,local,data in parsed:
            family=CLASS_IDS.get(typ)
            if not family:
                script=re.search(r"m_Script: .*guid: (\w+)",data)
                if script and script[1] in guids and guids[script[1]].stem in {"Volume","VisualEffect","VFXRenderer"}:family=guids[script[1]].stem
            if not family:continue
            owner=re.search(r"m_GameObject: \{fileID: (-?\d+)",data)
            serial.append((relative(p),family,local,objs.get(owner[1],"inherited") if owner else "",data.find("m_Enabled: 0")<0))
    save("SerializedVFX.csv",["Asset","Component","File ID","Owner","Enabled or inherited"],serial)
    shaders=[]
    for p in shader_files:
        s=read(p)
        title=re.search(r'Shader\s+"([^"]+)"',s)
        keys=re.findall(r"(?m)^\s*(?:\[[^\n\]]+\]\s*)*(_\w+)\s*\(",s)
        shaders.append((relative(p),p.suffix,title[1] if title else p.stem,"; ".join(dict.fromkeys(keys)),"; ".join(sorted(shader_references[p]))))
    save("ShaderInventory.csv",["Path","Type","Shader or graph","Properties","Serialized direct consumers"],shaders)
    calls=[]; bodies={}; runtime_refs=defaultdict(set)
    for p in FILES:
        if p.suffix!=".cs" or not p.is_relative_to(GAME):continue
        src=bodies[p]=read(p)
        for n,line in enumerate(src.splitlines(),1):
            if line.lstrip().startswith("//"):continue
            for token in dict.fromkeys(EFFECT_API.findall(line)):calls.append((relative(p),n,role(p),token,line.strip()))
        for asset in re.findall(r'Resources\.Load(?:<[^>]+>)?\(\s*"([^"]+)"',src):
            for ref in by_name[asset.rsplit("/",1)[-1]]:
                if "Resources" in ref.parts:runtime_refs[p].add(ref)
    save("RuntimeVFX.csv",["File","Line","Scope","API or presentation","Source"],calls)
    counters=Counter();rows=[];md=[]
    for spec in (Path(__file__).parent/"EffectEvents.txt").read_text(encoding="utf8").splitlines():
        if not spec.strip() or spec.startswith("#"):continue
        group,label,site,resources,family,status,event=spec.split("|")
        owner,_,method=site.partition(":");p=resolve(owner if owner.endswith(".cs") else owner+".cs")
        src=bodies[p];lines=src.splitlines()
        matches=[i for i,line in enumerate(lines,1) if method and re.search(r"\b"+re.escape(method)+r"\s*\(",line)]
        declaration=[i for i in matches if re.search(r"(?:void|bool|int|Vector3|Mesh|\w+)\s+"+re.escape(method)+r"\s*\(",lines[i-1])]
        if method and not matches:raise ValueError(f"{site} is not present in {p}")
        line=(declaration or matches or [1])[0]; refs={resolve(n) for n in resources.split(";") if n}
        refs.update(runtime_refs[p])
        materials={v for ref in refs for v in all_refs[ref] if v.suffix in SHADERS|{".mat",".png",".fbx",".obj"}}
        refs.update(materials)
        controls=", ".join(dict.fromkeys(re.findall(r'(?:public |\[SerializeField\]\s*)(?:float|bool|int|Vector[234]|Color|AnimationCurve)\s+(\w+)',src)))[:220]
        if group in {"Water","Silt","Energy","Organic","Impact","Feedback","Mechanical","Turbulence"}: controls="Water FX library / Styles: tint, size, spread, drag, rise, current, count, lifetime, visibleDistance"
        elif group=="Inventions" and ("DeviceWaterPorts" in resources):controls="DeviceWaterPorts: ports, direction, intensity, interval; Water FX library"
        elif group=="Creatures":controls="CreaturePresentation: bone/position, area, enable, effect, intensity, inheritance; Water FX library"
        elif group=="Fishing" and "CatchFishModel" in owner:controls="CreaturePresentation: spineAmplitude, tailAmplitude, finAction, banking, transitionSeconds"
        elif not controls:controls="Материал или компонент по ссылкам; расписание в указанном обработчике"
        counters[group]+=1; uid=f"{group.upper()}-{counters[group]:02}"
        rsrc="; ".join(sorted(relative(v) for v in refs))
        cost=("Общая клиентская эмиссия; ограничения жизни, числа и дистанции в библиотеке" if ("WaterFx" in src or "Water FX library" in resources) else "Стоимость входит в системный замер; отдельный GPU draw не измерялся")
        art=("Новый профиль/ресурс; разрешён повторный вызов из игровых систем" if status=="new" else "Изменено представление события; см. игровую галерею и карту проверок" if status=="reworked" else "Учтено существующее представление; отдельная художественная приёмка не заявлена")
        historical="https://github.com/Oblivio-Mentis/underwater-fishing/blob/docs/raid-audit-2026-11-29/Docs/Audits/2026-11-29/UI/"
        if group in {"Water","Turbulence","Silt","Energy","Mechanical","Organic","Impact","Feedback"}:
            evidence="WaterLibrary.md"
        else:
            evidence={
                "Fishing":"Gallery.md","Coop":"Gallery.md","Creatures":"CreatureGallery.md",
                "Defense":"DefenseEvidence.md","Ocean":"../VisualFoundation-01/Revision-03/Gallery.md",
                "Player":"Gallery.md","Nereid":"../VisualFoundation-01/Revision-03/Gallery.md",
                "Kraken":"../VisualFoundation-01/Revision-03/Gallery.md","Inventions":"WaterLibrary.md",
                "Gosha":historical+"Archive/RAID-014/gosha/gosha-fetch.png",
                "Crabs":historical+"Current/fish/crabs-digging.png",
                "UI":historical+"README.md"
            }[group]
        if group=="Inventions" and family=="BubbleStream" and "DeviceWaterPorts" in resources:
            evidence="DefenseEvidence.md" if "генератор" in event or "сопла кольца" in event else evidence
        provenance="Репозиторий RAID. Исходники зависимостей и лицензии: Docs/THIRD_PARTY.md и Docs/Licenses/"
        if group=="Creatures":
            provenance="Утверждённые модели и риги RAID из Visual Foundation 01; новые авторские привязки. Docs/ArtDirection/VisualFoundation-01/Revision-03/README.md"
        elif status=="new":
            provenance="Создано для RAID: WaterFx, собственный mesh или аналитический шейдер; Unity URP 17.5.0. Packages/manifest.json"
        rows.append((uid,group,label,event,site,relative(p),line,family,rsrc,controls,status,art,cost,evidence,provenance))
        md.append((uid,group,label,event,relative(p),line,status))
    save("VFX-Catalog.csv",["ID","Category","Name","Game event and purpose","Owner or entry","Source","Line","Effect family","Assets / materials / shader / mesh","Artist controls","Status","Review and reuse","Performance scope","Representative evidence","Provenance"],rows)
    text=["# Каталог VFX","",f"{len(rows)} событий и семейств. Полный CSV содержит источники, реализации, привязанные ресурсы и настройки. Обозначение existing означает инвентаризацию прежнего эффекта. Статус reworked относится к изменённому представлению конкретного события. Ссылки на галереи представляют группы. Для устройств WaterLibrary показывает импульс из общей библиотеки. Архивные кадры Гоши, крабов и интерфейса показывают контекст события в предыдущем билде. Индивидуальная съёмка текущей версии указана в карте сценариев.","","[Каталог CSV](VFX-Catalog.csv) · [Происхождение ресурсов и лицензии](../../THIRD_PARTY.md) · [Шейдеры и прямые потребители](ShaderInventory.csv) · [Сериализованные компоненты](SerializedVFX.csv) · [Вызовы и деформации в исходниках](RuntimeVFX.csv)","",f"Предыдущий аудит насчитывал 64 шейдерных файла и 201 текстовое совпадение. В этом срезе в Assets найдено {len(shader_files)} шейдеров, включаемых файлов и графов, {len(serial)} сериализованных записей и {len(calls)} совпадений в коде игры и её инструментов. Поиск шире и включает шейдерные блоки параметров, источники света, деформацию, камеры и инстансинг. Запись компонента в префабе или ссылка в коде сама по себе не подтверждает его воспроизведение.",""]
    for group in counters:
        text.extend([f"## {group}","","| ID | Эффект и событие | Реализация | Статус |","|---|---|---|---|"])
        for uid,g,label,event,p,l,status in md:
            if g==group:text.append(f"| {uid} | **{label}.** {event} | [{Path(p).name}](../../../{p.replace(' ','%20')}#L{l}) | {status} |")
        text.append("")
    (OUT/"VFX-Catalog.md").write_text("\n".join(text).rstrip()+"\n",encoding="utf8")
    print(len(rows),"semantic entries,",len(shader_files),"shaders,",len(serial),"serialized components,",len(calls),"source matches")

if __name__=="__main__":main()
