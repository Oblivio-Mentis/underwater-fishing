# AUDIO-01 · Реестр для звукорежиссёра

Откройте **Assets → _Game → World → Resources → WorldSoundBank**. В строке с ID события укажите клип. В развороте строки доступны gain, диапазон pitch, дистанции, приоритет, число экземпляров и параметры среды. Кнопка **Empty clip slots** оставляет незаполненные строки. Банк использует шину SFX. Приоритет Unity находится в диапазоне от 0 до 255, меньшие числа важнее. Поле **far** задаёт радиус 3D-источника в метрах. Внутренние 2D-фоны используют коэффициент среды у слушателя.

**READY** — триггер и клип есть. **NEED CLIP** — достаточно назначить файл. **NEED IMPLEMENTATION** — требуется программная привязка. **N/A** — механика отсутствует. Для строк основной таблицы место назначения — поле **Clip** одноимённого ID в WorldSoundBank. Все места вызова указаны относительно `Assets/_Game`.

| ID / слот банка | Событие | Триггер в игре | Тип | Радиус, м | Приоритет | Статус | Клип |
|---|---|---|---|---:|---:|---|---|
| WaterBed | Мир, подводный фон | World/Audio/WorldSoundPool.LateUpdate | 2D Loop | — | 180 | READY | waterBed |
| DiverBreath | Напарник, дыхание | WorldSoundPool, живой водолаз в воде | 3D Loop | 11 | 132 | READY | regulator |
| HarpoonWake | Гарпун, вытеснение воды | Fishing/HarpoonTool.ShotVisualObservers | 3D OneShot | 20 | 90 | READY | rushingWater |
| FishTug | Рыба, рывок | Fishing/FishActor.Fx.PresentFx, TugSequence | 3D OneShot | 15 | 144 | READY | bodyWash |
| FieldImpact | Барьер, удар | Threats/ThreatDirector.DefenseFeel.PresentRaidPressure | 3D OneShot | 32 | 55 | READY | jawImpact |
| LockFlow | Шлюз, поток воды | Nereid/NereidAirlock, Flooding или Draining | 3D Loop | 15 | 160 | READY | bodyWash |
| PredatorWash | Сталкер, движение | Threats/ReefEncounterAudio.Present | 3D Loop | 16 | 96 | READY | bodyWash |
| PredatorRush | Сталкер, преследование | ReefEncounterAudio, переход Pursuit | 3D OneShot | 29 | 60 | READY | rushingWater |
| PredatorBite | Сталкер, укус | ReefEncounterAudio, BiteSequence | 3D OneShot | 29 | 46 | READY | jawImpact |
| PredatorCall | Зов и предупредительный рык хищника | ReefEncounterAudio и ThreatDirector.OceanTactics.OceanGrowlObservers. Рык следует за хищником. Одновременно слышны до трёх источников | 3D OneShot | 29 | 80 | READY | farCall |
| Winch | Лебёдка, подмотка | Fishing/HarpoonTool, флаг активной подмотки | 3D Loop | 17 | 118 | NEED CLIP | — |
| GoshaSwim | Гоша, плавание | Nereid/GoshaView, видимая модель в воде | 3D Loop | 10 | 170 | READY | bodyWash |
| GearWake | Снасти, вытеснение воды | Systems/RaidWorld.Inventions.Active.AnnounceRigPulse, cue 2 | 3D OneShot | 15 | 145 | READY | rushingWater |
| VendorDispatch | Раздатчик, выдача | Systems/InventionVendorDisplay.Dispense | 3D OneShot | 12 | 100 | NEED CLIP | — |
| SuitBreath | Игрок, дыхание в шлеме | WorldSoundPool, живой владелец в воде | 2D Loop | — | 150 | READY | regulator |
| FeedingWake | Организм NEREID, вода у пасти | Nereid/NereidFeedingReaction.PlaySwallow | 3D OneShot | 31 | 88 | READY | rushingWater |
| WaterlineCrossing | Игрок, пересечение поверхности | Nereid/WaterlineLens, смена среды у глаза | 3D OneShot | 7 | 130 | READY | rushingWater |
| DiverKick | Напарник, гребок ластами | Player/DiverMotor.LateUpdate, пройденная дистанция в воде | 3D OneShot | 14 | 135 | NEED CLIP | — |
| DeckStep | Напарник, шаг на палубе | DiverMotor.LateUpdate, пройденная дистанция внутри | 3D OneShot | 13 | 128 | NEED CLIP | — |
| DiverHurt | Игрок, получение урона | DiverMotor.LateUpdate, уменьшение Health | 3D OneShot | 20 | 70 | NEED CLIP | — |
| DiverDeath | Игрок, смерть | DiverMotor.LateUpdate, переход в IsDead | 3D OneShot | 28 | 58 | NEED CLIP | — |
| DiverRescue | Игрок, успешная помощь | Player/RescueTool.RescueShown | 3D OneShot | 20 | 75 | NEED CLIP | — |
| HarpoonFire | Гарпун, спуск механизма | HarpoonTool.ShotVisualObservers | 3D OneShot | 23 | 86 | NEED CLIP | — |
| HitOrganic | Гарпун, удар по рыбе/скафандру | ShotVisualObservers, Fish / Suit | 3D OneShot | 15 | 106 | NEED CLIP | — |
| HitMetal | Гарпун, удар по металлу | ShotVisualObservers, Metal | 3D OneShot | 21 | 102 | NEED CLIP | — |
| HitReef | Гарпун, удар по грунту/камню | ShotVisualObservers, Reef / Seabed | 3D OneShot | 18 | 112 | NEED CLIP | — |
| HitShield | Гарпун, удар по полю | ShotVisualObservers, Shield | 3D OneShot | 22 | 89 | NEED CLIP | — |
| HitGear | Гарпун, удар по мячу | ShotVisualObservers, Ball | 3D OneShot | 14 | 120 | NEED CLIP | — |
| LineStrain | Снасти, натяжение лески | HarpoonTool, реплицированное LineTension | 3D Loop | 15 | 122 | NEED CLIP | — |
| FishCaught | Рыба, поимка | FishActor.Fx.PresentFx, переход в Captured | 3D OneShot | 18 | 109 | NEED CLIP | — |
| FishFlee | Рыба, испуг | FishActor.Fx.PresentFx, передний фронт Startled | 3D OneShot | 14 | 140 | NEED CLIP | — |
| LineSlack | Рыба сходит, ослабление оснастки | FishActor.Fx.PresentFx, переход в Escaped | 3D OneShot | 17 | 113 | NEED CLIP | — |
| EelSwim | Угорь, движение | Nereid/NereidFauna.PresentEelOnly | 3D Loop | 14 | 141 | NEED CLIP | — |
| EelLunge | Угорь, атака | PresentEelOnly, EelPhase 2 | 3D Loop | 26 | 62 | NEED CLIP | — |
| FeedGulp | Организм NEREID, заглатывание | NereidFeedingReaction.PlaySwallow | 3D OneShot | 26 | 111 | NEED CLIP | — |
| FeedEnd | Организм NEREID, завершение кормления | NereidFeedingReaction.Burp | 3D OneShot | 31 | 87 | NEED CLIP | — |
| LockDoorDrive | Шлюз, механизм в движении | NereidAirlock, движение соответствующей створки | 3D Loop | 21 | 97 | NEED CLIP | — |
| LockSwitch | Шлюз, принятие команды на цикл | NereidAirlock, начало ClosingInner / ClosingOuter | 3D OneShot | 12 | 113 | NEED CLIP | — |
| FieldHum | Оборона, активный барьер | ThreatDirector.DefenseFeel, целое поле в активной фазе | 3D Loop | 24 | 158 | NEED CLIP | — |
| FieldBreak | Оборона, свежий пробой | ThreatDirector.DefenseFeel, переход breached | 3D OneShot | 32 | 49 | NEED CLIP | — |
| FieldRestore | Оборона, начало восстановления | ThreatDirector.DefenseFeel, переход в Recovery | 3D OneShot | 26 | 91 | NEED CLIP | — |
| StockStolen | Оборона, похищение из запаса | ThreatDirector.DefenseFeel, рост счётчика lost | 3D OneShot | 23 | 68 | NEED CLIP | — |
| GoshaStep | Гоша, шаг на палубе | GoshaView, фаза поступи | 3D OneShot | 10 | 158 | NEED CLIP | — |
| GoshaSetDown | Гоша, освобождение из рук | GoshaView, выход из Cradled | 3D OneShot | 11 | 141 | NEED CLIP | — |
| GoshaHarvest | Гоша, получение груза | Nereid/GoshaView.Work, рост Load | 3D OneShot | 15 | 138 | NEED CLIP | — |
| NetSpread | Сеть, начало растяжения | Systems/TechRigShell.Display, переход в netting | 3D OneShot | 13 | 134 | NEED CLIP | — |
| NetStrain | Сеть, натяжение | TechRigShell.Display, netting и progress | 3D Loop | 16 | 136 | NEED CLIP | — |
| CageClose | Клеть, механизм закрытия/освобождения | RaidWorld.Inventions.Active, импульс 3 | 3D OneShot | 17 | 120 | NEED CLIP | — |
| CageTug | Клеть, нагрузка/подъём | RaidWorld.Inventions.Active, импульс 4 | 3D OneShot | 17 | 124 | NEED CLIP | — |
| DryCabinBed | Мир, гул интерьера | WorldSoundPool, сухая доля в среде слушателя | 2D Loop | — | 187 | NEED CLIP | — |
| Processing | Судно, работа переработчика | Factory/FishRoutePresentation, активная партия переработки у дробилки | 3D Loop | 18 | 124 | NEED CLIP | — |
| FishDeposit | Судно, доставка из клети в резервуар | Fishing/WetCargoShoal, переход модели из клети в резервуар | 3D OneShot | 19 | 128 | NEED CLIP | — |

Поля PredatorProfile и InventionVendorDisplay.sound в ранее созданных объектах поддерживаются как резервные ссылки, если слот банка пуст. Пул клиента содержит 12 эмиттеров. Два доступны событиям с приоритетом ≤64. Если один тип опасности уже занял свой лимит экземпляров, новое срабатывание сменяет старейший экземпляр. У сухого помещения отдельное раннее отражение 29 мс. Среду шлюза задаёт фактическая поверхность воды; препятствия проверяются по коллайдерам NEREID и процедурного рифа.

### Интерфейс, музыка и стенд

| ID | Назначение клипа | Триггер | Тип | Радиус | Приоритет | Статус |
|---|---|---|---|---|---|---|
| UI.click | UI/Overhaul/Audio/UiSoundSet.asset → click (Menu touch) | UiSoundFeedback.OnPointerClick | 2D OneShot, UI | — | Общий UI-источник | READY |
| UI.hover, UI.press, UI.release | UiSoundSet → одноимённое поле | PointerEnter/Select, PointerDown, PointerUp | 2D OneShot, UI | — | Общий UI-источник | NEED CLIP |
| UI.dragStart, UI.dragEnd | UiSoundSet → одноимённое поле | BeginDrag, EndDrag | 2D OneShot, UI | — | Общий UI-источник | NEED CLIP |
| UI.open, UI.close | UiSoundSet → open / close | Открытие страниц MenuView / TerminalView, закрытие терминала | 2D OneShot, UI | — | Общий UI-источник | NEED CLIP |
| UI.error, UI.notification | UiSoundSet → error / notification | Ошибка/уведомление UiRoot.Toast, выдача ProcessingReceiptHud | 2D OneShot, UI | — | Общий UI-источник | NEED CLIP |
| Music.Score | UiAudioController.score (Pelagic nocturne) | UiAudioController.Start | 2D Loop, Music | — | 128 | READY |
| QA.Sweep | WorldAudioShowcase, процедурный сигнал 24 кГц | `-raid-audio-showcase`, управляемый стенд | 2D/3D Loop, SFX | 35 в 3D | 128 | READY |

### Отдельные задания на привязку

Ниже — идентификаторы для планирования. Указана область игры, в которой появится триггер; для этих строк ещё нет места назначения в инспекторе. Радиус и приоритет согласуются при подключении.

| Предлагаемый ID | Область | Требуемый триггер | Тип | Радиус / приоритет | Статус |
|---|---|---|---|---|---|
| SchoolPass | Fishing/FishActor | Проход целой стаи как единого источника | 3D OneShot | — / — | NEED IMPLEMENTATION |
| LineBreak | Fishing/FishActor.Lines | Подтверждённая причина схода «разрыв» отдельно от LineSlack | 3D OneShot | — / — | NEED IMPLEMENTATION |
| AttackerDetach, NightSpeciesCall | Threats/ThreatDirector.DefenseView | Звук по виду при отрыве и отдельный ночной зов | 3D OneShot | — / — | NEED IMPLEMENTATION |
| HullPropulsion | Nereid/NereidCreatureMotion | Движение и нагрузка судна отдельно от интерьерного фона | 3D Loop | — / — | NEED IMPLEMENTATION |
| LocalBubbles, ReefCurrent, KelpRustle | Nereid/NereidWaterLife и World/ProceduralReef | Ближайшие пространственные эмиттеры окружения | 3D Loop / OneShot | — / — | NEED IMPLEMENTATION |
| Music.Night, Music.Danger | UiAudioController | Переход музыкального состояния по фазе и угрозе | 2D Loop | — / — | NEED IMPLEMENTATION |

**DEMO-02.** Все трёхмерные строки используют Steam Audio HRTF на стереовыходе Windows x64. Пул назначает режим при выдаче слота. 2D остаются WaterBed, SuitBreath и DryCabinBed. Для VendorDispatch при недоступном пуле отдельный источник раздатчика получает ту же настройку при воспроизведении. Музыка и UI идут через UiAudioController, голос лобби и матча через VoicePlayback и его три дочерних PCM-слота. Численные результаты и протокол приведены в [DEMO-02](DEMO-02.md).

**Источники**. Именованные клипы мировых событий — существующие WAV из `Threats/ReefAudio`. Музыка и UI-тон — файлы проекта из `UI/Overhaul/Audio`; их создание описано в [MM-04](MM-04/Acceptance.md). Стенд синтезирует сигнал в памяти. В AUDIO-01-R1 внешние файлы не добавлялись.

**Проверка сцены.** Development Player записывает `-raid-acoustics-qa <абсолютный-путь-к-JSON>` в существующей папке. В отдельной локальной хост-сессии `-raid-acoustics-cycle` нажимает штатные панели для заполнения и осушения, затем возвращает водолаза на исходную позицию. `-raid-acoustics-stress` один раз нагружает пул реальными профилями и отдельно считает запуски критического эффекта. Для клиента достаточно первого флага. Поля requestedShots и audibleShots позволяют сравнить получение события выстрела и старт источника на каждом получателе. Последнее — технический счётчик старта, субъективная слышимость проверяется при прослушивании.
