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
            const long cargo = 2401027;
            yield return HookInOpenWater(heavy,cargo);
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

        IEnumerator HookInOpenWater(FishActor heavy,long cargo)
        {
            var mark = HandoffWater + Vector3.forward * 3;
            heavy.StageFishingReplay(cargo,mark);
            yield return Pause(host.tuning.fireCooldown + .1f);
            float deadline=Time.unscaledTime+10;
            int attempts=0;
            while (host.HookedFish!=heavy)
            {
                Require(Time.unscaledTime<deadline,"No confirmed heavy hook from a clear approach.");
                heavy.SetArtMark(mark,Quaternion.identity);
                yield return null;
                Physics.SyncTransforms();
                var direction=Quaternion.Euler(0,attempts++*45,0)*Vector3.forward;
                var surface=heavy.GetComponentsInChildren<Collider>().First(c=>c.enabled && !c.isTrigger);
                var target=surface.bounds.center;
                var eye=target-direction*4f;
                helper.Motor.Teleport(eye+Vector3.right*7-Vector3.up*.6f);
                host.Motor.Teleport(eye-Vector3.up*.6f);
                host.Motor.LookAtConsole(target);
                yield return Wait(()=>Vector3.Dot(host.Motor.AimDirection,direction)>.995f,2,"Owner could not align on the heavy fish.");
                Physics.SyncTransforms();
                if (HarpoonTool.AimCast(host.tuning,host.FishingAnchor,host.Motor.AimDirection,out var hit) &&
                    hit.collider.GetComponentInParent<FishActor>()==heavy && host.QaFireOwned())
                    yield return Pause(host.tuning.fireCooldown+.1f);
            }
            var settings = UiRoot.Instance.Settings;
            settings.fishingCamera = settings.cameraShake = settings.hitImpulse = 1;
            Check($"Fixed fixture: cargo/fight seed {cargo}, fish {mark:F2}, firing approaches {attempts}, fixed delta {Time.fixedDeltaTime:F3} s.");
            yield return Wait(() => host.HookedFish == heavy && heavy.SoloTow, 4, "First harpoon did not establish solo tow.");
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
            yield return Wait(()=>heavy.Mode==FishMode.Captured && host.CarriedFish==heavy,7,
                "Two attached anglers did not land the fish within reach with the support reel released.");
            Require(host.HandsFull && heavy.CargoId==cargo && host.CatchCount+helper.CatchCount==1 && heavy.HookCount==0 &&
                host.LineLength==0 && helper.LineLength==0,"Exhausted landing did not deliver the original fish and clear both lines.");
            string request=Send("snapshot",0);
            yield return Wait(()=>ReadClient() is { } peer && peer.request==request && string.IsNullOrEmpty(peer.hookedFish) &&
                !peer.harpoonAttached,5,"The second client's harpoon stayed attached after landing.");
            Check($"Two attached anglers landed cargo {cargo} once, with the support reel released; both lines cleared.");
        }
    }

    public sealed partial class FishActor
    {
        internal bool CrewWoundForReplay=>lines.Count==2 && lines.All(l=>l.Tool.Reeling && l.Spool.WindingTime>tuning.minimumWindingSeconds+.15f);

        // Fixture setup only. Both hook impacts and both reel histories are from the ordinary network owners.
        internal bool StageOppositeFlanksForReplay(HarpoonTool carrier,HarpoonTool support)
        {
            Vector3 centre=transform.position;
            Physics.SyncTransforms();
            foreach (float height in new[]{0f,.18f,-.18f,.4f,-.4f})
            for (int angle=0; angle<360; angle+=30)
            {
                Vector3 inward=Quaternion.Euler(0,angle,0)*Vector3.forward;
                var ray=new Ray(centre-inward*8+Vector3.up*height,inward);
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
