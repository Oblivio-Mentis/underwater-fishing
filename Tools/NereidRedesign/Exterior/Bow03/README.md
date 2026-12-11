# Носовой осьминог NEREID

Игровая модель находится в сцене Blender **Octopus - bow exterior**. В основе модели лежит восьмирукий осьминог Tripo. В игровой версии мантия укорочена, вокруг глаз вылеплены складки, а руки с двумя рядами присосок посажены на опоры носа. Вторая UV-карта Feelers хранит номер руки и расстояние вдоль неё. Положение всей модели задаётся относительно корпуса. Коллайдеры кожи и пищевода берутся из тех же локальных сеток ближнего FBX.

Для ручной правки захвата откройте объект кожи в указанной сцене. Восемь кончиков огибают плечевые листы, боковые комингсы и накладки киля. Оставляйте рабочую поверхность кончика на металле в обеих моделях детализации. Переход от подвижного основания к неподвижной присоске задают координаты вдоль руки в слое **Feelers**. Инструмент исходной постановки и центры линий хвата находятся в `hull_grip.py`. Для уже поставленной модели редактируйте сетку непосредственно в Blender.

После изменения сетки сохраните файл и выполните из корня репозитория следующие команды.

```powershell
blender -b Tools/NereidRedesign/Exterior/Nereid-exterior.blend --python-exit-code 1 -P Tools/NereidRedesign/Exterior/Bow03/octopus.py -- --publish
blender -b Tools/NereidRedesign/Exterior/Nereid-exterior.blend --python-exit-code 1 -P Tools/NereidRedesign/Exterior/Bow03/verify.py
blender -b --factory-startup --python-exit-code 1 -P art/nereid-creature/check_creature_export.py
```

Первая команда обновляет ближний и дальний FBX. Исходный пищевод, его складки и зубы входят в обе сетки. Для повторной посадки исходника декодируйте `../Tripo/Bow-octopus.glb` при помощи `../Tripo/decode.mjs`, затем запустите Blender с исходной книгой и параметрами `-P Tools/NereidRedesign/Exterior/Bow03/octopus.py -- --fit <decoded.obj>`. Задание Tripo — `01a238d6-1fed-7d81-939b-a77e58e4c1bf`.

## Архив прежней формы и редактирование муфт

Продольный профиль лба и рельеф боков внешней головы перенесены с модели
Tripo `../Tripo/Bathyal-head.glb` (задача `01a238bc-522d-7e8e-a40f-9e93e4231504`).
В `../Tripo/Bathyal-head-sections.npz` записаны 37 поперечных сечений по
72 точки. Для повторного снятия сечений декодируйте GLB через `../Tripo/decode.mjs`,
затем запустите Blender с `-P ../Tripo/bow_mantle_transfer.py -- <путь к OBJ>`.
Для обычной художественной правки откройте ключ **Fitted bathyal anatomy** в Blender.

Голова редактируется в `../Nereid-exterior.blend`, сцена **Bow creature - living muscle relief**. Ключ **Fitted bathyal anatomy** содержит увеличенную мантию. **Revision 02 anatomy** сохраняет предыдущую форму для сравнения. У входа кормления начало роста привязано к сечению z = 19 м исходного FBX. Изменения формы и существующего слоя **Bathyal pigmentation** публикуются командой `--publish-bow-skin` из [руководства по корпусу](../README.md). Цвет нижней поверхности, полос и волны кормления задают материалы `Nereid_CreatureSkin`, `Nereid_CreatureDark`, `Nereid_CreatureGill` и `Saddle tendon`.

В той же книге Blender есть сцена **Bow load paths and bulkhead packing**. В ней доступны две вилки крепления и разборный сальник трубопровода. Для переноса правок запустите из корня проекта:

```powershell
blender -b Tools/NereidRedesign/Exterior/Nereid-exterior.blend -S "Bow load paths and bulkhead packing" --python-exit-code 1 -P Tools/NereidRedesign/Exterior/blender_source.py -- --publish-edits
```

В остановленной игровой сцене вызовите **RAID → NEREID → Bow → Fit mantle braces and bulkhead glands**. Вилки входят в ближний и дальний LOD. Муфты устанавливаются на обеих сторонах трёх действующих проходок. При перемещении трубы или переборки повторите команду, чтобы пересчитать посадку. Радиус и направление берутся у фактической линии. Пункт **Check mantle and pipe fittings** проверяет шесть муфт, штатные сокеты, дыхание и веки. Параметры потока и формы кривой доступны на существующем **Nereid Pipe Route**.

Проверка Blender выполняется командой:

```powershell
blender -b Tools/NereidRedesign/Exterior/Nereid-exterior.blend --python-exit-code 1 -P Tools/NereidRedesign/Exterior/Bow03/verify.py
```

В файле `camera-marks.json` сохранены две исходные точки для проверки из глаз водолаза. Первая показывает нос, плечо существа и крепления. Вторая направлена на трубопровод рядом с переборкой переработки.
