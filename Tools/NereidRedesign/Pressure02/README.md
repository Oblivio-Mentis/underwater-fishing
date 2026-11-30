# Насосы и область пасти

В файле [Ballast castings.blend](<Ballast castings.blend>) две коллекции. В `Fill diffuser` направляющие лопатки образуют выпускное отверстие. В `Drain strainer` отдельные полосы решётки защищают забор воды. Меняйте диаметр горловины, толщину литья и профиль каждой детали в Edit Mode. Названия коллекций и слотов связывают экспорт с Unity.

Из корня проекта опубликуйте сохранённую правку:

```powershell
blender -b "Tools/NereidRedesign/Pressure02/Ballast castings.blend" --python-exit-code 2 -P "Tools/NereidRedesign/Pressure02/ballast.py" -- --publish
```

Оба FBX вложены в [редактируемые префабы Unity](<../../../Assets/_Game/Nereid/Redesign/Revision02/Pressure>). В игровой сцене выпуск и водозабор являются пространственными привязками камеры шлюза. Передвиньте привязку, чтобы поменять точку выхода струи и место появления пены. Внешний вид воды задают материалы шлюза и шейдеры `PressurePumpFlow` и `PressureLockWater`.

У пасти выберите объект с компонентом `NereidJawVolume`. Центр и ориентацию задаёт Transform, радиусы задаются в Inspector. При выделении видны передний и задний контуры области контакта с игроком.
