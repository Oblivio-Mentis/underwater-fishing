# Рыбы и хищники

В этой папке лежат 13 исходных GLB из Tripo Studio. Каждый содержит скелет, веса вершин и исходные карты цвета, нормалей и поверхности. Пары задач модели и рига сохранены в `tripo-tasks.json`.

В Unity откройте `Assets/_Game/Fishing/TripoFauna/Resources/TripoFauna` и выберите префаб вида. Материал `Skin.mat`, скелетная сетка `Swim.asset` и сетка для дальних стай `Shoal.asset` лежат в папке соответствующего вида. Цвет и интенсивность свечения настраиваются в материале. Параметр `Body Scale` в `Atmosphere settings` меняет размер атакующих в игре. Размеры угря, морской ловушки и дикого кракена находятся в профиле `ThreatTuning` соответствующей локации.

## Обновление модели из GLB

1. Распакуйте геометрию командой `node decode_fauna.mjs source.glb decoded.glb`. Скрипт лежит в `Tools/DefenseCreatures` и использует пакеты `@gltf-transform/core`, `@gltf-transform/extensions` и `meshoptimizer`.
2. Запустите `blender -b --python-exit-code 2 --python prepare_fauna.py -- decoded.glb prepared SpeciesName`. Укажите имя существующего вида. Скрипт применяет ориентацию для Unity, извлекает карты и готовит облегчённую сетку стаи.
3. В Unity выберите **RAID → Art → Import prepared Tripo fauna** и укажите папку `prepared`. Импорт обновляет сетки, материалы и префабы для видов, найденных в папке. При повторном импорте ручные правки этих ресурсов будут перезаписаны.
