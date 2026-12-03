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
                case "FlankLand":
                    yield return ExhaustedFlankLanding(heavy,cargo);
                    break;
                default:
                    throw new System.ArgumentException("Unknown heavy replay scenario: " + scenario);
            }
        }

        IEnumerator ExhaustedFlankLanding(FishActor heavy,long cargo)
        {
            yield return HookPeer(heavy);
            StageCooperativePull(heavy,true);
            Require(host.QaHoldOwned(false,10),"First owner could not operate its reel.");
            Send("fish_reel",10);
            yield return Wait(()=>heavy.CrewWoundForReplay && heavy.CrewResistance>.42f &&
                ReadClient() is {crewResistance:>.25f},8,"Both owners must see the shared resistance build under two loaded reels.");
            Send("fish_reel",0);
            yield return Wait(()=>!helper.Reeling,3,"Support reel did not pause.");
            Require(heavy.StageOppositeFlanksForReplay(host,helper),"No reachable flank for the exhausted-fish test.");
            yield return Wait(()=>heavy.Mode==FishMode.Tired,2,"Exhausted fish did not reach its gameplay Tired state.");
            yield return Pause(.20f);
            Require(heavy.Mode==FishMode.Tired && heavy.HookCount==2 && !host.HandsFull,
                "The carrier landed the heavy catch while the second owner was not reeling.");
            float dot=Vector3.Dot((host.FishingAnchor-heavy.transform.position).normalized,(helper.FishingAnchor-heavy.transform.position).normalized);
            Require(dot<-.5f,"The two anglers did not remain on opposite sides.");
            var sample=Send("snapshot",0);
            yield return Wait(()=>ReadClient() is {} peer && peer.request==sample &&
                Mathf.Abs(peer.crewResistance-heavy.CrewResistance)<.04f && Mathf.Abs(peer.stamina-heavy.Stamina)<.05f,
                3,"The resting crew gauges on the peer did not match the host fish.");
            Check($"Both clients share resistance {heavy.CrewResistance:P0} and remaining stamina {heavy.Stamina:F2} while the second reel rests.");
            Send("fish_reel",8);
            yield return Wait(()=>heavy.Mode==FishMode.Captured && host.CarriedFish==heavy,7,
                "Both reels operated from opposite sides with an exhausted flank within hand reach, but no catch was delivered.");
            Require(host.HandsFull && heavy.CargoId==cargo && host.CatchCount+helper.CatchCount==1 && heavy.HookCount==0 &&
                host.LineLength==0 && helper.LineLength==0,"Exhausted landing did not deliver the original fish and clear both lines.");
            string request=Send("snapshot",0);
            yield return Wait(()=>ReadClient() is { } peer && peer.request==request && string.IsNullOrEmpty(peer.hookedFish) &&
                !peer.harpoonAttached,5,"The second client's harpoon stayed attached after landing.");
            Check($"Exhausted grip used two independently wound reels on opposite flanks (dot {dot:F2}); the support release blocked collection, "+
                $"resuming its reel delivered cargo {cargo} once to owner {host.OwnerId} and cleared both lines.");
        }
    }

    public sealed partial class FishActor
    {
        internal bool CrewWoundForReplay=>lines.Count==2 && lines.All(l=>l.Tool.Reeling && l.Spool.WindingTime>tuning.minimumWindingSeconds+.15f);

        // Fixture setup only. Both hook impacts and both reel histories are from the ordinary network owners.
        internal bool StageOppositeFlanksForReplay(HarpoonTool carrier,HarpoonTool support)
        {
            Vector3 centre=transform.position;
            foreach(var inward in new[]{Vector3.forward,Vector3.back,Vector3.right,Vector3.left})
            {
                var ray=new Ray(centre-inward*8+Vector3.up*.05f,inward);
                float nearest=14f;
                Vector3 hand=default;
                foreach(var surface in _colliders)
                    if(surface.Raycast(ray,out var hit,nearest))
                    {
                        nearest=hit.distance;
                        hand=hit.point-inward*(tuning.captureRange*.70f);
                    }
                var second=centre+inward*3.2f;
                if(nearest>=14f || !WithinHandReach(hand) || SolidAhead(centre,second))continue;
                carrier.Motor.Teleport(hand-Vector3.up*.6f);support.Motor.Teleport(second-Vector3.up*.6f);
                Physics.SyncTransforms();
                var state=_snapshot.Value;state.Stamina=0;_snapshot.Value=state;
                DesiredState=FishMode.Tired;
                return true;
            }
            return false;
        }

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
