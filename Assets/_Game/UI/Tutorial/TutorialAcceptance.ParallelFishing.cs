#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.IO;
using System.Linq;
using Raid.Nereid;
using UnityEngine;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        string ParallelFile(string name) => Path.Combine(Arg("-tut-shared"), "parallel-" + name);
        void ParallelSignal(string name) => File.WriteAllText(ParallelFile(name), "ok");

        async Awaitable ParallelFishingProof()
        {
            Directory.CreateDirectory(Arg("-tut-shared"));
            await Wait(() => ui.Context.Players.Count == 2 && world.TutorialProfileReceived, 100);
            var tool = ui.Context.Harpoon;
            tool.SelectSlot(0);
            try
            {
                if (world.IsServerInitialized) await ParallelFishingHost(tool);
                else await ParallelFishingPeer(tool);
            }
            finally
            {
                diver.QaSwimToward(default, 0);
                tool.QaHoldOwned(false, 0, true);
                if (tool.HookedFish) tool.QaReleaseOwned(true);
            }
        }

        async Awaitable VerifyFishingMiss(HarpoonTool tool)
        {
            FishActor candidate = null;
            await Wait(() => (candidate = AccessibleCandidate()) != null, 30);
            Check(TryCatchView(candidate, 6, out var from), "ocean position for a deliberate miss");
            diver.Teleport(from - Vector3.up * .6f);
            var camera = diver.GetComponentInChildren<Camera>();
            int shot = tool.ShotSequence, count = tool.CatchCount;
            bool fired = false;
            foreach (float yaw in bearings)
            {
                var heading = Quaternion.AngleAxis(yaw, Vector3.up) * (Vector3.forward + Vector3.up * 1.5f).normalized;
                diver.LookAtConsole(camera.transform.position + heading * 8);
                await Delay(.24f);
                if (Vector3.Dot(heading, diver.AimDirection) < .99f ||
                    HarpoonTool.AimCast(tool.tuning, tool.FishingAnchor, diver.AimDirection, out _, tool.FishingRange)) continue;
                if ((fired = tool.QaFireOwned(true))) break;
            }
            Check(fired, "owned shot into clear water");
            await Wait(() => tool.ShotSequence != shot, 4);
            Check(tool.LastShotSurface == HarpoonSurface.OpenWater && !tool.HookedFish && tool.CatchCount == count &&
                !ui.Tutorial.Done("fish.solo") && tool.FishingLessonLostUntil <= Time.unscaledTime,
                "F24 server-confirmed miss has no lesson, loot or loss notification");
        }

        async Awaitable ParallelFishingHost(HarpoonTool tool)
        {
            var peer = ui.Context.Players.First(p => p != diver);
            await Wait(() => File.Exists(ParallelFile("peer-ready")), 30);
            Check(world.TutorialLearner(diver, "fish.solo"), "fresh onboarded learner");
            world.LearnTutorial(peer, "fish.solo");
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
            await VerifyFishingMiss(tool);
            var learner = await HookPracticeFish(tool);
            var gear = peer.GetComponent<HarpoonTool>();
            FishActor ordinary = null;
            await Wait(() =>
            {
                ordinary = FishActor.ServerSchool.FirstOrDefault(f => f && f != learner && f.depthTier == world.CurrentDepth &&
                    f.AvailableForSoloCatch && gear.CanStowCatch(f) && Vector3.Distance(f.transform.position, learner.transform.position) > 5 &&
                    TryCatchView(f, 5.5f, out _));
                return ordinary;
            }, 45);
            var targetFile = ParallelFile("ordinary-id");
            File.WriteAllText(targetFile + ".tmp", ordinary.ObjectId.ToString());
            File.Move(targetFile + ".tmp", targetFile);
            float nextPlacement = 0;
            await Wait(() =>
            {
                if (gear.HookedFish == ordinary) return true;
                if (Time.unscaledTime > nextPlacement && TryCatchView(ordinary, 5.5f, out var eye))
                {
                    peer.Teleport(eye - Vector3.up * .6f);
                    nextPlacement = Time.unscaledTime + .28f;
                }
                return false;
            }, 28);
            Check(learner != ordinary && learner.LessonStage == FishLessonStage.GreenIntro &&
                ordinary.LessonStage == FishLessonStage.None && ordinary.HookCount == 1, "F20 two independent real fights");
            float day = world.Team.dayElapsed, oxygen = diver.Oxygen;
            var shoal = FishActor.ServerSchool.Where(f => f && f != learner && f != ordinary && f.InHabitat &&
                f.depthTier == world.CurrentDepth && f.Mode == FishMode.Roam).ToDictionary(f => f, f => f.transform.position);
            Check(shoal.Count > 0, "free fish available for AI movement observation");
            long peerCatch = ordinary.CargoId;
            ParallelSignal("both-attached");
            tool.QaHoldOwned(false, .7f, true);
            await Wait(() => world.Team.dayElapsed > day && diver.Oxygen < oxygen &&
                shoal.Any(pair => pair.Key && pair.Key.Mode == FishMode.Roam &&
                    (pair.Key.transform.position - pair.Value).sqrMagnitude > .025f), 12);
            Check(learner.LessonStage == FishLessonStage.GreenIntro && learner.Stamina > 0,
                $"F21 without a global pause: day {day:F1}->{world.Team.dayElapsed:F1}, oxygen {oxygen:F1}->{diver.Oxygen:F1}, roaming fish moved");
            await Wait(() => gear.LastLandedCatch == peerCatch && File.Exists(ParallelFile("peer-landed")), 25);
            Check(tool.HookedFish == learner && learner.LessonStage == FishLessonStage.GreenIntro && world.TutorialLearner(diver, "fish.solo"),
                "ordinary peer catch neither completed nor advanced the learner's paused fight");
            Photo("F20-independent-fights-host");
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => learner.LessonStage == FishLessonStage.YellowWarning, 10);
            tool.QaHoldOwned(false, 0, true);
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => learner.LessonStage == FishLessonStage.Reeling, 9);
            long taughtId = learner.CargoId;
            await Wait(() => tool.FindCatchSlot(taughtId) >= 0 && ui.Tutorial.Done("fish.solo"), 16);
            tool.QaHoldOwned(false, 0, true);
            var repeat = await HookPracticeFish(tool, FishLessonStage.None);
            await FinishOrdinaryCatch(tool, repeat);
            Check(ui.Tutorial.Done("fish.solo") && !ui.Tutorial.Done("fish.crew"), "F25 subsequent normal catch and independent skills");
            ParallelSignal("finished");
            await Wait(() => File.Exists(ParallelFile("peer-done")), 12);
        }

        async Awaitable FinishOrdinaryCatch(HarpoonTool tool, FishActor fish)
        {
            long id = fish.CargoId;
            try
            {
                await Wait(() =>
                {
                    if (tool.FindCatchSlot(id) >= 0) return true;
                    if (tool.HookedFish != fish) return false;
                    CheckOrdinaryMode(fish);
                    diver.LookAtConsole(fish.transform.position);
                    diver.QaSwimToward(fish.transform.position, .25f);
                    tool.QaHoldOwned(false, tool.LineTension < .58f ? .3f : 0f, true);
                    return false;
                }, 24);
                Check(tool.LastLandedCatch == id, "ordinary captured ID is present in the owner's real inventory");
            }
            finally
            {
                diver.QaSwimToward(default, 0);
                tool.QaHoldOwned(false, 0, true);
            }
        }

        static void CheckOrdinaryMode(FishActor fish)
        {
            if (fish.LessonStage != FishLessonStage.None)
                throw new System.InvalidOperationException("An ordinary fight acquired a tutorial stage.");
        }

        async Awaitable ParallelFishingPeer(HarpoonTool tool)
        {
            ParallelSignal("peer-ready");
            var targetFile = ParallelFile("ordinary-id");
            await Wait(() => File.Exists(targetFile) && ui.Tutorial.Done("fish.solo"), 90);
            int id = int.Parse(File.ReadAllText(targetFile));
            FishActor fish = null;
            await Wait(() =>
            {
                if (fish && tool.HookedFish == fish) return true;
                if (!fish && world.ClientManager.Objects.Spawned.TryGetValue(id, out var obj)) fish = obj.GetComponent<FishActor>();
                if (!fish) return false;
                diver.LookAtConsole(fish.transform.position);
                tool.QaFireOwned(true);
                return false;
            }, 28);
            await Wait(() => File.Exists(ParallelFile("both-attached")), 8);
            var hostTool = ui.Context.Players.First(p => p != diver).GetComponent<HarpoonTool>();
            await Wait(() => hostTool.HookedFish && hostTool.HookedFish.LessonStage == FishLessonStage.GreenIntro, 5);
            Check(hostTool.HookedFish != fish && fish.LessonStage == FishLessonStage.None &&
                !(ui.Tutorial.VisibleId?.StartsWith("fish.lesson.") ?? false), "peer sees no instructions for the other diver's lesson");
            Photo("F20-independent-fights-peer");
            await FinishOrdinaryCatch(tool, fish);
            ParallelSignal("peer-landed");
            await Wait(() => File.Exists(ParallelFile("finished")), 115);
            ParallelSignal("peer-done");
        }
    }
}
#endif
