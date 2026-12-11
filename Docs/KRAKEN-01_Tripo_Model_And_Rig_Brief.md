# KRAKEN-01 · Модель и риг для Tripo

## Задание художнику

Кракен **пожирает нос подлодки**. Носовые листы исчезают между тканями пасти и мантии, щупальца тянут корпус внутрь, складки сдавлены у металла. Эту сцену должно быть легко прочесть с игровой камеры даже в паузе анимации. Поставляется одно отдельное животное, пригодное для посадки на существующий корабль. В нейтральной позе для риггинга восемь щупалец разведены веером. Посадочную позу с захватом корпуса сохранить отдельно.

### Масштаб и опоры

| Ориентир | Основание для работы |
|---|---|
| Габарит исходного силуэта | В локальных осях старого экспорта X/Y/Z примерно **34,17 × 30,03 × 52,91 м** включая конечности и пищевод. Это разности min/max из отчётов экспорта. Капсула игрового водолаза имеет высоту **1,80 м** и радиус **0,35 м**. |
| Глаза | Авторинг прежних поз задаёт центры радужек около (−5,45; 11,04; 33,97) и (6,31; 11,38; 34,56) в координатах модели. Использовать для сравнения высоты и читаемости. |
| Размер головы и мантии | Предлагаемое увеличение линейных размеров основных масс **на 30%**. Толщину прибавлять с внешней и верхней стороны. Сечение стыка с глоткой, восемь опор, обзор панорамного стекла и проходимый маршрут к шлюзу определяют границы увеличения. |
| Ширина носа между боковыми комингсами | Примерно **29 м** между финальными точками правой и левой направляющих захвата по X. Это привязка к конкретным металлическим накладкам. |
| Допустимое движение | На металле фиксированы подушки кончиков. Свободный участок между основанием и контактом может изгибаться наружу от корпуса. Внутренность рубки, переднее остекление, шлюз и объём броска рыбы остаются свободны на всём цикле движения. |

В карте GRIPS восемь направляющих и нормали. По порядку это правое плечо, левое плечо, нижняя передняя опора, правый и левый нижние комингсы, правый и левый носовые зажимы, левый подбородок с килем. Размеры отдельных групп новой модели художник фиксирует после экспорта в нейтральной позе. [Карта опор](../Tools/NereidRedesign/Exterior/Bow03/hull_grip.py) · [Габариты прежнего экспорта](../Assets/_Game/Nereid/Art/Creature/Nereid_BowCreature_ExportCheck.json) · [Глаза](../Assets/_Game/Nereid/Editor/NereidCreaturePoses.cs) · [Водолаз](../Assets/_Game/Prefabs/Diver.prefab)

### Виды для постановки

- Общий вид захваченного корабля и крупный план сопряжения рта с корпусом передавать художнику вместе. Это архивные игровые ракурсы разных итераций. Финальный хват сверять по текущим GRIPS и рабочей сцене. [Корпус снаружи](RAID-011/Submarine-Rebuild/C06-complete-creature-exterior.png) · [Вход кормления с палубы](RAID-011/Submarine-Rebuild/C05-real-feeding-living-mouth.png)
- Для обсуждения силуэта доступны старые отдельные виды спереди и сбоку. Для контрольного вида сверху использовать ортографическую проекцию текущей модели в исходной сцене Blender. Сохранённой современной съёмки сверху в комплекте нет. [Спереди](../art/nereid-creature/preview_front.png) · [Сбоку](../art/nereid-creature/preview_side.png) · [Камеры постановки](../Tools/NereidRedesign/Exterior/Bow03/camera-marks.json)

## Geometry prompt · English

> Create a game-ready low-poly abyssal kraken for a cold, industrial underwater co-op game. Its role is to swallow the bow of a large submarine. Design a broad muscular oral collar that can wrap continuously around the captured hull, a heavy pear-shaped mantle pressing over the bow, and eight powerful arms able to brace on the shoulders, both lower sides and the keel and pull the vessel inward. Use a faceted dark blue-grey hide, restrained wet highlights, a readable lighter underside, sparse paired suction cups and two large inset eyes with distinct upper and lower fleshy eyelids. Make the head and mantle about thirty percent bulkier than the supplied reference while preserving the mouth opening. Deliver the animal alone in a neutral rigging pose, all eight arms separated from base to tip, gently curved, with clear silhouettes and enough loops for bends. Keep the oral opening and throat continuous. Give the lids enough topology to fully cover each eye. Allocate detail to the silhouette, bending zones and face. Provide clean UVs, consistent normals, a stable root and separable eye surfaces.

**Negative prompt**

> Extra or missing arms, fused or crossing limbs in the bind pose, humanoid limbs, rigid tube arms, disconnected suckers, decorative horns, tiny noisy spikes, exposed eyeballs without lids, glowing closed eyelids, floating teeth, duplicate faces, baked submarine, rocks, stand, seabed, text, water effects or background.

## Rig handoff · English

> Supply one non-humanoid root, body and head controls, and eight independent continuous deform chains, one per arm. Aim for 6–10 deform joints per long arm. Demonstrate independent base, middle and tip bending on every chain, including the two arms bracing under the hull. Preserve volume at the web and keep each sucker bound to its own arm. Provide independent weighted eyelids or left/right blink blend shapes with open, half-closed and fully closed states. Specify the actual exported root, axes, units, bind pose, chain order, lid controls and material slots. Include rig and weights in the FBX. Supply a separate neutral pose and, if authored, a hull-grip pose and optional idle/blink clips. Show all eight arms bending and both lids sealing over the eyes.

Перед платной задачей определить цену одной модели и одного риггинга по доступному тарифу, согласовать общий лимит и сохранить ID задач. После проверки совместимости использовать подходящий non-humanoid тип, например octopod. Стандарт Unity Humanoid предназначен для двуногих. Автоматический риг требует проверки фактических цепочек и век. При дефекте записать сторону, сустав, позу и скрин, передать на корректировку того же ассета. [Tripo Auto Rig](https://developers.tripo3d.ai/en/docs/animations-rig)

**Комплект передачи** — исходный результат Tripo и его ID, FBX с мешем, скелетом, bind pose и весами, текстуры с названиями каналов, карта реальных костей и век, перечень клипов и единицы. Включить rig при экспорте и animation при наличии клипов. GLB допустим как дополнительная копия. [Tripo Export & DCC](https://www.tripo3d.ai/product-doc/studio/export-and-integration/export-dcc)

**Ручная приёмка после получения.** Посадить модель на существующий нос рядом с водолазом. Проверить силуэт снаружи и с палубы, все восемь опор, каждую цепочку отдельно и оба глаза на 0/50/100% закрытия. Свет радужки полностью перекрыт закрытым веком. При одновременных idle, моргании и глотке металл остаётся в захвате, отверстие для рыбы доступно, крайние позы сохраняются при смене дистанции. [План подключения и совместного плейтеста](KRAKEN-01_Unity_Integration_Plan.md)
