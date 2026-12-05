#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using Raid.Nereid;
using UnityEngine;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable R2HaulCheckpointProof()
        {
            await Wait(() => world.TutorialProfileReceived, 12);
            if (world.View.r2Tutorial && world.View.firstFeedingClockStarted)
            {
                Check(world.IsServerInitialized && ui.Tutorial.Done("practice.secondExit") && !world.View.tutorialFed,
                    "saved second-exit checkpoint with an active feeding goal");
                if (!world.View.SecondDiveFoodReady(world.progression)) await R2SecondHaulProof();
                await R2ReturnAndFeed();
                return;
            }
            Check(world.IsServerInitialized && world.View.r2Tutorial && ui.Tutorial.Done("practice.exit") &&
                !ui.Tutorial.Done("practice.catch1") && !world.View.firstFeedingClockStarted,
                "saved first-exit checkpoint with the same profile, before its first landing");
            await R2CatchAndShipProof();
        }

        async Awaitable<long[]> R2CatchPairProof()
        {
            var tool = ui.Context.Harpoon;
            await Wait(() => ui.Tutorial.Done("practice.exit") && world.View.r2Tutorial, 12);
            var pair = new long[2];
            var first = await HookPracticeFish(tool, FishLessonStage.GreenIntro, true);
            pair[0] = first.CargoId;
            Check(first.Stamina > 0 && !tool.Reeling, "first fish still has stamina at the start of the close catch");
            try
            {
                float deadline = Time.realtimeSinceStartup + 20;
                float nextLog = 0;
                while (tool.HookedFish == first && tool.FindCatchSlot(pair[0]) < 0 && Time.realtimeSinceStartup < deadline)
                {
                    if (tool.AttachedContact.Resolve(out _, out var contact, out _, out _))
                    {
                        diver.QaSwimToward(contact, .28f, tool.tuning.captureRange * .35f, true);
                        if (Time.realtimeSinceStartup >= nextLog)
                        {
                            Log($"close swim id={pair[0]} distance={Vector3.Distance(tool.FishingAnchor,contact):F2} " +
                                $"capture={tool.tuning.captureRange:F2} winding={tool.Reeling} stamina={first.Stamina:F2} oxygen={diver.Oxygen:F1}");
                            nextLog = Time.realtimeSinceStartup + 2;
                        }
                    }
                    await Delay(.08f);
                }
                await Wait(() => tool.FindCatchSlot(pair[0]) >= 0, 3);
            }
            finally { diver.QaSwimToward(default, 0); }
            await Wait(() => ui.Tutorial.Done("practice.catch1") && ui.Tutorial.Done("fish.solo"), 6);
            Check(!ui.Tutorial.Done("practice.catch2") && !ui.Tutorial.Done("practice.cage"),
                "capture at full stamina without winding awards one distinct fish and leaves the cage lesson pending");
            await Wait(() => ui.Tutorial.VisibleId == "first.another", 6);
            Photo("R2-first-catch");
            var second = await HookPracticeFish(tool, FishLessonStage.None, true);
            pair[1] = second.CargoId;
            await FinishOrdinaryCatch(tool, second);
            await Wait(() => ui.Tutorial.Done("practice.catch2") &&
                world.LocalProgress.firstDiveCatchIds?.Contains(pair[1]) == true, 6);
            Check(pair[0] != pair[1] && tool.FindCatchSlot(pair[0]) >= 0 && !ui.Tutorial.Done("practice.delivery2"),
                "two real personal catches in inventory before any delivery");
            Photo("R2-two-personal-catches");
            return pair;
        }

        async Awaitable R2LoadFishProof(long id)
        {
            var tool = ui.Context.Harpoon;
            var control = world.container.GetComponentInChildren<CargoDispatch>();
            await Wait(() => world.View.hoistPhase == HoistPhase.Loading, 70);
            if (world.View.cargo.Exists(item => item.id == id))
            {
                Check(tool.FindCatchSlot(id) < 0, "specimen moved with the preceding physical batch");
                return;
            }
            int slot = tool.FindCatchSlot(id);
            Check(slot >= 0, "personally carried specimen before cargo load " + id);
            tool.SelectSlot(slot);
            foreach (var offset in new[] { new Vector3(1.12f, -.30f, -.35f), new Vector3(2.14f, -.18f, -.4f), Vector3.zero })
            {
                await StageFleetPosition(control.Frame.TransformPoint(offset));
                diver.LookAtConsole(control.Frame.position);
                await Delay(.45f);
                if (!CargoDispatch.TryLoadAim(world,diver,out _) || !tool.FishLoadTarget(out _,out _)) continue;
                ui.QaHoldCargo(1.25f);
                await Delay(1.4f);
                if (tool.FindCatchSlot(id) < 0 || world.View.cargo.Exists(item=>item.id==id)) break;
            }
            await Wait(() => world.View.cargo.Exists(item => item.id == id) && tool.FindCatchSlot(id) < 0, 8);
            Check(!world.View.deliveredIds.Contains(id), "actual basket contents are in transit only after a dispatch");
        }

        async Awaitable R2DispatchProof()
        {
            var control = world.container.GetComponentInChildren<CargoDispatch>();
            Check(world.View.hoistPhase == HoistPhase.Loading && world.View.HoistFishCount(world.progression) > 0,
                "dispatch control has real transferable fish");
            var camera = diver.GetComponentInChildren<Camera>();
            var rescue = diver.GetComponent<RescueTool>();
            var offsets = new[] { new Vector3(1.05f,-.6f,0), new Vector3(.85f,-.6f,-.72f),
                new Vector3(.9f,-.05f,-.45f), new Vector3(1.55f,-.62f,.34f) };
            float expires = Time.realtimeSinceStartup + 40;
            int attempts = 0;
            while (world.View.hoistPhase == HoistPhase.Loading && Time.realtimeSinceStartup < expires)
            {
                if (diver.IsDead) break;
                if (diver.CanBreakRaidGrip)
                {
                    if (rescue) rescue.QaStruggle(.7f);
                    await Delay(.35f);
                    continue;
                }
                var offset = offsets[attempts++ % offsets.Length];
                await StageFleetPosition(control.transform.position + control.Frame.TransformDirection(offset));
                float aimedUntil = Time.realtimeSinceStartup + 1.4f;
                while (Time.realtimeSinceStartup < aimedUntil && world.View.hoistPhase == HoistPhase.Loading)
                {
                    diver.LookAtConsole(control.transform.position);
                    await Delay(.14f);
                    ui.QaPointAtMonitor();
                    if (ui.CargoButton != control || CargoDispatch.Aimed(diver, camera) != control ||
                        !CargoDispatch.CanUse(diver) || ui.CommandPending) continue;
                    if (ui.QaClickReticle())
                    {
                        Photo("R2-cage-button");
                        await Delay(.30f);
                    }
                }
                if (world.View.hoistPhase == HoistPhase.Loading)
                    Log($"cargo button retry={attempts} local={ui.CargoButton == control} serverAim={CargoDispatch.CanUse(diver)} " +
                        $"held={diver.RaidGripVisual} health={diver.Health:F0} oxygen={diver.Oxygen:F0} pending={ui.CommandPending}");
            }
            Check(world.View.hoistPhase != HoistPhase.Loading,
                $"physical cargo button started the hoist, attempts={attempts} held={diver.RaidGripVisual} " +
                $"health={diver.Health:F0} oxygen={diver.Oxygen:F0}");
        }

        async Awaitable R2WaitForFirstDelivery()
        {
            await Wait(() => ui.Tutorial.Done("practice.delivery2") &&
                world.LocalProgress.firstDiveDeliveredIds?.Count == 2 &&
                world.LocalProgress.firstDiveDeliveredIds.TrueForAll(world.View.deliveredIds.Contains), 70);
            Check(world.LocalProgress.firstDiveDeliveredIds.TrueForAll(id =>
                world.View.deliveredIds.Contains(id) && world.LocalProgress.firstDiveCatchIds.Contains(id)),
                "shared dispatch credited this owner's delivered catches exactly once");
        }

        async Awaitable R2CatchAndShipProof()
        {
            var pair = await R2CatchPairProof();
            await R2LoadFishProof(pair[0]);
            await R2LoadFishProof(pair[1]);
            await R2DispatchProof();
            Check(!ui.Tutorial.Done("practice.delivery2"), "button press alone does not credit arrival");
            await R2WaitForFirstDelivery();
        }

        async Awaitable R2SecondHaulProof()
        {
            var tool = ui.Context.Harpoon;
            await Wait(() => world.View.firstFeedingClockStarted && ui.Tutorial.Done("practice.secondExit"), 12);
            Check(!world.View.SecondDiveFoodReady(world.progression), "first-trip stock does not count towards second-trip food");
            int shipments = 0;
            var awaiting = world.View.cargo.FindAll(item => world.View.secondDiveCatchIds.Contains(item.id));
            if (awaiting.Count > 0)
            {
                // Restarting the process preserves the real loaded cage or the shipment already in transit.
                if (world.View.hoistPhase == HoistPhase.Loading) await R2DispatchProof();
                await Wait(() => awaiting.TrueForAll(item => world.View.secondDiveDeliveredIds.Contains(item.id)), 65);
                shipments++;
            }
            while (!world.View.SecondDiveFoodReady(world.progression))
            {
                var ids = new List<long>();
                long food = 0;
                foreach (var item in world.View.tank)
                    if (!item.dispatchCommitted && world.View.secondDiveDeliveredIds.Contains(item.id))
                        food += world.View.FoodValue(item, world.progression);
                do
                {
                    var fish = await HookPracticeFish(tool, FishLessonStage.None, true);
                    long id = fish.CargoId;
                    food += world.View.FoodValue(fish.offering);
                    await FinishOrdinaryCatch(tool, fish);
                    ids.Add(id);
                } while (shipments > 0 && ids.Count < 4 && !tool.HasFullCreel && food < world.View.CurrentFoodRequirement(world.progression));
                Check(!world.View.SecondDiveFoodReady(world.progression), "second-trip catches in inventory are not a delivered food supply");
                foreach (long id in ids) await R2LoadFishProof(id);
                Check(!world.View.SecondDiveFoodReady(world.progression), "the loaded basket does not count as available food");
                await R2DispatchProof();
                await Wait(() => ids.TrueForAll(id => world.View.secondDiveDeliveredIds.Contains(id)), 65);
                shipments++;
                Check(shipments < 12, "second-trip shipments are making progress toward the current requirement");
            }
            Photo("R2-enough-real-food");
            Check(shipments > 0 && world.View.tank.Exists(item => world.View.secondDiveDeliveredIds.Contains(item.id)),
                "fresh catches from actual shipments meet the current feeding requirement");
        }
    }
}
#endif

