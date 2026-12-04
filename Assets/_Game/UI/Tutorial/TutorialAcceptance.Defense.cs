#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        async Awaitable DefenseProof()
        {
            var team = world.Team;
            var threats = world.threats;
            Check(world.IsServerInitialized && threats && team != null && !threats.DefenseActive &&
                team.deliveredIds.Count == 0 && !ui.Tutorial.Done("D07"), "fresh isolated defense campaign and profile");
            var deck = diver.transform.position;
            FishActor specimen = null;
            await Wait(() => (specimen = FishActor.ServerSchool.FirstOrDefault(f => f && !f.RequiresPartner && f.offering > 0)), 15);
            for (int i = 1; i <= 20; i++)
                if (!team.Deposit(specimen.ToCargo(875000L + i), world.progression))
                    throw new InvalidOperationException("Could not supply the trial reservoir at fish " + i);
            var original = new HashSet<long>(team.tank.Select(f => f.id));
            await MissDefenseMeal();
            await SeeDefenseHint("D01.Exit");
            DefenseViewFromWater(threats);
            await SeeDefenseHint("D02");
            await Wait(() => ui.Tutorial.Done("D02"), 12);
            Check(ui.Tutorial.Done("D01"), "actual exit completes the defense approach");

            threats.DefenseFixtureForceAssault();
            threats.DefenseFixturePauseGroups();
            Check(threats.DefenseFixtureSpawn(DefenseSpecies.Remora, false, 1, 8), "remora enters the live assault");
            int remora = 0;
            await Wait(() =>
            {
                for (int i = 0; i < threats.DefenseActorCount; i++)
                {
                    var actor = threats.DefenseActorAt(i);
                    if (actor.shieldAttached && actor.kind == DefenseSpecies.Remora) { remora = actor.id; return true; }
                }
                return false;
            }, 25);
            // The fixture sets squad membership. Repulsion still requires the live hook and winding action.
            threats.StageCounterplayWing(remora);
            threats.DefenseFixturePauseGroups();
            await SeeDefenseHint("D03");
            var tool = ui.Context.Harpoon;
            tool.DefenseFixtureSelect(0);
            Check(await DefenseHook(remora, false), "server validates the remora harpoon hit");
            Check(!ui.Tutorial.Done("D03"), "hitting a latched predator does not yet count as a repel");
            await DefenseReel(remora, false);
            await Wait(() => ui.Tutorial.Done("D03"), 5);
            Check(tool.ShieldDefenses > 0 && !threats.Defense.breached, "player landed the shield attacker before the breach");
            threats.DefenseFixturePauseGroups();
            await Wait(() => ui.Tutorial.Done("D04"), 42);
            Check(ui.Tutorial.Done("D02.Shield") && ui.Tutorial.Done("D04.Wave") &&
                ui.Tutorial.Done("D04.Enemies") && ui.Tutorial.Done("D04.Stock"), "all four real defense HUD readings were presented");

            bool cleanFirst = Array.IndexOf(Environment.GetCommandLineArgs(), "-tut-defense-clean-first") >= 0;
            if (cleanFirst)
            {
                diver.Teleport(deck);
                threats.DefenseFixtureEnd();
                await SeeDefenseHint("D07", 50);
                Check(ui.Tutorial.ReviewHint.Text.Contains("сохранить улов") && team.tank.Count == original.Count,
                    "intact shield reports a protected haul");
                await Wait(() => ui.Tutorial.Done("D07") && !threats.DefenseActive, 24);
                Check(!ui.Tutorial.Done("D06"), "theft training remains available after a clean defense");
                await MissDefenseMeal();
                threats.DefenseFixtureForceAssault();
                threats.DefenseFixturePauseGroups();
            }
            // Keep the diver on board while setting two known approaches. The ordinary breach spawns the rest of the school.
            diver.Teleport(deck);
            Check(threats.DefenseFixtureThief(1, 1, 8.5f) && threats.DefenseFixtureThief(4, -1, 14),
                "two thieves have live paths to the reservoir");
            threats.DefenseFixtureSetIntegrity(0);
            Check(threats.Defense.breached && team.ongoingDefense.lossLimit > 2 && team.tank.Count == original.Count,
                "breach alone leaves every original fish in the reservoir");
            await SeeDefenseHint("D05");
            DefenseViewFromWater(threats);
            int carrier = 0;
            long fishId = 0;
            await Wait(() =>
            {
                var hint = ui.Tutorial.ReviewHint;
                if (hint.Id != "D06" || ui.Tutorial.VisibleId != "D06") return false;
                for (int i = 0; i < threats.DefenseActorCount; i++)
                {
                    var actor = threats.DefenseActorAt(i);
                    if (actor.ocean || actor.stolenId <= 0 || !threats.TryDefenseSurface(actor.id, out var surface) ||
                        !hint.HasTarget || hint.Target != surface) continue;
                    carrier = actor.id;
                    fishId = actor.stolenId;
                    return true;
                }
                return false;
            }, 27);
            Check(original.Contains(fishId) && team.ongoingDefense.inTransit.Exists(f => f.id == fishId) &&
                !team.tank.Exists(f => f.id == fishId) && !ui.Tutorial.Done("D06"), "D06 points to the actual predator carrying an original fish");
            var before = threats.Defense.interceptedFish;
            bool hooked = await DefenseHook(carrier, true);
            if (hooked)
            {
                Log("D06 carrier hooked with the server harpoon");
                await DefenseReel(carrier, true);
            }
            // BlastDefense is the existing server damage path exercised by the expedition defense trial.
            // If a line snapped or a moving body never yielded a clear shot, report that distinction.
            bool blast = threats.DefenseFixtureCarrier(carrier, out var at);
            if (blast)
            {
                Log("D06 interception uses the production blast impact; harpoon landing was not observed.");
                threats.BlastDefense(at, .20f, 180);
            }
            await Wait(() => threats.Defense.interceptedFish > before && ui.Tutorial.Done("D06"), 8);
            Check(team.tank.Count(f => f.id == fishId) == 1 && !team.ongoingDefense.inTransit.Exists(f => f.id == fishId),
                (blast ? "blast" : "harpoon") + " interception returned the exact fish once without a pickup");
            Check(ui.Tutorial.ReviewHint.Id != "D06", "retired carrier no longer has a recovery arrow");

            diver.Teleport(deck);
            await Wait(() => world.StockLossCount > 0, 40);
            if (!cleanFirst)
            {
                await SeeDefenseHint("D07", 56);
                var result = ui.Tutorial.ReviewHint.Text;
                Check(result.Contains("потеряна") && result.Contains(threats.Defense.interceptedFish.ToString()),
                    "D07 displays the observed loss and number of intercepted fish: " + result);
            }
            await Wait(() => !threats.DefenseActive && ui.Tutorial.Done("D07"), 55);
            Check(team.ongoingDefense == null && team.tank.Count == original.Count - world.StockLossCount &&
                team.tank.All(f => original.Contains(f.id)) && team.tank.Count(f => f.id == fishId) == 1,
                "only escaped fish left the final reservoir manifest");
            await Wait(() => ui.Tutorial.VisibleId == null || !ui.Tutorial.VisibleId.StartsWith("D0", StringComparison.Ordinal), 6);
            Log("OK normal guidance resumes after recovery");
        }

        async Awaitable MissDefenseMeal()
        {
            var team = world.Team;
            if (team.gamePhase == GameCyclePhase.Night)
            {
                team.nightRemaining = .05f;
                await Wait(() => team.gamePhase == GameCyclePhase.Day, 6);
            }
            int cycle = team.feedingCycle;
            world.threats.NextTrialSeed = 586573238 + cycle;
            team.dayElapsed = team.dayMaxTime;
            await Wait(() => team.gamePhase == GameCyclePhase.Feeding, 8);
            team.feedingStartRemaining = .05f;
            await Wait(() => world.threats.Defense.phase == DefensePhase.Warning, 10);
            Check(team.feedingCycle == cycle + 1 && team.feedingHistory[^1].actualFed == 0 &&
                !world.threats.Defense.provoked, "the feeding deadline caused a real unprovoked raid");
        }

        async Awaitable SeeDefenseHint(string id, float timeout = 15)
        {
            Log("waiting for " + id);
            await Wait(() => ui.Tutorial.VisibleId == id && ui.Tutorial.ReviewHint.Id == id, timeout);
            Log(id + " " + ui.Tutorial.ReviewHint.Text);
            Photo("defense-" + id);
        }

        void DefenseViewFromWater(ThreatDirector threats)
        {
            var center = threats.DefenseCenter;
            for (int i = 0; i < 36; i++)
            {
                var at = center + Quaternion.Euler(0, i * 30 + 45, 0) * Vector3.forward * (10 + 3 * (i / 12))
                    + Vector3.down * 2.15f;
                if (!MarineSpawn.InOpenWater(world.CurrentDepth, at, .65f) || DiverMotor.IsSealedInterior(at)) continue;
                diver.Teleport(at);
                diver.LookAtConsole(threats.FieldContact(at));
                return;
            }
            throw new InvalidOperationException("No exterior defense viewpoint found.");
        }

        async Awaitable<bool> DefenseHook(int id, bool moving)
        {
            var d = world.threats;
            var tool = ui.Context.Harpoon;
            var body = d.DefenseFixtureBody(id);
            if (!body) return false;
            for (float end = Time.realtimeSinceStartup + 6; Time.realtimeSinceStartup < end && body;)
            {
                if (tool.HasDefenseLine) return tool.AttachedContact.defenseId == id;
                if (!d.TryDefenseFight(id, out var actor)) return false;
                var origin = moving && d.DefenseFixtureCarrier(id, out var at) ? at : actor.position;
                Physics.SyncTransforms();
                for (int i = 0; i < 16; i++)
                {
                    var axis = Quaternion.Euler(0, ((i % 8 + 1) / 2) * (i % 2 == 0 ? -23 : 23), 0) * -actor.forward;
                    var eye = origin + axis * (actor.scale * 1.24f + (i < 8 ? 1.65f : 3.1f));
                    var feet = eye - Vector3.up * .6f;
                    if (!MarineSpawn.InOpenWater(world.CurrentDepth, feet, .6f) || !MarineSpawn.InOpenWater(world.CurrentDepth, eye, .38f)) continue;
                    var skin = body.ClosestPoint(eye);
                    if ((skin - eye).sqrMagnitude < .35f || !HarpoonTool.AimCast(tool.tuning, eye, (skin - eye).normalized, out var hit) ||
                        hit.collider != body) continue;
                    diver.Teleport(feet);
                    diver.LookAtConsole(skin);
                    if (HarpoonTool.AimCast(tool.tuning, eye, diver.AimDirection, out var confirmed) && confirmed.collider == body)
                        tool.DefenseFixtureFire();
                    break;
                }
                await Awaitable.NextFrameAsync();
            }
            return tool.HasDefenseLine && tool.AttachedContact.defenseId == id;
        }

        async Awaitable DefenseReel(int id, bool follow)
        {
            var tool = ui.Context.Harpoon;
            bool wind = true;
            try
            {
                for (float end = Time.realtimeSinceStartup + 28; Time.realtimeSinceStartup < end && tool.HasDefenseLine;)
                {
                    if (!tool.TryHookedDefense(out var actor) || actor.id != id) break;
                    if (tool.LineTension > .71f) wind = false;
                    if (tool.LineTension < .40f) wind = true;
                    if (follow && world.threats.DefenseFixtureCarrier(id, out var at))
                    {
                        diver.LookAtConsole(at);
                        diver.QaSwimToward(at, .3f);
                    }
                    bool surge = actor.fightPhase is FishBehaviour.SurgeWindup or FishBehaviour.Surge or FishBehaviour.LastEscape;
                    tool.DefenseFixtureWind(wind && (!follow || !surge));
                    await Awaitable.NextFrameAsync();
                }
            }
            finally
            {
                tool.DefenseFixtureWind(false);
                if (follow) diver.QaSwimToward(default, 0);
            }
        }
    }
}
#endif
