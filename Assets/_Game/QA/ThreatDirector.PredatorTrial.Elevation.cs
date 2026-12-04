#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using Raid.UI;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        async Awaitable TrialElevation(PredatorTrial trial, DiverMotor[] crew, DiverMotor viewer)
        {
            if (!viewer.IsOwner) throw new ArgumentException("Elevation reads the host camera. Use -raid-trial-target 0.");
            foreach (var member in crew)
                member.Teleport(Nereid.NereidDeckNavigation.CrewSpawn(member.OwnerId, DefenseCenter));
            var camera = viewer.GetComponentInChildren<Camera>();
            float scale = OceanScale(defenseTuning.For(DefenseSpecies.Remora));
            var feet = FindElevationLane(scale);
            viewer.Teleport(feet);
            Physics.SyncTransforms();
            await PredatorTrial.Wait(() => (camera.transform.position - (viewer.transform.position + Vector3.up * .6f)).sqrMagnitude < .04f,
                "owned camera settled at the elevation station", 5);
            // Both sides use this same world-space lane, with a 180 degree camera turn.
            // Anchor it once to the real eye so currents cannot push later plateaus into untested scenery.
            var anchor = camera.transform.position;
            if (!ElevationLaneFits(anchor, scale))
                throw new InvalidOperationException($"Real eye {anchor:F2} no longer clears the complete elevation lane at {feet:F2}.");
            trial.Event($"checked elevation lane eye={anchor:F2} feet={feet:F2} lateral={ElevationRadius:F2} amplitude={ElevationHeight:F2} predatorScale={scale:F2}");
            viewer.LookAtConsole(anchor + Vector3.forward * 40);
            var hud = FindAnyObjectByType<HudWarnings>(FindObjectsInactive.Include);
            if (!hud || !hud.edges) throw new InvalidOperationException("No warning edge graphic on the owned HUD.");
            var edges = hud.edges;
            var vertices = new List<Vector3>(400);
            var colors = new List<Color32>(400);
            var trace = new List<string> { "side,step,clock,real,actor,target,graphic,source_x,source_y,source_z,peak_x,peak_y,peak_alpha,visible" };
            var errors = new List<string>();
            DefenseAttacker actor = null;
            try
            {
                var origin = anchor + Vector3.right * 2.85f;
                viewer.LookAtConsole(CaptiveChest(viewer) + Vector3.forward * 40);
                actor = SpawnOceanPredator(defenseTuning.For(DefenseSpecies.Remora), origin);
                await PredatorTrial.Wait(() => actor.target == viewer && actor.data.pose == AttackerPose.Windup,
                    "live remora acquisition and windup", 7);
                // Keep this single normal attack committed while it moves across six
                // elevations. This fixture measures the HUD, not the normal attack timing.
                actor.until = DefenseClock + 180;
                PredatorTrialCue("P04-elevation", viewer.OwnerId, actor.data.id, CaptiveChest(viewer), Vector3.forward, false);
                Vector3 start = actor.data.position;
                string[] levels = { "low", "level", "high" };
                for (int side = 1; side >= -1; side -= 2)
                {
                    float lastPeak = 0;
                    for (int step = 0; step < 3; step++)
                    {
                        string name = (side > 0 ? "right-" : "left-") + levels[step];
                        var end = anchor + Vector3.right * ElevationRadius + Vector3.up * ((step - 1) * ElevationHeight);
                        float travel = 0, largestJump = 0;
                        var path = new List<float>(100);
                        float finalSourceX = 0, finalSourceY = 0, finalPeak = 0, finalSide = 0;
                        int good = 0;
                        do
                        {
                            // Limit displacement per sampled frame on heavily loaded QA machines.
                            travel += Mathf.Min(.06f, Time.unscaledDeltaTime);
                            Vector3 position = Vector3.Lerp(start, end, Mathf.SmoothStep(0, 1, travel / .80f));
                            // Turning the same camera around makes the same world-space
                            // source appear on the left without crossing the player.
                            viewer.LookAtConsole(CaptiveChest(viewer) + Vector3.forward * (side * 40));
                            if (actor.target != viewer)
                                throw new InvalidOperationException($"{name}: target changed from owner {viewer.OwnerId} to {(actor.target ? actor.target.OwnerId : -1)} at {actor.data.position:F3}.");
                            if (actor.data.pose != AttackerPose.Windup)
                                throw new InvalidOperationException($"{name}: real attack entered {actor.data.pose} at clock {DefenseClock:F3}, windup deadline {actor.until:F3}.");
                            Vector3 facing = (CaptiveChest(viewer) - position).normalized;
                            if (!SetAttackerPosition(actor, position, facing))
                                throw new InvalidOperationException($"{name}: remora body sweep rejected from {actor.data.position:F3} to {position:F3}, eye={camera.transform.position:F3}, scale={actor.data.scale:F2}, inBounds={MarineSpawn.WithinExpedition(position, actor.data.scale)}.");
                            await Awaitable.EndOfFrameAsync();
                            if (hud.edges != edges) throw new InvalidOperationException("HUD edge graphic was replaced.");
                            bool threat = TryGetPredatorThreat(viewer, actor.data.id, out int sourceId, out var source, out _);
                            int sources = 0;
                            for (int i = 0; i < defenseActors.Count; i++)
                            {
                                var replica = defenseActors[i];
                                if (replica.huntedOwnerPlusOne == viewer.OwnerId + 1 && replica.huntedObjectId == viewer.ObjectId)
                                    sources++;
                            }
                            if (sources > 1 || threat && sourceId != actor.data.id)
                                throw new InvalidOperationException("Warning source was not the unique selected remora.");
                            Vector3 local = camera.transform.InverseTransformDirection(source - camera.transform.position);
                            Vector2 peak = default;
                            byte alpha = 0;
                            bool visible = threat && sources == 1 && edges.isActiveAndEnabled &&
                                TryFindElevationPeak(edges, vertices, colors, out peak, out alpha);
                            trace.Add(FormattableString.Invariant($"{side},{name},{DefenseClock:F4},{Time.realtimeSinceStartupAsDouble:F4},{actor.data.id},{viewer.OwnerId},{edges.GetEntityId()},{local.x:F3},{local.y:F3},{local.z:F3},{peak.x:F3},{peak.y:F3},{alpha},{visible}"));
                            if (visible && step > 0)
                            {
                                if (path.Count > 0) largestJump = Mathf.Max(largestJump, Mathf.Abs(peak.y - path[path.Count - 1]));
                                path.Add(peak.y);
                            }
                            if (travel >= 1.14f && visible)
                            {
                                good++;
                                finalSourceX = local.x;
                                finalSourceY = local.y;
                                finalPeak = peak.y;
                                finalSide = peak.x;
                            }
                        } while (travel < 1.60f);

                        trial.Event($"elevation {name} actor={actor.data.id} graphic={edges.GetEntityId()} sourceY={finalSourceY:F3} rimX={finalSide:F3} rimY={finalPeak:F3} visiblePlateauFrames={good} maxStep={largestJump:F3}");
                        if (good < 3 || finalSourceX * side < 2 || finalSide * side < .60f ||
                            step == 0 && (finalSourceY >= -.5f || finalPeak >= -.08f) ||
                            step == 1 && (Mathf.Abs(finalSourceY) > .6f || Mathf.Abs(finalPeak) > .30f) ||
                            step == 2 && (finalSourceY <= .5f || finalPeak <= .08f))
                            errors.Add(name + " failed the side, height or settling check");
                        if (step > 0)
                        {
                            float range = finalPeak - lastPeak;
                            if (range < .10f || !path.Exists(y => y > lastPeak + .15f * range && y < lastPeak + .85f * range)
                                || largestJump > Mathf.Max(.38f, range * .75f))
                                errors.Add(name + " omitted the intermediate rise or jumped between settled positions");
                        }
                        if (trial.RecordImages)
                            UiQaProbe.CapturePeerCamera(Path.Combine(trial.Folder, "P04-elevation-" + name + ".png"), Mathf.Min(1280, Screen.width), true);
                        lastPeak = finalPeak;
                        start = end;
                    }
                }
            }
            finally
            {
                File.WriteAllLines(Path.Combine(trial.Folder, "P04-elevation-trace.csv"), trace);
                if (actor != null && attackers.Contains(actor)) RemoveOceanPredator(attackers.IndexOf(actor), false, false);
                PublishAttackers();
                PredatorTrialCue("", -1, 0, default, default, false);
            }
            if (errors.Count > 0) throw new InvalidOperationException(string.Join(" / ", errors));
            trial.Event("P04 elevation PASS: six positions on one HUD; both lateral warning peaks moved through intermediate heights.");
        }

        const float ElevationRadius = 3.6f;
        const float ElevationHeight = 2.25f;

        Vector3 FindElevationLane(float scale)
        {
            for (int i = 0; i < 144; i++)
            {
                var radial = Quaternion.AngleAxis(i * 137.5f, Vector3.up) * Vector3.forward;
                var point = DefenseCenter + radial * Mathf.Min(52 + i % 23, MarineSpawn.ExpeditionRadius - 16);
                if (!MarineSpawn.Floor(depthTier, point, out var bed)) continue;
                // Prefer clear water above low rock and the swim corridor over the seabed.
                for (int height = 11; height <= 17; height += 3)
                {
                    point.y = bed.point.y + height;
                    if (MarineSpawn.InOpenWater(depthTier, point, 1.5f) &&
                        ElevationLaneFits(point + Vector3.up * .6f, scale)) return point;
                }
            }
            throw new InvalidOperationException("No wet observer station with a clear line of sight and a swept remora lane at all six heights.");
        }

        bool ElevationLaneFits(Vector3 eye, float scale)
        {
            Vector3 entry = eye + Vector3.right * 2.85f;
            Vector3 level = eye + Vector3.right * ElevationRadius;
            Vector3 low = level - Vector3.up * ElevationHeight, high = level + Vector3.up * ElevationHeight;
            float clearance = 1.45f * scale + .45f;
            if (!SquidScenery.ClearTube(entry, low, clearance) || !SquidScenery.ClearTube(low, high, clearance))
                return false;
            return SegmentFits(entry, low) && SegmentFits(low, high) && SegmentFits(high, low);
            bool SegmentFits(Vector3 from, Vector3 to)
            {
                int steps = Mathf.CeilToInt(Vector3.Distance(from, to) / .25f);
                Vector3 previous = from;
                for (int i = 0; i <= steps; i++)
                {
                    Vector3 at = Vector3.Lerp(from, to, (float)i / steps);
                    Vector3 facing = (eye - at).normalized;
                    if (!MarineSpawn.WithinExpedition(at, clearance) || !OutsideAttackEntry(DefenseSpecies.Remora, at, facing, scale) ||
                        !SquidScenery.PredatorFits(DefenseSpecies.Remora, at, Quaternion.LookRotation(facing), scale, at - previous) ||
                        !SquidScenery.ClearTube(eye, at, .4f)) return false;
                    previous = at;
                }
                return true;
            }
        }

        // Use the actually submitted geometry. The strongest vertices can tie after
        // eight-bit alpha quantization, so use the centre of their segment on the rim.
        static bool TryFindElevationPeak(HudWarningEdges edges, List<Vector3> vertices,
            List<Color32> colors, out Vector2 peak, out byte maximum)
        {
            peak = default;
            maximum = 0;
            var mesh = edges.canvasRenderer.GetMesh();
            if (!mesh) return false;
            mesh.GetVertices(vertices);
            mesh.GetColors(colors);
            if (vertices.Count != colors.Count) return false;
            Rect rect = edges.rectTransform.rect;
            if (rect.width < 1 || rect.height < 1) return false;
            int tied = 0;
            for (int i = 0; i < vertices.Count; i++)
            {
                var rim = new Vector2((vertices[i].x - rect.center.x) * 2 / rect.width,
                                      (vertices[i].y - rect.center.y) * 2 / rect.height);
                byte alpha = colors[i].a;
                if (Mathf.Max(Mathf.Abs(rim.x), Mathf.Abs(rim.y)) < .98f || alpha < 12 || alpha < maximum) continue;
                if (alpha > maximum) { maximum = alpha; tied = 0; peak = default; }
                peak += rim;
                tied++;
            }
            if (tied == 0) return false;
            peak /= tied;
            return true;
        }
    }
}
#endif
