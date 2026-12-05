#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using Raid.Nereid;
using UnityEngine;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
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
                await Wait(() =>
                {
                    if (tool.FindCatchSlot(pair[0]) >= 0) return true;
                    if (tool.HookedFish == first) diver.QaSwimToward(first.transform.position, .25f);
                    return false;
                }, 16);
            }
            finally { diver.QaSwimToward(default, 0); }
            await Wait(() => ui.Tutorial.Done("practice.catch1") && ui.Tutorial.Done("fish.solo"), 6);
            Check(!ui.Tutorial.Done("practice.catch2") && !ui.Tutorial.Done("practice.cage"),
                "capture at full stamina without winding awards one distinct fish and leaves the cage lesson pending");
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
                if (!CargoDispatch.CanLoad(world, diver)) continue;
                if (CargoDispatch.TryLoadAim(world, diver, out var direction))
                {
                    tool.RequestCargoBatch(direction);
                    break;
                }
            }
            await Wait(() => world.View.cargo.Exists(item => item.id == id) && tool.FindCatchSlot(id) < 0, 8);
            Check(!world.View.deliveredIds.Contains(id), "actual basket contents are in transit only after a dispatch");
        }

        async Awaitable R2DispatchProof()
        {
            var control = world.container.GetComponentInChildren<CargoDispatch>();
            Check(world.View.hoistPhase == HoistPhase.Loading && world.View.HoistFishCount(world.progression) > 0,
                "dispatch control has real transferable fish");
            foreach (var offset in new[] { new Vector3(1.05f,-.6f,0), new Vector3(.85f,-.6f,-.72f), new Vector3(.9f,-.05f,-.45f) })
            {
                await StageFleetPosition(control.transform.position + control.Frame.TransformDirection(offset));
                diver.LookAtConsole(control.transform.position);
                await Delay(.45f);
                if (!CargoDispatch.CanUse(diver)) continue;
                Photo("R2-cage-button");
                world.Command(WorldAction.Hoist, 0);
                break;
            }
            await Wait(() => world.View.hoistPhase != HoistPhase.Loading, 8);
        }

        async Awaitable R2WaitForFirstDelivery()
        {
            await Wait(() => ui.Tutorial.Done("practice.delivery2") &&
                world.LocalProgress.firstDiveDeliveredIds?.Count == 2, 70);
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

