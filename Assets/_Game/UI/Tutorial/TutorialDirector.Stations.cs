using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector : MonoBehaviour
    {
        RaidWorld stationWorld;
        ShipConsole suggestedStation;
        bool hasStock, hasDraft, canFeedDraft, canProcessDraft;
        TeamProgress inspectedStock;
        int inspectedProcessSequence, inspectedFeedSequence, inspectedSelectionRevision;
        readonly System.Collections.Generic.List<Transform> stationOutlines = new(5);
        RectTransform[] navigationRow, speciesFields, singleMaterials, batchMaterials;

        internal bool StationsRead => Done("tour.stock") && Done("tour.process") && Done("tour.feed") &&
            Done("tour.skills") && Done("tour.depths") && FloorRead;
        bool FloorRead => Done("tour.floor") || Done("H02") || Done("tour.hud");
        internal bool ExamplesOnBoard => World && Ctx.View != null && !Ctx.View.migratedOnboarding &&
            !Done("practice.exit") && (MandatoryTour || Done("tour.stock"));
        internal int LanternQuantity { get => profile.LanternQuantity; set => profile.RememberLantern(value); }
        internal string ExamplePage { get => profile.ExamplePage; set => profile.RememberPage(value); }

        static string StationKey(ShipConsoleKind kind) => kind switch
        {
            ShipConsoleKind.Reservoir => "tour.stock", ShipConsoleKind.Feed => "tour.feed",
            ShipConsoleKind.Process => "tour.process", ShipConsoleKind.SkillTree => "tour.skills",
            ShipConsoleKind.Depths => "tour.depths", _ => null
        };

        internal bool Touring(ShipConsoleKind kind) => MandatoryTour && StationKey(kind) is string id && !Done(id);
        internal bool StationInput(string step, ShipConsoleKind kind) => Touring(kind) && !Done(step) &&
            Player && !Player.IsHelpless && !ui.HasDialog && !ui.CheatsOpen && ui.PhysicalStation?.kind == kind &&
            Ctx.SelectedConsole == ui.PhysicalStation && VisibleId == step;
        internal void StationAction(string step) => Complete(step);

        void ResetStations()
        {
            if (stationWorld) stationWorld.LocalUpgradePurchased -= OnLocalUpgradePurchased;
            stationWorld = null;
            suggestedStation = null;
            inspectedStock = null;
            navigationRow = speciesFields = singleMaterials = batchMaterials = null;
            if (ui && ui.terminal) ui.terminal.ResetExample();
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
            if (inspectedStock == view && inspectedProcessSequence == process.sequence &&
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

        // The navigation marks are authored with the vessel, so the suggested route follows
        // its staircase when the closest monitor is on the other deck.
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

        TutorialHint StationTour(out bool inspecting)
        {
            inspecting = false;
            if (!Player || !Player.IsInside || Player.IsHelpless || ui.Page is not (UiPage.Terminal or UiPage.SkillTree or UiPage.None)) return default;
            ShipConsole nearest = null, examined = null;
            float distance = float.PositiveInfinity;
            stationOutlines.Clear();
            Vector3? marker=null;
            foreach (var station in ShipConsole.Stations)
            {
                if (!station || station.gameObject.scene != Player.gameObject.scene || !Touring(station.kind)) continue;
                stationOutlines.Add(station.transform);
                Transform face = station.dispatchButton && station.dispatchButton.palmContact ? station.dispatchButton.palmContact :
                    station.screenAnchor ? station.screenAnchor : station.transform;
                float route=StationRoute(station,face.position,out var via);
                if (station==suggestedStation) route-=.7f;
                if (route<distance) { nearest=station; distance=route; marker=via; }
                if (ui.PhysicalStation == station && station.InRange(Player) && (!station.IsMonitor ||
                    Ctx.SelectedConsole == station && ui.Page == (station.kind == ShipConsoleKind.SkillTree ? UiPage.SkillTree : UiPage.Terminal)))
                    examined = station;
            }
            var floor = Done("tour.stock") && !FloorRead ? Nereid.NereidReservoirGlass.Surface : null;
            if (floor) stationOutlines.Add(floor.transform);
            display.StationHighlights(stationOutlines);
            suggestedStation=nearest;
            if (!examined && floor)
            {
                bool looking = ui.Page == UiPage.None && Nereid.NereidReservoirGlass.CanInspect(Player);
                inspecting = looking;
                string text = looking ? $"Под стеклянным полом главного зала находится резервуар. Он вмещает {Ctx.View.ReservoirCapacity(World.progression)} рыб. Кракену нужно {TeamProgress.FoodText(Ctx.View.CurrentFoodRequirement(World.progression))} ед. корма. Количество рыб для кормления зависит от их вида."
                    : "Посмотрите на стеклянный пол в главном зале. Под ним находится резервуар с уловом.";
                var hint = Point(looking ? "tour.floor" : "stock.glass", text, floor.bounds.center, looking, 5f);
                hint.WorldHighlight = floor.transform;
                hint.SpotlightWorld = looking;
                return hint;
            }
            if (!nearest) return default;
            if (!examined)
            {
                if (ui.Page != UiPage.None) return default;
                if (marker.HasValue) return Point("tour.stairs","Осмотрите оборудование на подлодке.",marker.Value);
                return AtStation("tour.approach", "Осмотрите оборудование на подлодке.", nearest.kind);
            }
            inspecting = true;
            var lesson = examined.kind switch
            {
                ShipConsoleKind.Reservoir => ReservoirTour(),
                ShipConsoleKind.SkillTree => SkillTour(),
                ShipConsoleKind.Depths => NavigationTour(),
                ShipConsoleKind.Feed => Aim("tour.feed", "Кнопка кормления отправляет выбранную партию Кракену, когда он голоден.", StationFace(examined.kind), true, 3f),
                ShipConsoleKind.Process => Aim("tour.process", "Кнопка переработчика отправляет выбранную партию на материалы для улучшений.", StationFace(examined.kind), true, 3f),
                _ => default
            };
            if (examined.dispatchButton && examined.dispatchButton.cap) lesson.WorldHighlight = examined.dispatchButton.cap;
            return lesson;
        }

        TutorialHint ReservoirTour()
        {
            var terminal = ui.terminal;
            if (!terminal.DemoCatalog) return default;
            if (!Done("tour.R01")) return Note("tour.R01", "Здесь можно распределить пойманную рыбу. Рассмотрим пример улова.", true, 2f);
            if (!Done("tour.R02")) return Aim("tour.R02", "Нажмите {primary} на карточку рыбы.", terminal.DemoTile);
            if (!terminal.cardPage.gameObject.activeInHierarchy) return default;
            if (!Done("tour.R03"))
            {
                var hint = Aim("tour.R03", "Здесь указан вид рыбы.", terminal.cardName.transform, true, 2f);
                hint.FocusGroup = speciesFields ??= new[] { terminal.cardName.rectTransform, (RectTransform)terminal.cardArt.transform };
                return hint;
            }
            if (!Done("tour.R04")) return Aim("tour.R04", "Столько рыб этого вида находится в резервуаре.", terminal.stockValue.transform, true, 2f);
            if (!Done("tour.R05")) return MaterialRows("tour.R05", "Столько ресурсов даёт одна рыба при переработке.", terminal.perOne);
            if (!Done("tour.R06")) return MaterialRows("tour.R06", "Столько ресурсов даст переработка выбранной партии.", terminal.perSelection);
            if (!Done("tour.R07")) return Aim("tour.R07", "Этот процент показывает, какую долю рациона Кракена составляет одна рыба.", terminal.perOne[4].transform, true, 3f);
            if (!Done("tour.R08")) return Aim("tour.R08", "Столько процентов рациона Кракена покроет выбранная партия.", terminal.perSelection[4].transform, true, 3f);
            if (!Done("tour.R09")) return Aim("tour.R09", "Ползунок позволяет выбрать количество рыбы.", terminal.quantitySlider.transform, true, 2f);
            if (!Done("tour.R10")) return Aim("tour.R10", "Измените количество рыбы.", terminal.quantitySlider.transform);
            return Aim("tour.R11", "Нажмите {primary}, чтобы вернуться к списку рыб.", terminal.backButton.transform);
        }

        TutorialHint MaterialRows(string id, string text, TMPro.TMP_Text[] rows)
        {
            var hint = Aim(id, text, rows[0].transform, true, 2.5f);
            ref RectTransform[] fields = ref (rows == ui.terminal.perOne ? ref singleMaterials : ref batchMaterials);
            hint.FocusGroup = fields ??= new[] { rows[0].rectTransform, rows[1].rectTransform, rows[2].rectTransform, rows[3].rectTransform };
            return hint;
        }

        TutorialHint SkillTour()
        {
            var tree = ui.skills;
            if (!Done("tour.U01")) return Aim("tour.U01","Здесь можно улучшать снаряжение и возможности команды.",tree.hubTitle.transform,true,2f);
            if (!Done("tour.U02")) return Aim("tour.U02","Откройте индивидуальную прокачку.",tree.TutorialCategory("personal"));
            if (!Done("tour.U03")) return Aim("tour.U03","Расходуйте ресурсы, чтобы улучшать собственное снаряжение и характеристики.",tree.treasury[0].transform,true,3f);
            if (!Done("tour.U04.back")) return Aim("tour.U04.back","Вернитесь назад и откройте командную прокачку.",tree.hubBack.transform);
            if (!Done("tour.U04")) return Aim("tour.U04","Откройте командную прокачку.",tree.TutorialCategory("team"));
            if (!Done("tour.U05")) return Aim("tour.U05","Командные улучшения действуют для всего экипажа.",tree.hubTitle.transform,true,2.5f);
            if (!Done("tour.U06")) return Aim("tour.U06","Откройте раздел технологий.",tree.TutorialCategory("technology"));
            return Aim("tour.U07","Новые технологии помогут экипажу эффективнее рыбачить.",tree.hubTitle.transform,true,3f);
        }

        TutorialHint NavigationTour()
        {
            var terminal = ui.terminal;
            if (!Done("tour.N01")) return Note("tour.N01","Используйте навигационный монитор для исследования новых глубин.",true,2f);
            var current = System.Array.Find(terminal.depths, card => card.depth == World.CurrentDepth);
            if (!current) return default;
            if (!Done("tour.N02")) return Aim("tour.N02", World.CurrentDepth == 1 ?
                "Вы находитесь в этой локации на первой глубине." : "Здесь сейчас находится ваша подлодка.",current.artwork.transform,true,2.5f);
            // The authored chart has a replicated destination per playable depth. The other
            // cells are landmarks only; the campaign has no swim-to-discover command.
            if (!Done("tour.N03"))
            {
                var adjacent = System.Array.Find(terminal.depths, card => card != current && SameRow(card,current));
                return Aim("tour.N03","Рядом показан другой район этой глубины. Затемнённые районы пока недоступны для перехода.",
                    adjacent ? adjacent.artwork.transform : current.artwork.transform,true,3f);
            }
            var lower = System.Array.Find(terminal.depths, card => card.depth == 2);
            if (!lower) return default;
            navigationRow ??= System.Array.ConvertAll(System.Array.FindAll(terminal.depths, card => SameRow(card, lower)), card => card.artwork.rectTransform);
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
            if (ui.Page == UiPage.SkillTree && !Done("22") && ui.skills.TutorialBranchOpen)
            {
                var affordable = ui.skills.TutorialUpgrade(true);
                if (affordable) return Aim("22.buy","Удерживайте {primary} на карточке выбранного улучшения до заполнения рамки.",affordable.button.transform);
            }
            if (Done("practice.process")) return default;
            if (!hasStock || Ctx.View.gamePhase == GameCyclePhase.Feeding) return default;
            if (canProcessDraft && Done("practice.reservoir"))
            {
                if (reservoir && ui.terminal.cardPage.gameObject.activeInHierarchy)
                    return Aim("practice.back", "Вернитесь к списку рыб, затем подойдите к кнопке переработки.",ui.terminal.backButton.transform);
                return ui.Page is UiPage.None or UiPage.Terminal ? AtStation("practice.send", "Чтобы отправить рыбу на переработку, нажмите кнопку «Переработка».", ShipConsoleKind.Process) : default;
            }
            if (reservoir)
            {
                var terminal = ui.terminal;
                if (terminal.cardPage.gameObject.activeInHierarchy)
                {
                    if (terminal.quantitySlider.maxValue > 0) return Aim("practice.quantity", "Выберите количество рыбы. Размер партии сохраняется автоматически.",terminal.quantitySlider.transform);
                    return Aim("practice.other","Этот вид уже разобрали. Выберите другую рыбу.",terminal.backButton.transform);
                }
                var tile = terminal.TutorialFishTile();
                return tile ? Aim("practice.card", "Распределите улов.", tile.button.transform) : default;
            }
            if (ui.Page != UiPage.None) return default;
            string prompt = Done("fish.solo") ? "Вы поймали рыбу. Подойдите к панели распределения улова." :
                "Улов доставлен. Подойдите к панели распределения рыбы.";
            return AtStation("practice.stock", prompt, ShipConsoleKind.Reservoir);
        }

        TutorialHint FirstFeedingHint(bool reservoir)
        {
            var view = Ctx.View;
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
