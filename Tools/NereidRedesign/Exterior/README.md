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
