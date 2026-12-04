#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable EdgesProof()
        {
            var tool = ui.Context.Harpoon;
            Check(world.IsServerInitialized && !ui.Tutorial.Done("04") && !ui.Tutorial.Done("06"), "fresh local fishing profile");
            FishActor candidate = null;
            await Wait(() => (candidate = AccessibleCandidate()) != null, 30);
            Check(TryCatchView(candidate, 5, out var eye), "initial fishing position is clear");
            diver.Teleport(eye - Vector3.up * .6f);
            await AlignEdgeShot(tool, candidate);
            Check(ui.Tutorial.VisibleId == "04", "shot guidance shown for a real fish in range");

            var shot = tool.ShotSequence;
            var cam = diver.GetComponentInChildren<Camera>();
            bool aimedAtWater = false;
            foreach (float yaw in bearings)
            {
                var heading = Quaternion.AngleAxis(yaw, Vector3.up) * (Vector3.forward + Vector3.up * 1.5f).normalized;
                diver.LookAtConsole(cam.transform.position + heading * 8);
                await Delay(.24f);
                if (Vector3.Dot(heading, diver.AimDirection) < .99f ||
                    HarpoonTool.AimCast(tool.tuning, tool.FishingAnchor, diver.AimDirection, out _, tool.FishingRange)) continue;
                aimedAtWater = true;
                break;
            }
            Check(aimedAtWater && tool.QaFireOwned(true), "owned harpoon fires into unobstructed water");
            await Wait(() => tool.ShotSequence != shot, 3);
            await Delay(.55f);
            Check(tool.LastShotSurface == HarpoonSurface.OpenWater && !tool.HookedFish && !ui.Tutorial.Done("04") &&
                !ui.Tutorial.Done("06") && tool.CatchCount == 0, "server accepted the miss and fishing milestones stayed incomplete");

            var fish = await HookEdgeFish(tool, candidate);
            long firstId = fish.CargoId;
            await SeeTensionEdge(fish);
            var caption = ui.hudCanvas.transform.Find("Обучение/Подсказка").GetComponent<TMP_Text>();
            var fire = tool.FireBinding;
            var previous = fire.bindings[0];
            string key = HudKeyLabel.For(fire, "") == "F9" ? "F8" : "F9";
            try
            {
                var binding = previous;
                binding.overridePath = "<Keyboard>/" + key.ToLowerInvariant();
                fire.ApplyBindingOverride(0, binding);
                await Wait(() => ui.Tutorial.VisibleId == "05" && caption.text.Contains(key), 3);
                Check(fire.bindings[0].effectivePath == binding.overridePath && caption.text.Contains(key),
                    $"live tension HUD displays the active override {key}: {caption.text}");
                Photo("rebound-tension");
            }
            finally { fire.ApplyBindingOverride(0, previous); }
            Check(fire.bindings[0].effectivePath == previous.effectivePath, "original effective binding restored");
            bool clear = TryCatchView(fish, tool.FishingRange + 5, out var distant);
            if (!clear)
            {
                foreach (float bearing in bearings)
                {
                    var direction = Quaternion.AngleAxis(bearing, Vector3.up) * (Vector3.forward + Vector3.up * .2f).normalized;
                    distant = fish.transform.position + direction * (tool.FishingRange + 5);
                    if (GoodCatchEye(distant, distant)) { clear = true; break; }
                }
            }
            Check(clear, "clear staging point beyond the current line range");
            diver.Teleport(distant - Vector3.up * .6f);
            await Wait(() => !tool.HookedFish && fish.HookCount == 0, 4);
            await Delay(.6f);
            Check(tool.FindCatchSlot(firstId) < 0 && tool.LastLandedCatch == 0 && tool.CatchCount == 0 &&
                ui.Tutorial.Done("04") && !ui.Tutorial.Done("05") && !ui.Tutorial.Done("06"),
                "range break detached the fish without landing it or mastering the catch");

            await Wait(() => (candidate = AccessibleCandidate()) != null, 25);
            Check(TryCatchView(candidate, 4, out eye), "another shot is available after the break");
            diver.Teleport(eye - Vector3.up * .6f);
            fish = await HookEdgeFish(tool, candidate);
            await SeeTensionEdge(fish);
            Check(!ui.Tutorial.Done("06") && tool.CatchCount == 0, "the next confirmed hook repeats tension guidance");
            Photo("tension-after-break");
        }

        async Awaitable SeeTensionEdge(FishActor fish)
        {
            await Wait(() => {
                diver.LookAtConsole(fish.transform.position);
                return ui.Tutorial.VisibleId == "05";
            }, 10);
        }

        async Awaitable<FishActor> AlignEdgeShot(HarpoonTool tool, FishActor fallback)
        {
            var cam = diver.GetComponentInChildren<Camera>();
            float nextPlacement = 0;
            for (float end = Time.realtimeSinceStartup + 24; Time.realtimeSinceStartup < end;)
            {
                var hint = ui.Tutorial.ReviewHint;
                var subject = hint.Target ? hint.Target.GetComponent<FishActor>() : null;
                if (subject) fallback = subject;
                if (!fallback || !fallback.AvailableForSoloCatch) fallback = AccessibleCandidate();
                if (fallback)
                {
                    diver.LookAtConsole(fallback.transform.position);
                    if (ui.Tutorial.VisibleId == "04" && hint.Id == "04" && subject == fallback && tool.ShotReady &&
                        HarpoonTool.AimCast(tool.tuning, tool.FishingAnchor, diver.AimDirection, out var hit, tool.FishingRange) &&
                        hit.collider.GetComponentInParent<FishActor>() == fallback) return fallback;
                    if (Time.realtimeSinceStartup >= nextPlacement && TryCatchView(fallback, 4f, out var eye))
                    {
                        diver.Teleport(eye - Vector3.up * .6f);
                        diver.LookAtConsole(cam.transform.position + (fallback.transform.position - eye));
                        nextPlacement = Time.realtimeSinceStartup + 1.5f;
                    }
                }
                await Delay(.045f);
            }
            throw new TimeoutException($"No visible, shootable 04 target; active {ui.Tutorial.VisibleId}, wanted {ui.Tutorial.ReviewHint.Id}, oxygen {diver.Oxygen:F1}.");
        }

        async Awaitable<FishActor> HookEdgeFish(HarpoonTool tool, FishActor fish)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                fish = await AlignEdgeShot(tool, fish);
                if (tool.QaFireOwned(true)) await Delay(.22f);
                if (tool.HookedFish && !tool.HookedFish.RequiresPartner) return tool.HookedFish;
            }
            throw new InvalidOperationException("The six confirmed shooting opportunities did not start a fight.");
        }
    }
}
#endif
