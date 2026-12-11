# RAID UI Polish V2 · отчёт по изменениям

**10 декабря 2026 г.** Windows x64 собран из текущего состояния ветки `integration/raid-integrated-main`. [Игровой клиент](../Builds/FishOrBeFished-2026-12-10-UI-Polish-V2/FishOrBeFished.exe) · [ZIP для второго игрока](../Builds/FishOrBeFished-2026-12-10-UI-Polish-V2.zip).

| Этап | Результат |
|---|---|
| Приоритет | На чтение квоты отведено 6 секунд; количество зависит от состава команды и уже скормленной рыбы. После первого улучшения можно показать отсчёт в состоянии ожидания. Первые 7 минут начинают идти при выходе в море на следующий заплыв. Убраны обе ветки магнита, покупочное уведомление «Аварийная муфта» и статус микрофона в интерфейсе. PTT и функциональные настройки голоса сохранены. |
| 09 | Нажатие по рабочему монитору открывает экран с обычным курсором. Входной клик изолирован от покупки. Карточка покупается одним кликом, граф поддерживает перетаскивание и масштабирование. Сервер проверяет станцию и право покупки. Обычный возврат мяча Гошей ждёт выхода из меню; попадание чужим мячом сохраняет игровую реакцию. |
| 10 | Стрелка указывает на край экранного элемента или группы, учитывает safe area, подпись и кнопку выхода. Размер шеврона стабилен; меняется свечение. Для цели за препятствием предусмотрен краевой указатель. |
| 11 | Карточки 340 × 222, отдельные зоны названия, эффекта, цены и статуса. Нулевые материалы скрыты. Командные улучшения получили холодный синий акцент. |
| 12 | Рельеф, стороны света, подлодка, игроки и живые контакты используют одну проекцию. Напарники и подлодка за границей остаются на окружности. Вне радиуса рыбы и противники скрываются. На радар попадают до 64 ближайших рыб, выбор при равной дальности стабилен. |
| 13 | Единый источник Steam-имени для HUD, экипажа и подписей над моделями. Обновление зависит от persona и авторизованной identity. Локальный запасной вариант «Игрок N». Подпись скрыта за стеной и за пределами 22 м, затухание начинается с 18 м. |
| 14 | HP и O₂ по отдельности включают красное предупреждение при значении строго ниже 20%. Виден даже пустой индикатор. Период пульса 1,1 с; уменьшенное движение оставляет постоянный цвет. Критическая строка имеет приоритет поверх панели и затемнения. |
| 15 | Один образец каждого вида в витрине. Локальный заголовок меняется при наведении. Прозрачность уменьшена только у стекла через свойство renderer. Командные ограничения на число активных приборов, сохранённый предел 400 и общий запрет второй открытой сети сняты. Личный карман, занятость рук, размещение и вместимость улова проверяются отдельно. Оплаченный заказ привязан к серийному номеру и владельцу; посылка зачисляется после доставки. Совместимые старые стеки зарядов распределяются по доступным карманам, остаток сохраняется в правах выдачи. Дополнительные приборы после исследования выдаются без новой платы, заряд сохраняет цену пополнения. |
| 16 | Подготовлены задание на модель и риг и план подключения. В обоих закреплена композиция пожирания носа подлодки. Платная генерация, получение нового FBX и его интеграция в этот этап не входили. |

**Числа дерева.** Скриншот с цифрами недоступен. По текущим единицам положительные процентные бонусы получили +40/+80/+160%, ограниченные снижения — 12/24/48%. У секунд, метров и количества предметов собственные значения, в частности +1/+2/+4 кармана. Полный каталог приложен в списке файлов.

**Проверки.** При подготовке V2 были просмотрены исходники, diff, префабы и прежние журналы. Прогон 08 предшествует этим изменениям (12 из 12 EditMode-тестов). По запросу на игровой билд выполнены импорт и сборка Windows x64. Исправлены две оборванные строки YAML у вендингового автомата, после чего Unity загрузила префаб. Сборка завершилась с 0 ошибок и 8 предупреждениями. Целостность ZIP проверена. Игру, Play Mode и тесты для V2 не запускали. [Итог сборки](../Logs/UI-Polish-V2-build.txt) · [Запись прогона 08](../Logs/manual-coop-08-01aee65a.json).

## Что проверить вручную в билде V2

1. **Обучение вдвоём.** Отдельно у хоста и гостя купить первое улучшение, остаться на борту дольше пяти секунд, прочитать обе подсказки, выйти из шлюза и засечь начало 07:00. Сверить квоту при разном составе.
2. **Терминал.** Проверить короткий клик, отпускание входного клика над карточкой, drag, scroll, недоступную покупку, Esc и кнопку закрытия. Пусть Гоша принесёт мяч, пока открыт терминал, затем другой игрок попадёт мячом в пользователя терминала.
3. **HUD.** На двух соотношениях сторон проверить длинное название, несколько ресурсов в цене, границу подсветки и стрелку к двери за стеной. Пройти HP и O₂ через 21%, 20%, 19% и 0% с открытым терминалом, при наблюдении и в режиме уменьшенного движения.
4. **Радар и имена.** Хост и клиент поворачиваются на четверть оборота, смотрят вертикально, плывут боком и назад, пересекают радиус. Посмотреть на косяк до и после вылова. Проверить длинный Steam-ник, смену ника, одинаковые имена, отключённый голос, стену между игроками, поздний вход и локальный fallback.
5. **Автомат и сохранения.** Навести прицелы двух игроков на разные образцы. Заказать два динамита, занять слот во время полёта, оборвать соединение после оплаты и повторно получить посылку. Сопоставить слоты, цену и экземпляры после загрузки.
6. **Четыре игрока.** Два дуэта одновременно раскрывают две сети, пересекают один косяк и складывают сети. Установить два рыбососа рядом, передать один, частично выгрузить улов и переподключиться. Сопоставить серийные номера и удостовериться, что одна рыба учтена единожды.
7. **Кракен.** После поставки рига отдельно выполнить приёмку из двух документов, включая узнаваемый захват носа, независимость восьми цепочек, веки, кормление, плевок и LOD.

## Изменённые и добавленные файлы

Пути ниже относятся к этому пакету. Служебные логи, сцена и посторонние изменения рабочего каталога сюда не включены.

**Assets/Resources**

[TUT-01.asset](../Assets/Resources/TUT-01.asset)

**Assets/_Game/Data/ExpeditionModels**

[Technology Dispenser.prefab](../Assets/_Game/Data/ExpeditionModels/Technology%20Dispenser.prefab)

**Assets/_Game/Factory**

[DiverSuitVisual.cs](../Assets/_Game/Factory/DiverSuitVisual.cs), [ShipConsole.cs](../Assets/_Game/Factory/ShipConsole.cs)

**Assets/_Game/Fishing**

[FishActor.Lines.cs](../Assets/_Game/Fishing/FishActor.Lines.cs), [TechCrewTrial.Fleet.cs](../Assets/_Game/Fishing/TechCrewTrial.Fleet.cs), [TechCrewTrial.Parcels.cs](../Assets/_Game/Fishing/TechCrewTrial.Parcels.cs)

**Assets/_Game/Nereid**

[NereidShipScreens.cs](../Assets/_Game/Nereid/NereidShipScreens.cs)

**Assets/_Game/Player**

[DiverMotor.Life.cs](../Assets/_Game/Player/DiverMotor.Life.cs)

**Assets/_Game/Progression/Resources**

[ProgressionV6.json](../Assets/_Game/Progression/Resources/ProgressionV6.json)

**Assets/_Game/Progression/Resources/Technology**

[catalog.json](../Assets/_Game/Progression/Resources/Technology/catalog.json)

**Assets/_Game/Progression**

[SkillTreeDefinition.cs](../Assets/_Game/Progression/SkillTreeDefinition.cs), [TeamProgress.Skills.cs](../Assets/_Game/Progression/TeamProgress.Skills.cs), [TeamProgress.TechInventory.cs](../Assets/_Game/Progression/TeamProgress.TechInventory.cs), [TeamSave.cs](../Assets/_Game/Progression/TeamSave.cs), [TechRig.cs](../Assets/_Game/Progression/TechRig.cs)

**Assets/_Game/Systems**

[InventionVendorDisplay.cs](../Assets/_Game/Systems/InventionVendorDisplay.cs), [RaidWorld.Gosha.cs](../Assets/_Game/Systems/RaidWorld.Gosha.cs), [RaidWorld.IndustrialTrial.cs](../Assets/_Game/Systems/RaidWorld.IndustrialTrial.cs), [RaidWorld.InventionInventoryTrial.cs](../Assets/_Game/Systems/RaidWorld.InventionInventoryTrial.cs), [RaidWorld.InventionPlacement.cs](../Assets/_Game/Systems/RaidWorld.InventionPlacement.cs), [RaidWorld.InventionRack.cs](../Assets/_Game/Systems/RaidWorld.InventionRack.cs), [RaidWorld.Inventions.Nets.cs](../Assets/_Game/Systems/RaidWorld.Inventions.Nets.cs), [RaidWorld.NetSchools.cs](../Assets/_Game/Systems/RaidWorld.NetSchools.cs), [RaidWorld.Skills.cs](../Assets/_Game/Systems/RaidWorld.Skills.cs), [RaidWorld.Tutorial.cs](../Assets/_Game/Systems/RaidWorld.Tutorial.cs), [RaidWorld.VendingInput.cs](../Assets/_Game/Systems/RaidWorld.VendingInput.cs), [RaidWorld.VendingParcels.cs](../Assets/_Game/Systems/RaidWorld.VendingParcels.cs), [RaidWorld.cs](../Assets/_Game/Systems/RaidWorld.cs), [TechRigShell.Dispenser.cs](../Assets/_Game/Systems/TechRigShell.Dispenser.cs)

**Assets/_Game/Tests/EditMode**

[ManualUpgradeTests.cs](../Assets/_Game/Tests/EditMode/ManualUpgradeTests.cs), [ProgressionV6Tests.cs](../Assets/_Game/Tests/EditMode/ProgressionV6Tests.cs), [TechInventoryTests.cs](../Assets/_Game/Tests/EditMode/TechInventoryTests.cs)

**Assets/_Game/Tests/EditMode/Technology**

[TechnologyTests.cs](../Assets/_Game/Tests/EditMode/Technology/TechnologyTests.cs)

**Assets/_Game/UI/Overhaul/Editor**

[UiPrefabAuthoring.ConsoleLayout.cs](../Assets/_Game/UI/Overhaul/Editor/UiPrefabAuthoring.ConsoleLayout.cs), [UiPrefabAuthoring.Refinement.cs](../Assets/_Game/UI/Overhaul/Editor/UiPrefabAuthoring.Refinement.cs), [UiPrefabAuthoring.SkillArt.cs](../Assets/_Game/UI/Overhaul/Editor/UiPrefabAuthoring.SkillArt.cs)

**Assets/_Game/UI/Overhaul/Hud**

[CrewNameplates.cs](../Assets/_Game/UI/Overhaul/Hud/CrewNameplates.cs), [CrewNameplates.cs.meta](../Assets/_Game/UI/Overhaul/Hud/CrewNameplates.cs.meta), [DiveInstruments.Layout.cs](../Assets/_Game/UI/Overhaul/Hud/DiveInstruments.Layout.cs), [DiveInstruments.cs](../Assets/_Game/UI/Overhaul/Hud/DiveInstruments.cs), [HudCrewIndicator.cs](../Assets/_Game/UI/Overhaul/Hud/HudCrewIndicator.cs), [ProcessingReceiptHud.cs](../Assets/_Game/UI/Overhaul/Hud/ProcessingReceiptHud.cs), [UiText.ContextActions.cs](../Assets/_Game/UI/Overhaul/Hud/UiText.ContextActions.cs), [UiText.Hud.cs](../Assets/_Game/UI/Overhaul/Hud/UiText.Hud.cs)

**Assets/_Game/UI/Overhaul**

[InstrumentFrame.cs](../Assets/_Game/UI/Overhaul/InstrumentFrame.cs), [PlayerDisplayNames.cs](../Assets/_Game/UI/Overhaul/PlayerDisplayNames.cs), [PlayerDisplayNames.cs.meta](../Assets/_Game/UI/Overhaul/PlayerDisplayNames.cs.meta), [ReticleBoardInput.cs](../Assets/_Game/UI/Overhaul/ReticleBoardInput.cs), [UiContext.cs](../Assets/_Game/UI/Overhaul/UiContext.cs), [UiRoot.cs](../Assets/_Game/UI/Overhaul/UiRoot.cs), [UiSkillNodeView.cs](../Assets/_Game/UI/Overhaul/UiSkillNodeView.cs), [UiText.cs](../Assets/_Game/UI/Overhaul/UiText.cs)

**Assets/_Game/UI/Overhaul/Menu**

[MenuView.cs](../Assets/_Game/UI/Overhaul/Menu/MenuView.cs), [PauseReview.cs](../Assets/_Game/UI/Overhaul/Menu/PauseReview.cs), [SettingsPage.Voice.cs](../Assets/_Game/UI/Overhaul/Menu/SettingsPage.Voice.cs)

**Assets/_Game/UI/Overhaul/Prefabs**

[HudView.prefab](../Assets/_Game/UI/Overhaul/Prefabs/HudView.prefab), [SkillNode.prefab](../Assets/_Game/UI/Overhaul/Prefabs/SkillNode.prefab), [SkillTreeView.prefab](../Assets/_Game/UI/Overhaul/Prefabs/SkillTreeView.prefab)

**Assets/_Game/UI/Overhaul/Terminal**

[SkillGraphPan.cs](../Assets/_Game/UI/Overhaul/Terminal/SkillGraphPan.cs), [SkillPurchaseButton.cs](../Assets/_Game/UI/Overhaul/Terminal/SkillPurchaseButton.cs), [SkillTreeView.Technology.cs](../Assets/_Game/UI/Overhaul/Terminal/SkillTreeView.Technology.cs), [SkillTreeView.cs](../Assets/_Game/UI/Overhaul/Terminal/SkillTreeView.cs)

**Assets/_Game/UI/Tutorial**

[TutorialAcceptance.Layout.cs](../Assets/_Game/UI/Tutorial/TutorialAcceptance.Layout.cs), [TutorialAcceptance.cs](../Assets/_Game/UI/Tutorial/TutorialAcceptance.cs), [TutorialConfig.cs](../Assets/_Game/UI/Tutorial/TutorialConfig.cs), [TutorialDirector.Stations.cs](../Assets/_Game/UI/Tutorial/TutorialDirector.Stations.cs), [TutorialDirector.cs](../Assets/_Game/UI/Tutorial/TutorialDirector.cs), [TutorialDisplay.cs](../Assets/_Game/UI/Tutorial/TutorialDisplay.cs), [TutorialFocus.cs](../Assets/_Game/UI/Tutorial/TutorialFocus.cs), [TutorialHighlights.cs](../Assets/_Game/UI/Tutorial/TutorialHighlights.cs)

**Docs**

[KRAKEN-01_Tripo_Model_And_Rig_Brief.md](KRAKEN-01_Tripo_Model_And_Rig_Brief.md), [KRAKEN-01_Unity_Integration_Plan.md](KRAKEN-01_Unity_Integration_Plan.md), [RAID_UI_Polish_V2_Report.md](RAID_UI_Polish_V2_Report.md)
