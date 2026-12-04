#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        // This cue only stages the cameras and starts sampling. All encounter state still
        // travels through the production network snapshots and target/observer RPCs.
        [ObserversRpc]
        void PredatorTrialCue(string label, int owner, int actor, Vector3 site, Vector3 heading, bool sweep)
        {
            PredatorTrial.Instance?.Cue(label, owner, actor, site, heading, sweep);
        }

        internal async Awaitable RunPredatorTrial(PredatorTrial trial, int crewSize, int targetIndex, string selection)
        {
            var world = RaidWorld.Instance;
            if (!world.StageDefenseFilmDepth(1)) throw new InvalidOperationException("Could not stage the reef.");
            await PredatorTrial.Wait(() => Reef.Active && oceanRandom != null && !UI.UiInputGate.WorldLoading &&
                Nereid.ProceduralReef.Active && Nereid.ProceduralReef.Active.CompletedSeed == world.WorldSeed &&
                DiverMotor.ServerDivers.Count == crewSize, "reef and LAN crew", 140);
            var crew = DiverMotor.ServerDivers.OrderByDescending(member => member.IsOwner).ThenBy(member => member.OwnerId).ToArray();
            if (targetIndex >= crew.Length) throw new ArgumentOutOfRangeException(nameof(targetIndex));
            var victim = crew[targetIndex];
            foreach (var member in crew)
                await PredatorTrial.Wait(() => File.Exists(Path.Combine(trial.Folder, $"ready-{member.OwnerId}.txt")), "peer camera ready", 90);
            trial.Event($"seed={world.WorldSeed} depth={world.CurrentDepth} target={victim.OwnerId} crew={crew.Length}");
            // Isolate the staged animal from unrelated roamers, leaving ordinary fish,
            // rigging, combat, collisions and the regular snapshot publisher active.
            foreach (var a in attackers.Where(actor => actor.data.ocean).ToArray())
                RemoveOceanPredator(attackers.IndexOf(a), false, false);
            void QuietPopulation()
            {
                for (int i = 0; i < oceanArrival.Length; i++) oceanArrival[i] = double.PositiveInfinity;
                nextBasePulse = nextPressureSurvey = double.PositiveInfinity;
            }
            QuietPopulation();
            oceanRandom = new System.Random(44617);
            var failures = new List<string>();
            async Awaitable Run(string label, DefenseSpecies kind, float bearing, bool direction, bool sweep = false, float? entryDistance = null)
            {
                DefenseAttacker staged = null;
                try
                {
                    QuietPopulation();
                    foreach (var member in crew)
                        member.Teleport(Nereid.NereidDeckNavigation.CrewSpawn(member.OwnerId, DefenseCenter));
                    await PredatorTrial.Wait(() => victim.CanBeRaidCaptive, "post-release immunity", 14);
                    Vector3 feet = TrialSite(kind, crewSize);
                    var site = feet + Vector3.up * .62f;
                    Vector3 towards = Vector3.forward;
                    float distance = entryDistance ?? (kind == DefenseSpecies.Abductor ? 13 : 7);
                    Vector3 origin = site + towards * distance;
                    Vector3 heading = Quaternion.AngleAxis(-bearing, Vector3.up) * towards;
                    victim.Teleport(feet);
                    int buddy = 0;
                    foreach (var member in crew)
                    {
                        if (member == victim) continue;
                        member.Teleport(feet + TrialObserverOffset(buddy++));
                    }
                    Physics.SyncTransforms();
                    PredatorTrialCue(label, victim.OwnerId, 0, site, heading, false);
                    await Awaitable.WaitForSecondsAsync(.8f);
                    if (selection == "species") oceanRandom = new System.Random(0);
                    float healthBefore = victim.Health;
                    int biteBefore = BiteSequence;
                    staged = SpawnOceanPredator(defenseTuning.For(kind), origin);
                    if (!SetAttackerPosition(staged, origin, -towards)) throw new InvalidOperationException("Rejected staging pose");
                    PublishAttackers();
                    PredatorTrialCue(label, victim.OwnerId, staged.data.id, site, heading, sweep);
                    trial.Event($"spawn {kind} id={staged.data.id} body={origin:F2} victim={victim.transform.position:F2} hp={victim.Health:F1} aim={victim.AimDirection:F2} requestedBearing={bearing}");
                    if (entryDistance.HasValue)
                    {
                        Vector3 gap = origin - CaptiveChest(victim);
                        float facing = Vector3.Dot(victim.AimDirection, gap.normalized);
                        trial.Event($"entry actualRange={gap.magnitude:F3} aimDot={facing:F3} hp={healthBefore:F2}");
                        if (Mathf.Abs(gap.magnitude - entryDistance.Value) > .25f || facing > -.95f || healthBefore < 99.95f)
                            throw new InvalidOperationException("Near remora requires full health and a 3.3 m rear start.");
                    }
                    await PredatorTrial.Wait(() => staged.target == victim, $"actor {staged.data.id} did not acquire the staged victim", 10);
                    trial.Event("server acquired intended victim");
                    var last = staged.data.pose;
                    double started = DefenseClock;
                    double windup = -1;
                    bool strikeSeen = false;
                    bool ConfirmedDamage() => victim.Health < healthBefore && staged.data.contactSerial > 0 &&
                        (kind == DefenseSpecies.Rammer && staged.ramVictims.Contains(victim) ||
                         kind == DefenseSpecies.Stalker && BiteSequence != biteBefore && BiteVictim == victim.OwnerId);
                    while (DefenseClock - started < 12)
                    {
                        if (staged.data.pose != last)
                        {
                            last = staged.data.pose;
                            trial.Event($"server pose={last} poseAt={staged.data.poseAt:F3} range={Vector3.Distance(staged.data.position, CaptiveChest(victim)):F2}");
                        }
                        if (last == AttackerPose.Strike) strikeSeen = true;
                        if (ConfirmedDamage()) break;
                        if (last == AttackerPose.Windup && windup < 0) windup = DefenseClock;
                        if (direction && windup >= 0 && DefenseClock - windup >= (sweep ? .85 : .22)) break;
                        if (staged.data.victim == victim.OwnerId && victim.RaidCaptive == staged.data.id) break;
                        await Awaitable.NextFrameAsync();
                    }
                    if (direction)
                    {
                        if (windup < 0 && staged.data.victim < 0) throw new Exception("No preparation/contact observed during bearing trial.");
                        return;
                    }
                    if (selection == "species")
                        trial.Event($"phases {kind} windup={windup >= 0} strike={strikeSeen} hpBefore={healthBefore:F2} hpAfter={victim.Health:F2} victim={staged.data.victim} contactSeq={staged.data.contactSerial}");
                    if (ConfirmedDamage())
                    {
                        trial.Event($"server damaging contact kind={kind} victim={victim.OwnerId} damage={healthBefore - victim.Health:F2}");
                        await Awaitable.WaitForSecondsAsync(.8f);
                        return;
                    }
                    if (staged.data.victim != victim.OwnerId || victim.RaidCaptive != staged.data.id)
                        throw new Exception($"No contact, pose={staged.data.pose}, distance={Vector3.Distance(staged.data.position, CaptiveChest(victim)):F2}");
                    trial.Event($"server contact kind={kind} contactTick={staged.captureStarted:F3} grip={victim.RaidCaptive} hp={victim.Health:F2} shots={victim.GetComponent<HarpoonTool>().ShotSequence}");
                    await Awaitable.WaitForSecondsAsync(1.45f);
                    if (crewSize == 1 && kind != DefenseSpecies.Thief)
                    {
                        victim.GetComponent<RescueTool>().QaStruggle(3f);
                        trial.Event("owner held ordinary solo struggle");
                    }
                    else
                    {
                        // Same authoritative response as a repelling blast. Do not count
                        // this setup as validation of a second player's rescue input.
                        BlastDefense(staged.data.position, 2f, 1f);
                        trial.Event("fixture triggered production blast release");
                    }
                    await PredatorTrial.Wait(() => victim.RaidCaptive == 0, "capture release", 6);
                    trial.Event($"server released hp={victim.Health:F2} shots={victim.GetComponent<HarpoonTool>().ShotSequence}");
                    await Awaitable.WaitForSecondsAsync(1.65f);
                }
                catch (Exception problem)
                {
                    failures.Add(label + " " + problem.Message);
                    trial.Event("case incomplete " + problem.Message);
                }
                finally
                {
                    if (staged != null && attackers.Contains(staged))
                        RemoveOceanPredator(attackers.IndexOf(staged), false, false);
                    PublishAttackers();
                    PredatorTrialCue("", -1, 0, default, default, false);
                }
                await Awaitable.NextFrameAsync();
            }

            if (selection == "elevation") await TrialElevation(trial, crew, victim);
            if (selection is "species" or "near")
                await Run("P02-near-remora-back", DefenseSpecies.Remora, 180, false, entryDistance:3.3f);
            if (selection == "species")
            {
                try { await TrialPatrolPair(trial, crew); }
                catch (Exception problem)
                {
                    failures.Add("P01 " + problem.Message);
                    trial.Event("P01 incomplete " + problem.Message);
                }
                await Run("P10-rammer", DefenseSpecies.Rammer, 0, false);
                await Run("P10-thief", DefenseSpecies.Thief, 0, false);
                await Run("P10-stalker", DefenseSpecies.Stalker, 0, false);
            }
            if (selection is "all" or "remora")
            {
                await Run("P02-P06-P08-remora-back", DefenseSpecies.Remora, 180, false);
                await Run("P02-turn-to-remora", DefenseSpecies.Remora, 180, false);
            }
            if (selection is "all" or "squid")
            {
                await Run("P07-P08-squid-right", DefenseSpecies.Abductor, 90, false);
                await Run("P07-squid-back-moving", DefenseSpecies.Abductor, 180, false, true);
            }
            if (selection is "all" or "directions")
            {
                string[] labels = { "front", "front-right", "right", "rear-right", "rear", "rear-left", "left", "front-left" };
                await Run("P04-camera-sweep", DefenseSpecies.Remora, 90, true, true);
                for (int i = 0; i < labels.Length; i++)
                    await Run("P04-" + labels[i], DefenseSpecies.Remora, i * 45, true);
            }
            if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        }

        static Vector3 TrialObserverOffset(int index) => new Vector3(3.2f + index * 1.8f, .4f, -3.2f);

        Vector3 TrialSite(DefenseSpecies kind, int crew)
        {
            var card = defenseTuning.For(kind);
            float distance = kind == DefenseSpecies.Abductor ? 13 : 7;
            for (int i = 0; i < 180; i++)
            {
                var radial = Quaternion.AngleAxis(i * 137.5f, Vector3.up) * Vector3.forward;
                var point = DefenseCenter + radial * Mathf.Min(54 + i % 30, MarineSpawn.ExpeditionRadius - 24);
                if (!MarineSpawn.Floor(depthTier, point, out var bed)) continue;
                point.y = bed.point.y + 7;
                var origin = point + Vector3.up * .62f + Vector3.forward * distance;
                if (!MarineSpawn.InOpenWater(depthTier, point, 2.2f) || !MarineSpawn.InOpenWater(depthTier, origin, 2.1f) ||
                    !SquidScenery.PredatorFits(kind, origin, Quaternion.LookRotation(Vector3.back), OceanScale(card)) ||
                    !SquidScenery.ClearTube(point, origin, 2.2f) || !DefensePathClear(origin, point)) continue;
                bool clear = true;
                for (int j = 0; j < crew - 1; j++)
                    clear &= MarineSpawn.InOpenWater(depthTier, point + TrialObserverOffset(j), .8f);
                if (clear) return point;
            }
            throw new InvalidOperationException("Could not find a clear replay lane.");
        }
    }
}
#endif
