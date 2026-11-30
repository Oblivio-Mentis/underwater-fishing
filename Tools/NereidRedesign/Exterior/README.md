# Наружный корпус NEREID

`Assets/_Game/Nereid/Redesign/Exterior/Nereid pressure works.prefab` содержит съёмные секции корпуса. В Prefab Mode раскрывайте группы по борту и назначению. У каждой детали есть собственный Transform, MeshFilter и назначаемые материалы. Надписи меняются в `Hull markings` на компоненте TextMeshPro. Рабочий корпус находится в `ShipRebuild/Prefabs/Hull/PressureHull.prefab` внутри `NereidVessel`.

Команда **RAID → NEREID → Exterior → Install twin-keel pressure works** устанавливает наружный модуль по точке существующего корпуса. После ручных правок геометрии, материалов или расположения используйте **Rebake distant silhouette after art edits**. Команда пересобирает дальний LOD и показывает подтверждение. Коллайдеры выступающих деталей находятся на их собственных объектах. Существующие коллайдеры гермокорпуса и функциональные узлы принадлежат своим модулям.

В `Silhouette studies` лежат три самостоятельных blockout-префаба. Их формы можно сравнить в `Silhouette-study.jpg`. `Exterior-views.jpg` показывает выбранный корпус с исходной обшивкой в студийном освещении. Материалы игровых проверок с полем, действующим краном, освещением и остальными системами собираются в интеграционной сцене.

## Редактирование формы в Blender

Откройте `Nereid-exterior.blend`. Основная сцена содержит отдельные узлы и неселектируемую коллекцию исходной обшивки для примерки. В списке сцен находятся три варианта силуэта. Один метр исходника равен одной локальной единице префаба. Игровой масштаб задаётся на корневом объекте корабля. Сохраняйте материал на каждом существующем слоте. Материалы также можно заменить непосредственно в Unity.

Эти команды выполняются из корня репозитория. `--check-publish` проверяет экспорт в памяти. `--publish-edits` обновляет содержимое авторских Mesh assets с сохранением их GUID, исходных точек привязки и префабов. После импорта обновите дальний LOD в Unity.

```powershell
blender -b Tools/NereidRedesign/Exterior/Nereid-exterior.blend --python-exit-code 1 -P Tools/NereidRedesign/Exterior/blender_source.py -- --check-publish
blender -b Tools/NereidRedesign/Exterior/Nereid-exterior.blend --python-exit-code 1 -P Tools/NereidRedesign/Exterior/blender_source.py -- --publish-edits
blender -b Tools/NereidRedesign/Exterior/Nereid-exterior.blend --python-exit-code 1 -P Tools/NereidRedesign/Exterior/inspect_exterior.py
```

Для авторских вариантов производственные сечения и узлы находятся в `hull_art.py`, общие конструктивные профили и три ранних варианта в `hull_forms.py`. Полный повторный экспорт через `export_unity.py --replace` явно заменяет исходную иерархию и геометрию. При обычном редактировании префаба или исходника эта операция не требуется.

## Мышечные доли кракена

Исходная скульптура `Tripo/Mantle-source.glb` содержит 3 348 треугольников. Это одна генерация Tripo Studio с идентификатором `01a22ca2-3b9e-7942-b145-7d275ff03e8c`. Файл сохраняет исходное сжатие EXT_meshopt_compression. Цвет всех долей задаёт проектный материал `Rooted graft tissue`. Вблизи каждая доля содержит 820 треугольников, вдали 164.

Обычная правка ближней геометрии выполняется в главной сцене `Nereid-exterior.blend` с помощью `--publish-edits`. Для правки дальнего рельефа откройте в том же файле сцену `Mantle - distance proxies`, измените соответствующие вершины и сохраните файл. Команда пишет шесть секций одного упрощённого меша в папку Unity Editor. Завершите операцию командой **RAID → NEREID → Exterior → Rebake distant silhouette after art edits**. В пакетной обработке доступен метод `Raid.Nereid.Editor.NereidExteriorInstall.RebakeDistanceMesh`.

```powershell
blender -b Tools/NereidRedesign/Exterior/Nereid-exterior.blend --python-exit-code 1 -P Tools/NereidRedesign/Exterior/blender_source.py -- --publish-mantle-proxies
```

Для повторной подготовки исходной скульптуры установите `meshoptimizer@1.0.1` в рабочую папку вне репозитория. Из неё запустите `node <путь к Tripo/decode.mjs> <путь к Mantle-source.glb> decoded.obj`, затем `blender -b --factory-startup --python-exit-code 1 -P <путь к Tripo/reduce.py> -- <абсолютный путь к decoded.obj>`. Второй шаг формирует пары вершин и треугольников в `Tripo/Mantle-levels.json`. Посадку на шесть разных рёбер обоймы задаёт `exposed_mantle` в `hull_art.py`. Команда `python -B Tools/NereidRedesign/Exterior/Tripo/publish.py` обновляет только шесть ближних Mesh и редакторские прокси; последующая запечка Unity собирает дальний корпус.

## Живая голова перед подвеской

В сцене Blender **Bow creature - living muscle relief** находятся пять настоящих частей `Nereid_BowCreature.fbx`. Для кожи есть два ключа формы. `Unfolded mantle` показывает исходную поверхность, `Attached muscle pleats` — рельеф, перенесённый со скульптуры на исходные сечения мешка. Три продольные мышцы каждого бока разделены естественными углублениями той же поверхности. В игре кожа дышит и реагирует на кормление через штатный `NereidCreatureMotion`.

Чтобы изменить рельеф, выберите `Nereid_CreatureSkin`, установите `Attached muscle pleats` в 1 и редактируйте его в Edit Mode. Сохраните Blender-файл и выполните из корня проекта указанную команду. Она обновляет вершины 37 колец головы и их нормали в `Assets/_Game/Nereid/Art/Creature/Nereid_BowCreature.fbx`. Сохраняйте исходное число и порядок вершин головы. В этом режиме редактирования доступны складки самой кожи до перехода в щупальца. После импорта Unity установит существующие дыхательные blend shapes. Посмотрите в игре сбоку, сверху и от точки захвата динамита.

```powershell
blender -b Tools/NereidRedesign/Exterior/Nereid-exterior.blend --python-exit-code 1 -P Tools/NereidRedesign/Exterior/blender_source.py -- --publish-bow-skin
```
