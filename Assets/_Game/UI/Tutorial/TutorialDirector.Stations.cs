using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector : MonoBehaviour
    {
        RaidWorld stationWorld;
        ShipConsole suggestedStation;
        bool reservoirReadLocally;
        RectTransform[] navigationRow, treasuryFields;
        bool hasStock, hasDraft, canFeedDraft, canProcessDraft;
        TeamProgress inspectedStock;
        int inspectedProcessSequence, inspectedFeedSequence, inspectedSelectionRevision;
        readonly System.Collections.Generic.List<Transform> stationOutlines = new(5);

        internal bool StationsRead => TutorialMilestones.AllStations(World?.LocalProgress);
        internal bool ReservoirIntroOnly => World && Ctx.View is { r2Tutorial: true, firstFeedingClockStarted: false } view &&
            (!view.tutorialStockReady || (!Done("practice.return") && !Done("practice.joinStock")));

        internal bool AtReservoirIntroduction => ReservoirIntroOnly && Ctx.SelectedConsole &&
            Ctx.SelectedConsole.kind == ShipConsoleKind.Reservoir && Examining(Ctx.SelectedConsole, UiPage.Terminal);

        TutorialHint ReservoirIntroduction()
        {
            if (Done("tour.stock")) return default;
            if (reservoirReadLocally)
            {
                Complete("tour.stock");
                return default;
            }
            return Note("tour.stock", "Здесь будет отображаться пойманная вами рыба.", true, 1.5f);
        }

        internal bool BeforeFirstDive => World && Ctx.View != null && !Ctx.View.migratedOnboarding && !Done("practice.exit");

        internal bool Touring(ShipConsoleKind kind) => MandatoryTour && (kind switch
        {
            ShipConsoleKind.Reservoir => !reservoirReadLocally && !Done("tour.stock"),
            ShipConsoleKind.SkillTree => !Done("tour.skills"),
            _ => false
        });

        bool Examining(ShipConsole station, UiPage page) => station && station.isActiveAndEnabled &&
            Player && Player.IsInside && !Player.IsHelpless && station.gameObject.scene == Player.gameObject.scene &&
            ui.PhysicalStation == station && Ctx.SelectedConsole == station && ui.Page == page && station.InRange(Player);

        internal void SkillTourAction(string step)
        {
            var station = Ctx.SelectedConsole;
            if (Touring(ShipConsoleKind.SkillTree) && desired.Id == step && station &&
                station.kind == ShipConsoleKind.SkillTree && Examining(station, UiPage.SkillTree))
            {
                Complete(step);
                desired = default;
                nextPoll = 0;
            }
        }

        void ResetStations()
        {
            if (stationWorld) stationWorld.LocalUpgradePurchased -= OnLocalUpgradePurchased;
            stationWorld = null;
            suggestedStation = null;
            reservoirReadLocally = false;
            navigationRow = treasuryFields = null;
            inspectedStock = null;
            if (ui && ui.terminal) ui.terminal.ResetStationPage();
        }

        void OnLocalUpgradePurchased() => nextPoll = 0;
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
                if (!station || !station.isActiveAndEnabled || station.kind != kind || station.gameObject.scene != Player.gameObject.scene) continue;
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

        float StationRoute(ShipConsole station,Vector3 face,out Vector3? waypoint)
        {
            waypoint=null;
            var from=Player.transform.position;
            var deck=Nereid.NereidDeckNavigation.Active;
            var vessel=Nereid.NereidVessel.Active;
            if (!deck || !vessel || deck.bridgeStairFoot==deck.bridgeStairLanding) return Vector3.Distance(from,face);
            var hull=vessel.transform;
            var floor=hull.InverseTransformPoint(from).y;
            bool upper=station.kind==ShipConsoleKind.Depths;
            var low=deck.bridgeStairFoot;
            var high=deck.bridgeStairLanding;
            if (upper ? floor>=high.y-.25f : floor<=low.y+1.6f) return Vector3.Distance(from,face);
            var entry=hull.TransformPoint(upper ? low : high)+hull.up*.8f;
            var exit=hull.TransformPoint(upper ? high : low)+hull.up*.8f;
            var travel=exit-entry;
            float fraction=Vector3.Dot(from-entry,travel)/travel.sqrMagnitude;
            bool onFlight=fraction>=-.13f && fraction<=1.1f &&
                Vector3.Distance(from,entry+Mathf.Clamp01(fraction)*travel)<1.9f;
            waypoint=onFlight ? exit : entry;
            return (onFlight ? Vector3.Distance(from,exit) : Vector3.Distance(from,entry)+travel.magnitude)+Vector3.Distance(exit,face);
        }

        TutorialHint StationTour()
        {
            if (!Player || !Player.IsInside || Player.IsHelpless ||
                ui.Page is not (UiPage.Terminal or UiPage.SkillTree or UiPage.None)) return default;

            ShipConsole nearest = null, examined = null;
            float distance = float.PositiveInfinity;
            Vector3? waypoint = null;
            stationOutlines.Clear();
            foreach (var station in ShipConsole.Stations)
            {
                if (!station || !station.isActiveAndEnabled || station.gameObject.scene != Player.gameObject.scene ||
                    !Touring(station.kind)) continue;
                stationOutlines.Add(station.transform);
                var face = station.screenAnchor ? station.screenAnchor : station.transform;
                float route = StationRoute(station, face.position, out var via);
                if (station == suggestedStation) route -= .7f;
                if (route < distance)
                {
                    nearest = station;
                    distance = route;
                    waypoint = via;
                }
                if (Examining(station, station.kind == ShipConsoleKind.SkillTree ? UiPage.SkillTree : UiPage.Terminal))
                    examined = station;
            }
            display.StationHighlights(stationOutlines);
            suggestedStation = nearest;
            if (AtReservoirIntroduction) return ReservoirIntroduction();
            if (examined && examined.kind == ShipConsoleKind.SkillTree) return SkillTour();

            const string text = "Осмотрите подсвеченные панели подлодки.";
            if (!nearest) return Note("tour.inspect", text);
            if (waypoint.HasValue) return Point("tour.stairs", text, waypoint.Value);
            return AtStation("tour.approach", text, nearest.kind);
        }

        TutorialHint SkillTour()
        {
            var tree = ui.skills;
            TutorialHint Back(string id, string text) => Aim(id, text, tree.TutorialBack);
            TutorialHint Category(string id, string text, string key) =>
                tree.TutorialCategory(key) is Transform target && target ? Aim(id, text, target) :
                    Back("skills.back", "Вернитесь к выбору раздела.");

            if (!Done("tour.U01"))
                return tree.TutorialScope("") ? Note("tour.U01", "Здесь можно улучшать снаряжение и возможности экипажа.", true, 2f) :
                    Back("skills.back", "Вернитесь к выбору раздела.");
            if (!Done("tour.U02")) return Category("tour.U02", "Откройте индивидуальные улучшения. Они действуют на ваше снаряжение.", "personal");
            if (!Done("tour.U03"))
            {
                if (!tree.TutorialScope("personal"))
                    return Category("skills.personal", "Откройте индивидуальные улучшения.", "personal");
                if (tree.treasury == null || tree.treasury.Length < 4) return default;
                if (treasuryFields == null)
                {
                    var fields = new RectTransform[4];
                    for (int i = 0; i < fields.Length; i++)
                    {
                        if (!tree.treasury[i] || tree.treasury[i].transform is not RectTransform field) return default;
                        fields[i] = field;
                    }
                    treasuryFields = fields;
                }
                var hint = Aim("tour.U03", "Улучшения покупаются за ресурсы. Здесь показано, сколько ресурсов есть у экипажа.",
                    treasuryFields[0], true, 3f);
                hint.FocusOnly = true;
                hint.FocusGroup = treasuryFields;
                return hint;
            }
            if (!Done("tour.U04.back"))
                return tree.TutorialScope("personal") ? Back("tour.U04.back", "Вернитесь к выбору раздела.") :
                    Category("skills.personal", "Откройте индивидуальные улучшения.", "personal");
            if (!Done("tour.U04")) return Category("tour.U04", "Откройте командные улучшения.", "team");
            if (!Done("tour.U05"))
                return tree.TutorialScope("team") ? Note("tour.U05", "Командные улучшения действуют для всего экипажа.", true, 2.5f) :
                    Category("skills.team", "Откройте командные улучшения.", "team");
            if (!Done("tour.U06") || !tree.TutorialTechnologyHub)
            {
                if (!tree.TutorialScope("team"))
                    return Category("skills.team", "Откройте командные улучшения.", "team");
                return Category(Done("tour.U06") ? "skills.technology" : "tour.U06",
                    "Откройте раздел технологий и изобретений.", "technology");
            }
            return Note("tour.U07", "Здесь можно открывать и улучшать новое оборудование для экипажа.", true, 3f);
        }

        TutorialHint NavigationTour()
        {
            var station = Ctx.SelectedConsole;
            if (!HintsEnabled || !BeforeFirstDive || Done("tour.depths") || !station ||
                station.kind != ShipConsoleKind.Depths || !Examining(station, UiPage.Terminal)) return default;
            var terminal = ui.terminal;
            if (!Done("tour.N01")) return Note("tour.N01","На этом мониторе можно выбирать районы погружения.",true,2f);
            var current = System.Array.Find(terminal.depths, card => card && card.depth == World.CurrentDepth);
            if (!current) return default;
            if (!Done("tour.N02")) return Aim("tour.N02", World.CurrentDepth == 1 ?
                "Вы находитесь в этой локации на первой глубине." : "Здесь сейчас находится ваша подлодка.",current.artwork.transform,true,2.5f);
            // The authored chart has a replicated destination per playable depth. The other
            // cells are landmarks only; the campaign has no swim-to-discover command.
            if (!Done("tour.N03"))
            {
                var adjacent = System.Array.Find(terminal.depths, card => card && card != current && SameRow(card,current));
                return Aim("tour.N03","Рядом показан другой район этой глубины. Затемнённые районы пока недоступны для перехода.",
                    adjacent ? adjacent.artwork.transform : current.artwork.transform,true,3f);
            }
            var lower = System.Array.Find(terminal.depths, card => card && card.depth == 2);
            if (!lower) return default;
            navigationRow ??= System.Array.ConvertAll(System.Array.FindAll(terminal.depths, card => card && SameRow(card, lower)), card => card.artwork.rectTransform);
            var hint = Aim("tour.N04","Для перехода на вторую глубину откройте «Экспедиционный комплекс» в командной ветке «Подлодка».",lower.artwork.transform,true,3.8f);
            hint.FocusGroup = navigationRow;
            return hint;
        }

        static bool SameRow(UiNavigationDepthView a, UiNavigationDepthView b) =>
            Mathf.Abs(a.artwork.rectTransform.anchoredPosition.y - b.artwork.rectTransform.anchoredPosition.y) < 1f;

        TutorialHint StationHint()
        {
            if (!Player || !World || !Player.IsInside || Player.IsHelpless || Ctx.View == null) return default;
            bool reservoir = ui.Page == UiPage.Terminal && Ctx.SelectedConsole?.kind == ShipConsoleKind.Reservoir;
            var feeding = FirstFeedingHint(reservoir);
            if (feeding.Id != null) return feeding;
            if (CanSuggestUpgrade && ui.Page == UiPage.SkillTree && !Done("22") && ui.skills.TutorialBranchOpen)
            {
                var affordable = ui.skills.TutorialUpgrade(true);
                if (affordable) return Aim("22.buy","Удерживайте {primary} на карточке выбранного улучшения до заполнения рамки.",affordable.button.transform);
            }
            if (Done("practice.process") || (Ctx.View.r2Tutorial && (!Done("H.Stock") ||
                (!Done("practice.return") && !Done("practice.joinStock")) || !Ctx.View.tutorialStockReady))) return default;
            if (!hasStock || Ctx.View.gamePhase == GameCyclePhase.Feeding) return default;
            if (canProcessDraft && Done("practice.reservoir"))
            {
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
                            return Aim("stock.yields", "В карточке указаны запас этого вида и выход ресурсов за одну рыбу.",terminal.perOne[0].transform,true,2.4f);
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
            if (!CanSuggestUpgrade || !Player.IsInside || Done("22") || World.LocalProgress?.skills == null) return default;
            var view = Ctx.View;
            if (ui.Page is not (UiPage.None or UiPage.SkillTree)) return default;
            foreach (var node in SkillTreeDefinition.All)
            {
                if (node.Team || !view.Spendable(World.LocalProgress,true).Covers(node.Cost) || !SkillTreeDefinition.IsAvailable(node.Id,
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
            if (view.r2Tutorial && view.TutorialFeedingPending)
            {
                if (!view.TutorialFeedingOpen || InLock)
                    return default;
                if (canFeedDraft && (!view.tutorialFeedingReady ||
                    view.feedingStartRemaining <= Ctx.Tuning.feeding.feedingStartSeconds ||
                    PreparedFood() + view.offeringPoints >= view.CurrentFoodRequirement(World.progression)))
                {
                    if (view.gamePhase != GameCyclePhase.Feeding || view.feedingStarted || view.feedingStartRemaining <= 0)
                        return default;
                    return AtStation("feed.send", "Отправьте выбранную рыбу Кракену {primary}.", ShipConsoleKind.Feed);
                }
                if (!hasStock || ui.Page is not (UiPage.None or UiPage.Terminal)) return default;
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
            if (view.gamePhase != GameCyclePhase.Feeding || (!view.r2Tutorial && Done("practice.feed"))) return default;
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
