import csv,hashlib,html,json,os,re,shutil,subprocess,sys
from pathlib import Path
from PIL import Image
repo=Path(sys.argv[1]); dst=Path(sys.argv[2]); temp=Path(os.environ['TEMP']); run=temp/'RAID-Audit-6f590fd'
ui=dst/'UI'; current=ui/'Current'; archive=ui/'Archive'
seen=set(); manifest=[]
def store(src, name, folder, origin, title=None):
    target=folder/name
    target.parent.mkdir(parents=True,exist_ok=True)
    sig=hashlib.sha256(src.read_bytes()).hexdigest()
    if sig in seen:return
    with Image.open(src) as im:
        im.load(); width,height=im.size
        if width<300 or height<200:return
    if src!=target:shutil.copy2(src,target)
    seen.add(sig)
    manifest.append((target.relative_to(ui).as_posix(),title or target.stem,origin,width,height,sig))
for f in sorted((current/'Menu').glob('*.png')):
    if f.name=='09-pause.png':continue
    store(f,f.name,f.parent,'Текущая сборка. Меню и варианты подключения')
groups={'defense':'Рейд','fish':'Рыбалка, хищники и устройства','tech':'Автомат выдачи и технологии',
        'monitors':'Физические экраны','cheats':'Панель читов','skills':'Штатная проверка навыков','extra-ui-final':'Инспекция экранов'}
for prefix,title in groups.items():
    if not (run/prefix).exists():continue
    for f in sorted((run/prefix).rglob('*.png')):
        store(f,f.name,current/('extra-ui' if prefix=='extra-ui-final' else prefix),'Текущая ревизия. '+title)
prior=temp/'RAID-Defense-Feel'/'SurgeScoped-Combat'
for f in sorted(prior.rglob('*.png')):
    store(f,f.name,current/'combat','Текущая ревизия. Ранее выполненный боевой прогон того же QA-билда')
all_paths=subprocess.check_output(['git','-C',str(repo),'ls-files','-z','Docs'],encoding='utf-8').split('\0')
pattern=r'(reservoir|navigation|settings|pause|crew|spectat|death|respawn|confirm|cheat|tension|route|term|cage|tether|oxygen|inventory|hud|reel|radial|harpoon|water.exit|hoist|feeding|materials.required|workshop|dispenser|submarine|orders|gosha|process|net|tug|oxygen|rescue).*(?:\.png|\.jpg)$'
for p in all_paths:
    if re.search(pattern,Path(p).name,re.I):
        src=repo/p
        store(src,src.name,archive/Path(p).parent.relative_to('Docs'),'Прежний плейтест · '+p)
def section(key):
    result=[]
    for p,t,o,w,h,s in manifest:
        if not p.startswith(key):continue
        url='/'.join(__import__('urllib.parse',fromlist=['quote']).quote(part) for part in p.split('/'))
        result.append(f'| [{p}]({url}) | {w}×{h} | {o} |')
    return '\n'.join(result)
uicount=sum(x[0].startswith('Current/') for x in manifest)
acount=len(manifest)-uicount
intro="""# Интерфейс игры

Каждая строка ниже ведёт к настоящему скриншоту. Папка Current содержит свежие снимки Windows Development ревизии 6f590fd7 и боевой прогон той же ревизии. Archive содержит подписанные кадры прежних плейтестов. Для просмотра на рабочем столе откройте [галерею](gallery.html).

| Экран или состояние | Состав и управление | Где смотреть |
|---|---|---|
| Главное меню | Соло, создание/вход, настройки, выход и подтверждение | Current/Menu |
| Подключение | Создание и вход, вкладки Steam и локальной сети, идентификатор лобби/IP, отмена ожидания | Current/Menu |
| Пауза, экипаж, настройки | Возврат, параметры камеры/UI, управление сессией, список команды и подтверждение выхода | Current/extra-ui |
| HUD водолаза | Глубина, кормовой цикл, кислород и здоровье, экипаж, прицел, слоты, действие у объекта | Current/Menu, Current/defense, Current/fish |
| Гарпун | Трос, натяжение, рывок, цель и помощь. Состояния обычной рыбы и хищников | Current/combat, Archive |
| Спасение и гибель | Пленение кальмаром, спасение, гипоксия, наблюдение и возврат на борт | Current/combat, Archive |
| Рейд и щит | Предупреждение, состояние поля, тревога, боевая фаза, пробой и восстановление | Current/defense |
| Резервуар | Общий список и выбор направления, количество и обратная связь | Current/monitors, Archive |
| Навигация | Пункт назначения, доступность глубины, переход и условия | Current/monitors, Archive |
| Радиальное дерево | Восемь веток навыков, граф узлов, требования, покупка, ранг, этап, панель стоимости | Current/skills, Current/extra-ui |
| Технологии | Категории, карточки и описания, ранги, экипировка, физический автомат выдачи | Current/extra-ui, Current/tech |
| Клетка и доставка | Подъёмник, заполнение и физическое управление; старый экран Cargo отдельно открыт QA-обходом | Current/tech, Current/extra-ui |
| Внутриигровые устройства | Воронка, заполнение, контекст, прицел, посылка, удержание действия | Current/fish, Current/tech, Archive |
| Панель X | Ресурсы, рыба в резервуаре, ввод количества, проход сквозь коллайдеры, ускорение | Current/cheats |
| Внешний Steam | Подключение из игры на снимках. Внешний оверлей, реальный invite, варианты сетевого сбоя и редкие сочетания состояний требуют отдельного прогона | Current/Menu |

Исходники. [Компоненты UI в сценах и префабах](../Catalogs/ui-scene-components.csv) · [Экраны и контролы в C#](../Catalogs/ui-source-locations.csv) · [Манифест изображений](screenshots.csv).
"""
(ui/'README.md').write_text(intro+f'\n## Текущая ревизия — {uicount} кадров\n\n| Кадр | Размер | Источник |\n|---|---|---|\n'+section('Current/')
    +f'\n\n## Архив — {acount} кадров\n\n| Кадр | Размер | Источник |\n|---|---|---|\n'+section('Archive/')+'\n',encoding='utf-8')
with (ui/'screenshots.csv').open('w',encoding='utf-8-sig',newline='') as f:
    w=csv.writer(f);w.writerow(('file','title','provenance','width','height','sha256'));w.writerows(manifest)
cards='\n'.join(f'<figure><a href="{html.escape(p,quote=True)}"><img loading="lazy" src="{html.escape(p,quote=True)}" alt="{html.escape(t,quote=True)}"></a><figcaption>{html.escape(t)}<small>{html.escape(o)}</small></figcaption></figure>'
    for p,t,o,w,h,s in manifest)
(ui/'gallery.html').write_text('''<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>RAID · Фотографии интерфейса</title><style>
body{color:#e4edef;background:#0c151a;font:16px system-ui;margin:30px}a{color:#70d1e4}.gallery{display:grid;gap:16px;grid-template-columns:repeat(auto-fit,minmax(min(100%,340px),1fr))}
figure{margin:0;border:1px solid #324651;background:#16242d;overflow:hidden;border-radius:8px}img{display:block;width:100%;aspect-ratio:16/9;object-fit:contain;background:#091016}
figcaption{padding:10px 12px}small{display:block;color:#acc0ca;overflow-wrap:anywhere;margin-top:5px}</style>
<h1>RAID — интерфейс и игровые состояния</h1><p>Откройте кадр для просмотра в полном разрешении.</p><main class="gallery">'''+cards+'</main></html>',encoding='utf-8')
if (run/'extra-ui-final/runtime-start-objects.csv').is_file():
    shutil.copy2(run/'extra-ui-final/runtime-start-objects.csv',dst/'Catalogs/runtime-start-objects.csv')
print(uicount,acount)
