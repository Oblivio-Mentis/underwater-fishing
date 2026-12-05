#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.IO;
using System.Linq;
using Raid.Nereid;
using UnityEngine;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable FishingInterruptProof()
        {
            await Wait(() => world.TutorialProfileReceived, 15);
            Check(world.IsServerInitialized && world.TutorialLearner(diver, "fish.solo"), "fresh onboarded solo fishing profile");
            if (!world.Team.firstFeedingClockStarted)
            {
                var chamber = NereidAirlock.Active;
                await Wait(() => !world.Airlock.Busy, 20);
                if (world.Airlock.Phase == AirlockPhase.InnerOpen) await CycleAirlock(chamber, true);
                diver.Teleport(chamber.PassagePoint(true, true));
                await Delay(.3f);
                diver.Teleport(chamber.PassagePoint(true, false));
                await Wait(() => world.Team.firstFeedingClockStarted, 5);
            }
            var tool = ui.Context.Harpoon;
            int initialCount = tool.CatchCount;
            var stages = new[] { FishLessonStage.GreenIntro, FishLessonStage.EnterYellow, FishLessonStage.YellowWarning,
                FishLessonStage.ReturnGreen, FishLessonStage.GreenResume, FishLessonStage.StaminaFocus,
                FishLessonStage.Reeling, FishLessonStage.RedFailure };
            try
            {
                for (int i = 0; i < stages.Length; i++)
                {
                    var stage = stages[i];
                    var fish = await HookPracticeFish(tool);
                    if (stage != FishLessonStage.GreenIntro)
                    {
                        tool.QaHoldOwned(false, 15, true);
                        if (stage is FishLessonStage.ReturnGreen or FishLessonStage.GreenResume or FishLessonStage.StaminaFocus or FishLessonStage.Reeling)
                        {
                            await Wait(() => fish.LessonStage == FishLessonStage.YellowWarning, 10);
                            tool.QaHoldOwned(false, 0, true);
                            tool.QaHoldOwned(false, 15, true);
                        }
                        await Wait(() => fish.LessonStage == stage, 12);
                    }
                    if (stage == FishLessonStage.RedFailure)
                    {
                        float day = world.Team.dayElapsed, oxygen = diver.Oxygen;
                        await Wait(() => world.Team.dayElapsed > day && diver.Oxygen < oxygen, .4f);
                        Check(fish.LessonStage == stage && tool.HookedFish == fish,
                            $"F21 before red detach, day {day:F3}->{world.Team.dayElapsed:F3}, oxygen {oxygen:F3}->{diver.Oxygen:F3}");
                    }

                    // Test two ordinary interruption paths, including a range break while red is already committed.
                    if ((i & 1) == 0) Check(tool.QaReleaseOwned(true), "player released hook during " + stage);
                    else diver.Teleport(fish.transform.position + Vector3.up * (tool.FishingRange + 8f));
                    tool.QaHoldOwned(false, 0, true);
                    await Wait(() => !tool.HookedFish && fish.LessonStage == FishLessonStage.None && fish.HookCount == 0, 5);
                    await Delay(.12f);
                    Check(world.TutorialLearner(diver, "fish.solo") && tool.CatchCount == initialCount &&
                        tool.FishingLessonLostUntil <= Time.unscaledTime && tool.LineLength <= .01f,
                        $"F13 {stage} ended normally, no critical notice, stale line, credit or loot");
                }
                await HookPracticeFish(tool);
                Check(tool.LineTension < FishLesson.Caution, "last interrupted fight restarts at green with a fresh line");
            }
            finally
            {
                tool.QaHoldOwned(false, 0, true);
                if (tool.HookedFish) tool.QaReleaseOwned(true);
            }
        }

        async Awaitable LateCrewProof()
        {
            Directory.CreateDirectory(Arg("-tut-shared"));
            await Wait(() => ui.Context.Players.Count == 3 && world.TutorialProfileReceived, 105);
            var tool = ui.Context.Harpoon;
            tool.SelectSlot(0);
            try
            {
                if (world.IsServerInitialized) await LateCrewHost(tool);
                else await LateCrewPeer(tool);
            }
            finally
            {
                tool.QaHoldOwned(false, 0, true);
                if (tool.HookedFish) tool.QaReleaseOwned(true);
            }
        }

        async Awaitable LateCrewHost(HarpoonTool tool)
        {
            var peers = ui.Context.Players.Where(p => p != diver).OrderBy(p => p.OwnerId).ToArray();
            var early = peers[0];
            var late = peers[1];
            await DuoWait("ready-" + early.OwnerId);
            await DuoWait("ready-" + late.OwnerId);
            Check(ui.Context.Players.All(p => world.TutorialLearner(p, "fish.crew")), "three real learners before the shared hook");
            DuoSignal("early-" + early.OwnerId);
            DuoSignal("late-" + late.OwnerId);
            var fish = await StageDuoFight("trio", tool, early);
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => fish.LessonStage == FishLessonStage.YellowWarning, 12);
            tool.QaHoldOwned(false, 0, true);
            await Wait(() => fish.LessonStage == FishLessonStage.GreenResume, 5);
            Check(fish.HookCount == 2, "original pair performed both required yellow releases before the third harpoon");
            DuoSignal("third-enter");
            var thirdTool = late.GetComponent<HarpoonTool>();
            float nextPlacement = 0;
            await Wait(() =>
            {
                if (fish.HookCount == 3 && thirdTool.HookedFish == fish) return true;
                if (Time.unscaledTime >= nextPlacement && TryCatchView(fish, 4.1f, out var from))
                {
                    nextPlacement = Time.unscaledTime + .18f;
                    Vector3 ray = from - fish.transform.position;
                    foreach (float yaw in new[] { -75f, 100f, 160f, 0f })
                    {
                        var eye = fish.transform.position + Quaternion.AngleAxis(yaw, Vector3.up) * ray;
                        var aim = fish.transform.position - eye;
                        if (!GoodCatchEye(eye, fish.transform.position) || (eye - tool.FishingAnchor).sqrMagnitude < 2f ||
                            (eye - early.transform.position).sqrMagnitude < 2f ||
                            !Physics.Raycast(eye, aim.normalized, out var hit, aim.magnitude + 1f, tool.tuning.hitMask, QueryTriggerInteraction.Ignore) ||
                            hit.collider.GetComponentInParent<FishActor>() != fish) continue;
                        late.Teleport(eye - Vector3.up * .6f);
                        break;
                    }
                }
                return false;
            }, 26);
            await DuoWait("third-stage", 7);
            Check(fish.LessonStage == FishLessonStage.GreenResume && world.TutorialLearner(late, "fish.crew"),
                "third validated hook joined the live stage without restarting the pair's clock");
            DuoSignal("resume");
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => fish.LessonStage == FishLessonStage.Reeling, 10);
            await Wait(() => !world.TutorialLearner(diver, "fish.crew") && !world.TutorialLearner(early, "fish.crew"), 16);
            Check(world.TutorialLearner(late, "fish.crew") && (fish.Mode == FishMode.Captured || fish.Mode == FishMode.Transported),
                "F19 actual heavy catch credited both original owners and kept the late learner eligible");
            DuoSignal("trio-finish");
            await DuoWait("checked-" + early.OwnerId, 10);
            await DuoWait("checked-" + late.OwnerId, 10);
        }

        async Awaitable LateCrewPeer(HarpoonTool tool)
        {
            DuoSignal("ready-" + diver.OwnerId);
            await Wait(() => File.Exists(DuoFile("early-" + diver.OwnerId)) || File.Exists(DuoFile("late-" + diver.OwnerId)), 25);
            bool late = File.Exists(DuoFile("late-" + diver.OwnerId));
            await DuoWait(late ? "third-enter" : "hook-trio");
            var expected = late ? FishLessonStage.GreenResume : FishLessonStage.None;
            FishActor fish = null;
            await Wait(() =>
            {
                fish = ui.Context.Players.Where(p => p != diver).Select(p => p.GetComponent<HarpoonTool>().HookedFish)
                    .FirstOrDefault(f => f && f.RequiresPartner && f.LessonStage == expected);
                return fish;
            }, 8);
            Check(!tool.HookedFish && !ui.Tutorial.Done("fish.crew"), "remote real owner has no hook or inherited skill before entry");
            await Wait(() =>
            {
                if (tool.HookedFish == fish) return true;
                diver.LookAtConsole(fish.transform.position);
                tool.QaFireOwned(true);
                return false;
            }, 25);
            if (!late)
            {
                tool.QaHoldOwned(false, 15, true);
                await Wait(() => fish.LessonStage == FishLessonStage.YellowWarning, 12);
                tool.QaHoldOwned(false, 0, true);
                await Wait(() => fish.LessonStage == FishLessonStage.GreenResume, 5);
            }
            else
            {
                await Wait(() => fish.HookCount == 3 && ui.Tutorial.VisibleId == "fish.lesson.resume", 6);
                Check(fish.LessonStage == FishLessonStage.GreenResume, "late owner sees only the shared current stage");
                Photo("F19-late-third-harpoon");
                DuoSignal("third-stage");
            }
            await DuoWait("resume");
            tool.QaHoldOwned(false, 15, true);
            await DuoWait("trio-finish", 28);
            if (!late) await Wait(() => ui.Tutorial.Done("fish.crew"), 4);
            Check(ui.Tutorial.Done("fish.crew") == !late, late ? "missed mandatory yellow was not credited" : "original peer earned heavy lesson");
            DuoSignal("checked-" + diver.OwnerId);
        }
    }
}
#endif
