using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector : MonoBehaviour
    {
        RaidWorld stationWorld;
        Raid.Factory.FactoryVisuals stationFactory;
        int creditedMaterial = -1;
        bool hasStock, hasDraft, canFeedDraft, canProcessDraft;
        readonly System.Collections.Generic.HashSet<long> routing = new();
        TeamProgress inspectedStock;
        int inspectedSequence, inspectedRouteCount;
        int affordabilityTeamRevision = -1, affordabilityPersonalRevision = -1;
        MaterialCost affordabilityWallet;
        bool affordableUpgrade;

        void ResetStations()
        {
            if (stationWorld)
            {
                stationWorld.ProcessingFinished -= OnFishProcessed;
                stationWorld.LocalUpgradePurchased -= OnLocalUpgradePurchased;
            }
            stationWorld = null;
            stationFactory = null;
            inspectedStock = null;
            creditedMaterial = -1;
            affordabilityTeamRevision = affordabilityPersonalRevision = -1;
            hasStock = hasDraft = canFeedDraft = canProcessDraft = false;
        }

        void OnLocalUpgradePurchased()
        {
            if (HintsEnabled) Complete("22");
        }

        void OnFishProcessed(MaterialCost yield, MaterialCost before, MaterialCost after, bool salvage)
        {
            if (!HintsEnabled || salvage || Done("18")) return;
            for (int i = 0; i < 4; i++)
            {
                if (MaterialStrip.Amount(after, i) <= MaterialStrip.Amount(before, i)) continue;
                creditedMaterial = i;
                Complete("18.credit");
                break;
            }
        }

        void ObserveStations()
        {
            if (stationWorld != World)
            {
                ResetStations();
                stationWorld = World;
                if (stationWorld)
                {
                    stationWorld.ProcessingFinished += OnFishProcessed;
                    stationWorld.LocalUpgradePurchased += OnLocalUpgradePurchased;
                    stationFactory = FindAnyObjectByType<Raid.Factory.FactoryVisuals>();
                }
            }
            var view = Ctx.View;
            if (view == null || !World) return;

            InspectStock(view);

            // A shared plan may already have been launched or cleared by a crew mate.
            if (!Done("16") && (hasDraft || view.reservoirSelectionRevision > 0 || World.FishRoute.sequence > 0)) Complete("16");
            if (!Done("22") && World.LocalProgress?.skills?.Count > 0) Complete("22");
            if (!Done("17") && (Done("17.full") || Done("17.short"))) Complete("17");
            if (ui.Page == UiPage.SkillTree && !Done("19")) Complete("19");
            if (ui.Page != UiPage.Terminal) return;
            if (Ctx.SelectedConsole?.kind == ShipConsoleKind.Reservoir && !Done("11")) Complete("11");
            if (Ctx.SelectedConsole?.kind == ShipConsoleKind.Depths && !Done("23.open")) Complete("23.open");
        }

        void InspectStock(TeamProgress view)
        {
            int count = World.RoutingCount, sequence = World.FishRoute.sequence;
            if (inspectedStock == view && inspectedSequence == sequence && inspectedRouteCount == count) return;
            inspectedStock = view;
            inspectedSequence = sequence;
            inspectedRouteCount = count;
            routing.Clear();
            for (int i = 0; i < count; ++i) routing.Add(World.ActiveRouteId(i));
            hasStock = hasDraft = false;
            canFeedDraft = canProcessDraft = true;
            foreach (var fish in view.tank)
            {
                if (!World.AvailableForPlanning(fish, routing)) continue;
                hasStock = true;
                if (!FishRouteQuote.IsDraft(fish)) continue;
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
            return face ? Aim(id, text, face, timed) : default;
        }

        TutorialHint StationHint()
        {
            var hint = SelectStationHint();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            ShortenStationProofInformation(ref hint);
#endif
            return hint;
        }

        TutorialHint SelectStationHint()
        {
            if (!Player || !World || Ctx.View == null) return default;
            bool reservoir = ui.Page == UiPage.Terminal && Ctx.SelectedConsole?.kind == ShipConsoleKind.Reservoir;
            bool navigation = ui.Page == UiPage.Terminal && Ctx.SelectedConsole?.kind == ShipConsoleKind.Depths;

            var feeding = FirstFeedingHint(reservoir);
            if (feeding.Id != null) return feeding;
            // Receipts are short-lived. Prefer the actual animated amount when it is on screen.
            if (!Done("18") && Done("18.credit"))
            {
                var resource = ui.processingReceipt.ResourceAmount(creditedMaterial);
                if (resource) return Aim("18", "Используйте полученные ресурсы для покупки улучшений.", resource, true);
                if (ui.Page == UiPage.None || reservoir || ui.Page == UiPage.SkillTree)
                {
                    var ledger = reservoir ? (ui.terminal.cardPage.gameObject.activeSelf ? ui.terminal.cardMaterials : ui.terminal.catalogMaterials)
                        : ui.Page == UiPage.SkillTree ? ui.skills.treasury : null;
                    if (ledger != null && creditedMaterial >= 0 && creditedMaterial < ledger.Length && ledger[creditedMaterial].isActiveAndEnabled)
                        return Aim("18", "Используйте полученные ресурсы для покупки улучшений.", ledger[creditedMaterial].value.transform, true);
                    return Note("18", "Используйте полученные ресурсы для покупки улучшений.", true);
                }
            }
            if (reservoir) return ReservoirLesson();
            if (navigation) return NavigationLesson();
            if (ui.Page == UiPage.SkillTree) return SkillLesson();
            if (ui.Page != UiPage.None) return default;
            if (Done("23") && !Done("25")) return ExpeditionGoal();
            if (!Player.IsInside) return default;
            if (!Done("10") && !Done("11") && !Done("19") && !Done("23.open")) return default;

            if (Done("11") && !Done("13") && ui.hud.instruments.normalFeeding.gameObject.activeInHierarchy)
                return FeedingClockHint();
            var route = World.FishRoute;
            if (route.active && !route.feeding && !Done("18.flow"))
            {
                const string text = "Следите за рыбой на конвейере. Ресурсы начисляются по мере завершения разделки.";
                return stationFactory && stationFactory.processorGrinder
                    ? Aim("18.flow", text, stationFactory.processorGrinder, true) : Note("18.flow", text, true);
            }

            if (!Done("25"))
            {
                if (!Done("11"))
                    return AtStation("11.monitor", "Здесь можно распределить пойманную рыбу.", ShipConsoleKind.Reservoir);
                if (hasDraft && Done("16") && !Done("15.feed.key"))
                    return AtStation("15.feed.key", "Кнопка кормления отправляет выбранную партию Кракену, когда он голоден.", ShipConsoleKind.Feed, true);
                if (hasDraft && canProcessDraft && !World.HasFishDispatch && !Done("18.switch"))
                    return AtStation("18.switch", "Кнопка переработчика отправляет выбранную партию на материалы для улучшений.", ShipConsoleKind.Process, true);
                if (!Done("19"))
                    return AtStation("19.monitor", "Здесь можно улучшать снаряжение и возможности команды.", ShipConsoleKind.SkillTree);
                if (!Done("23"))
                    return AtStation("23.monitor", "Используйте навигационный монитор для исследования новых глубин.", ShipConsoleKind.Depths);
            }
            if (Done("25") && Done("19") && !Done("22") && !Done("22.return") && AffordableUpgradeExists())
                return AtStation("22.return", "Ночью доступна покупка улучшения. В казне уже есть нужные ресурсы.", ShipConsoleKind.SkillTree, true);
            return default;
        }

        TutorialHint FeedingClockHint() =>
            Aim("13", "Следите за временем до кормления Кракена. Подготовьте рыбу к началу этого интервала.", ui.hud.instruments.normalFeeding, true);

        TutorialHint FirstFeedingHint(bool reservoir)
        {
            if (Done("17")) return default;
            var view = Ctx.View;
            if (view.gamePhase == GameCyclePhase.Night && view.feedingCycle > 0 && view.lastFeedingPercent >= 0)
            {
                if (view.lastFeedingPercent >= 100)
                    return Note("17.full", "Кракен сыт. Оставшийся улов можно использовать для развития.", true);
                return Note("17.short", "Кракен остался голодным. Недокорм приводит хищников к резервуару.", true);
            }
            if (view.gamePhase != GameCyclePhase.Feeding) return default;
            var terminal = ui.terminal;
            if (reservoir && !Done("17.satiety"))
            {
                var indicator = terminal.cardPage.gameObject.activeSelf ? terminal.perSelection[4] : terminal.catalogMaterials[4].value;
                return Aim("17.satiety", "Сравните насыщение Кракена с потребностью в корме.", indicator.transform, true);
            }
            if (!view.feedingStarted && view.feedingStartRemaining > 0)
            {
                if (ui.Page == UiPage.None && Player.IsInside && !World.HasFishDispatch)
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

        TutorialHint ReservoirLesson()
        {
            var terminal = ui.terminal;
            bool card = terminal.cardPage.gameObject.activeInHierarchy;
            var satiety = card ? terminal.perSelection[4] : terminal.catalogMaterials[4].forecast;
            if (!Done("12.kraken"))
                return Aim("12.kraken", "Кракен удерживает нашу подлодку и заставляет нас кормить его рыбой.", satiety.transform, true);
            if (!Done("12"))
                return Aim("12", "Если Кракен останется голодным, он пошлёт хищников атаковать наши запасы.", satiety.transform, true);
            if (!Done("13") && ui.hud.instruments.normalFeeding.gameObject.activeInHierarchy) return FeedingClockHint();
            if (!card)
            {
                if (!Done("14") || !Done("16"))
                {
                    var tile = terminal.TutorialFishTile();
                    if (tile) return Aim("14.card", "Откройте карточку рыбы в резервуаре.", tile.button.transform);
                    if (!hasStock && !Done("14.empty"))
                        return Note("14.empty", "Когда экипаж доставит рыбу, здесь появятся её карточки.", true);
                }
                return default;
            }
            if (terminal.quantitySlider.maxValue <= 0)
                return hasStock ? Aim("14.other", "Этот вид уже разобрали. Выберите другую рыбу в каталоге.", terminal.backButton.transform) : default;
            if (!Done("14.stock"))
                return Aim("14.stock", "Здесь указано, сколько рыб этого вида доступно в резервуаре.", terminal.stockValue.transform, true);
            if (!Done("14.yield"))
                return Aim("14.yield", "В этой колонке указан выход материалов за одну рыбу, в граммах.", terminal.perOne[0].transform, true);
            if (!Done("14.satiety"))
                return Aim("14.satiety", "Насыщение показывает, какую долю рациона даст одна рыба.", terminal.perOne[4].transform, true);
            if (!Done("14"))
                return Aim("14", "Ползунок и кнопки рядом с ним задают размер партии.", terminal.quantitySlider.transform, true);
            if (!Done("15.feed"))
                return Aim("15.feed", "Рыба, отданная Кракену, утоляет его голод.", terminal.perSelection[4].transform, true);
            if (!Done("15"))
                return Aim("15", "Переработанная рыба превращается в ресурсы для улучшений.", terminal.perSelection[0].transform, true);
            if (!Done("16"))
                return Aim("16.plan", "Выберите количество рыбы. Размер партии сохраняется автоматически.", terminal.quantitySlider.transform);
            if (!Done("16.forecast"))
                return Aim("16.forecast", "За выбранную партию вы получите либо указанные граммы материалов, либо указанный процент насыщения.", terminal.selectedColumn.transform, true);
            if (!Done("18.stock"))
                return Note("18.stock", "Хищники могут унести выбранную рыбу, пока партия остаётся в резервуаре и подача ещё не началась.", true);
            if (!Done("18.yield"))
                return Aim("18.yield", "Командные улучшения в разделе «Переработка» увеличивают выход материалов.", terminal.perSelection[0].transform, true);
            return default;
        }

        TutorialHint SkillLesson()
        {
            var tree = ui.skills;
            Transform heading = tree.TutorialBranchOpen ? tree.branchTitle.transform : tree.hubTitle.transform;
            if (!Done("20.personal"))
                return Aim("20.personal", "Индивидуальная прокачка улучшает ваше снаряжение и возможности.", tree.TutorialCategory("personal") ?? heading, true);
            if (!Done("20.team"))
                return Aim("20.team", "Командная прокачка улучшает подлодку и общие устройства экипажа.", tree.TutorialCategory("team") ?? heading, true);
            if (!Done("20"))
                return Aim("20", "В командном разделе «Технологии и изобретения» новое оборудование открывается за ресурсы, затем его можно улучшать.", tree.TutorialCategory("technology") ?? tree.TutorialCategory("team") ?? heading, true);
            if (!tree.TutorialBranchOpen)
            {
                if (!Done("21") && !Done("22"))
                {
                    var harpoon = tree.TutorialCategory("harpoon");
                    if (harpoon) return Aim("21.harpoon", "Откройте ветку гарпуна, чтобы осмотреть первое улучшение.", harpoon);
                    var personal = tree.TutorialCategory("personal");
                    if (personal) return Aim("21.personal", "Ветка «Гарпун» находится в индивидуальной прокачке.", personal);
                }
                return default;
            }
            if (Done("22")) return default;
            var card = tree.TutorialUpgrade(false);
            if (!card) return default;
            if (!Done("21.effect"))
                return Aim("21.effect", "Здесь показано, что изменит следующий ранг улучшения.", card.effect.transform, true);
            if (!Done("21.price"))
                foreach (var price in card.costs)
                    if (price && price.isActiveAndEnabled)
                        return Aim("21.price", "Рядом указаны запас каждого материала и стоимость следующего ранга.", price.transform, true);
            if (!Done("21.rank"))
                return Aim("21.rank", "Сверху указаны купленный и максимальный ранги.", card.rankLabel.transform, true);
            if (!Done("21"))
                return Aim("21", "Для покупки удерживайте {primary} на карточке. Полные ранги открывают следующие улучшения по линиям дерева.", card.caption.transform, true);
            if (!Ctx.View.CanBuyUpgrades)
                return Done("22.night") ? default : Aim("22.night", "Покупка улучшений доступна ночью, после кормления.", card.rankLabel.transform, true);
            var affordable = tree.TutorialUpgrade(true);
            if (affordable)
                return Aim("22.buy", "Удерживайте {primary} на карточке выбранного улучшения до заполнения рамки.", affordable.button.transform);
            if (AffordableUpgradeExists())
                return Done("22.other") ? default : Aim("22.other", "В другой ветке есть доступное улучшение. Вы можете выбрать любую покупку.", tree.backButton.transform, true);
            return Done("22.materials") ? default : Aim("22.materials", "Продолжайте ловить рыбу, чтобы накопить ресурсы для улучшений.", tree.treasury[0].value.transform, true);
        }

        bool AffordableUpgradeExists()
        {
            var profile = World.LocalProgress;
            var team = Ctx.View;
            if (!team.CanBuyUpgrades || profile == null) return false;
            if (affordabilityTeamRevision == team.teamRevision && affordabilityPersonalRevision == profile.revision &&
                affordabilityWallet.Equals(team.Treasury)) return affordableUpgrade;
            affordabilityTeamRevision = team.teamRevision;
            affordabilityPersonalRevision = profile.revision;
            affordabilityWallet = team.Treasury;
            foreach (var perk in SkillTreeDefinition.Perks)
            {
                var owned = perk.team ? team.teamSkills : profile.skills;
                int rank = SkillTreeDefinition.Rank(owned, perk.Line);
                if (rank == perk.MaxRank || !affordabilityWallet.Covers(perk.prices[rank])) continue;
                if (SkillTreeDefinition.IsAvailable(SkillTreeDefinition.Id(perk.Line, rank + 1), owned)) return affordableUpgrade = true;
            }
            return affordableUpgrade = false;
        }

        TutorialHint NavigationLesson()
        {
            var terminal = ui.terminal;
            UiNavigationDepthView current = null, other = null, unavailable = null;
            foreach (var card in terminal.depths)
            {
                if (card.depth == World.CurrentDepth) current = card;
                else if (card.depth > 0) other = card;
                else if (card.atlasCell > 0 && !unavailable) unavailable = card;
            }
            if (!Done("23.current") && current)
                return Aim("23.current", "Здесь находится подлодка. Шкала слева показывает глубину района.", current.artwork.transform, true);
            if (other)
            {
                bool open = Ctx.View.CanVisitDepth(other.depth);
                if (!open && !Done("23.locked"))
                    return Aim("23.locked", "Закрытая глубина пока недоступна для перехода.", other.artwork.transform, true);
                if (!open && !Done("23.unlock"))
                    return Aim("23.unlock", "Для рейса на вторую глубину нужен «Экспедиционный комплекс» в командной ветке «Подлодка».", other.artwork.transform, true);
                if (open && !Done("23.route"))
                    return Aim("23.route", "Этот район открыт. Выберите его, чтобы проложить курс.", other.artwork.transform, true);
                if (open && unavailable && !Done("23.unavailable"))
                    return Aim("23.unavailable", "Затемнённые районы пока недоступны для рейса.", unavailable.artwork.transform, true);
            }
            if (!Done("23"))
                return Aim("23", "Для перехода соберите экипаж на борту и освободите клеть. Отправляйтесь после завершения подачи и обороны.", terminal.diveButton.transform, true);
            return ExpeditionGoal();
        }

        TutorialHint ExpeditionGoal()
        {
            if (!Done("24"))
                return Note("24", "На больших глубинах водится более ценная рыба, но обитатели становятся опаснее.", true);
            if (!Done("25"))
                return Note("25", "Найдите чудовище страшнее Кракена, способное одолеть его и освободить нашу команду.", true);
            return default;
        }
    }
}
