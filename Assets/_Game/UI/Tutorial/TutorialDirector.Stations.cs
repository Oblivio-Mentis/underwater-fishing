using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector : MonoBehaviour
    {
        RaidWorld stationWorld;
        ShipConsole inspectedButton;
        bool hasStock, hasDraft, canFeedDraft, canProcessDraft;
        TeamProgress inspectedStock;
        int inspectedProcessSequence, inspectedFeedSequence, inspectedSelectionRevision;
        readonly System.Collections.Generic.List<Transform> stationOutlines = new(5);

        internal bool StationsRead => Done("tour.stock") && Done("tour.process") && Done("tour.feed") &&
            Done("tour.skills") && Done("tour.depths");
        internal bool BeforeFirstDive => World && Ctx.View != null && !Ctx.View.migratedOnboarding && !Done("practice.exit");

        static string StationKey(ShipConsoleKind kind) => kind switch
        {
            ShipConsoleKind.Reservoir => "tour.stock", ShipConsoleKind.Feed => "tour.feed",
            ShipConsoleKind.Process => "tour.process", ShipConsoleKind.SkillTree => "tour.skills",
            ShipConsoleKind.Depths => "tour.depths", _ => null
        };

        internal bool Touring(ShipConsoleKind kind) => MandatoryTour && StationKey(kind) is string id && !Done(id);
        internal void InspectStationButton(ShipConsole station)
        {
            if (!station || !Touring(station.kind) || ui.PhysicalStation != station || !Player) return;
            var eye = Player.GetComponentInChildren<Camera>();
            if (!eye || !Physics.Raycast(eye.ViewportPointToRay(new Vector3(.5f,.5f,0)),out var hit,4f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return;
            inspectedButton = station;
            World.InspectTrainingSwitch(station.kind,hit.point);
        }

        void ResetStations()
        {
            if (stationWorld) stationWorld.LocalUpgradePurchased -= OnLocalUpgradePurchased;
            stationWorld = null;
            inspectedButton = null;
            inspectedStock = null;
            if (ui && ui.terminal) ui.terminal.ResetStationPage();
        }

        void OnLocalUpgradePurchased() { if (HintsEnabled) Complete("22"); }
        void ObserveStations()
        {
            if (stationWorld != World)
            {
                ResetStations();
                stationWorld = World;
                if (stationWorld) stationWorld.LocalUpgradePurchased += OnLocalUpgradePurchased;
            }
            if (!World || Ctx.View == null) return;
            InspectStock(Ctx.View);
            if (!Done("17") && (Done("17.full") || Done("17.short"))) Complete("17");
        }

        void InspectStock(TeamProgress view)
        {
            var process = World.ProcessingRoute;
            var feed = World.FeedingRoute;
            if ((!view.r2Tutorial || view.tutorialProcessingReleased) && inspectedStock == view && inspectedProcessSequence == process.sequence &&
                inspectedFeedSequence == feed.sequence && inspectedSelectionRevision == World.LocalDraftRevision) return;
            inspectedStock = view;
            inspectedProcessSequence = process.sequence;
            inspectedFeedSequence = feed.sequence;
            inspectedSelectionRevision = World.LocalDraftRevision;
            hasStock = hasDraft = false;
            canFeedDraft = canProcessDraft = true;
            foreach (var fish in view.tank)
            {
                if (!World.LocalCanPlan(fish)) continue;
                hasStock = true;
                if (!World.InLocalDraft(fish)) continue;
                hasDraft = true;
                canFeedDraft &= RaidWorld.CanRoute(fish, CatchDestination.Feed);
                canProcessDraft &= RaidWorld.CanRoute(fish, CatchDestination.Process);
            }
            canFeedDraft &= hasDraft;
            canProcessDraft &= hasDraft;
        }

        Transform StationFace(ShipConsoleKind kind)
        {
            foreach (var station in ShipConsole.Stations)
            {
                if (!station || station.kind != kind || station.gameObject.scene != Player.gameObject.scene) continue;
                if (station.dispatchButton && station.dispatchButton.palmContact) return station.dispatchButton.palmContact;
                return station.screenAnchor ? station.screenAnchor : station.transform;
            }
            return null;
        }

        TutorialHint AtStation(string id, string text, ShipConsoleKind kind, bool timed = false)
        {
            var face = StationFace(kind);
            if (!face) return default;
            var hint = Aim(id, text, face, timed);
            var station = face.GetComponentInParent<ShipConsole>();
            if (station) hint.WorldHighlight = station.transform;
            return hint;
        }

        TutorialHint StationTour(out bool inspecting)
        {
            inspecting = false;
            if (!Player || !Player.IsInside || Player.IsHelpless || ui.Page is not (UiPage.Terminal or UiPage.SkillTree or UiPage.None)) return default;
            ShipConsole examined = null;
            stationOutlines.Clear();
            foreach (var station in ShipConsole.Stations)
            {
                if (!station || station.gameObject.scene != Player.gameObject.scene || !Touring(station.kind)) continue;
                stationOutlines.Add(station.transform);
                if (ui.PhysicalStation == station && station.InRange(Player) && (!station.IsMonitor ||
                    Ctx.SelectedConsole == station && ui.Page == (station.kind == ShipConsoleKind.SkillTree ? UiPage.SkillTree : UiPage.Terminal)))
                    examined = station;
            }
            display.StationHighlights(stationOutlines);
            if (inspectedButton != examined) inspectedButton = null;
            if (!examined) return Note("tour.inspect", "Осмотрите подсвеченные панели подлодки.");
            inspecting = true;
            if (examined.dispatchButton && inspectedButton != examined)
                return Aim("tour.button", "Нажмите {primary}, чтобы осмотреть кнопку.", StationFace(examined.kind));
            string text = examined.kind switch
            {
                ShipConsoleKind.Reservoir => "Здесь будет отображаться пойманная вами рыба. Наведите прицел на монитор, чтобы посмотреть улов.",
                ShipConsoleKind.SkillTree => "Здесь можно улучшать снаряжение и оборудование подлодки. Нажмите {primary} на ветку, чтобы осмотреть её.",
                ShipConsoleKind.Depths => "Здесь можно выбрать место для погружения. На карте показаны доступные глубины.",
                ShipConsoleKind.Feed => "Это оборудование для кормления Кракена.",
                ShipConsoleKind.Process => "Здесь рыба перерабатывается в ресурсы для улучшений.",
                _ => null
            };
            return Note(StationKey(examined.kind), text, true, 3f);
        }

        TutorialHint StationHint()
        {
            if (!Player || !World || !Player.IsInside || Player.IsHelpless || Ctx.View == null) return default;
            bool reservoir = ui.Page == UiPage.Terminal && Ctx.SelectedConsole?.kind == ShipConsoleKind.Reservoir;
            var feeding = FirstFeedingHint(reservoir);
            if (feeding.Id != null) return feeding;
            if (ui.Page == UiPage.SkillTree && !Done("22") && ui.skills.TutorialBranchOpen)
            {
                var affordable = ui.skills.TutorialUpgrade(true);
                if (affordable) return Aim("22.buy","Удерживайте {primary} на карточке выбранного улучшения до заполнения рамки.",affordable.button.transform);
            }
            if (Done("practice.process") || (Ctx.View.r2Tutorial && !Done("H.Stock"))) return default;
            if (!hasStock || Ctx.View.gamePhase == GameCyclePhase.Feeding) return default;
            if (canProcessDraft && Done("practice.reservoir"))
            {
                if (World.FirstPractice && !Ctx.View.tutorialStockReady)
                    return Note("practice.awaitStock", "Дождитесь, пока команда доставит свой учебный улов.");
                return ui.Page is UiPage.None or UiPage.Terminal ? AtStation("practice.send", "Отправьте выбранную рыбу на переработку кнопкой «Переработка» {primary}.", ShipConsoleKind.Process) : default;
            }
            if (reservoir)
            {
                var terminal = ui.terminal;
                if (terminal.cardPage.gameObject.activeInHierarchy)
                {
                    if (terminal.quantitySlider.maxValue > 0)
                    {
                        if (World.FirstPractice && !Done("stock.yields"))
                            return Aim("stock.yields", "В карточке показано, сколько ресурсов даст переработка одной рыбы.",terminal.perOne[0].transform,true,2.4f);
                        return Aim("practice.quantity", World.FirstPractice ? "Выберите одну рыбу для переработки." : "Выберите количество рыбы для переработки.",terminal.quantitySlider.transform);
                    }
                    return Aim("practice.other","Этот вид уже разобрали. Выберите другую рыбу.",terminal.backButton.transform);
                }
                var tile = terminal.TutorialFishTile();
                return tile ? Aim("practice.card", "Выберите рыбу для переработки {primary}.", tile.button.transform) : default;
            }
            if (ui.Page != UiPage.None) return default;
            const string prompt = "Подойдите к панели распределения рыбы.";
            return AtStation("practice.stock", prompt, ShipConsoleKind.Reservoir);
        }

        TutorialHint AvailableUpgrade()
        {
            if (!Player.IsInside || Done("22") || World.LocalProgress?.skills == null) return default;
            var view = Ctx.View;
            if (ui.Page is not (UiPage.None or UiPage.SkillTree)) return default;
            foreach (var node in SkillTreeDefinition.All)
            {
                if (!view.Treasury.Covers(node.Cost) || !SkillTreeDefinition.IsAvailable(node.Id,
                    node.Team ? view.teamSkills : World.LocalProgress.skills)) continue;
                if (ui.Page == UiPage.None && Done("22.station")) return default;
                if (ui.Page == UiPage.None)
                    return AtStation("22.station","Хватает ресурсов на улучшение. Подойдите к монитору улучшений.",ShipConsoleKind.SkillTree,true);
                if (ui.skills.TutorialBranchOpen)
                {
                    var card=ui.skills.TutorialUpgrade(true);
                    return card ? Aim("22.buy","Удерживайте {primary}, чтобы изучить улучшение.",card.button.transform) : default;
                }
                var target=ui.skills.TutorialBranchTarget(node);
                if (target) return Aim("22.branch","Откройте ветку с доступным улучшением.",target);
            }
            return default;
        }

        long PreparedFood()
        {
            long food = 0;
            foreach (var fish in Ctx.View.tank)
                if (World.InLocalDraft(fish)) food += Ctx.View.FoodValue(fish, World.progression);
            return food;
        }

        TutorialHint FirstFeedingHint(bool reservoir)
        {
            var view = Ctx.View;
            if (view.r2Tutorial)
            {
                if (!view.firstFeedingClockStarted || view.tutorialFed || InLock || !view.SecondDiveFoodReady(World.progression))
                    return default;
                if (canFeedDraft && (view.gamePhase == GameCyclePhase.Feeding || PreparedFood() >= view.CurrentFoodRequirement(World.progression)))
                {
                    if (view.gamePhase != GameCyclePhase.Feeding)
                        return AtStation("feed.ready", "Корм выбран. Когда Кракен проголодается, нажмите кнопку кормления.", ShipConsoleKind.Feed);
                    return AtStation("feed.send", "Отправьте выбранную рыбу Кракену {primary}.", ShipConsoleKind.Feed);
                }
                if (!reservoir) return AtStation("feed.stock", "Подойдите к панели распределения рыбы.",ShipConsoleKind.Reservoir);
                var monitor = ui.terminal;
                if (monitor.cardPage.gameObject.activeInHierarchy)
                {
                    if (monitor.quantitySlider.value < monitor.quantitySlider.maxValue)
                        return Aim("feed.quantity", "Выберите рыбу для кормления Кракена.",monitor.quantitySlider.transform);
                    return Aim("feed.other", "Вернитесь к списку, чтобы добавить рыбу другого вида.", monitor.backButton.transform);
                }
                var choice=monitor.TutorialFishTile(forFeed:true);
                return choice ? Aim("feed.card", "Выберите рыбу для кормления Кракена.",choice.button.transform) : default;
            }
            if (!Done("17") && view.gamePhase == GameCyclePhase.Night && view.feedingCycle > 0 && view.lastFeedingPercent >= 0)
            {
                if (view.lastFeedingPercent >= 100)
                    return Note("17.full", "Кракен сыт. Оставшийся улов можно использовать для развития.", true);
                return Note("17.short", "Кракен остался голодным. Недокорм приводит хищников к резервуару.", true);
            }
            if (view.gamePhase != GameCyclePhase.Feeding || Done("practice.feed")) return default;
            var terminal = ui.terminal;
            if (reservoir && !Done("Kraken.bond")) return Note("Kraken.bond", "Кракен удерживает нашу подлодку и заставляет нас кормить его рыбой.", true);
            if (reservoir && !Done("Kraken.threat")) return Note("Kraken.threat", "Если Кракен останется голодным, он пошлёт хищников атаковать наши запасы.", true);
            if (reservoir && !Done("17.satiety"))
            {
                var indicator = terminal.cardPage.gameObject.activeSelf ? terminal.perSelection[4] : terminal.catalogMaterials[4].value;
                return Aim("17.satiety", "Сравните насыщение Кракена с потребностью в корме.", indicator.transform, true);
            }
            if (!view.feedingStarted && view.feedingStartRemaining > 0)
            {
                if (ui.Page == UiPage.None && Player.IsInside && !World.FeedingRoute.active)
                {
                    if (canFeedDraft && !Done("17.switch"))
                        return AtStation("17.switch", "Кракен голоден. Отправьте выбранную рыбу кнопкой кормления.", ShipConsoleKind.Feed);
                    if (hasStock && !canFeedDraft && !Done("17.plan"))
                        return AtStation("17.plan", "Кракен голоден. Выберите корм на мониторе резервуара.", ShipConsoleKind.Reservoir);
                }
                if (!Done("17.window") && ui.hud.instruments.urgentFeeding.gameObject.activeInHierarchy)
                    return Aim("17.window", "Кракен голоден. Таймер показывает, сколько осталось на запуск подачи.", ui.hud.instruments.urgentValue.transform, true);
            }
            return default;
        }

    }
}
