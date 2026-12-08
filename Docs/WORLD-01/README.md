# WORLD-01 — Seabed Salvage System

## Реализация

На первой процедурной локации сервер размещает до 240 небольших находок; жёсткий максимум настройки — 300. Каждая находка выдаёт ровно одну единицу biomass, chitin, scrap или electronics непосредственно в `TeamProgress.Treasury`. Инвентарь, клеть, резервуар, переработчики, статистика рыбы и кормление не используются.

### Генерация и контакт с грунтом

- `SeabedSalvagePlan` использует отдельный `ReefRandom` stream `64217` и не меняет `ReefLayout` или его fingerprint.
- Целевое распределение — 60% одиночных, 30% групп по 2–3 и 10% тематических находок. Кандидаты резервируются отдельно для групп, интересных мест и одиночных объектов, а физический отбор выполняется по целевым квотам. Недостаток допустимых точек компенсируется другими категориями.
- В seed 424242 размещено 240 находок: 134 одиночные, 83 групповые и 23 тематические. Открытые участки дна сохраняются; независимые группы разнесены минимум на 8 м, близкие предметы внутри группы — на 1.8–4 м.
- Тип ресурса зависит от `ReefLayout`: открытое дно, kelp, rock, shells/bone gardens, wrecks и stations. Веса доступны в Inspector.
- Сервер рассматривает ограниченный oversampling до 64 проходов кандидатов и не ослабляет физические проверки ради заполнения квоты.
- Размещение выполняется после готовности `ProceduralReef.Bed`. Центр и четыре опорные точки с учётом реальных размеров Mesh и yaw проходят raycast только на главном потоке. Проверяются наклон, перепад высот, `OverlapBox`, граница течения, корпус подлодки, клеть и swim lanes.
- Pivot каждой модели находится у нижней границы. Объект выравнивается по нормали, получает yaw 0–360°, scale 0.85–1.2 и погружение 0.02–0.07 м.

### Серверная синхронизация и сбор

`SeabedSalvageActor` — статичный локальный `MonoBehaviour` с простым `BoxCollider`, без `NetworkObject`, `NetworkTransform`, `Rigidbody` и собственного `Update`. Mesh и Material общие, дальность отображения контролирует `ProceduralReef`.

Только сервер выбирает позиции и выполняет физические проверки. Клиенты получают компактные `SeabedSalvageRecord` через `SyncList`: ID слота и экземпляра, поколение, ресурс, вариант, позицию, поворот и масштаб. Полный набор трансформаций не включается в периодический snapshot прогресса.

`UiContext` использует существующий raycast и клавишу E. `RequestCollect` отправляет только ID экземпляра в ServerRpc `RaidWorld` без требования владения. Сервер проверяет отправителя, текущую глубину, authoritative actor, поколение слота, состояние игрока, дистанцию и raycast по `AimDirection`. Одновременные и задержанные запросы не могут начислить ресурс дважды или собрать новый экземпляр по старому ID.

После успешной транзакции объект удаляется через изменение `SyncList`. `ObserversRpc` воспроизводит VFX и существующий звук ровно один раз на пире. Неудачные RPC, загрузка, late join и возрождение эффект не запускают.

### Возрождение

Собранный слот остаётся в сохранении неактивным и получает случайный таймер 120–180 секунд. `TickSeabedSalvageRespawn()` вызывается рядом с `TickCoastSalvage()`, но работает с интервалом 2 секунды, создаёт не более двух находок за проверку и выполняет до 20 попыток размещения на слот.

Новая позиция не привязана к прежней: минимальное удаление — 12 м. Сервер учитывает всех `DiverMotor.ServerDivers`, минимальную дистанцию 35 м, дистанцию видимости 60 м, `AimDirection` и перекрытие статичной геометрией. Также используются `ReefHabitats.CanArrive()` и повторный placement resolver. При неудаче попытка переносится на 10 секунд.

При возрождении поколение увеличивается:

`world01.v2:{seed}:1:{slotId}:{generation}`

Новый экземпляр появляется без вспышки, звука, частиц, падения или изменения масштаба. Смена дня/ночи, глубины и повторная генерация рифа не создают новый полный набор.

### Сохранение

`TeamProgress.CurrentSchema` обновлена до 17. Для каждого слота сохраняются позиция, поворот, масштаб, вариант, ресурс, активность, поколение и оставшееся время возрождения. После загрузки таймеры продолжаются с сохранённого значения; время вне игры не выдаёт ресурсы.

Схема 16 и старые кампании получают пустой список V2-слотов. `collectedSeabedSalvage` сохраняется только для совместимости с V1 и больше не растёт. Казна, revision и состояние слота изменяются одной транзакцией через `SaveTransaction`; при ошибке записи выполняется rollback.

## Ассеты

Обновлены существующие 16 Mesh-ассетов с сохранением GUID через `EditorUtility.CopySerialized`. Каждый вариант содержит 500–1500 треугольников и использует общий vertex-color material с существующим underwater reef shader.

- Chitin: `CH-01 Broken Crab Shell`, `CH-02 Shell Cluster`, `CH-03 Shed Carapace`, `CH-04 Chitin Plates`.
- Biomass: `BM-01 Tangled Kelp`, `BM-02 Organic Deposits`, `BM-03 Dead Marine Growth`, `BM-04 Organic Remains`.
- Electronics: `EL-01 Broken Circuit Board`, `EL-02 Damaged Sensor`, `EL-03 Electronic Module`, `EL-04 Control Panel Fragment`.
- Scrap: `MT-01 Twisted Metal Plates`, `MT-02 Broken Pipes`, `MT-03 Mechanical Components`, `MT-04 Structural Debris`.

Геометрия включает полые сегменты и повреждённые края хитина, изогнутые листья и пористые наросты, платы и открытые корпуса электроники, деформированные пластины, трубы со стенками и промышленные профили. Добавлены локальные полости, коррозия, обрастание и осевший песок через vertex colors.

`CollectVFX.prefab` содержит два одноразовых Particle System: 8 мягких облаков и 14 мелких частиц. Используются burst, world simulation, size/color/velocity/rotation over lifetime и специализированный прозрачный URP-шейдер. Пул на 8 эффектов переиспользует объекты; постоянных Particle System на находках нет. Оттенок слегка зависит от ресурса.

Настройки: `Assets/_Game/World/Resources/SeabedSalvage/Tuning.asset` и `Definition.asset`.

## Основные файлы

- `Assets/_Game/Progression/World/SeabedSalvagePlan.cs` — детерминированные кандидаты.
- `Assets/_Game/Progression/World/SeabedSalvageTuning.cs` — популяция, контакт и возрождение.
- `Assets/_Game/World/Salvage/SeabedSalvagePlacement.cs` — физическая проверка основания.
- `Assets/_Game/World/Salvage/SeabedSalvageRecord.cs` — компактная сетевая запись.
- `Assets/_Game/World/Salvage/SeabedSalvageActor.cs` — локальный объект и наведение.
- `Assets/_Game/World/Salvage/SeabedSalvageVfxPool.cs` — пул эффектов сбора.
- `Assets/_Game/Systems/RaidWorld.SeabedSalvage.cs` — серверный lifecycle, сбор и возрождение.
- `Assets/_Game/Progression/TeamProgress.SeabedSalvage.cs` — транзакция и валидация слотов.
- `Assets/_Game/World/Salvage/Editor/` — авторинг, валидация, галерея и запись VFX.
- `Tools/WORLD01/Run-SeabedTrial.ps1` — повторяемый LAN-прогон.

## Проверки и кадры

- Seed 424242: 240 активных находок; 134 одиночные, 83 групповые, 23 тематические.
- VFX-прогон подтверждает четыре фактических сбора и записывает 48 кадров с частотой 12 fps.
- `Docs/WORLD-01/gallery/` — все 16 моделей на 2, 5 и 10 м, обзорные листы `contacts-2m.jpg`, `contacts-5m.jpg`, `contacts-10m.jpg` и сравнение `before-after.jpg`.
- `Docs/WORLD-01/vfx-frames/` — покадровая запись четырёх сборов; `Docs/WORLD-01/collection-vfx.mp4` — короткое видео.

- `Raid.Tests.SeabedSalvageTests`: 9/9, включая 10 seed, повторяемость, точную единицу, повторный и устаревший RPC, rollback, save/load, миграцию и исключение трансформаций из snapshot.
- Общий EditMode: 306/308. Два прежних падения относятся к `CrewProgressTests.FiveRealStationsUnlockPersonalVitalsAndSeparateReturnAndDispatchLessons` и `FishLessonTests.FailureHasFullYellowAndIrreversibleRedIntervals`; их код не изменялся.
- Asset validation: 16/16 meshes, размеры, pivots, 500–1500 треугольников, уникальные FishNet ID и отсутствие NetworkObject/Rigidbody на находках.
- Editor Play Mode: одиночное начисление, повторный RPC, неизменные fish/feeding, немедленное сохранение, запрет дистанционного сбора и сбора через стену — пройдено.
- Windows QA build: успешно.
- Windows LAN: хост и три клиента одновременно запросили одну кучку; начислена ровно одна единица. Удаление исходной записи, сохранение таймера, появление generation 1 с новой позицией и late join подтверждены на всех пирах.
- Отдельно проверен регрессионный случай различия campaign seed и pinned placement seed: транзакция использует seed фактического размещения и не отклоняет корректный instance ID.
