import csv,json,re,subprocess,sys
from collections import Counter,defaultdict
from pathlib import Path
repo=Path(sys.argv[1]); out=Path(sys.argv[2]); cat=out/'Catalogs'
def git(*args):return subprocess.check_output(['git','-C',str(repo),*args]).decode('utf-8-sig','replace')
sha=git('rev-parse','HEAD').strip()
paths=git('ls-files','-z').rstrip('\0').split('\0')
modified=set(git('diff','--name-only','HEAD').splitlines())
def read(path):return git('show',sha+':'+path) if path in modified else (repo/path).read_text(encoding='utf-8-sig',errors='replace')
def rows(name):
    with (cat/name).open(encoding='utf-8-sig',newline='') as f:return list(csv.DictReader(f))
def table(name,head,data):
    with (cat/name).open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f);w.writerow(head);w.writerows(data)
objects=rows('objects.csv'); components=rows('components.csv'); scenes=rows('scene-summary.csv')
assets=rows('unity-assets.csv'); fields=rows('component-fields.csv'); subassets=rows('subassets.csv')
imported={x['path']:x for x in assets}; consumers=defaultdict(set)
for row in assets:
    for dep in row['directDependencies'].split('; '):
        if dep:consumers[dep].add(row['path'])
table('asset-files.csv',['path','extension','scope','imported type','guid','direct consumers'],
 ((p,Path(p).suffix,'RAID' if p.startswith('Assets/_Game/') else 'Dependency / Project',imported.get(p,{}).get('importedType',''),
   imported.get(p,{}).get('guid',''),'; '.join(sorted(consumers[p]))) for p in paths if p.startswith(('Assets/','Packages/','ProjectSettings/'))))
symbols=[]; methods=[]; effects=[]; runtimes=[]; ui=[]; construction=[]; modules=Counter()
declarations=re.compile(r'\b(class|struct|interface|enum|record)\s+([A-Za-z_]\w*)')
method=re.compile(r'^\s*(?:(?:public|private|internal|protected|static|virtual|override|sealed|async|unsafe|readonly|partial|new)\s+)+(?:[\w.<>,?\[\] ]+?)\s+([A-Za-z_]\w*)\s*\(')
effect=re.compile(r'\b(ParticleSystem|TrailRenderer|LineRenderer|DecalProjector|VisualEffect|ScriptableRenderPass|Volume|Vignette|Bloom)\b')
for p in paths:
    if not p.startswith(('Assets/','Packages/')):continue
    if p.endswith(('.shader','.hlsl','.compute','.vfx','.shadergraph')):
        raw=read(p)
        match=re.search(r'\bShader\s+"([^"]+)"',raw)
        params=re.findall(r'(?m)^\s*(?:\[[^\]]+\]\s*)*(_\w+)\s*\(\s*"([^"]+)"',raw)
        effects.append((p,Path(p).suffix,match[1] if match else Path(p).stem,
                        '; '.join(k+' = '+v for k,v in params),'; '.join(sorted(consumers[p]))))
    if not p.endswith('.cs'):continue
    raw=read(p); own=p.startswith('Assets/_Game/'); area=p.split('/')[2 if own else 1]
    lines=raw.splitlines()
    context='Editor' if '/Editor/' in p else 'Test / QA' if '/Tests/' in p or 'Trial' in Path(p).stem else 'Runtime / mixed'
    marks=[x for x in ('ServerRpc','ObserversRpc','TargetRpc','SyncVar','SyncList','RuntimeInitializeOnLoadMethod','InitializeOnLoad',
                        'CreateAssetMenu','ExecuteAlways','MonoBehaviour','ScriptableObject','NetworkBehaviour') if x in raw]
    symbols.append((p,area,context,'; '.join(dict.fromkeys(re.findall(r'\bnamespace\s+([\w.]+)',raw))),
                    '; '.join(f'{a} {b}' for a,b in declarations.findall(raw)),len(lines),'; '.join(marks)))
    if not own:continue
    modules[area]+=1
    for n,line in enumerate(lines,1):
        m=method.match(line)
        if m:methods.append((p,n,m[1]))
        match=effect.search(line)
        if match and not line.strip().startswith('using '):runtimes.append((p,n,match[1],line.strip()))
        if re.search(r'Resources\.Load|AddComponent<|new GameObject\(|\bInstantiate\(',line):construction.append((p,n,line.strip()))
        if ('/UI/' in p or 'Terminal' in p or 'Monitor' in p) and re.search(r'UiKit\.(Button|Input|Slider|Label)|UiPage\.|new GUIContent|GUI\.|GUILayout\.|SelectTab',line):
            ui.append((p,n,line.strip()))
table('code-files.csv',['path','module','context','namespace','declared types (lexical)','lines','markers'],symbols)
table('project-methods.csv',['path','line','method (lexical)'],methods)
table('runtime-construction.csv',['path','line','creation or resource reference'],construction)
table('effects-assets.csv',['path','kind','shader / display name','controls','direct consumers'],effects)
table('effects-runtime.csv',['path','line','type','reference'],runtimes)
table('ui-source-locations.csv',['path','line','UI declaration or routing'],ui)
def subset(file,pattern):
    selection=[(x['container'],x['hierarchy'],x['type'],x['script']) for x in components if re.search(pattern,x['type'])]
    table(file,['container','hierarchy','type','script'],selection)
    return len(selection)
effect_count=subset('effects-components.csv',r'ParticleSystem|LineRenderer|TrailRenderer|VisualEffect|DecalProjector|Volume')
ui_count=subset('ui-scene-components.csv',r'Canvas|TMPro|UnityEngine\.UI|TextMesh|EventSystem|ShipConsole|SkillTreeStation|CargoDispatch|Terminal|Monitor')
fish_count=subset('fish-and-encounter-objects.csv',r'FishActor|FishHabitat|Predator|Gosha|Crab|ThreatDirector|SpawnPoint|SpawnLayout|ReefHabitat')
missing=[(x['container'],x['hierarchy'],x['componentIndex']) for x in components if x['type']=='MISSING_SCRIPT']
table('missing-scripts.csv',['container','hierarchy','component index'],missing)
for scene in scenes:
    table('scene-'+Path(scene['scene']).stem+'.csv',objects[0].keys(),(x.values() for x in objects if x['container']==scene['scene']))
fish=[]
for p in paths:
    if p.startswith('Assets/_Game/Data/Fishing/Profiles/') and p.endswith('.asset'):
        values=dict(re.findall(r'^  (\w+): ([^\n]+)$',read(p),re.M))
        fish.append((p,values.get('m_Name',Path(p).stem),values.get('speciesId',''),
                     '; '.join(f'{k}={v}' for k,v in values.items() if not k.startswith(('m_','serializedVersion')) and '{fileID:' not in v)))
table('fish-profiles.csv',['asset','name','species ID','top-level values'],fish)
tech_path=next(p for p in paths if p.endswith('/Technology/catalog.json'))
tech=json.loads(read(tech_path))['items']
columns=('id','title','purpose','description','category','stage','limit','capacity','stackBase','interval','radius','range')
table('technologies.csv',columns,([i.get(x,'') for x in columns] for i in tech))
columns=('id','title','kind','description','values','biomass','chitin','scrap','electronics')
table('technology-upgrades.csv',['technology',*columns],([i['id']]+[u.get(x,'') for x in columns] for i in tech for u in i['upgrades']))
stats=dict(scenes=len(scenes),scene_objects=sum(int(x['objects']) for x in scenes),objects=len(objects),components=len(components),
 fields=len(fields),assets=len(assets),subassets=len(subassets),scripts=len(symbols),own_scripts=sum(modules.values()),effects=len(effects),
 tech=len(tech),tech_upgrades=sum(len(i['upgrades']) for i in tech),missing=len(missing),effect_components=effect_count,
 effect_source=len(runtimes),ui_components=ui_count,ui_source=len(ui),modules=modules,revision=sha)
(cat/'summary.json').write_text(json.dumps(stats,ensure_ascii=False,indent=2),encoding='utf-8')
def md(s):return str(s).replace('|','\\|').replace('\n',' ')
(out/'Technology.md').write_text('# Каталог технологий\n\nИсточник '+tech_path+'\n\n| ID | Название | Назначение | Описание | Стадия | Лимит |\n|---|---|---|---|---:|---:|\n'
    + '\n'.join('| '+' | '.join(md(i.get(k,'')) for k in ('id','title','purpose','description','stage','limit'))+' |' for i in tech)
    +'\n\n[Все значения](Catalogs/technologies.csv) · [Улучшения, ранги и цены](Catalogs/technology-upgrades.csv)\n',encoding='utf-8')
print(json.dumps(stats,ensure_ascii=False))
