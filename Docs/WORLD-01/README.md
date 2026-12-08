# WORLD-01 — Seabed Salvage System

## Реализация

На первой процедурной локации сервер размещает до 80 небольших находок из целевых 80 (жёсткий максимум настроек — 100). Каждая находка выдаёт ровно одну единицу biomass, chitin, scrap или electronics непосредственно в `TeamProgress.Treasury`. Инвентарь, клеть, резервуар, переработчики, статистика рыбы и кормление не используются.

### Генерация

- `SeabedSalvagePlan` использует отдельный `ReefRandom` stream `64217` и не меняет `ReefLayout` или его fingerprint.
- Кандидаты распределяются как 60% одиночных, 30% в группах по 2–3 и 10% тематических около станций и обломков. Используются jittered spatial grid, минимальные дистанции и шум плотности.
- Тип ресурса зависит от `ReefLayout`: открытое дно, kelp, rock, shells/bone gardens, wrecks и stations. Веса вынесены в Inspector.
- Сервер рассматривает ограниченный oversampling-кандидатов и останавливается при `targetCount`.
- Размещение выполняется после готовности `ProceduralReef.Bed`. Центр и четыре точки основания проходят raycast только на главном потоке. Любое первое попадание не в `ProceduralReef.Bed` отклоняется.
- Дополнительно проверяются наклон до 30°, перепад высот основания, `OverlapBox`, граница течения, корпус подлодки, клеть и существующие swim lanes.
- Pivot каждой модели находится у нижней границы. Объект выравнивается по нормали, получает yaw 0–360°, scale 0.85–1.2 и погружение 0.02–0.07 м.
- Повторный `CompleteTravel` на той же глубине не дублирует объекты. При смене глубины старые объекты удаляются; на первой глубине создаются только несобранные ID.

### Сеть и сбор

`SeabedSalvageActor` — статичный локальный `MonoBehaviour` с простым `BoxCollider`, без `NetworkObject`, `NetworkTransform`, `Rigidbody` и собственного `Update`. Все пиры строят одинаковый набор по `worldSeed` и общим настройкам генератора; Mesh и Material общие. Видимость централизованно ограничивается через `ProceduralReef`.

`UiContext` использует существующий raycast и клавишу E. Подсказка выводится через `UiText.ContextActions`. `SeabedSalvageActor.RequestCollect` отправляет только стабильный ID в ServerRpc `RaidWorld` без требования владения. Сервер проверяет отправителя, текущую глубину, actor в authoritative registry, состояние игрока, дистанцию и raycast по `AimDirection`. Одновременные запросы обрабатываются последовательно; награда выдаётся один раз.

После успешной записи объект исчезает у всех через ObserversRpc. Собранные ID синхронизируются в существующем `snapshot`, поэтому поздний клиент не создаёт собранные кучки. Подтверждённый сбор воспроизводит один из четырёх приглушённых звуков, а казна публикуется через существующий `WalletChanged`.

### Сохранение

`TeamProgress.CurrentSchema` обновлена до 16. Поле `collectedSeabedSalvage` содержит стабильные ID вида:

`world01.v1:{seed}:{depth}:{kind}:{cellX}:{cellY}:{serial}`

Схема 15 и более ранние сохранения получают пустой ledger при миграции. `TryCollectSeabedSalvage` изменяет казну, revision и ledger одной транзакцией через `SaveTransaction`. При ошибке записи все три изменения откатываются, а объект остаётся в мире. Возрождения по таймеру, дню/ночи или повторному входу нет.

## Ассеты

Общий vertex-color material использует существующий underwater reef shader. Сохранённые Mesh-ассеты не генерируются повторно в runtime. Все 16 вариантов проверены на 200–1000 треугольников, габариты и нижний pivot.

- Chitin: `CH-01 Broken Crab Shell`, `CH-02 Shell Cluster`, `CH-03 Shed Carapace`, `CH-04 Chitin Plates`.
- Biomass: `BM-01 Tangled Kelp`, `BM-02 Organic Deposits`, `BM-03 Dead Marine Growth`, `BM-04 Organic Remains`.
- Electronics: `EL-01 Broken Circuit Board`, `EL-02 Damaged Sensor`, `EL-03 Electronic Module`, `EL-04 Control Panel Fragment`.
- Scrap: `MT-01 Twisted Metal Plates`, `MT-02 Broken Pipes`, `MT-03 Mechanical Components`, `MT-04 Structural Debris`.

Дополнительно подготовлены 16 визуальных prefab, один сетевой prefab и четыре WAV: мягкий органический звук, сухой хруст, металлический звук и приглушённый электронный щелчок.

Настройки: `Assets/_Game/World/Resources/SeabedSalvage/Tuning.asset` и `Definition.asset`.

## Основные файлы

- `Assets/_Game/Progression/World/SeabedSalvagePlan.cs` — детерминированные кандидаты.
- `Assets/_Game/Progression/World/SeabedSalvageTuning.cs` — настройки и веса местности.
- `Assets/_Game/World/Salvage/SeabedSalvagePlacement.cs` — физическая проверка основания.
- `Assets/_Game/World/Salvage/SeabedSalvageActor.cs` — сетевой объект и наведение.
- `Assets/_Game/Systems/RaidWorld.SeabedSalvage.cs` — серверный lifecycle, сбор и эффекты.
- `Assets/_Game/Progression/TeamProgress.SeabedSalvage.cs` — транзакция и валидация ledger.
- `Assets/_Game/World/Salvage/Editor/` — авторинг, валидация, debug-визуализация и capture.
- `Assets/_Game/World/Salvage/Art/` — Mesh, Material, визуальные prefab и WAV.
- `Assets/_Game/World/Resources/SeabedSalvage/` — сетевой prefab, Definition и Tuning.
- `Tools/WORLD01/Run-SeabedTrial.ps1` — повторяемый LAN-прогон.

Изменены существующие `ProceduralReef`, `UiContext`, `UiRoot`, `UiText.ContextActions`, `RaidWorld`, `DiverMotor` (только development QA), `TeamProgress`, `TeamSave`, `WorldSoundBank` и `DefaultPrefabObjects`.

## Отладка

Меню `RAID/World/Seabed salvage` включает gizmos по типам, отклонённые позиции с причинами, запрещённые зоны, распределение по типам и отчёт по 10 seed. `RAID/World/Author seabed salvage assets` пересоздаёт ассеты и регистрирует NetworkObject.

## Проверки

- Компиляция проекта и editor asset validation: пройдено.
- `Raid.Tests.SeabedSalvageTests`: 6/6, включая 10 seed, повторяемость, все типы, точную единицу, повторный сбор, полную казну, rollback, save/load и миграцию схемы 15.
- Общий EditMode: 303/305. Два падения в старых тестах `CrewProgressTests.FiveRealStationsUnlockPersonalVitalsAndSeparateReturnAndDispatchLessons` и `FishLessonTests.FailureHasFullYellowAndIrreversibleRedIntervals`; их код не изменялся.
- Editor Play Mode seed 424242: 80/80; распределение Biomass=23, Chitin=24, Scrap=18, Electronics=15.
- Одиночный серверный сбор, повторный RPC, неизменные fish/feeding, немедленное сохранение, запрет дистанционного сбора и сбора через стену: пройдено.
- Windows LAN: хост и три клиента одновременно запросили одну кучку; начислена ровно одна единица, ledger и исчезновение подтверждены на всех пирах. Позднее подключение также прошло: собранная кучка отсутствует, ledger присутствует.

## Кадры

`Docs/WORLD-01/screens/biomass.png`, `chitin.png`, `electronics.png`, `scrap.png` — типы в игровом мире. `distribution-01.png`, `distribution-02.png` — распределение. `collection-confirmed.png` — состояние после подтверждения.

## Ограничения

Физическое размещение подробно проверено на seed 424242; остальные девять seed проверены на уровне детерминированного плана. Сценарии одновременного сбора разных кучек, отключения во время RPC, перехода глубин и перезапуска хоста после LAN-сбора не выделены в отдельные автоматические тесты.
