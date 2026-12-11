using Raid.Nereid;
using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        FishActor firstFish;
        float nextFishSurvey;

        bool InLock => NereidAirlock.Active && NereidAirlock.Active.Contains(Player.transform.position);
        void ResetFishing() { firstFish = null; nextFishSurvey = 0; }

        TutorialHint PassageHint(string id, string text, bool returning)
        {
            var room = NereidAirlock.Active;
            if (!room) return Note(id, text);
            bool insideLock = InLock;
            bool seaDoor = returning != insideLock;
            return Point(id, text, room.DoorCentre(seaDoor));
        }

        TutorialHint PracticeFightHint()
        {
            var tool = Ctx.Harpoon;
            if (!tool || tool.HoldingHeavyCatch) return default;
            var fish = tool.HookedFish;
            if (!fish) return Time.unscaledTime < tool.FishingLessonLostUntil ?
                Note("fish.lesson.lost", "Рыба сорвалась") : default;
            if (fish.Mode < FishMode.Hooked || fish.Mode > FishMode.Tired) return default;

            if (Done(fish.RequiresPartner ? "fish.crew" : "fish.solo")) return default;
            var phase = fish.LessonStage;
            var reel = ui.hud.reel;
            if (phase == FishLessonStage.RedFailure) return Note("fish.lesson.red", "Отпустите {primary}");
            bool yellow = phase == FishLessonStage.YellowWarning ||
                phase == FishLessonStage.None && !fish.RequiresPartner && tool.LineTension >= LineTensionArc.Caution;
            if (yellow) return ArcHint("fish.lesson.yellow", "Отпустите {primary}", reel ? reel.tensionArc : null,
                (LineTensionArc.Caution + LineTensionArc.Danger) * .5f);
            if ((phase is FishLessonStage.None or FishLessonStage.StaminaFocus ||
                phase == FishLessonStage.Reeling && VisibleId == "manual.stamina") &&
                (!fish.RequiresPartner || fish.HookCount >= 2) && !Done("manual.stamina") &&
                reel && reel.ShowsStamina(fish) && eye && (fish.Stamina > 0 || VisibleId == "manual.stamina"))
            {
                var point = eye.WorldToViewportPoint(fish.transform.position);
                if (phase != FishLessonStage.None || point.z > eye.nearClipPlane && point.x is >= 0 and <= 1 && point.y is >= 0 and <= 1)
                    return ArcHint("manual.stamina", "Удерживайте {primary} — силы рыбы снижаются",
                        reel.staminaArc, reel.staminaArc.Load * .5f, true, 3f);
            }
            if (phase == FishLessonStage.None) return default;
            if (phase == FishLessonStage.Reeling) return Note("manual.reel", "{primary} Подтягивайте рыбу");
            return ArcHint("manual.hold", "Удерживайте {primary}", reel ? reel.tensionArc : null,
                LineTensionArc.Caution * .5f);
        }

        TutorialHint ArcHint(string id, string text, LineTensionArc arc, float fraction, bool timed = false, float seconds = 0)
        {
            if (!arc || !arc.isActiveAndEnabled) return timed ? default : Note(id, text);
            float angle = Mathf.Lerp(arc.startAngle, arc.endAngle, fraction) * Mathf.Deg2Rad;
            return UiAim(id, text, arc.rectTransform, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * arc.radius, timed, seconds);
        }

        TutorialHint FishingHint(bool feed)
        {
            var tool = Ctx.Harpoon;
            if (!tool || tool.HookedFish && !tool.HoldingHeavyCatch || tool.AssistTarget || tool.TetherActive ||
                tool.HasDefenseLine || tool.OpenNet != null || tool.NetInputContext) return default;
            bool processed = Done(TutorialMilestones.Processed);
            var cycle = Ctx.View.manualCycle;
            if (processed && (cycle.satisfied || Done(TutorialMilestones.Fed) && !(feed && cycle.cycleId == 1))) return default;
            bool hasLooseFish = tool.CatchCount > 0;
            bool hasCatch = hasLooseFish || tool.HasPackedFish(Ctx.View);
            if (hasCatch || (feed && Player.IsInside && !InLock && Ctx.View.crewHeldFish > 0))
            {
                string id = feed ? "manual.mouth" : "manual.belt";
                string text = "Рыбу можно переработать";
                if (feed) text = hasLooseFish ? "Выберите рыбу и бросьте её в пасть кракена" :
                    hasCatch ? "Выгрузите улов из невода в пасть кракена" : "Экипаж уже поймал рыбу. Принесите её к пасти кракена";
                if (!Player.IsInside || InLock)
                    return PassageHint("manual.return.catch", feed ? "Вернитесь через шлюз, чтобы покормить кракена" :
                        "Рыбу можно переработать. Вернитесь с уловом через шлюз", true);
                var target = World.TutorialCatchSink(feed, Player.transform.position);
                return target ? Aim(id, text, target) : Note(id, text);
            }
            if (Player.IsInside || InLock)
                return PassageHint("manual.exit", feed ? "Выйдите в море за рыбой для кракена" : "Выходите в море", false);
            if (Done("fish.solo")) return feed ? Note("manual.catchForKraken", "Поймайте рыбу для кракена") : default;
            if (tool.HandsFull || !eye || !tool.tuning) return default;
            var from = eye.transform.position;
            if (!SuitableFish(firstFish, tool, from, float.PositiveInfinity)) firstFish = null;
            if (Time.unscaledTime >= nextFishSurvey)
            {
                nextFishSurvey = Time.unscaledTime + .45f;
                firstFish = NearestFish(tool, from, float.PositiveInfinity);
            }
            return firstFish ? Aim("manual.catch", "Поймайте рыбу", firstFish.transform) :
                Note("manual.catch", "Поймайте рыбу");
        }

        bool SuitableFish(FishActor fish, HarpoonTool tool, Vector3 eye, float nearby) =>
            fish && fish.IsClientInitialized && fish.isActiveAndEnabled && fish.AvailableForSoloCatch &&
            fish.depthTier == World.CurrentDepth && (fish.transform.position - eye).sqrMagnitude <= nearby * nearby &&
            tool.CanStowCatch(fish);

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

    }
}
