# AUDIO-01 · Реестр звуков игры

Точки привязки приведены относительно `Assets/_Game`. В `World/Resources/WorldSoundBank.asset` каждому событию соответствует стабильный ID перечисления `WorldSound`. В инспекторе доступны клип, коэффициент, диапазон pitch, дистанции, приоритет, число экземпляров и параметры среды. При пустом клипе событие остаётся беззвучным.

| Категория | Событие / ID | Место привязки | Клип | Группа / профиль | Пространство | Статус | Источник |
|---|---|---|---|---|---|---|---|
| Игрок | Дыхание владельца / SuitBreath | World/Audio/WorldSoundPool, живой водолаз в воде | regulator | SFX, скафандр | 2D | wired | R |
| Напарник | Дыхание / DiverBreath | WorldSoundPool, реплика живого водолаза | regulator | SFX, 1,4–11 м | 3D loop | wired | R |
| Игрок | Пересечение границы вода/воздух / WaterlineCrossing | Nereid/WaterlineLens, переход глаза через поверхность | rushingWater | SFX | 3D, местный эффект | wired | R |
| Игрок | Гребки, ласты, шаги на палубе, урон, помощь и смерть | Player/DiverMotor, DiverMotor.Life | — | SFX | 3D | clip missing | — |
| Рыбалка | Вода за гарпуном / HarpoonWake | Fishing/HarpoonTool.ShotVisualObservers, принятый выстрел | rushingWater | SFX, 1,8–20 м | 3D | wired | R |
| Рыбалка | Механика выстрела, контакт по материалу, отцепление, разрыв | Fishing/HarpoonTool, Factory/HarpoonShotFx | — | SFX | 3D | clip missing | — |
| Рыбалка | Подмотка / Winch | Fishing/HarpoonTool, реплицированный флаг активной подмотки | слот Winch пуст | SFX, привязка к инструменту | 3D loop | clip missing | — |
| Рыбы | Вода при рывке / FishTug | Fishing/FishActor.Fx.PresentFx, смена TugSequence живой видимой рыбы | bodyWash | SFX, 1,8–15 м, максимум 2 | 3D | wired | R |
| Рыбы | Движение стаи, испуг, натяжение, поимка и сдача улова | Fishing/FishActor, FishActor.Fx; мокрый груз в Systems | — | SFX | 3D | clip missing | — |
| Сталкер | Движение / PredatorWash, начало преследования / PredatorRush | Threats/ReefEncounterAudio; визуальная реплика ThreatDirector | bodyWash, rushingWater | SFX, 2–16 / 2–29 м | 3D | wired | R |
| Сталкер | Укус / PredatorBite, дальний зов / PredatorCall | ReefEncounterAudio, BiteSequence и редкие местные вызовы | jawImpact, farCall | SFX, 2–29 м | 3D | wired | R |
| Хищники | Угорь, отдельные голоса видов, сигналы других ночных угроз | Nereid/NereidFauna.PresentEelOnly, Threats/ThreatDirector.DayNight | — | SFX | 3D | clip missing | — |
| Организм NEREID | Вода при заглатывании / FeedingWake | Nereid/NereidFeedingReaction.PlaySwallow, у пасти | rushingWater | SFX, 2–31 м | 3D | wired | R |
| Организм NEREID | Ход корпуса, кормление как отдельный органический звук, завершение цикла | Nereid/NereidCreatureMotion, NereidFeedingReaction | — | SFX | 3D | clip missing | — |
| Шлюз | Вода насоса / LockFlow | Nereid/NereidAirlock, состояния Flooding/Draining, у крыльчатки | bodyWash | SFX, 1,6–15 м | 3D loop | wired | R |
| Судно | Моторы, закрытие створок, кнопки, резервуар и переработка | Nereid/NereidAirlock, Systems/RaidWorld | — | SFX | 3D | clip missing | — |
| Судно | Выдача / VendorDispatch | Systems/InventionVendorDisplay.Dispense | сериализуемый sound; воспроизведение при наличии назначения | SFX, 1,2–12 м | 3D | clip missing при пустом sound | V |
| Оборона | Контакт с полем / FieldImpact | Threats/ThreatDirector.DefenseFeel.PresentRaidPressure, свежий удар или пробой | jawImpact | SFX, 2–32 м, приоритет 55 | 3D | wired | R |
| Оборона | Петля барьера, восстановление, отрыв атакующего, кража рыбы | Threats/ThreatDirector.DefenseView | — | SFX | 3D | clip missing | — |
| Гоша | Вода во время плавания / GoshaSwim | Nereid/GoshaView, движущаяся модель в воде | bodyWash | SFX, 1–10 м | 3D loop | wired | R |
| Гоша | Лапы на палубе, размещение, работа с добычей | Nereid/GoshaView.Work, Systems/RaidWorld.GoshaOrders | — | SFX | 3D | clip missing | — |
| Снасти | Смещение воды при сборе / GearWake | Systems/RaidWorld.Inventions.Active.AnnounceRigPulse, общий подтверждённый импульс 2 у сети/клетки/устройства | rushingWater | SFX, 1–15 м | 3D | wired | R |
| Снасти | Постановка, натяжение сети, механизмы клеток и ловушек | Systems/RaidWorld.Inventions.Nets и .Cage | — | SFX | 3D | clip missing | — |
| Мир | Подводный фон / WaterBed | WorldSoundPool, локальный слушатель | waterBed | SFX, изменяемый уровень в шлюзе | 2D loop | wired | R |
| Мир | Отдельные пузырьки, течения, растительность, интерьерный гул | Nereid/NereidWaterLife, World/ProceduralReef | — | SFX | 2D/3D | clip missing | — |
| UI | Нажатие; hover/drag/open/error/notification | UI/Overhaul/UiSoundFeedback, Audio/UiSoundSet.asset | Menu touch для click; остальные слоты набора пусты | UI | 2D | wired для click; clip missing для отдельных вариантов | M |
| Музыка | Фоновая петля | UI/Overhaul/UiAudioController.Start | Pelagic nocturne | Music | 2D loop | wired | M |
| Музыка | Ночь и опасность, отдельные переходы | UI/Overhaul/UiAudioController | — | Music | 2D | event missing | — |
| QA | Синтетический контрольный сигнал | World/Audio/WorldAudioShowcase | синтезируемый sweep 24 кГц | SFX | 2D/3D | wired в development | Q |

**Происхождение.** R — WAV из `Threats/ReefAudio` в существующем репозитории. Банк повторно использует воду, дыхание и удары для родственных событий. Условия отдельного распространения этих WAV в рамках AUDIO-01 не устанавливались. M — файлы из `UI/Overhaul/Audio`, создание музыки и тона описано в [MM-04](MM-04/Acceptance.md). V — сериализуемая ссылка существующего раздатчика; предыдущая проверка MM-04 использовала jawImpact. Q — контрольный сигнал генерирует код проекта. Новых сторонних записей и загрузок нет.

**Пространственная обработка.** В клиентском мире живут 12 переиспользуемых эмиттеров эффекта. У каждого 3D-профиля линейный rolloff Unity, сужается полоса высоких частот в воде. Попадание в объём шлюза учитывает текущий уровень воды относительно источника и слушателя. Внутри сухого помещения добавляется тихое отражение с задержкой 29 мс. Переход через стену и между средами меняет уровень и cutoff плавно, отдельно от дистанционного rolloff. Проверяется максимум один луч за кадр по коллайдерам NEREID и процедурного рифа. Приоритеты и радиусы — стартовый тюнинг до прослушивания. Вертикальная координата входит в позицию эмиттера; используется штатное стереопанорамирование Unity.

**Проверка направления.** В development build запустить локального хоста с `-raid-host -raid-audio-showcase`. После загрузки доступны sweep, орбита, высота, дальность, 2D/3D и сравнение профилей. Панель показывает число активных мировых эмиттеров. Положение создаваемой двери в реальной игре нужно проверять отдельно на шлюзе; переключатель стенда воспроизводит фильтр закрытой двери. Для автоматических прогонов проекта действует `-noaudio`.
