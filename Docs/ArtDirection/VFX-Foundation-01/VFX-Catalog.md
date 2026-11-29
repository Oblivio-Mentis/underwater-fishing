# Каталог VFX

105 событий и семейств. Полный CSV содержит источники, реализации, привязанные ресурсы и настройки. Обозначение existing означает инвентаризацию прежнего эффекта. Статус reworked относится к изменённому представлению конкретного события. Ссылки на галереи представляют группы. Для устройств WaterLibrary показывает импульс из общей библиотеки. Архивные кадры Гоши, крабов и интерфейса показывают контекст события в предыдущем билде. Индивидуальная съёмка текущей версии указана в карте сценариев.

[Каталог CSV](VFX-Catalog.csv) · [Происхождение ресурсов и лицензии](../../THIRD_PARTY.md) · [Шейдеры и прямые потребители](ShaderInventory.csv) · [Сериализованные компоненты](SerializedVFX.csv) · [Вызовы и деформации в исходниках](RuntimeVFX.csv)

Предыдущий аудит насчитывал 64 шейдерных файла и 201 текстовое совпадение. В этом срезе в Assets найдено 65 шейдеров, включаемых файлов и графов, 137 сериализованных записей и 404 совпадений в коде игры и её инструментов. Поиск шире и включает шейдерные блоки параметров, источники света, деформацию, камеры и инстансинг. Запись компонента в префабе или ссылка в коде сама по себе не подтверждает его воспроизведение.

## Water

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| WATER-01 | **Micro bubbles.** Изредка при сильном движении или дыхании, подъём и слабый поперечный дрейф | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L42) | new |
| WATER-02 | **Bubble burst.** Короткая группа у выстрела, попадания или рта | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L42) | new |
| WATER-03 | **Bubble stream.** Порционная подача из регулятора или клапана, отрыв в мировом пространстве | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L42) | new |
| WATER-04 | **Large air pockets.** Редкие большие воздушные полости при сбросе и заполнении | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L42) | new |

## Turbulence

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| TURBULENCE-01 | **Tail wash.** Направленная полоса с затуханием после гребка | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L42) | new |
| TURBULENCE-02 | **Pressurized jet.** Вытесненная вода покидает край сопла или мантию | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L42) | new |

## Silt

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| SILT-01 | **Bottom fines.** Выброс при близости подходящей поверхности, проверка коллайдера и нормали | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L49) | new |

## Energy

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| ENERGY-01 | **Field arcs.** Локальная дуга вокруг контакта | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L42) | new |

## Mechanical

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| MECHANICAL-01 | **Metal strike.** Краткий скол в пространстве поверхности при механическом контакте | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L42) | new |

## Organic

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| ORGANIC-01 | **Ink veil.** Короткий тёмный след от отрыва присоски | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L42) | new |

## Impact

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| IMPACT-01 | **Surface dimple.** Небольшое видимое смещение в месте удара | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L42) | new |

## Feedback

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| FEEDBACK-01 | **Capture ripple.** Локальный сигнал успешного действия или выдачи | [WaterFx.cs](../../../Assets/_Game/VFX/Water/WaterFx.cs#L42) | new |

## Ocean

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| OCEAN-01 | **Океан и вид через стекло.** Переход сухой камеры, окна и наружной воды, меняется видимость | [UnderwaterLook.Ocean.cs](../../../Assets/_Game/Factory/UnderwaterLook.Ocean.cs#L213) | existing |
| OCEAN-02 | **Глубина, туман и поверхность.** Дальность, направление взгляда и горизонт определяют оттенок | [UnderwaterLook.Ocean.cs](../../../Assets/_Game/Factory/UnderwaterLook.Ocean.cs#L51) | existing |
| OCEAN-03 | **Кромка у маски.** Линия воды пересекает камеру шлюза | [WaterlineLens.cs](../../../Assets/_Game/Nereid/WaterlineLens.cs#L45) | existing |
| OCEAN-04 | **Блики на грунте и лучи.** Высота, тень и три просвета над отмелью | [NereidReef.cs](../../../Assets/_Game/Nereid/NereidReef.cs#L24) | existing |
| OCEAN-05 | **Плавающая взвесь.** Плотность по глубине и расстоянию до зарослей | [NereidWaterLife.cs](../../../Assets/_Game/Nereid/NereidWaterLife.cs#L182) | existing |
| OCEAN-06 | **Листья в течении.** Движение от течения и прохода тела в ближней зоне | [NereidWaterLife.cs](../../../Assets/_Game/Nereid/NereidWaterLife.cs#L182) | existing |
| OCEAN-07 | **Разлёт мелких косяков.** Особи расходятся вдоль траектории хищника | [NereidDecorativeShoals.cs](../../../Assets/_Game/Nereid/NereidDecorativeShoals.cs#L128) | existing |

## Player

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| PLAYER-01 | **Выдох и гребки.** Локальный подводный выдох и импульсы плавания | [UnderwaterLook.cs](../../../Assets/_Game/Factory/UnderwaterLook.cs#L32) | reworked |
| PLAYER-02 | **Движение корпуса и рук.** Скорость шага или гребка, рука поддерживает упор | [DiverStride.cs](../../../Assets/_Game/Factory/DiverStride.cs#L35) | existing |
| PLAYER-03 | **Фонарь и видимость частиц.** Свет владельца в толще и на дне | [UnderwaterLook.Ocean.cs](../../../Assets/_Game/Factory/UnderwaterLook.Ocean.cs#L80) | existing |
| PLAYER-04 | **Подводный удар и оптика.** Экранная волна приходит по расстоянию до взрыва | [NereidFeedingCameraImpulse.cs](../../../Assets/_Game/Nereid/NereidFeedingCameraImpulse.cs#L33) | existing |
| PLAYER-05 | **Крен от кормления и удара.** Короткая отдача в камере при подтверждённом контакте | [NereidFeedingCameraImpulse.cs](../../../Assets/_Game/Nereid/NereidFeedingCameraImpulse.cs#L110) | existing |

## Fishing

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| FISHING-01 | **Иглорыба.** Быстрый боковой изгиб, отставание хвоста | [CatchFishModel.cs](../../../Assets/_Game/Fishing/CatchFishModel.cs#L138) | reworked |
| FISHING-02 | **Фонарная рыба.** Движение плавников и ограниченный органический свет | [CatchFishModel.cs](../../../Assets/_Game/Fishing/CatchFishModel.cs#L138) | reworked |
| FISHING-03 | **Щетинник.** Тяжёлый разгон и нарастание изгиба перед рывком | [CatchFishModel.cs](../../../Assets/_Game/Fishing/CatchFishModel.cs#L138) | reworked |
| FISHING-04 | **Парусный скат.** Выраженный ход крыла и разворот диска | [CatchFishModel.cs](../../../Assets/_Game/Fishing/CatchFishModel.cs#L138) | reworked |
| FISHING-05 | **Анимация сопротивления.** HookShock, Lateral, SurgeWindup, Surge, Weakened и LastEscape | [CatchFishModel.Presentation.cs](../../../Assets/_Game/Fishing/CatchFishModel.Presentation.cs#L1) | reworked |
| FISHING-06 | **Хвостовые импульсы.** Изменение движения анимированной поверхности и усилия | [FishActor.Fx.cs](../../../Assets/_Game/Fishing/FishActor.Fx.cs#L22) | reworked |
| FISHING-07 | **Рывок и боковая турбулентность.** Событие тяги и боковой ход вместо постоянной мутной оболочки | [FishActor.Fx.cs](../../../Assets/_Game/Fishing/FishActor.Fx.cs#L22) | reworked |
| FISHING-08 | **Взвесь под уловом.** Вода над мягким грунтом в зоне действия брюха | [FishActor.Fx.cs](../../../Assets/_Game/Fishing/FishActor.Fx.cs#L22) | reworked |
| FISHING-09 | **Наконечник в изгибающемся теле.** Позиция по деформированному треугольнику для каждого гарпуна | [HarpoonContact.cs](../../../Assets/_Game/Fishing/HarpoonContact.cs#L50) | reworked |
| FISHING-10 | **Выстрел и полёт болта.** Болт из ствола, направленное короткое возмущение | [HarpoonShotFx.cs](../../../Assets/_Game/Factory/HarpoonShotFx.cs#L127) | reworked |
| FISHING-11 | **Попадание по поверхности.** Вода, живая рыба и твёрдая поверхность получают разные импульсы | [HarpoonShotFx.cs](../../../Assets/_Game/Factory/HarpoonShotFx.cs#L303) | reworked |
| FISHING-12 | **Провис, катушка и натяг.** Кабель связывает рукоять с конкретной точкой контакта | [HarpoonShotFx.cs](../../../Assets/_Game/Factory/HarpoonShotFx.cs#L344) | reworked |
| FISHING-13 | **Освобождение и обрыв.** Отдача и отскок свободного конца при потере цели | [HarpoonShotFx.cs](../../../Assets/_Game/Factory/HarpoonShotFx.cs#L331) | reworked |
| FISHING-14 | **Поимка, захват рукой.** Переход к удерживаемому улову и затухание борьбы | [DiveHands.cs](../../../Assets/_Game/Factory/DiveHands.cs#L332) | reworked |
| FISHING-15 | **Рыба в руках напарника.** Поза сетевой модели удерживает улов в руках | [DiverSuitVisual.cs](../../../Assets/_Game/Factory/DiverSuitVisual.cs#L298) | existing |
| FISHING-16 | **Падение на грунт.** Брошенный предмет имеет отображение и положение по сетевому состоянию | [RaidWorld.DroppedItems.cs](../../../Assets/_Game/Systems/RaidWorld.DroppedItems.cs#L204) | existing |
| FISHING-17 | **Оседание тушек и обводка.** Пассивная поза тушки и белая кромка вблизи | [RaidWorld.BlastFish.cs](../../../Assets/_Game/Systems/RaidWorld.BlastFish.cs#L142) | reworked |
| FISHING-18 | **Перенос погибшей рыбы.** Признак смерти сохраняется в манифесте и попадает в представление резервуара | [WetCargoShoal.cs](../../../Assets/_Game/Fishing/WetCargoShoal.cs#L429) | reworked |
| FISHING-19 | **Клеть, аквариум, разгрузка.** Отдельные особи, индивидуальные позы и движение приёмки | [WetCargoShoal.cs](../../../Assets/_Game/Fishing/WetCargoShoal.cs#L128) | reworked |
| FISHING-20 | **Дрейф погибшего хищника.** Пассивные позы челюстей и плавников на маршруте и в аквариуме | [WetPredatorRagdoll.cs](../../../Assets/_Game/Fishing/WetPredatorRagdoll.cs#L89) | existing |

## Coop

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| COOP-01 | **Второй гарпун.** Две независимые точки приложения на одной сетевой рыбе | [FishActor.Lines.cs](../../../Assets/_Game/Fishing/FishActor.Lines.cs#L1) | reworked |
| COOP-02 | **Хват и страховка.** Второй водолаз удерживает ведущего, при освобождении состояние снимается | [HarpoonTool.cs](../../../Assets/_Game/Fishing/HarpoonTool.cs#L1) | reworked |
| COOP-03 | **Хват рукой и передача грузов.** Визуальная поза рук другого участника в сети | [DiverSuitVisual.cs](../../../Assets/_Game/Factory/DiverSuitVisual.cs#L283) | existing |
| COOP-04 | **Язык и помощь пленнику.** Обхват в точке захвата, освобождение после разрыва связи | [SquidTongueView.cs](../../../Assets/_Game/Threats/SquidTongueView.cs#L76) | reworked |
| COOP-05 | **Общий подъём и предметы.** Участники и лебёдка показаны физическими линями | [RigFishingLines.cs](../../../Assets/_Game/Systems/RigFishingLines.cs#L22) | existing |

## Nereid

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| NEREID-01 | **Шлюз, створки и уровень.** Фазы затопления и осушения задают створки и кромку | [NereidAirlock.cs](../../../Assets/_Game/Nereid/NereidAirlock.cs#L311) | existing |
| NEREID-02 | **Шлюз, струя, брызги, слив.** Более редкий выброс и крупные карманы воздуха под поднимающейся водой | [AirlockWaterVfx.cs](../../../Assets/_Game/Nereid/AirlockWaterVfx.cs#L136) | reworked |
| NEREID-03 | **Давление на насосе.** Вода движется через рабочий патрубок | [PressureTransferFlow.cs](../../../Assets/_Game/Nereid/PressureTransferFlow.cs#L122) | existing |
| NEREID-04 | **Тросы, клеть и привод.** Цикл лебёдки, механизм, индикатор груза | [NereidCargoDavit.cs](../../../Assets/_Game/Nereid/ShipRebuild/Transit/NereidCargoDavit.cs#L51) | existing |
| NEREID-05 | **Касание клети о дно.** Осадок в месте посадки | [CargoLandingSilt.cs](../../../Assets/_Game/Nereid/CargoLandingSilt.cs#L73) | existing |
| NEREID-06 | **Приём улова и аэрация.** Аэрация на разгрузке от источника, вода отделяется от объекта | [NereidVfx.cs](../../../Assets/_Game/Nereid/NereidVfx.cs#L21) | reworked |
| NEREID-07 | **Рыба в трубах.** Позиции по профилю трубопровода и зерну улова | [FactoryVisuals.RouteMotion.cs](../../../Assets/_Game/Factory/FactoryVisuals.RouteMotion.cs#L154) | existing |
| NEREID-08 | **Вода в трубах и выход.** Струя по контуру трубы и выброс на конце | [PipeInteriorWater.cs](../../../Assets/_Game/Nereid/ShipRebuild/Transit/PipeInteriorWater.cs#L178) | existing |
| NEREID-09 | **Завихрение и подача к пасти.** Локальная воронка на входе и разгон по магистрали | [FactoryVisuals.RouteMotion.cs](../../../Assets/_Game/Factory/FactoryVisuals.RouteMotion.cs#L64) | existing |
| NEREID-10 | **Конвейер и шестерни.** Стадия переработки вращает привод и меняет позу рыбы | [FactoryVisuals.cs](../../../Assets/_Game/Factory/FactoryVisuals.cs#L151) | existing |
| NEREID-11 | **Фрагменты переработки.** Выброс от соприкосновения улова с шестернями | [FactoryVisuals.TransferEffects.cs](../../../Assets/_Game/Factory/FactoryVisuals.TransferEffects.cs#L141) | existing |
| NEREID-12 | **Посылка из автомата.** Предмет физически вылетает и перемещается к рукам | [RaidWorld.VendingParcels.cs](../../../Assets/_Game/Systems/RaidWorld.VendingParcels.cs#L1) | existing |
| NEREID-13 | **Маркировка, рабочие фары.** Наружный объём прожектора следует за светильником | [NereidPracticalBeam.cs](../../../Assets/_Game/Nereid/NereidPracticalBeam.cs#L33) | existing |

## Kraken

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| KRAKEN-01 | **Дыхание и органика.** Независимые слои челюстей, глотки и щупалец | [NereidCreatureMotion.cs](../../../Assets/_Game/Nereid/NereidCreatureMotion.cs#L40) | existing |
| KRAKEN-02 | **Проглатывание.** Капли в пасти и воздушный карман только в воде | [NereidFeedingReaction.cs](../../../Assets/_Game/Nereid/NereidFeedingReaction.cs#L189) | reworked |
| KRAKEN-03 | **Выдох, вода и рыгание.** Меньше белой взвеси и капель на импульсе | [NereidFeedingReaction.cs](../../../Assets/_Game/Nereid/NereidFeedingReaction.cs#L203) | reworked |
| KRAKEN-04 | **Пламя после заряда.** Языки пламени следуют серверной фазе выдоха | [KrakenFlameFx.cs](../../../Assets/_Game/Nereid/KrakenFlameFx.cs#L27) | existing |

## Defense

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| DEFENSE-01 | **Купол роя и глаза.** Облачные группы, дальние силуэты и свечение глаз | [DefenseAtmosphereView.cs](../../../Assets/_Game/Nereid/DefenseAtmosphere/DefenseAtmosphereView.cs#L351) | existing |
| DEFENSE-02 | **Подход волны.** Переход из стаи в модель атакующего | [DefenseAtmosphereView.cs](../../../Assets/_Game/Nereid/DefenseAtmosphere/DefenseAtmosphereView.cs#L258) | existing |
| DEFENSE-03 | **Сигнализация и прожекторы.** Сиренные огни и направление лучей к подходу | [NereidDefenseLighting.cs](../../../Assets/_Game/Nereid/DefenseShield/NereidDefenseLighting.cs#L49) | existing |
| DEFENSE-04 | **Касание щита и труб.** Локальное свечение рядом с трубой и присоской | [DefenseFieldView.cs](../../../Assets/_Game/Nereid/DefenseShield/DefenseFieldView.cs#L197) | existing |
| DEFENSE-05 | **Удар по щиту.** Положение и нормаль из поверхности, выброс только на свежем ударе | [ThreatDirector.DefenseFeel.cs](../../../Assets/_Game/Threats/ThreatDirector.DefenseFeel.cs#L12) | reworked |
| DEFENSE-06 | **Пробой и восстановление.** Разрыв поля, мерцание, возврат оболочки | [DefenseFieldView.cs](../../../Assets/_Game/Nereid/DefenseShield/DefenseFieldView.cs#L218) | existing |
| DEFENSE-07 | **Приоритетная цель.** Опасная рыба отмечается в нужной фазе | [DefenseSignal.cs](../../../Assets/_Game/Threats/DefenseSignal.cs#L79) | existing |

## Creatures

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| CREATURES-01 | **Сталкер, скрытное скольжение.** Ход хвоста создаёт импульс при фактическом перемещении | [ReefStalkerView.cs](../../../Assets/_Game/Nereid/ReefStalkerView.cs#L34) | reworked |
| CREATURES-02 | **Сталкер, укус.** Изменение BiteSequence отрабатывает у пасти | [ReefStalkerView.cs](../../../Assets/_Game/Nereid/ReefStalkerView.cs#L34) | reworked |
| CREATURES-03 | **Таранщик.** Напор перед головой и реальное место удара по полю | [ThreatDirector.DefenseFx.cs](../../../Assets/_Game/Threats/ThreatDirector.DefenseFx.cs#L99) | reworked |
| CREATURES-04 | **Прилипала.** Контакт на щите, деформация и чернила при отрыве | [ThreatDirector.DefenseFx.cs](../../../Assets/_Game/Threats/ThreatDirector.DefenseFx.cs#L1) | reworked |
| CREATURES-05 | **Вор.** Водяной импульс у захваченного улова, след на вывозе | [ThreatDirector.DefenseFx.cs](../../../Assets/_Game/Threats/ThreatDirector.DefenseFx.cs#L99) | reworked |
| CREATURES-06 | **Кальмар.** Сифон, движение эмиссии с кончиком языка, хват и освобождение | [ThreatDirector.DefenseFx.cs](../../../Assets/_Game/Threats/ThreatDirector.DefenseFx.cs#L99) | reworked |

## Inventions

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| INVENTIONS-01 | **Динамит, фитиль.** Свет и искры у фитиля привязаны к установленному заряду | [FisheryEffects.cs](../../../Assets/_Game/Systems/FisheryEffects.cs#L11) | existing |
| INVENTIONS-02 | **Динамит, подводный взрыв.** Локальная вспышка, волна, отдельные карманы воздуха и осадок у дна | [FisheryEffects.cs](../../../Assets/_Game/Systems/FisheryEffects.cs#L50) | reworked |
| INVENTIONS-03 | **Рыбосос.** Воронка с вращением, поступление рыбы и локальный знак выгрузки | [RaidWorld.Inventions.IndustryView.cs](../../../Assets/_Game/Systems/RaidWorld.Inventions.IndustryView.cs#L54) | reworked |
| INVENTIONS-04 | **Невод.** Увод кромки сети на развёртывании и натяг между участниками | [RigFishingLines.cs](../../../Assets/_Game/Systems/RigFishingLines.cs#L22) | reworked |
| INVENTIONS-05 | **Рыбная ловушка.** Локальное возмущение при изменении наполнения | [TechRigShell.Water.cs](../../../Assets/_Game/VFX/Inventions/TechRigShell.Water.cs#L14) | reworked |
| INVENTIONS-06 | **Акустический манок.** Поочерёдный импульс из двух излучателей работающего манка | [TechRigShell.Water.cs](../../../Assets/_Game/VFX/Inventions/TechRigShell.Water.cs#L14) | reworked |
| INVENTIONS-07 | **Пузырьковый загон.** Четыре выпускных сопла кольца, пузырьки всплывают самостоятельно | [TechRigShell.Water.cs](../../../Assets/_Game/VFX/Inventions/TechRigShell.Water.cs#L14) | reworked |
| INVENTIONS-08 | **Завеса между генераторами.** Подтверждённая рабочая пара выпускает отдельные всплывающие порции вдоль промежутка между корпусами | [IndustryFeed.cs](../../../Assets/_Game/Systems/IndustryFeed.cs#L127) | reworked |
| INVENTIONS-09 | **Рыбная ферма.** Заселение и сбор сопровождаются локальной реакцией воды | [TechRigShell.Water.cs](../../../Assets/_Game/VFX/Inventions/TechRigShell.Water.cs#L14) | reworked |
| INVENTIONS-10 | **Ловушка на монстров.** Закрывающийся механизм, движение улова и импульс захлопывания | [TechRigShell.cs](../../../Assets/_Game/Systems/TechRigShell.cs#L305) | reworked |
| INVENTIONS-11 | **Переносная лебёдка.** Трос к цели и воздух от нагруженного барабана | [RigFishingLines.cs](../../../Assets/_Game/Systems/RigFishingLines.cs#L22) | reworked |
| INVENTIONS-12 | **Магнитный сборщик.** Импульс от концов полюсов во время притягивания | [TechRigShell.Water.cs](../../../Assets/_Game/VFX/Inventions/TechRigShell.Water.cs#L14) | reworked |
| INVENTIONS-13 | **Кислородная станция.** Клапаны выпускают воздух при уменьшении запаса | [TechRigShell.Water.cs](../../../Assets/_Game/VFX/Inventions/TechRigShell.Water.cs#L14) | reworked |
| INVENTIONS-14 | **Подводный робот.** Вода отделяется у двух двигателей при движении | [TechRigShell.Water.cs](../../../Assets/_Game/VFX/Inventions/TechRigShell.Water.cs#L14) | reworked |
| INVENTIONS-15 | **Пневмопочта.** Смена transit запускает направленный импульс из трубы | [TechRigShell.Water.cs](../../../Assets/_Game/VFX/Inventions/TechRigShell.Water.cs#L14) | reworked |
| INVENTIONS-16 | **Установка и подтверждение.** Призрак на разрешённой поверхности | [RaidWorld.InventionPlacement.cs](../../../Assets/_Game/Systems/RaidWorld.InventionPlacement.cs#L1) | existing |

## Gosha

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| GOSHA-01 | **Плавание и работа.** Поиск, движение в воде, находка и возвращение к грузу | [GoshaView.Work.cs](../../../Assets/_Game/Nereid/GoshaView.Work.cs#L16) | reworked |
| GOSHA-02 | **Ласка, игра и перенос.** Поза головы и тела реагирует на состояние компаньона | [GoshaView.cs](../../../Assets/_Game/Nereid/GoshaView.cs#L135) | existing |
| GOSHA-03 | **Домик и склад.** Размещение принесённых предметов в убежище | [GoshaView.Den.cs](../../../Assets/_Game/Nereid/GoshaView.Den.cs#L1) | existing |

## Crabs

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| CRABS-01 | **Выход крабов, перенос, уход в расщелину.** Группа переносит конкретную тушку, грунт взлетает при выкопке | [CrabHaulVisual.cs](../../../Assets/_Game/Nereid/CrabHaulVisual.cs#L105) | reworked |

## UI

| ID | Эффект и событие | Реализация | Статус |
|---|---|---|---|
| UI-01 | **Дуга натяжения.** Направление и запас натяга без изменения камеры | [LineTensionArc.cs](../../../Assets/_Game/UI/Overhaul/Hud/LineTensionArc.cs#L22) | existing |
| UI-02 | **Рывок и критический натяг.** Край экрана и показания катушки | [FishingPullEdges.cs](../../../Assets/_Game/UI/Overhaul/Hud/FishingPullEdges.cs#L11) | existing |
| UI-03 | **Урон и риск.** Края экрана, дыхание и предупреждение | [HudWarningEdges.cs](../../../Assets/_Game/UI/Overhaul/Hud/HudWarningEdges.cs#L11) | existing |
| UI-04 | **Рейд и захват.** Сигналы команде при атаке и пленении | [HudDefenseSignals.cs](../../../Assets/_Game/UI/Overhaul/Hud/HudDefenseSignals.cs#L36) | existing |
| UI-05 | **Переработка и награда.** Поступление материала отражается после транзакции | [ProcessingReceiptHud.cs](../../../Assets/_Game/UI/Overhaul/Hud/ProcessingReceiptHud.cs#L97) | existing |
| UI-06 | **Покупка навыка и отклик монитора.** Отметки и переход состояния под центральным прицелом | [SkillBoardPaint.cs](../../../Assets/_Game/UI/Overhaul/Terminal/SkillBoardPaint.cs#L1) | existing |
