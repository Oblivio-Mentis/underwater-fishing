# Носовая мантия и муфты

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
