#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using Raid.Nereid;
using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        internal void ReadBackgroundReviewFrame()
        {
            if (!Application.isFocused && desired.Timed)
                profile.ReadVisible(desired.Id, display.ReadableDelta, desired.Duration);
        }

        internal void StagePreviouslyLearnedRoute()
        {
            for (int i = 1; i <= 25; i++) Complete(i.ToString("00"));
        }
    }

    internal sealed partial class TutorialAcceptance
    {
        async Awaitable ContextProof()
        {
            string shared = Arg("-tut-context-shared");
            if (!string.IsNullOrEmpty(shared)) Directory.CreateDirectory(shared);
            if (!world.IsServerInitialized)
            {
                if (string.IsNullOrEmpty(shared)) throw new ArgumentException("Context peer requires -tut-context-shared.");
                await ContextPeer(shared);
                return;
            }

            var lesson = ui.Tutorial;
            Check(!lesson.Done("Radar") && !lesson.Done("Oxygen.Gauge") && !lesson.Done("Gosha"), "fresh contextual lessons");
            lesson.StagePreviouslyLearnedRoute();
            var deck = diver.transform.position;
            var instruments = ui.hud.instruments;
            DefenseViewFromWater(world.threats);
            await ContextShown("Radar", instruments.submarine.transform);
            diver.Teleport(deck);
            await ContextHidden("Radar");
            Check(!lesson.Done("Radar"), "interrupted radar lesson remains available");
            DefenseViewFromWater(world.threats);
            await ContextShown("Radar", instruments.submarine.transform);
            await Wait(() => lesson.Done("Radar"), 15);

            float health = diver.Health;
            diver.TakePredatorImpact(12f, Vector3.zero);
            Check(diver.Health < health, "server registered actual impact damage");
            await ContextShown("Health", instruments.healthBar.transform);
            // A new critical condition must interrupt the lower-priority health reading.
            diver.DamageOxygen(Mathf.Max(0, diver.Oxygen - diver.AirCapacity * .20f));
            await ContextShown("Oxygen.Gauge", instruments.oxygenBar.transform);
            await ContextShown("Oxygen.Return");
            var returning = lesson.ReviewHint;
            var room = NereidAirlock.Active;
            Check(returning.HasPosition && Vector3.Distance(returning.Position, room.PassagePoint(true, false)) < .1f ||
                returning.HasTarget && returning.Target == room.GetPad(3).transform, "return arrow leads to the real sea-side airlock");
            diver.Teleport(deck);
            await Wait(() => lesson.Done("Oxygen.Return"), 7);
            await ContextHidden("Oxygen.Return");
            await Wait(() => diver.Oxygen >= diver.AirCapacity * .9f, 20);

            world.Team.goshaTamed = world.Team.goshaMet = true;
            world.ResetGosha();
            await Wait(() => world.View.goshaTamed && world.Gosha.Active, 10);
            uint pats = world.Gosha.Pats;
            await Wait(() =>
            {
                if (world.IsHoldingGosha(diver)) return true;
                var at = world.Gosha.Position;
                diver.Teleport(at - world.Gosha.Heading * .55f + Vector3.up * .05f);
                diver.LookAtConsole(at);
                world.RequestGosha(GoshaAction.Pet);
                return false;
            }, 10);
            await ContextShown("Gosha");
            var pet = lesson.ReviewHint;
            Check(world.Gosha.Pats > pats && world.Gosha.Rider == diver.OwnerId &&
                (pet.HasPosition && Vector3.Distance(pet.Position, world.Gosha.Position) < 1f ||
                 pet.HasTarget && pet.Target == world.PetPromptAnchor(false)), "Gosha tutorial targets the companion held by this diver");
            await Wait(() => lesson.Done("Gosha"), 14);
            world.RequestGosha(GoshaAction.Pet);
            await Wait(() => !world.IsHoldingGosha(diver), 4);
            await ContextHidden("Gosha");

            var gear = ui.Context.Harpoon;
            var profile = world.Team.Player(world.ProgressKey(diver));
            var unlock = TechCatalog.Find("trap").Upgrade("unlock").Perk;
            Check(profile != null && !world.Team.CanTakeTechFromRack(profile, "trap", 0, out _), "locked trap cannot enter the inventory");
            world.Team.teamSkills.Add(SkillTreeDefinition.Id(unlock.Line, 1));
            Check(world.Team.TakeTechFromRack(profile, "trap", 0, null, out var reason), "actual rack-to-pocket issue " + reason);
            gear.SyncInventionPockets(profile.pocketStacks);
            await ContextShown("Equipment.trap", instruments.slots[TechSlot.FirstPocket].transform);
            Check(gear.InventionInSlot(TechSlot.FirstPocket).kind == "trap" && lesson.ReviewHint.Text.Contains(TechCatalog.Find("trap").tutorial),
                "slot and help belong to the unlocked catalog item");
            await Wait(() => lesson.Done("Equipment.trap"), 14);
            await ContextHidden("Equipment.trap");

            DiverMotor friend = null;
            if (!string.IsNullOrEmpty(shared))
            {
                await Wait(() => File.Exists(Path.Combine(shared, "ready")) && ui.Context.Players.Count == 2, 95);
                friend = ui.Context.Players.First(p => p != diver);
                friend.Teleport(deck + Vector3.right * 1.35f);
                friend.Trap();
                await ContextShown("Rescue.Crew", friend.transform);
                ui.Context.Rescue.QaPressF(diver.tuning.rescueSeconds + 1.5f, true);
                await Wait(() => ui.Context.Rescue.CompletedRescues > 0 && !friend.CanBeRescued && lesson.Done("Rescue.Crew"), 10);
                await ContextHidden("Rescue.Crew");
            }

            FishActor heavy = null;
            await Wait(() => (heavy = FishActor.ServerSchool.FirstOrDefault(f => f && f.RequiresPartner && f.depthTier == world.CurrentDepth &&
                f.InHabitat && f.Mode == FishMode.Roam && TryCatchView(f, 4.5f, out _))), 60);
            await Wait(() =>
            {
                if (gear.HookedFish == heavy) return true;
                if (TryCatchView(heavy, 4.5f, out var eye))
                {
                    diver.Teleport(eye - Vector3.up * .6f);
                    diver.LookAtConsole(heavy.transform.position);
                    if (Vector3.Dot(diver.AimDirection, (heavy.transform.position - eye).normalized) > .997f) gear.QaFireOwned(true);
                }
                return false;
            }, 17);
            await ContextShown("CoopFish.Partner", heavy.transform);
            await Wait(() => lesson.Done("CoopFish.Partner"), 13);
            Check(heavy.HookCount == 1 && gear.HookedFish == heavy && gear.CatchCount == 0, "one real owner line does not land a partner fish");
            if (friend)
            {
                File.WriteAllText(Path.Combine(shared, "second-hook"), heavy.ObjectId.ToString());
                await Wait(() =>
                {
                    if (heavy.HookCount >= 2) return true;
                    if (TryCatchView(heavy, 3f, out var eye)) friend.Teleport(eye - Vector3.up * .6f);
                    return false;
                }, 23);
                await ContextShown("CoopFish.Reels", heavy.transform);
                await Wait(() => lesson.Done("CoopFish.Reels") && File.Exists(Path.Combine(shared, "two-hooks")), 16);
                File.WriteAllText(Path.Combine(shared, "finish"), "ok");
            }
            heavy.ReleaseHook(gear);
            await Wait(() => !gear.HookedFish, 5);
            await ContextHidden("CoopFish.Reels");
            Check(!DiverMotor.PressureEnabled && !instruments.pressureRow.gameObject.activeInHierarchy && !lesson.Done("Pressure"),
                "current pressure-disabled build keeps the pressure gauge and lesson dormant");
        }

        async Awaitable ContextPeer(string shared)
        {
            ui.Tutorial.StagePreviouslyLearnedRoute();
            File.WriteAllText(Path.Combine(shared, "ready"), diver.OwnerId.ToString());
            await Wait(() => File.Exists(Path.Combine(shared, "second-hook")), 220);
            Check(!ui.Tutorial.Done("Rescue.Crew"), "receiving aid did not award the rescuer's lesson to its target");
            var gear = ui.Context.Harpoon;
            var host = ui.Context.Players.First(p => p != diver).GetComponent<HarpoonTool>();
            var fish = host.HookedFish;
            Check(fish && fish.RequiresPartner && !gear.HookedFish && !ui.Tutorial.Done("CoopFish.Partner"),
                "the first player's hook leaves the second player's local lesson untouched");
            await Wait(() =>
            {
                if (gear.HookedFish == fish) return true;
                if (ui.Page == UiPage.Pause) ui.ShowPage(UiPage.None);
                diver.LookAtConsole(fish.transform.position);
                gear.QaFireOwned(true);
                return false;
            }, 20);
            await ContextShown("CoopFish.Reels", fish.transform);
            await Wait(() => ui.Tutorial.Done("CoopFish.Reels"), 14);
            File.WriteAllText(Path.Combine(shared, "two-hooks"), "ok");
            await Wait(() => File.Exists(Path.Combine(shared, "finish")), 25);
        }

        async Awaitable ContextShown(string id, Transform target = null)
        {
            Log("wait for " + id);
            await Wait(() => ui.Tutorial.VisibleId == id && ui.Tutorial.ReviewHint.Id == id, 15);
            var hint = ui.Tutorial.ReviewHint;
            if (target) Check(hint.HasTarget && hint.Target == target && target.gameObject.activeInHierarchy, "visible target for " + id);
            Photo("context-" + id);
        }

        async Awaitable ContextHidden(string id)
        {
            await Wait(() => ui.Tutorial.VisibleId != id && ui.Tutorial.ReviewHint.Id != id, 6);
            Log("hidden " + id);
        }
    }
}
#endif
