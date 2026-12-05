#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable<FishActor> HookPracticeFish(HarpoonTool tool, FishLessonStage expected = FishLessonStage.GreenIntro, bool small = false)
        {
            tool.SelectSlot(0);
            FishActor fish = null;
            float until = Time.realtimeSinceStartup + 40;
            while (!tool.HookedFish && Time.realtimeSinceStartup < until)
            {
                fish = AccessibleCandidate(small);
                if (fish && TryCatchView(fish, 4.8f, out var eye))
                {
                    await StageFleetPosition(eye - Vector3.up * .6f);
                    diver.LookAtConsole(fish.transform.position);
                    await Delay(.18f);
                    diver.LookAtConsole(fish.transform.position);
                    tool.QaFireOwned(true);
                }
                await Delay(.24f);
            }
            Check(tool.HookedFish && tool.HookedFish.LessonStage == expected,
                "real solo shot has the expected fishing state: " + expected);
            return tool.HookedFish;
        }

        async Awaitable RestoredCatchProof()
        {
            await Wait(()=>world.TutorialProfileReceived,12);
            Check(ui.Tutorial.Done("fish.solo") && !ui.Context.Harpoon.HookedFish,"F23 completed learning restored with no active hook");
            await HookPracticeFish(ui.Context.Harpoon,FishLessonStage.None);
            Check(!ui.Tutorial.VisibleId?.StartsWith("fish.lesson.") ?? true,"F23 restored owner has an ordinary next fight");
        }

        void RequireRunningFishingDay()
        {
            Check(world.Team.firstFeedingClockStarted && world.Team.gamePhase == GameCyclePhase.Day,
                "clock-observation fixture is an existing campaign with its feeding clock running in daylight");
        }

        async Awaitable GuidedCatchProof()
        {
            var tool = ui.Context.Harpoon;
            var fish = await HookPracticeFish(tool);
            bool dayRunning = world.Team.firstFeedingClockStarted;
            float dayAtHook = world.Team.dayElapsed;
            try
            {
                int count = tool.CatchCount;
                float at = Time.realtimeSinceStartup;
                tool.QaHoldOwned(false, 15, true);
                await Wait(() => fish.LessonStage == FishLessonStage.YellowWarning, 12);
                Check(Time.realtimeSinceStartup - at >= tool.tuning.lesson.firstHold - .05f && tool.LineTension >= FishLesson.Caution,
                    "full configured winding interval before the real yellow zone");
                float yellowAt = Time.fixedTime;
                Photo("F04-yellow");
                await Wait(() => fish.LessonStage == FishLessonStage.RedFailure, tool.tuning.lesson.reaction + 3f);
                Check(Time.fixedTime - yellowAt >= tool.tuning.lesson.reaction - .15f && tool.HookedFish == fish &&
                    tool.LineTension >= FishLesson.Danger, "full yellow reaction window before red");
                float redAt = Time.fixedTime;
                Photo("F11-red");
                await Wait(() => !tool.HookedFish, tool.tuning.lesson.redWarning + 3f);
                tool.QaHoldOwned(false, 0, true);
                await Wait(()=>tool.FishingLessonLostUntil>Time.unscaledTime,2);
                Check(Time.fixedTime - redAt >= tool.tuning.lesson.redWarning - .15f && tool.CatchCount == count &&
                    !ui.Tutorial.Done("fish.solo") && tool.FishingLessonLostUntil - Time.unscaledTime >= tool.tuning.lesson.failureNotice - .55f,
                    "normal detach, owner notice and no reward");
                await Delay(.20f);
                Photo("F12-detached");

                fish = await HookPracticeFish(tool);
                Photo("F02-green");
                tool.QaHoldOwned(false, 15, true);
                await Wait(() => fish.LessonStage == FishLessonStage.YellowWarning, 12);
                tool.QaHoldOwned(false, 0, true);
                tool.QaHoldOwned(false, 15, true);
                await Wait(() => fish.LessonStage == FishLessonStage.GreenResume, 4);
                Check(tool.LineTension < FishLesson.Caution, "quick release and re-press returned to green");
                Photo("F07-resume");
                await Wait(() => fish.LessonStage == FishLessonStage.StaminaFocus, tool.tuning.lesson.secondHold + 3f);
                await Delay(.3f);
                Photo("F08-stamina");
                tool.QaHoldOwned(false, 0, true);
                await Delay(.2f);
                float paused = fish.Stamina;
                await Delay(.3f);
                Check(paused > 0 && Mathf.Approximately(paused, fish.Stamina), "stamina waits for actual input");
                tool.QaHoldOwned(false, 15, true);
                await Wait(() => fish.LessonStage == FishLessonStage.Reeling, tool.tuning.lesson.exhaust + 3f);
                tool.QaHoldOwned(false, 15, true);
                Check(fish.Stamina == 0 && tool.CatchCount == count, "exhaustion has not granted a catch");
                Photo("F09-reeling");
                long id = fish.CargoId;
                await Wait(() => tool.FindCatchSlot(id) >= 0, 15);
                await Wait(() => ui.Tutorial.Done("fish.solo"), 4);
                Check(tool.CatchCount == count + 1 && !ui.Tutorial.Done("fish.crew"), "actual landing awards solo only");
                Check(world.Team.firstFeedingClockStarted == dayRunning && (dayRunning ? world.Team.dayElapsed > dayAtHook :
                    Mathf.Approximately(world.Team.dayElapsed, dayAtHook)), "fishing preserved the campaign clock policy");
            }
            finally { tool.QaHoldOwned(false, 0, true); }
        }
    }
}
#endif
