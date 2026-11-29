import csv,json,re,sys
from pathlib import Path
root=Path(sys.argv[1]);cat=root/'Catalogs'
def read(name):
    with (cat/name).open('r',encoding='utf-8-sig',newline='') as f:return list(csv.DictReader(f))
def write_table(name,header,records):
    with (cat/name).open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f);w.writerow(header);w.writerows(records)
object_roles=[
 (r'FishActor','Инстанс рыбы. Управляет видовым поведением, движением и жизненным состоянием.'),
 (r'FishHabitat|ReefHabitat|SpawnPoint|SpawnLayout','Маркер появления или область поведения в среде.'),
 (r'DefenseFieldView','Защитная мембрана. Представляет контакт, пробой и восстановление.'),
 (r'ShipConsole|SkillTreeStation','Интерактивный пульт или поверхность интерфейса корабля.'),
 (r'CargoDispatch|CageReceivingHopper|CargoBasket','Механизм приёма груза, подъёма или разгрузки.'),
 (r'Gosha','Функция спутника, сервиса или представления Гоши.'),
 (r'Crab','Поведение либо представление крабов у скоплений рыбы.'),
 (r'NereidVessel|NereidDeckNavigation|NereidShipLayout','Корень корабля, параметры помещений или навигация по палубе.'),
 (r'Pipe|Conveyor|Processor|FishFlow','Перенос рыбы, вода или оборудование переработки.'),
 (r'RaidWorld|ThreatDirector|RaidSession|NetworkManager','Управляющий узел мира, угроз или сетевой сессии.'),
 (r'Canvas|TextMesh|TMPro|UnityEngine\.UI','Визуальный элемент интерфейса или надпись.'),
 (r'ParticleSystem|TrailRenderer|LineRenderer|DecalProjector|VisualEffect','Визуальный эффект, траектория или линия.'),
 (r'Light','Источник освещения.'),
 (r'AudioSource','Звуковой эмиттер.'),
 (r'Camera','Точка обзора или визуализация камеры.'),
]
def role(row):
    text=row['components']
    for pattern,purpose in object_roles:
        if re.search(pattern,text):return purpose
    if 'Renderer' in text and 'Collider' in text:return 'Геометрия с визуальным представлением и физической поверхностью.'
    if 'Renderer' in text:return 'Видимая геометрия или поверхность, определяется мешем и материалом.'
    if 'Collider' in text:return 'Физическая поверхность, блокировка или триггер; режим у компонента коллизии.'
    if 'Raid.' in text:return 'Игровое поведение задают перечисленные скрипты RAID.'
    if 'Volume' in text:return 'Профиль постобработки или зона визуального представления.'
    return 'Трансформационный узел, опорная точка или иерархический контейнер.'
objects=read('objects.csv')
write_table('object-purpose.csv',['container','hierarchy','name','role inferred from components','components','prefab source'],
    ((r['container'],r['hierarchy'],r['name'],role(r),r['components'],r['prefabSource']) for r in objects))
asset_examples={'UnityEngine.Material':'Материал рендерера. Конкретные параметры смотрите в материале и шейдере.',
  'UnityEngine.Mesh':'Геометрия для рендера, коллизии или генераторов.',
  'UnityEngine.Shader':'GPU-эффект или материал. Свойства приведены в каталоге VFX.',
  'UnityEngine.AudioClip':'Импортированный звук. Источник воспроизведения сверяйте по потребителям.',
  'UnityEngine.Texture2D':'Импортированная текстура, атлас или исходник спрайта.',
  'UnityEngine.GameObject':'Префаб или импортированная модель. Состав смотрите в реестре узлов и подассетов.',
  'UnityEditor.SceneAsset':'Unity-сцена. Объекты перечислены в отдельной таблице.',
  'UnityEditor.MonoScript':'Unity-скрипт. Модули и типы см. в каталоге кода.',
  'UnityEngine.AnimationClip':'Клип анимации, используемый через контроллер либо код.',
  'UnityEngine.TextAsset':'Текстовый ресурс, конфиг или данные загрузки.',
  'UnityEngine.RuntimeAnimatorController':'Контроллер анимации со своими состояниями и переходами.'}
assets=read('unity-assets.csv')
write_table('asset-purpose.csv',['path','type','guid','role by imported type','dependencies'],((x['path'],x['importedType'],x['guid'],
    asset_examples.get(x['importedType'],'Импортированный ресурс проекта. Тип, путь и зависимости приведены в этой строке.'),
    x['directDependencies']) for x in assets))
prefab_roots=[r for r in objects if r['container'].endswith('.prefab') and r['hierarchy'].count('/')==1]
write_table('prefab-catalog.csv',['prefab','root','role by root components','root components','object count'],
    ((r['container'],r['name'],role(r),r['components'],sum(x['container']==r['container'] for x in objects)) for r in prefab_roots))
summary=json.loads((cat/'summary.json').read_text(encoding='utf-8'))
summary['prefabs']=len(prefab_roots)
with (cat/'runtime-start-objects.csv').open(encoding='utf-8-sig',newline='') as f:summary['start_runtime_objects']=sum(1 for _ in csv.DictReader(f))
(cat/'summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding='utf-8')
print(summary['prefabs'],summary['start_runtime_objects'])
