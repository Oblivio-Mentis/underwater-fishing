#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.IO;
using System.Linq;
using UnityEngine;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        string DuoFile(string signal) => Path.Combine(Arg("-tut-shared"), "duo-" + signal);
        void DuoSignal(string signal) => File.WriteAllText(DuoFile(signal), "ok");
        async Awaitable DuoWait(string signal, float seconds = 90)
        {
            Log("waiting for " + signal);
            await Wait(() => File.Exists(DuoFile(signal)), seconds);
        }

        // Both processes own their own control input and send real shots / wind / release RPCs.
        // The host only stages clear viewpoints and seeds one veteran profile between fights.
        async Awaitable GuidedDuoProof()
        {
            Directory.CreateDirectory(Arg("-tut-shared"));
            await Wait(() => ui.Context.Players.Count == 2 && world.TutorialProfileReceived, 100);
            var tool = ui.Context.Harpoon;
            tool.SelectSlot(0);
            try
            {
                if (world.IsServerInitialized) await GuidedDuoHost(tool);
                else await GuidedDuoPeer(tool);
            }
            finally
            {
                tool.QaHoldOwned(false, 0, true);
                if (tool.HookedFish) tool.QaReleaseOwned(true);
            }
        }

        async Awaitable<FishActor> StageDuoFight(string round, HarpoonTool tool, DiverMotor peer)
        {
            FishActor heavy = null;
            await Wait(() =>
            {
                if (tool.HookedFish && tool.HookedFish.RequiresPartner) return true;
                heavy = FishActor.ServerSchool.FirstOrDefault(f => f && f.RequiresPartner && f.depthTier == world.CurrentDepth &&
                    f.InHabitat && f.Mode == FishMode.Roam && f.DesiredState == FishMode.Roam && TryCatchView(f, 5f, out _));
                if (!heavy || !TryCatchView(heavy, 5f, out var from)) return false;
                diver.Teleport(from - Vector3.up * .6f);
                diver.LookAtConsole(heavy.transform.position);
                if (Vector3.Dot(diver.AimDirection, (heavy.transform.position - from).normalized) > .997f) tool.QaFireOwned(true);
                return false;
            }, 65);
            heavy = tool.HookedFish;
            Check(heavy.HookCount == 1 && heavy.LessonStage == FishLessonStage.None, round + " solo heavy tow is ordinary");
            DuoSignal("hook-" + round);
            var peerGear = peer.GetComponent<HarpoonTool>();
            float nextPlacement = 0;
            await Wait(() =>
            {
                if (heavy.HookCount == 2 && peerGear.HookedFish == heavy) return true;
                if (Time.unscaledTime < nextPlacement) return false;
                nextPlacement = Time.unscaledTime + .12f;
                if (TryCatchView(heavy, 3.6f, out var from))
                {
                    Vector3 side = Vector3.Cross((from - heavy.transform.position).normalized, Vector3.up) * 1.35f;
                    if (GoodCatchEye(from + side, heavy.transform.position)) from += side;
                    peer.Teleport(from - Vector3.up * .6f);
                }
                diver.LookAtConsole(heavy.transform.position);
                return false;
            }, 28);
            return heavy;
        }

        async Awaitable GuidedDuoHost(HarpoonTool tool)
        {
            await DuoWait("peer-ready");
            var peer = ui.Context.Players.First(p => p != diver);
            Check(world.TutorialLearner(diver, "fish.crew") && world.TutorialLearner(peer, "fish.crew"),
                "two onboarded learners on a fresh fishing save");
            world.LearnTutorial(diver, "fish.solo");
            world.LearnTutorial(peer, "fish.solo");
            var interrupted = await StageDuoFight("abort", tool, peer);
            Check(interrupted.LessonStage == FishLessonStage.GreenIntro, "two validated harpoons start a shared stage");
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => interrupted.LessonStage == FishLessonStage.YellowWarning, 14);
            tool.QaHoldOwned(false, 0, true);
            tool.QaHoldOwned(false, 15, true);
            await Delay(.18f);
            Check(interrupted.LessonStage == FishLessonStage.YellowWarning, "one learner cannot answer for the other");
            DuoSignal("release-second");
            await DuoWait("peer-green", 5);
            Check(interrupted.LessonStage == FishLessonStage.GreenResume, "two distinct release edges advance one shared clock");
            DuoSignal("abort");
            await Wait(() => interrupted.HookCount == 1 && interrupted.LessonStage == FishLessonStage.None, 6);
            Check(world.TutorialLearner(diver, "fish.crew") && world.TutorialLearner(peer, "fish.crew") &&
                tool.FishingLessonLostUntil <= Time.unscaledTime, "participant loss ends training without a red notice or credit");
            tool.QaHoldOwned(false, 0, true);
            tool.QaReleaseOwned(true);
            await Wait(() => !tool.HookedFish, 5);
            world.LearnTutorial(diver, "fish.crew");
            var mixed = await StageDuoFight("mixed", tool, peer);
            Check(mixed.LessonStage == FishLessonStage.GreenIntro && !world.TutorialLearner(diver, "fish.crew"),
                "a veteran joins the actual learner's slowed fight");
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => mixed.LessonStage == FishLessonStage.YellowWarning, 14);
            Check(tool.LineTension >= FishLesson.Caution, "veteran sees actual yellow tension");
            Photo("F15-mixed-host-yellow");
            await Wait(() => mixed.LessonStage == FishLessonStage.GreenResume, 5);
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => mixed.LessonStage == FishLessonStage.Reeling, tool.tuning.lesson.secondHold + tool.tuning.lesson.exhaust + 4f);
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => !world.TutorialLearner(peer, "fish.crew"), 15);
            Check(mixed.Mode == FishMode.Captured || mixed.Mode == FishMode.Transported,
                "learner earned shared skill on an actual heavy landing");
            tool.QaHoldOwned(false, 0, true);
            await DuoWait("mixed-earned");
            if (tool.HookedFish) tool.QaReleaseOwned(true);
            await Wait(() => !tool.HookedFish && !peer.GetComponent<HarpoonTool>().HookedFish, 6);
            var normal = await StageDuoFight("normal", tool, peer);
            tool.QaHoldOwned(false, 5, true);
            await Delay(.7f);
            Check(normal.HookCount == 2 && normal.LessonStage == FishLessonStage.None && normal.Stamina > 0,
                "two trained owners retain the ordinary heavy fish fight");
            Photo("F25-ordinary-crew-host");
            DuoSignal("finished");
            await DuoWait("peer-done", 10);
        }

        async Awaitable<FishActor> JoinDuoFight(string round, HarpoonTool tool)
        {
            await DuoWait("hook-" + round);
            var hostTool = ui.Context.Players.First(p => p != diver).GetComponent<HarpoonTool>();
            await Wait(() => hostTool && hostTool.HookedFish && hostTool.HookedFish.RequiresPartner, 6);
            var fish = hostTool.HookedFish;
            Check(!tool.HookedFish && fish.LessonStage == FishLessonStage.None, "observer has no active lesson before joining " + round);
            await Wait(() =>
            {
                if (tool.HookedFish == fish) return true;
                diver.LookAtConsole(fish.transform.position);
                tool.QaFireOwned(true);
                return false;
            }, 26);
            return fish;
        }

        async Awaitable GuidedDuoPeer(HarpoonTool tool)
        {
            DuoSignal("peer-ready");
            var interrupted = await JoinDuoFight("abort", tool);
            await Wait(() => interrupted.LessonStage == FishLessonStage.GreenIntro, 5);
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => interrupted.LessonStage == FishLessonStage.YellowWarning, 12);
            await DuoWait("release-second", 1.15f);
            tool.QaHoldOwned(false, 0, true);
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => interrupted.LessonStage == FishLessonStage.GreenResume, 5);
            DuoSignal("peer-green");
            await DuoWait("abort", 10);
            tool.QaHoldOwned(false, 0, true);
            tool.QaReleaseOwned(true);
            await Wait(() => !tool.HookedFish, 5);
            Check(!ui.Tutorial.Done("fish.crew") && tool.FishingLessonLostUntil <= Time.unscaledTime,
                "remote detachment preserves missing skill without failure notice");
            var mixed = await JoinDuoFight("mixed", tool);
            await Wait(() => mixed.LessonStage == FishLessonStage.GreenIntro, 5);
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => mixed.LessonStage == FishLessonStage.YellowWarning, 12);
            await Wait(() => ui.Tutorial.VisibleId == "fish.lesson.yellow", .95f);
            Photo("F15-mixed-peer-yellow");
            tool.QaHoldOwned(false, 0, true);
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => mixed.LessonStage == FishLessonStage.GreenResume, 5);
            Check(!ui.Tutorial.Done("fish.crew"), "release alone cannot teach the peer's shared skill");
            tool.QaHoldOwned(false, 15, true);
            await Wait(() => ui.Tutorial.Done("fish.crew"), 24);
            Check(ui.Tutorial.Done("fish.solo"), "independent solo skill preserved on crew award");
            tool.QaHoldOwned(false, 0, true);
            if (tool.HookedFish) tool.QaReleaseOwned(true);
            DuoSignal("mixed-earned");
            var normal = await JoinDuoFight("normal", tool);
            tool.QaHoldOwned(false, 5, true);
            await DuoWait("finished", 12);
            Check(normal.LessonStage == FishLessonStage.None, "second ordinary joint fight uses no training overrides on peer");
            DuoSignal("peer-done");
        }
    }
}
#endif
