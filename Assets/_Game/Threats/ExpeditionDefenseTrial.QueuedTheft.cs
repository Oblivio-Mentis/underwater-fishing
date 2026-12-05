#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Raid
{
    static partial class ExpeditionDefenseTrial
    {
        static async Awaitable FilmQueuedTheft(Report report, string folder)
        {
            var world = RaidWorld.Instance;
            var team = world.Team;
            var director = world.threats;
            var player = UI.UiRoot.Instance.Context.Player;
            report.Check(world.ProcessingReviewOwns(folder) && team.tank.Count == 0 &&
                team.ProcessingSeconds == 60 && team.WorkingProcessorLanes == 1, "Fresh, isolated base-tier campaign.");
            var stock = new List<CatchItem>();
            for (int i = 0; i < 10; i++)
            {
                var fish = new CatchItem(820001+i, 4, 1, 1, 1, 1, species: "Bristlefish");
                if (!team.Deposit(fish,world.progression)) throw new InvalidOperationException("Cannot seed the reservoir.");
                stock.Add(team.tank.Single(f => f.id == fish.id));
            }
            report.Check(world.ReviewDispatch(CatchDestination.Process,stock), "Real processor accepts ten fish.");
            await Wait(() => world.ProcessorLane(0).fishId == stock[0].id && world.ProcessingQueueCount == 9,
                "One physical slot has launched and nine assignments are still vulnerable", 10);
            long protectedId = stock[0].id;
            var waiting = new HashSet<long>(team.processingQueue);
            File.WriteAllText(Path.Combine(folder,"before-theft.json"),JsonUtility.ToJson(team,true));
            report.Check(director.DefenseFixtureBegin(1f,team.RequiredFood(world.progression)), "A severe raid starts.");
            director.DefenseFixtureForceAssault();
            director.DefenseFixturePauseGroups();
            report.Check(director.DefenseFixtureThief(1,1,8.5f) || director.DefenseFixtureThief(1,-1,8.5f),
                "A live thief approaches the reservoir.");
            director.DefenseFixtureSetIntegrity(0);
            report.Check(director.Defense.breached && team.ongoingDefense.lossLimit > 0,
                "Shield breached with a positive theft quota.");
            ReportPhase("Filming the approach, snatch and stolen queued catch",report,folder);
            string frames = Path.Combine(folder,"queued-theft");
            Directory.CreateDirectory(frames);
            int frame = 0, loadedFrames = 0, carrier = 0;
            long stolen = 0;
            bool windup = false;
            double nextFrame = 0, until = Time.realtimeSinceStartupAsDouble + 42;
            while (Time.realtimeSinceStartupAsDouble < until && loadedFrames < 10)
            {
                await Awaitable.NextFrameAsync();
                ThreatDirector.AttackerSnapshot best = default;
                int bestPriority = -1;
                float nearest = float.PositiveInfinity;
                for (int i = 0; i < director.DefenseActorCount; i++)
                {
                    var actor = director.DefenseActorAt(i);
                    if (actor.ocean || actor.kind != DefenseSpecies.Thief || carrier != 0 && actor.id != carrier) continue;
                    int priority = actor.stolenId > 0 ? 2 : actor.pose == AttackerPose.Snatch ? 1 : 0;
                    float distance = (actor.position - director.DefenseCenter).sqrMagnitude;
                    if (priority < bestPriority || priority == bestPriority && distance >= nearest) continue;
                    best = actor;
                    nearest = distance;
                    bestPriority = priority;
                }
                if (bestPriority < 0 || !director.TryDefenseSurface(best.id,out var model)) continue;
                if (best.pose == AttackerPose.Snatch) windup = true;
                if (stolen == 0 && best.stolenId > 0)
                {
                    carrier = best.id;
                    stolen = best.stolenId;
                    report.Check(waiting.Contains(stolen) && !team.processingQueue.Contains(stolen) &&
                        !team.tank.Exists(f => f.id == stolen) && team.ongoingDefense.inTransit.Exists(f => f.id == stolen) &&
                        team.InProcessor(protectedId), $"Replicated thief {carrier} took queued ID {stolen}; lane retains {protectedId}.");
                    File.WriteAllText(Path.Combine(folder,"carried-catch.json"),JsonUtility.ToJson(team,true));
                }
                if (Time.realtimeSinceStartupAsDouble < nextFrame) continue;
                nextFrame = Time.realtimeSinceStartupAsDouble + .125;
                FramePredator(player,director,model);
                await Awaitable.NextFrameAsync();
                UI.UiQaProbe.CapturePeerCamera(Path.Combine(frames,$"{frame++:D4}.png"),960,false);
                if (stolen > 0 && director.DefenseFixtureGrip(carrier,out var gap) && gap < .18f)
                {
                    if (loadedFrames++ == 0)
                        File.Copy(Path.Combine(frames,$"{frame-1:D4}.png"),Path.Combine(folder,"live-thief-carry.png"));
                }
            }
            report.Check(windup, "Observed the attacker's snatch animation before carriage.");
            report.Check(stolen > 0 && loadedFrames >= 10,
                $"Recorded {frame} approach/carry frames including {loadedFrames} with the stolen fish mesh at its mouth.");
        }
    }
}
#endif
