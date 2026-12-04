#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using Raid.UI;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        // Film a real roaming fish alongside a patrol from outside its detection range.
        // Move the observer into range only after measuring the quiet pass.
        async Awaitable TrialPatrolPair(PredatorTrial trial, DiverMotor[] crew)
        {
            var viewer = crew[0];
            foreach (var member in crew)
                member.Teleport(Nereid.NereidDeckNavigation.CrewSpawn(member.OwnerId, DefenseCenter));
            var camera = viewer.GetComponentInChildren<Camera>();
            var card = defenseTuning.For(DefenseSpecies.Rammer);
            FishActor fish = null;
            Vector3 eye = default, origin = default, leg = default;
            float limit = Time.realtimeSinceStartup + 40;
            while (!TryStagePair(card, out fish, out eye, out origin, out leg))
            {
                if (Time.realtimeSinceStartup >= limit)
                    throw new TimeoutException("No free-swimming fish with a clear patrol lane and a shared view.");
                await Awaitable.WaitForSecondsAsync(.25f);
            }

            DefenseAttacker hunter = null;
            try
            {
                viewer.Teleport(eye - Vector3.up * .62f);
                hunter = SpawnOceanPredator(card, origin);
                if (!SetAttackerPosition(hunter, origin, leg))
                    throw new InvalidOperationException("The selected patrol pose was rejected.");
                // Only the first patrol waypoint is staged. Perception, target choice,
                // speed, steering, windup and contact proceed through the regular ocean tick.
                hunter.patrolHeading = leg;
                hunter.patrolPoint = origin + leg * 16;
                hunter.patrolUntil = DefenseClock + 9;
                PublishAttackers();
                PredatorTrialCue("P01-fish-and-patrol", viewer.OwnerId, hunter.data.id, eye, leg, false);
                double began = DefenseClock;
                int clearFrames = 0, falseWarnings = 0;
                bool firstPlate = false;
                Vector3 firstFish = fish.transform.position;
                while (DefenseClock - began < 2.4)
                {
                    if (!fish || !fish.InHabitat || !fish.IsFreeSwimming) throw new Exception("Fish left the comparison.");
                    if (hunter.target || hunter.data.pose != AttackerPose.Approach)
                        throw new Exception("Predator acquired a target during the quiet pass.");
                    if (HudWarnings.AttackNearby(UiRoot.Instance.Context)) falseWarnings++;
                    Vector3 middle = (fish.transform.position + hunter.data.position) * .5f;
                    viewer.LookAtConsole(middle);
                    await Awaitable.EndOfFrameAsync();
                    if (!visibleAttackers.TryGetValue(hunter.data.id, out var view) || !view.root) continue;
                    Vector3 fishView = camera.WorldToViewportPoint(fish.transform.position);
                    Vector3 hunterView = camera.WorldToViewportPoint(view.root.position);
                    if (!Inside(fishView) || !Inside(hunterView) ||
                        Vector2.Distance((Vector2)fishView, (Vector2)hunterView) < .07f ||
                        !SquidScenery.ClearTube(camera.transform.position, fish.transform.position, .05f) ||
                        !SquidScenery.ClearTube(camera.transform.position, view.root.position, .05f)) continue;
                    clearFrames++;
                    if (firstPlate || DefenseClock - began < .38) continue;
                    firstPlate = true;
                    if (trial.RecordImages)
                        UiQaProbe.CapturePeerCamera(Path.Combine(trial.Folder, "P01-patrol-and-catchable.png"), Mathf.Min(1280, Screen.width), true);
                    trial.Event($"pair liveFish={fish.SpeciesId} fishObject={fish.ObjectId} kind={card.kind} actor={hunter.data.id} fishViewport={fishView:F3} predatorViewport={hunterView:F3}");
                }
                float patrolDistance = Vector3.Distance(origin, hunter.data.position);
                trial.Event($"quiet pass seconds={DefenseClock - began:F3} falseWarnings={falseWarnings} clearFrames={clearFrames} patrolMetres={patrolDistance:F2} fishMetres={Vector3.Distance(firstFish, fish.transform.position):F2}");
                if (!firstPlate || clearFrames < 2 || falseWarnings > 0 || patrolDistance < .5f)
                    throw new Exception("The comparison lacked simultaneous clear subjects, patrol movement or a quiet HUD.");

                var towardCamera = Vector3.ProjectOnPlane(eye - hunter.data.position, Vector3.up).normalized;
                Vector3 swimmer = hunter.data.position + towardCamera * 6 - Vector3.up * .62f;
                if (!MarineSpawn.InOpenWater(depthTier, swimmer, .7f)) throw new Exception("Approach station obstructed.");
                viewer.Teleport(swimmer);
                viewer.LookAtConsole(hunter.data.position);
                Physics.SyncTransforms();
                await PredatorTrial.Wait(() => hunter.target == viewer, "same patrol did not acquire the closer observer", 5);
                await PredatorTrial.Wait(() => TryDefenseFight(hunter.data.id, out var replica) &&
                    replica.huntedOwnerPlusOne == viewer.OwnerId + 1 && HudWarnings.AttackNearby(UiRoot.Instance.Context),
                    "no targeted warning for the former observer", 4);
                trial.Event($"same patrol acquired owner={viewer.OwnerId} actor={hunter.data.id} distance={Vector3.Distance(hunter.data.position, viewer.transform.position):F2}");
                await Awaitable.WaitForSecondsAsync(.28f);
                if (trial.RecordImages)
                    UiQaProbe.CapturePeerCamera(Path.Combine(trial.Folder, "P01-patrol-acquired.png"), Mathf.Min(1280, Screen.width), true);
            }
            finally
            {
                if (hunter != null && attackers.Contains(hunter))
                    RemoveOceanPredator(attackers.IndexOf(hunter), false, false);
                PublishAttackers();
                PredatorTrialCue("", -1, 0, default, default, false);
            }
            static bool Inside(Vector3 vp) => vp.z > .1f && vp.x > .08f && vp.x < .92f && vp.y > .10f && vp.y < .90f;
        }

        bool TryStagePair(DefenseTuning.Species card, out FishActor fish, out Vector3 eye, out Vector3 origin, out Vector3 leg)
        {
            fish = null; eye = origin = leg = default;
            foreach (var candidate in FishActor.ServerSchool)
            {
                if (!candidate || candidate.depthTier != depthTier || !candidate.InHabitat || !candidate.IsFreeSwimming) continue;
                var swim = candidate.transform.position;
                for (int i = 0; i < 12; i++)
                {
                    var forward = Quaternion.AngleAxis(i * 30, Vector3.up) * Vector3.forward;
                    leg = Vector3.Cross(Vector3.up, forward);
                    eye = swim - forward * 7f + leg * 1.8f + Vector3.up * .7f;
                    origin = eye + forward * (defenseTuning.oceanHuntRadius + 5) + leg * 1.8f;
                    var end = origin + leg * 16;
                    if (!MarineSpawn.InOpenWater(depthTier, eye - Vector3.up * .62f, .8f) ||
                        !MarineSpawn.InOpenWater(depthTier, origin, 1.3f) ||
                        !SquidScenery.PredatorFits(card.kind, origin, Quaternion.LookRotation(leg), OceanScale(card)) ||
                        !ClearPatrolLeg(card.kind, origin, end, leg, OceanScale(card)) ||
                        !SquidScenery.ClearTube(eye, origin, .1f) || !SquidScenery.ClearTube(eye, swim, .1f)) continue;
                    fish = candidate;
                    return true;
                }
            }
            return false;
        }
    }
}
#endif
