using Raid.Nereid;
using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector : MonoBehaviour
    {
        FishActor firstFish, teachingFight;
        CargoBasket recoveryBasket;
        Camera fishingEye;
        long seenLanding, seenLoading, inventoryCatch, cargoCatch;
        int teachingHook;
        float seaEnteredAt = -1f, nextFishSurvey;
        bool tensionShown, localLoadSeen;

        void ResetFishing()
        {
            firstFish = teachingFight = null;
            recoveryBasket = null;
            fishingEye = null;
            teachingHook = 0;
            tensionShown = localLoadSeen = false;
            inventoryCatch = RememberedCatch;
            cargoCatch = RememberedCargo;
            seenLanding = Ctx?.Harpoon ? Ctx.Harpoon.LastLandedCatch : 0;
            seenLoading = Ctx?.Harpoon ? Ctx.Harpoon.LastLoadedCatch : 0;
            seaEnteredAt = -1f;
            nextFishSurvey = 0;
        }

        bool InLock => NereidAirlock.Active && NereidAirlock.Active.Contains(Player.transform.position);

        void ObserveFishing()
        {
            var tool = Ctx.Harpoon;
            if (!Player || !tool || !World || Ctx.View == null || Done("07") && Done("10")) return;
            bool chamber = InLock;
            bool outside = !chamber && !Player.IsInside;
            if (chamber || outside) Complete("01");
            if (outside)
            {
                Complete("02");
                if (seaEnteredAt < 0f) seaEnteredAt = ReadyAge;
            }
            else seaEnteredAt = -1f;

            var hooked = tool.HookedFish;
            if (hooked != teachingFight || (hooked && teachingHook != hooked.HookSequence))
            {
                teachingFight = hooked;
                teachingHook = hooked ? hooked.HookSequence : 0;
                tensionShown = false;
            }
            if (hooked && !hooked.RequiresPartner && hooked.Mode is >= FishMode.Hooked and <= FishMode.Tired)
            {
                Complete("03");
                Complete("04");
                if (VisibleSeconds("05") >= 3.5f) tensionShown = true;
            }

            if (seenLanding != tool.LastLandedCatch && tool.LastLandedCatch > 0)
            {
                seenLanding = tool.LastLandedCatch;
                RememberedCatch = seenLanding;
                if (!localLoadSeen && !Done("09") && !ManifestHas(Ctx.View, cargoCatch)) RememberedCargo = cargoCatch = 0;
                if (tool.FindCatchSlot(inventoryCatch) < 0) inventoryCatch = seenLanding;
                Complete("03");
                Complete("04");
                Complete("05");
                Complete("06");
            }

            ObserveCatchDelivery(tool, Ctx.View);
            if (Done("06") && Done("09") && Player.IsInside && !chamber && !Player.IsDead)
                Complete("10");
        }

        void ObserveCatchDelivery(HarpoonTool tool, TeamProgress view)
        {
            if (seenLoading != tool.LastLoadedCatch && tool.LastLoadedCatch > 0)
            {
                seenLoading = tool.LastLoadedCatch;
                if (!Done("09")) RememberedCargo = cargoCatch = seenLoading;
                localLoadSeen = true;
                Complete("08");
            }
            // A teammate can pick up this exact catch and place it in the basket.
            long landed = RememberedCatch;
            bool landedInBasket = ManifestHas(view, landed);
            if (!Done("09") && landed > 0 && tool.FindCatchSlot(landed) < 0 && (landedInBasket || view.deliveredIds.Contains(landed)))
            {
                if (cargoCatch != landed && !localLoadSeen && !ManifestHas(view, cargoCatch) &&
                    (landedInBasket || !view.deliveredIds.Contains(cargoCatch))) RememberedCargo = cargoCatch = landed;
                Complete("08");
            }
            if (Done("08") && inventoryCatch > 0 && tool.FindCatchSlot(inventoryCatch) < 0 &&
                (inventoryCatch == cargoCatch || ManifestHas(view, inventoryCatch) || view.deliveredIds.Contains(inventoryCatch)))
                Complete("07");
            if (Done("08") && !Done("09"))
            {
                bool sent = view.hoistPhase != HoistPhase.Loading && ManifestHas(view, cargoCatch);
                bool delivered = cargoCatch > 0 && view.deliveredIds.Contains(cargoCatch);
                bool freshInPocket = NeedsFreshLoad(tool, view);
                if (!freshInPocket && (sent || delivered))
                {
                    Complete("09");
                    RememberedCargo = 0;
                }
                else if (!freshInPocket && !localLoadSeen && !ManifestHas(view, cargoCatch) &&
                    !delivered && view.HoistFishCount(World.progression) > 0)
                {
                    // Across campaigns an old ID can have no counterpart in this world.
                    // Follow a real fish in the current shipment, including one a crewmate started.
                    foreach (var item in view.cargo)
                        if (!item.IsSalvage) { RememberedCargo = cargoCatch = item.id; break; }
                }
            }
        }

        static bool ManifestHas(TeamProgress view, long id)
        {
            if (id <= 0) return false;
            foreach (var item in view.cargo)
                if (item.id == id) return true;
            return false;
        }

        bool NeedsFreshLoad(HarpoonTool tool, TeamProgress view) =>
            !localLoadSeen && tool.FindCatchSlot(RememberedCatch) >= 0 && !ManifestHas(view, cargoCatch);

        TutorialHint FishingHint()
        {
            var tool = Ctx.Harpoon;
            if (!tool || !World || !Player || Ctx.View == null || !tool.tuning ||
                ui.Page != UiPage.None || Player.IsHelpless || Player.IsTrapped) return default;

            if (!Done("07") && inventoryCatch > 0)
            {
                var slots = ui.hud.instruments.slots;
                int slot = tool.FindCatchSlot(inventoryCatch);
                if (slots != null && slot >= 0 && slot < slots.Length && slots[slot] &&
                    slots[slot].gameObject.activeInHierarchy && !(slot == tool.ActiveSlot && tool.HandsFull))
                {
                    var rect = (RectTransform)slots[slot].transform;
                    return UiAim("07", "Пойманная рыба находится в вашем инвентаре.", rect, rect.rect.center, true, 2.5f);
                }
            }
            if (Done("06") && Done("09"))
                return Done("10") ? default : LockHint(true);
            if (Player.IsInside || InLock) return LockHint(false);
            if (seaEnteredAt < 0f || ReadyAge - seaEnteredAt < SwimDelay) return default;

            if (!Done("06"))
            {
                if (tool.HookedFish) return FightHint(tool);
                return FindFishHint(tool, false);
            }
            if (!Done("08"))
                return tool.CatchCount > 0 ? LoadHint("08", "Доставьте улов в клетку.", tool) : FindFishHint(tool, true);

            var view = Ctx.View;
            if (view.hoistPhase != HoistPhase.Loading) return default;
            if (NeedsFreshLoad(tool, view)) return LoadHint("08", "Доставьте улов в клетку.", tool);
            if (view.HoistFishCount(World.progression) <= 0)
            {
                // A fresh session can start with an empty cage after loading was learned elsewhere.
                if (view.cargo.Count == 0)
                    return tool.CatchCount > 0 ? LoadHint("08", "Доставьте улов в клетку.", tool) : FindFishHint(tool, true);
                return default;
            }
            var basket = Basket();
            return basket && basket.Dispatch ? Aim("09", "Отправьте улов на подлодку.", basket.Dispatch.transform) : default;
        }

        TutorialHint LockHint(bool returning, string contextId = null, string contextText = null)
        {
            var room = NereidAirlock.Active;
            if (!room) return default;
            bool chamber = InLock;
            bool seaDoor = returning ? !chamber : chamber;
            string id = contextId ?? (returning ? "10" : chamber ? "02" : "01");
            string text = contextText ?? (returning ? "Возвращайтесь на подлодку." : chamber ? "Выходите в море." : "Отправляйтесь на рыбалку.");
            Vector3 approach = room.PassagePoint(seaDoor, chamber);
            if (returning && !chamber && (Player.transform.position - approach).sqrMagnitude > 64f)
                return Point(id, text, approach);
            if (World.Airlock.Busy) return default;
            if (World.Airlock.CanRequest(seaDoor))
            {
                var pad = room.GetPad(seaDoor ? (chamber ? 2 : 3) : (chamber ? 1 : 0));
                return pad && pad.CanRequest ? Aim(id, text, pad.transform) : default;
            }
            return Point(id, text, room.PassagePoint(seaDoor, !chamber));
        }

        TutorialHint FightHint(HarpoonTool tool)
        {
            var fish = tool.HookedFish;
            var reel = ui.hud.reel;
            if (fish.RequiresPartner || fish.Mode is < FishMode.Hooked or > FishMode.Tired || !reel || !reel.Visible)
                return default;
            var arc = tensionShown ? reel.staminaArc : reel.tensionArc;
            if (!arc || !arc.isActiveAndEnabled || arc.canvasRenderer.GetAlpha() < .1f) return default;
            string key = HudKeyLabel.For(tool.FireBinding, "—");
            string text = tensionShown ? $"Когда шкала выносливости опустеет, рыба ослабеет. Удерживайте {key}, чтобы подтянуть её." :
                $"Удерживайте {key} для подмотки. Отпускайте, чтобы натяжение оставалось в зелёной или жёлтой зоне.";
            float angle = Mathf.Lerp(arc.startAngle, arc.endAngle, tensionShown ? .75f : .28f) * Mathf.Deg2Rad;
            var offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * arc.radius;
            return UiAim(tensionShown ? "06" : "05", text, arc.rectTransform, offset);
        }

        TutorialHint FindFishHint(HarpoonTool tool, bool refill)
        {
            if (World.IsNight || !tool.OwnsHarpoon || tool.HandsFull || tool.HookedFish || tool.AssistTarget ||
                tool.HasDefenseLine || tool.HasBallLine || tool.TetherActive || Player.RemoraOnFace ||
                World.IsHoldingGosha(Player) || World.GoshaKnocked(Player)) return default;
            if (!fishingEye) fishingEye = Player.GetComponentInChildren<Camera>();
            if (!fishingEye) return default;

            Vector3 eye = fishingEye.transform.position;
            float range = tool.FishingRange;
            float nearby = Mathf.Max(46f, range * 2f);
            if (!SuitableFish(firstFish, tool, eye, nearby)) firstFish = null;
            if (Time.unscaledTime >= nextFishSurvey)
            {
                nextFishSurvey = Time.unscaledTime + .45f;
                if (!firstFish || !ClearToFish(tool, eye, firstFish))
                    firstFish = NearestFish(tool, eye, nearby);
            }
            if (!firstFish)
                return tool.HasFullCreel && tool.CatchCount > 0 ? LoadHint("pockets", "Освободите место для улова в клетке.", tool) : default;
            if (tool.ActiveSlot != 0)
            {
                string slotKey = HudKeyLabel.For(tool.FirstSlotBinding, "—");
                return FishActionHint("equip-harpoon", $"Выберите гарпун клавишей {slotKey}.");
            }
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
                return FishActionHint("04", $"Нажмите {HudKeyLabel.For(tool.FireBinding, "—")}, чтобы выстрелить из гарпуна.");
            return Aim("aim-harpoon", "Наведите гарпун на рыбу.", firstFish.transform);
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

        FishActor NearestFish(HarpoonTool tool, Vector3 eye, float nearby)
        {
            FishActor best = null;
            float bestDistance = nearby * nearby;
            foreach (var actor in World.ClientManager.Objects.Spawned.Values)
            {
                if (!actor || !actor.TryGetComponent<FishActor>(out var fish) || !SuitableFish(fish, tool, eye, nearby)) continue;
                float distance = (fish.transform.position - eye).sqrMagnitude;
                if (distance > bestDistance || !ClearToFish(tool, eye, fish)) continue;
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
            if (relative.sqrMagnitude > 64f) return Aim(id, text, frame);
            var interior = CargoDispatch.Interior;
            Vector3 point = interior.center;
            // The sliding loading shutter is on the +X face. Approach the opening before entering the basket.
            if (!interior.Contains(relative) && relative.x < interior.max.x)
                point.x = CargoBasket.Width * .5f + 1.15f;
            return Point(id, text, frame.TransformPoint(point));
        }
    }
}
