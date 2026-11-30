# NEREID • Литая арматура и приборы

[Образцы материалов и деталей](Catalog/FoundrySamples.png) · [Слесарный верстак](Catalog/CalibrationEquipment.png) · [Пульт мостика](Catalog/WatchConsole.png) · [Арматура пасти](Catalog/ContainmentIronwork.png)

В `Catalog/NereidMachinery.blend` у каждого из 20 модулей своя сцена и одноимённая коллекция. Внутри коллекции корпус, подвижная губка, ходовой винт или приборная шкала доступны как отдельные меши с собственными центрами вращения. Метр Blender соответствует метру префаба Unity. В vessel координаты отсека масштабируются его родительским Transform. Исходный физический образец семи деталей сохранён отдельно в `Catalog/CastSamples.blend`. Рендеры каталога выполнены в Blender. Кадры игрового освещения снимаются на борту действующей сцены.

| Семейство | Коллекции в исходнике |
| --- | --- |
| Обшивка, пол, проходки | PressureBay, ServiceDeck, DeckSill, DoggedHatch, CableRace, SplitSaddle, VaultHaunch |
| Зал и резервуар | ContainmentQuadrant, GraftTrunnion, TankPrism |
| Мастерская | CalibrationBench, PressureVise, HarpoonFieldstrip, PartsLocker, BenchLoadRecorder |
| Рубка | HelmWing, PilotSeat, SoundingRepeater, CourseRepeater |
| Общие приборы | PressureDial, MonitorCoaming, GuardLamp |

У модулей общие материалы URP в `Assets/_Game/Nereid/Redesign/Revision02/Interior/Palette`. Например, CastEdge отвечает за шлифованную кромку, BootRubber — за тёмную резину, HandleOchre — за рабочие рукоятки, GaugeGlaze — за приборное стекло. Каждый FBX имеет явные соответствия материалам Unity. Список деталей, используемых материалов и фактических треугольников после модификаторов содержится в [каталоге моделей](Catalog/Modules.json).

## Редактура художником

1. Для перестановки в Unity выберите комнату под `NEREID | Industrial outfitting 02`, затем экземпляр конкретного модуля. Open Prefab открывает отдельную сборку с вложенным FBX. Положение креплений, палитра и работающие источники света доступны в Inspector.
2. Для новой формы откройте `Catalog/NereidMachinery.blend`, выберите сцену детали в верхней строке Blender и нужный меш в Outliner. В мастерской это, например, `PressureVise → FixedJaw`. Измените сетку в Edit Mode и сохраните исходник. Три маленьких Empty задают начало, лицевую сторону и верх импортируемой детали. Сохраняйте их положение.
3. Выполните из корня проекта следующую команду со своим путём к Blender. Она обновляет один выбранный FBX. Unity повторно импортирует его с прежним GUID, общими материалами и ссылками из префабов.

```powershell
$art = "Tools/NereidRedesign/Interior02"
$models = "Assets/_Game/Nereid/Redesign/Revision02/Interior/Models"
& blender -b "$art/Catalog/NereidMachinery.blend" --python-exit-code 2 -P "$art/publish.py" -- --module PressureVise --output $models
```

`Bake missing industrial module prefabs` в меню NEREID/Redesign создаёт только отсутствующие обёртки. `NereidIndustrialInterior02.Install(vessel)` один раз ставит композицию в остановленной сцене после монтажа действующих терминалов. При повторном вызове сохраняются ручные перемещения. Обычная компиляция C# не вызывает монтаж. `author.py` и библиотека профилей документируют способ изготовления первичного эталона; обычная публикация работает с сохранённым художником blend-файлом.

## Проверка Blender → Unity

Первая команда делает внешнюю копию тисков с расширенной на 48 % неподвижной губкой. Вторая импортирует исходный экземпляр, заменяет его в том же временном asset-пути изменённым FBX и измеряет меши в Unity. Результат и хэши двух FBX записываются в `UnityReimport.json`. Для команды Unity используйте закрытую копию проекта и версию редактора из ProjectSettings.

```powershell
$proof = "$env:TEMP/Nereid-Jaw-Reimport"
& blender -b "$art/Catalog/NereidMachinery.blend" --python-exit-code 2 -P "$art/publish.py" -- --proof --output $proof
& Unity -batchmode -noaudio -quit -projectPath (Get-Location).Path -executeMethod Raid.Nereid.Editor.NereidIndustrialReimport02.Verify -industrial-proof-dir $proof -industrial-proof-images -logFile "$proof/unity.log"
```

[Отчёт проверенного импорта](Catalog/UnityReimport.json) содержит размер неподвижной губки до и после, размеры соседней детали, четыре меша, пять общих материалов и GUID временного объекта. Две фотографии показывают одинаковую проекцию Unity Preview до и после замены FBX. [Исходная геометрия](Catalog/UnityJawBefore.png) · [Расширенная губка](Catalog/UnityJawAfter.png).
