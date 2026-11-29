# Визуальные эффекты и звуковые ресурсы

| Группа | Реализованные эффекты | Основная точка настройки |
|---|---|---|
| Вода и риф | Туман, цвет по глубине, рассеяние, каустика, фонарь, вид через стекло, оптика на линии воды | UnderwaterLook, NereidReef.shader, NereidWaterColumn.hlsl, WaterlineLens |
| Шлюз | Водяная кромка, заполнение и слив, струи, брызги и пузырьки | NereidAirlock, LockSpray |
| Рыбалка | Траектория болта, трос, натяг, предупреждение о рывке, движение камеры, контур мёртвой рыбы | HarpoonShotFx, LineTensionArc, RaidFishOutline |
| Рейд | Дальний свет глаз, разные горизонты, подлёт атакующих, биение хвостов, следы взвеси | DefenseAtmosphereView, Silhouette, SuspendedCurrent |
| Щит | Живая триангуляция, свечение периметра труб, контакт присоски, импульсы, бегущий пробой и восстановление | DefenseFieldView, DefenseField.shader, ThreatDirector.DefenseFeel |
| Хищники | Таран, шлейфы, пузырьки, чернила, растяжение присоски, обёрнутый язык кальмара, красная опасность | ThreatDirector.DefenseFx, RemoraStretch, SquidTongueView, DefenseSignal |
| Динамит | Полёт, вспышка, волна, взвесь, деформация камеры, отлёт улова | FisheryEffects, RaidWorld.HandThrownCharge, NereidFeedingCameraImpulse |
| Кормление и пасть | Воронка, поток в трубах и на выходе, рыба на дуге, оптика пасти, огонь/отрыжка | NereidFeedingReaction, RaidWorld.KrakenCharge, FishFlow |
| Переработка | Позиции рыбы на конвейере, дёргание на входе, частицы переработки | FactoryVisuals, Nereid, FishFlow |
| Изобретения | Силуэт размещения, выброс и перелёт посылки, всасывание и индикация наполнения | TechRigShell, RaidWorld.Inventions |
| Спутник и риф | Реакции Гоши, взвесь и пузырьки, выкопка крабов, динамическая растительность и стаи | RaidWorld.CrabHauls, FisheryEffects, FishActor.Reef, NereidReef |
| Постобработка | Виньетка, bloom, градация экспозиции, импульсы повреждения, подводная видимость | UnderwaterLook, Volume, материалы URP |

[64 файла шейдеров и графов](Catalogs/effects-assets.csv) · [Компоненты VFX, линий и Volume](Catalogs/effects-components.csv) · [201 упоминание систем визуальных эффектов в исходниках](Catalogs/effects-runtime.csv)

Звуковая библиотека и её метаданные индексируются в общем реестре файлов. Наличие AudioClip в ассетах не доказывает вызов в игре. Привязанные AudioSource можно найти по типу компонента в [components.csv](Catalogs/components.csv). Скриншоты визуальных фаз рейда, рыбалки и реакций устройств входят в галерею UI.
