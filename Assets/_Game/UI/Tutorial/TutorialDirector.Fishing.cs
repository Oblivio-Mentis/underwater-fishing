using Raid.Nereid;
using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector : MonoBehaviour
    {
        FishActor firstFish;
        CargoBasket recoveryBasket;
        Camera fishingEye;
        long seenLanding, inventoryCatch;
        float seaEnteredAt = -1f, nextFishSurvey, inventoryNoticeUntil;

        void ResetFishing()
        {
            firstFish = null;
            recoveryBasket = null;
            fishingEye = null;
            inventoryCatch = RememberedCatch;
            seenLanding = Ctx?.Harpoon ? Ctx.Harpoon.LastLandedCatch : 0;
            seaEnteredAt = -1f;
            nextFishSurvey = inventoryNoticeUntil = 0;
        }

        bool InLock => NereidAirlock.Active && NereidAirlock.Active.Contains(Player.transform.position);

        void ObserveFishing()
        {
            var tool = Ctx.Harpoon;
            if (!Player || !tool || !World || Ctx.View == null) return;
            if (Player.IsInside || InLock) seaEnteredAt = -1f;
            else if (seaEnteredAt < 0f) seaEnteredAt = ReadyAge;

            long landed = tool.LastLandedCatch;
            if (landed <= 0 || seenLanding == landed) return;
            seenLanding = RememberedCatch = inventoryCatch = landed;
            if (!Done("07")) inventoryNoticeUntil = Time.unscaledTime + 10f;
        }

        TutorialHint PracticeFightHint()
        {
            var tool = Ctx.Harpoon;
            if (!tool || !Player || Player.IsHelpless || ui.Page != UiPage.None) return default;
            var fish = tool.HookedFish;
            if (!fish)
                return Time.unscaledTime < tool.FishingLessonLostUntil
                    ? Note("fish.lesson.lost", "Рыба сорвалась") : default;
            var phase = fish.LessonStage;
            if (phase == FishLessonStage.None) return default;
            var (id, text) = phase switch
            {
                FishLessonStage.GreenIntro or FishLessonStage.EnterYellow => ("intro", "Удерживайте {primary}"),
                FishLessonStage.YellowWarning => ("yellow", "Отпустите {primary}!"),
                FishLessonStage.ReturnGreen or FishLessonStage.GreenResume => ("resume", "Снова удерживайте {primary}"),
                FishLessonStage.StaminaFocus => ("stamina", "Удерживайте {primary}"),
                FishLessonStage.Reeling => ("reel", "Удерживайте {primary}, чтобы притянуть рыбу"),
                _ => ("red", string.Empty)
            };
            string key = "fish.lesson." + id;
            var reel = ui.hud.reel;
            if (!reel || !reel.Visible || phase is FishLessonStage.Reeling or FishLessonStage.RedFailure)
                return Note(key, text);
            var arc = phase == FishLessonStage.StaminaFocus ? reel.staminaArc : reel.tensionArc;
            if (!arc || !arc.isActiveAndEnabled) return Note(key, text);
            float fraction = phase == FishLessonStage.StaminaFocus ? .6f : phase == FishLessonStage.YellowWarning
                ? (arc.caution + arc.danger) / 2f : arc.caution / 2f;
            float angle = Mathf.Lerp(arc.startAngle, arc.endAngle, fraction) * Mathf.Deg2Rad;
            return UiAim(key, text, arc.rectTransform, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * arc.radius);
        }

        TutorialHint FishingHint()
        {
            var tool = Ctx.Harpoon;
            if (!tool || !World || !Player || Ctx.View == null || !tool.tuning ||
                ui.Page != UiPage.None || Player.IsHelpless || Player.IsTrapped) return default;
            if (tool.HookedFish && !tool.HoldingHeavyCatch || Time.unscaledTime < tool.FishingLessonLostUntil) return PracticeFightHint();
            if (Ctx.View.r2Tutorial) return R2FishingHint(tool);
            if (Time.unscaledTime < inventoryNoticeUntil && inventoryCatch > 0)
            {
                var slots = ui.hud.instruments.slots;
                int slot = tool.FindCatchSlot(inventoryCatch);
                if (slots != null && slot >= 0 && slot < slots.Length && slots[slot] && slots[slot].gameObject.activeInHierarchy)
                    return Aim("07", "Пойманная рыба находится в вашем инвентаре.", slots[slot].transform, true, 2.3f);
            }

            if (Done("practice.process")) return default;

            // A crewmate may have run the cycle on the first trip. Offer the personal action
            // again on a later trip only while its actual panel is in reach and under the reticle.
            var pad = ui.AimedPad;
            if (pad && pad.CanRequest && !Done(pad.Sea ? "practice.flood" : "practice.drain"))
                return Aim(pad.Sea ? "practice.lock.flood" : "practice.lock.drain", AirlockAction(pad.Sea), pad.transform);
            var view = Ctx.View;
            bool afloat = !Player.IsInside && !InLock;
            bool shipment = view.hoistPhase != HoistPhase.Loading || view.deliveredIds.Count > 0 || view.tank.Count > 0;
            // A shared shipment lets everyone return. Personal skill credit comes only from the accepted server command.
            if (Player.IsInside && !InLock && (shipment || Done("practice.return"))) return default;
            if (Player.IsInside || InLock) return LockHint(shipment && Done("practice.exit"));
            if (!afloat || seaEnteredAt < 0f || ReadyAge - seaEnteredAt < SwimDelay) return default;
            bool ownsCatch = tool.CatchCount > 0 || tool.HoldingHeavyCatch;
            if (ownsCatch && (!Done("practice.cage") || !Done("practice.dispatch") && view.cargo.Count == 0) && view.hoistPhase == HoistPhase.Loading)
            {
                var load = LoadHint("cargo.approach", "Подплывите к клети, чтобы выгрузить рыбу.", tool);
                if (load.Id != null) return load;
            }
            if (!Done("practice.dispatch") && view.hoistPhase == HoistPhase.Loading && view.HoistFishCount(World.progression) > 0)
            {
                var basket = Basket();
                return basket && basket.Dispatch ? Aim("cargo.dispatch", "Нажмите {cargoDispatch}, чтобы поднять клеть с уловом.", basket.Dispatch.transform) : default;
            }
            if (shipment && !Done("practice.return")) return LockHint(true);
            if (!Done("fish.solo") || !shipment && !ownsCatch && !Done("practice.cage"))
                return FindFishHint(tool, Done("fish.solo"));
            return default;
        }

        static string AirlockAction(bool flood) => flood ? "Нажмите {airlockAction}, чтобы затопить шлюз." : "Нажмите {airlockAction}, чтобы осушить шлюз.";

        TutorialHint SecondDiveReturnHint()
        {
            const string text = "Улова достаточно для кормления. Возвращайтесь на подлодку.";
            if (NereidAirlock.Active) return LockHint(true, "second.return", text);
            var vessel = NereidVessel.Active;
            return vessel ? Point("second.return", text, vessel.transform.position) : Note("second.return", text);
        }

        TutorialHint R2FishingHint(HarpoonTool tool)
        {
            var view = Ctx.View;
            bool aboard = Player.IsInside && !InLock;
            if (view.firstFeedingClockStarted)
            {
                if (view.tutorialFirstAttemptResolved || view.feedingStarted || aboard) return default;
                if (!Done("practice.secondExit") && !view.tutorialFeedingReady)
                    return Note("second.haul", "Поймайте и отправьте на подлодку достаточно рыбы для Кракена.");
                if (view.TutorialFeedingOpen && !view.tutorialExtendedWindow)
                    return LockHint(true, "feed.return", "Кракен голоден. Вернитесь на подлодку, чтобы отправить доступный корм.");
                if (view.TutorialFeedingPending ? !view.tutorialFeedingReady : !view.SecondDiveFoodReady(World.progression))
                    return Note("second.haul", "Поймайте и отправьте на подлодку достаточно рыбы для Кракена.");
                return SecondDiveReturnHint();
            }
            if (Done("practice.return") || Done("practice.joinStock")) return default;
            if (Done("practice.delivery2")) return aboard ?
                Note("first.waitReturn", "Улов доставлен. Подтверждаем возвращение на подлодку.") :
                LockHint(true, "first.return", "Возвращайтесь на подлодку.");
            if (aboard && Done("practice.exit"))
            {
                var pending = World.LocalProgress?.firstDiveCatchIds;
                if (pending != null && view.cargo.Exists(item => pending.Contains(item.id)))
                    return view.hoistPhase == HoistPhase.Loading
                        ? LockHint(false, "first.dispatch", "Отправьте оставшийся улов из клети.")
                        : Note("first.waitCage", "Дождитесь доставки улова.");
                return LockHint(false, "first.refill", "Поймайте и доставьте недостающую рыбу.");
            }
            if (Player.IsInside || InLock) return LockHint(false);
            bool second = Done("practice.catch1");
            if (!Done("practice.exit") && !Done("tour.hud")) return default;
            if (!second && (seaEnteredAt < 0f || ReadyAge - seaEnteredAt < SwimDelay))
                return Note("first.prepare", "Подготовьте гарпун и осмотритесь в поисках рыбы.");
            if (second && !Done("practice.catch2") && tool.HoldingHeavyCatch)
                return Note("first.another", "Поймайте ещё одну рыбу. Сначала освободите руки.");
            if (!Done("practice.catch2"))
                return FindFishHint(tool, false, second);
            var ids = World.LocalProgress?.firstDiveCatchIds;
            bool carried = ids?.Exists(id => tool.FindCatchSlot(id) >= 0 || tool.HoldingHeavyCatch && tool.HeldCargoId == id) == true;
            bool aboardCage = ids != null && view.cargo.Exists(item => ids.Contains(item.id));
            if (view.hoistPhase != HoistPhase.Loading && (aboardCage || carried))
                return Note("first.waitCage", "Дождитесь доставки улова и возвращения клети.");
            if (carried)
            {
                var load = LoadHint("first.cage", "Доставьте улов в клеть.", tool);
                if (load.Id != null) return load;
            }
            if ((carried || aboardCage) && view.hoistPhase == HoistPhase.Loading && view.HoistFishCount(World.progression) > 0)
            {
                var basket = Basket();
                return basket && basket.Dispatch ? Aim("first.dispatch", "Отправьте улов на подлодку. Нажмите {cargoDispatch}.", basket.Dispatch.transform) : default;
            }
            if (aboardCage || carried) return Note("first.full", "Для доставки освободите место в резервуаре.");
            return FindFishHint(tool, true);
        }

        TutorialHint LockHint(bool returning, string contextId = null, string contextText = null)
        {
            var room = NereidAirlock.Active;
            if (!room) return default;
            bool chamber = InLock;
            bool seaDoor = returning ? !chamber : chamber;
            Vector3 approach = room.PassagePoint(seaDoor, chamber);
            if (contextId != null && (Player.transform.position - approach).sqrMagnitude > 64f)
                return Point(contextId, contextText, approach);
            if ((Player.transform.position - approach).sqrMagnitude > 36f)
                return Point("practice.lock.approach", returning ? "Возвращайтесь на подлодку." : "Подойдите к шлюзу.", approach);
            if (World.Airlock.Busy) return Note("practice.lock.wait", "Дождитесь окончания цикла шлюза.");
            if (World.Airlock.CanRequest(seaDoor))
            {
                var pad = room.GetPad(seaDoor ? (chamber ? 2 : 3) : (chamber ? 1 : 0));
                if (!pad || !pad.CanRequest) return default;
                return Aim(contextId ?? (seaDoor ? "practice.lock.flood" : "practice.lock.drain"), contextText ?? AirlockAction(seaDoor), pad.transform);
            }
            return Point(contextId ?? "practice.lock.walk", contextText ?? (returning ? "Возвращайтесь на подлодку." :
                chamber ? "Выходите в море." : "Войдите в шлюз."), room.PassagePoint(seaDoor, !chamber));
        }



        TutorialHint FindFishHint(HarpoonTool tool, bool refill, bool second = false)
        {
            if (World.IsNight || !tool.OwnsHarpoon || tool.HandsFull || tool.HookedFish || tool.AssistTarget ||
                tool.HasDefenseLine || tool.HasBallLine || tool.TetherActive || Player.RemoraOnFace ||
                World.IsHoldingGosha(Player) || World.GoshaKnocked(Player)) return default;
            if (!fishingEye) fishingEye = Player.GetComponentInChildren<Camera>();
            if (!fishingEye) return default;

            Vector3 eye = fishingEye.transform.position;
            float range = tool.FishingRange;
            float nearby = Mathf.Max(46f, range * 2f);
            if (!SuitableFish(firstFish, tool, eye, float.PositiveInfinity)) firstFish = null;
            if (Time.unscaledTime >= nextFishSurvey)
            {
                nextFishSurvey = Time.unscaledTime + .45f;
                if (!firstFish || !ClearToFish(tool, eye, firstFish))
                {
                    firstFish = NearestFish(tool, eye, nearby) ?? NearestFish(tool, eye, float.PositiveInfinity);
                    if (!firstFish && World.FirstPractice)
                        firstFish = NearestFish(tool, eye, float.PositiveInfinity, requireClearSight: false);
                }
            }
            if (second && !firstFish) return Note("first.another", "Поймайте ещё одну рыбу.");
            if (!firstFish)
                return tool.HasFullCreel && tool.CatchCount > 0 ? LoadHint("pockets", "Освободите место для улова в клетке.", tool) :
                    World.FirstPractice ? Note("first.search", "Осмотрите воду вокруг подлодки и найдите рыбу.") : default;
            if (tool.ActiveSlot != 0)
            {
                return FishActionHint("equip-harpoon", "Выберите гарпун клавишей {slot}.");
            }
            if (second) return Aim("first.another", "Поймайте ещё одну рыбу.", firstFish.transform);
            if (refill) return Aim("new-catch", "Поймайте рыбу для клетки.", firstFish.transform);
            if ((firstFish.transform.position - eye).sqrMagnitude > range * range)
                return Aim("03", "Подплывите к рыбе.", firstFish.transform);
            Complete("03");
            if (!tool.ShotReady)
            {
                var tracking = Aim("04", string.Empty, firstFish.transform);
                tracking.Text = string.Empty;
                return tracking;
            }
            if (HarpoonTool.AimCast(tool.tuning, eye, fishingEye.transform.forward, out var hit, range) &&
                hit.collider.GetComponentInParent<FishActor>() == firstFish)
                return FishActionHint("04", "Нажмите {primary}, чтобы выстрелить из гарпуна.");
            return Ctx.View.r2Tutorial ? Aim("first.aim", "Прицельтесь в рыбу и выстрелите {primary}.", firstFish.transform) :
                Aim("aim-harpoon", "Наведите гарпун на рыбу.", firstFish.transform);
        }

        bool SuitableFish(FishActor fish, HarpoonTool tool, Vector3 eye, float nearby) =>
            fish && fish.IsClientInitialized && fish.isActiveAndEnabled && fish.AvailableForSoloCatch &&
            fish.depthTier == World.CurrentDepth && (fish.transform.position - eye).sqrMagnitude <= nearby * nearby &&
            tool.CanStowCatch(fish);

        TutorialHint FishActionHint(string id, string text)
        {
            var hint = Aim(id, text, firstFish.transform);
            if (ui.hud.ShowsActionOn(firstFish.transform)) hint.Text = string.Empty;
            return hint;
        }

        FishActor NearestFish(HarpoonTool tool, Vector3 eye, float nearby, bool requireClearSight = true)
        {
            FishActor best = null;
            float bestDistance = nearby * nearby;
            foreach (var actor in World.ClientManager.Objects.Spawned.Values)
            {
                if (!actor || !actor.TryGetComponent<FishActor>(out var fish) || !SuitableFish(fish, tool, eye, nearby)) continue;
                float distance = (fish.transform.position - eye).sqrMagnitude;
                if (distance > bestDistance || (requireClearSight && !ClearToFish(tool, eye, fish))) continue;
                bestDistance = distance;
                best = fish;
            }
            return best;
        }

        static bool ClearToFish(HarpoonTool tool, Vector3 eye, FishActor fish) =>
            !Physics.Linecast(eye, fish.transform.position, out var hit, tool.tuning.hitMask, QueryTriggerInteraction.Ignore) ||
            hit.collider.GetComponentInParent<FishActor>() == fish;

        CargoBasket Basket()
        {
            if (!recoveryBasket && World.container) recoveryBasket = World.container.GetComponentInChildren<CargoBasket>();
            return recoveryBasket && recoveryBasket.isActiveAndEnabled ? recoveryBasket : null;
        }

        TutorialHint LoadHint(string id, string text, HarpoonTool tool)
        {
            var view = Ctx.View;
            if (view.hoistPhase != HoistPhase.Loading || view.CargoUsed + tool.SmallestCatchSize > view.Capacity(World.progression))
                return default;
            var basket = Basket();
            if (!basket) return default;
            var frame = basket.transform;
            var relative = frame.InverseTransformPoint(Player.transform.position + Vector3.up * .6f);
            if (CargoDispatch.CanLoad(World, Player) && tool.FishLoadTarget(out _, out _))
                return Aim("cargo.load", "Выгрузите рыбу, нажав {cargoLoad}.", frame);
            var interior = CargoDispatch.Interior;
            if (relative.sqrMagnitude > 64f)
            {
                var approach = Point(id, text, frame.TransformPoint(new Vector3(interior.max.x + .7f, interior.center.y, interior.center.z)));
                approach.WorldHighlight = frame;
                return approach;
            }
            Vector3 point = interior.center;
            // The sliding loading shutter is on the +X face. Approach the opening before entering the basket.
            if (!interior.Contains(relative) && relative.x < interior.max.x)
                point.x = CargoBasket.Width * .5f + 1.15f;
            var entry = Point("cargo.enter", "Заплывите внутрь клети.", frame.TransformPoint(point));
            entry.WorldHighlight = frame;
            return entry;
        }
    }
}
