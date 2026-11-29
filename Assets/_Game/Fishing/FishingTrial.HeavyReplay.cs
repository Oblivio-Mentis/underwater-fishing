#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using Raid.UI;
using UnityEngine;

namespace Raid
{
    public sealed partial class FishingTrial
    {
        private IEnumerator HeavyReplay(string scenario)
        {
            Phase("Fixed two-owner heavy fishing / " + scenario);
            yield return RefillOnDeck();
            var heavy = Fish("Bristlefish");
            var mark = HandoffWater + Vector3.forward * 3;
            var eye = mark - Vector3.forward * 3.8f;
            var camera = host.GetComponentInChildren<Camera>();
            helper.Motor.Teleport(eye + Vector3.right * 6 - Vector3.up * .6f);
            host.Motor.Teleport(eye - Vector3.up * .6f);
            host.Motor.LookAtConsole(camera.transform.position + Vector3.forward * 10);
            yield return Wait(() => Vector3.Dot(host.Motor.AimDirection, Vector3.forward) > .999f, 3, "Fixed owner yaw did not settle.");
            const long cargo = 2401027;
            heavy.StageFishingReplay(cargo, mark);
            Physics.SyncTransforms();
            Require(Physics.Raycast(eye, Vector3.forward, out var hit, host.tuning.maxRange, host.tuning.hitMask, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<FishActor>() == heavy, "Fixed owner lane is obstructed.");
            var settings = UiRoot.Instance.Settings;
            settings.fishingCamera = settings.cameraShake = settings.hitImpulse = 1;
            Check($"Fixed fixture: cargo/fight seed {cargo}, fish {mark:F2}, host eye {eye:F2}, heading +Z, fixed delta {Time.fixedDeltaTime:F3} s.");
            Require(host.QaFireOwned(), "Owned heavy replay shot was rejected.");
            yield return Wait(() => host.HookedFish == heavy && heavy.SoloTow, 4, "First harpoon did not establish solo tow.");
            switch (scenario)
            {
                case "Tow":
                    yield return VerifySoloTow(heavy);
                    break;
                case "Hooks":
                    yield return HookPeer(heavy);
                    yield return Wait(() => heavy.HookCount == 2 && host.HookedFish == heavy && helper.HookedFish == heavy
                        && !heavy.SoloTow && ReadClient()?.activeBoltOwners?.Distinct().Count() == 2, 6, "Two independent harpoons did not attach.");
                    yield return Pause(.85f);
                    yield return VerifyBothBolts();
                    break;
                case "Rescue":
                    yield return VerifyGripAndFriendTether(heavy);
                    break;
                case "Camera":
                case "Break":
                    foreach (var impulse in FindObjectsByType<Nereid.NereidFeedingCameraImpulse>())
                        impulse.BeginBackgroundQa(30);
                    yield return VerifyViewAfterLineBreak(heavy, rangeBreak: scenario == "Camera");
                    break;
                case "Land":
                    yield return HookPeer(heavy);
                    StageCooperativePull(heavy);
                    remoteReeling = true;
                    yield return Reel(heavy);
                    remoteReeling = false;
                    Send("fish_reel", 0);
                    var carrier = host.CarriedFish == heavy ? host : helper;
                    Require(!carrier.Motor.IsDead && carrier.HandsFull && carrier.CarriedFish == heavy && heavy.CargoId == cargo
                        && host.CatchCount + helper.CatchCount == 1 && heavy.HookCount == 0 && host.LineLength == 0 && helper.LineLength == 0,
                        "Cooperative landing left a stale line or failed to deliver the original fish to either diver.");
                    Check($"Cooperative landing delivered cargo {heavy.CargoId} to owner {carrier.OwnerId}; both lines released.");
                    break;
                default:
                    throw new System.ArgumentException("Unknown heavy replay scenario: " + scenario);
            }
        }
    }

    public sealed partial class FishActor
    {
        internal void StageFishingReplay(long cargo, Vector3 position)
        {
            SetArtMark(position, Quaternion.identity);
            _cargoId = cargo;
            var state = _snapshot.Value;
            state.CaptureId = cargo;
            _snapshot.Value = state;
        }
    }
}
#endif
