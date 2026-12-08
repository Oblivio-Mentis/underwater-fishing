using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid.World
{
    [Serializable]
    public struct SeabedSalvageCandidate
    {
        public string stableId;
        public SeabedSalvageResource resource;
        public int variant;
        public Vector3 position;
        public float yaw, scale, burial;
        public bool thematic, grouped;
    }

    public struct SeabedSalvagePlacement
    {
        public string stableId;
        public SeabedSalvageResource resource;
        public int variant;
        public Vector3 position;
        public Quaternion rotation;
        public float scale;
    }

    public static class SeabedSalvagePlan
    {
        public const int GeneratorVersion = 1;
        const int Stream = 64217;

        struct Anchor
        {
            public Vector2 at;
            public string id;
            public bool thematic;
        }

        public static List<SeabedSalvageCandidate> Generate(int seed, int depth, ReefLayout layout, SeabedSalvageTuning tuning,
            int candidateMultiplier = 1)
        {
            var result = new List<SeabedSalvageCandidate>();
            if (layout == null || tuning == null || tuning.maximumCount <= 0) return result;
            int maximum = Mathf.Max(1, tuning.maximumCount * Mathf.Clamp(candidateMultiplier, 1, 8));
            int singles = Mathf.RoundToInt(maximum * tuning.singleFraction);
            int grouped = Mathf.RoundToInt(maximum * tuning.groupedFraction);
            int thematic = Mathf.Max(0, maximum - singles - grouped);
            var anchors = new List<Anchor>();
            var random = new ReefRandom(seed, Stream);

            AddGroups(seed, depth, layout, tuning, grouped, anchors, result, ref random);
            AddThematic(seed, depth, layout, tuning, thematic, anchors, result, random);
            AddSingles(seed, depth, layout, tuning, singles, anchors, result, ref random);
            if (result.Count < tuning.targetCount)
                AddSingles(seed, depth, layout, tuning, tuning.targetCount - result.Count,
                    new List<Anchor>(), result, ref random);
            return result;
        }

        static void AddSingles(int seed, int depth, ReefLayout layout, SeabedSalvageTuning tuning, int target,
            List<Anchor> anchors, List<SeabedSalvageCandidate> result, ref ReefRandom random)
        {
            int serial = 0, produced = 0;
            var local = random;
            ForEachCell(layout, tuning, (cell, at) =>
            {
                if (produced >= target || !Eligible(layout, tuning, at) || !FarFromGroups(anchors, at, tuning)) return;
                float density = Density(layout, at, false);
                if (!local.Chance(density)) return;
                string id = Id(seed, depth, "s", cell, serial++);
                anchors.Add(new Anchor { at = at, id = id });
                result.Add(Make(layout, at, id, false, ref local, tuning));
                produced++;
            });
            random = local;
        }

        static void AddGroups(int seed, int depth, ReefLayout layout, SeabedSalvageTuning tuning, int target,
            List<Anchor> anchors, List<SeabedSalvageCandidate> result, ref ReefRandom random)
        {
            int serial = 0, produced = 0;
            var local = random;
            ForEachCell(layout, tuning, (cell, at) =>
            {
                if (produced >= target || !Eligible(layout, tuning, at) || !FarFromGroups(anchors, at, tuning) ||
                    !local.Chance(Density(layout, at, false) * .8f)) return;
                string id = Id(seed, depth, "g", cell, serial++);
                int remaining = target - produced;
                if (remaining < 2) return;
                int count = remaining >= 3 && tuning.maximumGroupSize >= 3 && local.Chance(.55f) ? 3 : 2;
                var members = new List<SeabedSalvageCandidate>();
                for (int member = 0; member < count; member++)
                {
                    float angle = local.Range(0, Mathf.PI * 2) + member * 2.35f;
                    float distance = local.Range(tuning.groupedPileDistance.x, tuning.groupedPileDistance.y);
                    if (member > 0) distance += local.Range(.35f, 1.1f);
                    var p = at + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                    if (!Eligible(layout, tuning, p)) return;
                    bool separated = true;
                    foreach (var other in members)
                        if (Vector2.Distance(other.position.XZ(), p) < tuning.groupedPileDistance.x) separated = false;
                    if (!separated) return;
                    var candidate = Make(layout, p, id + ":" + member, false, ref local, tuning);
                    candidate.grouped = true;
                    members.Add(candidate);
                }
                anchors.Add(new Anchor { at = at, id = id });
                result.AddRange(members);
                produced += members.Count;
            });
            random = local;
        }

        static void AddThematic(int seed, int depth, ReefLayout layout, SeabedSalvageTuning tuning, int target,
            List<Anchor> anchors, List<SeabedSalvageCandidate> result, ReefRandom random)
        {
            int serial = 0, produced = 0;
            foreach (var site in layout.Dungeons)
            {
                if (produced >= target) break;
                TrySite(site.origin, site.radius + 4f, site.kind == DungeonKind.FloodedStation);
            }
            foreach (var site in layout.SurveySites)
            {
                if (produced >= target) break;
                TrySite(site.position, site.radius + 3f, true);
            }

            void TrySite(Vector3 centre, float radius, bool station)
            {
                for (int attempt = 0; attempt < 32 && produced < target; attempt++)
                {
                    var at = centre.XZ() + random.InCircle(radius + 7f);
                    if (!Eligible(layout, tuning, at) || !FarFromGroups(anchors, at, tuning)) continue;
                    string id = Id(seed, depth, "t", new Vector2Int(Mathf.FloorToInt(centre.x), Mathf.FloorToInt(centre.z)), serial++);
                    anchors.Add(new Anchor { at = at, id = id, thematic = true });
                    var candidate = Make(layout, at, id, true, ref random, tuning);
                    candidate.resource = Choose(layout, at, ref random, tuning, station ? 2 : 1);
                    result.Add(candidate);
                    produced++;
                }
            }
        }

        delegate void CellVisitor(Vector2Int cell, Vector2 at);

        static void ForEachCell(ReefLayout layout, SeabedSalvageTuning tuning, CellVisitor visitor)
        {
            float cellSize = Mathf.Max(4, tuning.cellSize);
            float radius = layout.Settings.radius - layout.Settings.boundaryBand - 2f;
            int side = Mathf.CeilToInt(radius / cellSize);
            var jitter = new ReefRandom(layout.Seed, Stream + 91);
            for (int pass = 0; pass < Mathf.Max(1, tuning.maximumCandidatePasses); pass++)
            for (int z = -side; z <= side; z++)
            for (int x = -side; x <= side; x++)
            {
                var cell = new Vector2Int(x, z);
                var at = new Vector2(x, z) * cellSize + jitter.InCircle(cellSize * .42f);
                visitor(cell, at);
            }
        }

        static SeabedSalvageCandidate Make(ReefLayout layout, Vector2 at, string id, bool thematic,
            ref ReefRandom random, SeabedSalvageTuning tuning)
        {
            return new SeabedSalvageCandidate
            {
                stableId = id,
                resource = Choose(layout, at, ref random, tuning, 0),
                variant = random.Next(4),
                position = layout.OnBed(at),
                yaw = random.Range(0, 360),
                scale = random.Range(tuning.uniformScale.x, tuning.uniformScale.y),
                burial = random.Range(tuning.burialDepth.x, tuning.burialDepth.y),
                thematic = thematic
            };
        }

        static string Id(int seed, int depth, string kind, Vector2Int cell, int serial) =>
            $"world01.v{GeneratorVersion}:{seed}:{depth}:{kind}:{cell.x}:{cell.y}:{serial}";

        static bool FarFromGroups(List<Anchor> anchors, Vector2 at, SeabedSalvageTuning tuning)
        {
            foreach (var anchor in anchors)
                if (Vector2.Distance(anchor.at, at) < tuning.independentGroupDistance) return false;
            return true;
        }

        public static bool Eligible(ReefLayout layout, SeabedSalvageTuning tuning, Vector2 at)
        {
            float radius = layout.Settings.radius - layout.Settings.boundaryBand - 2f;
            return at.sqrMagnitude <= radius * radius &&
                ReefLayout.HullDistance(at) >= tuning.hullClearance &&
                !layout.AtCargoBerth(at, tuning.cargoClearance) &&
                !layout.InPassage(at, 1.2f);
        }

        static float Density(ReefLayout layout, Vector2 at, bool thematic)
        {
            if (thematic) return 1;
            float habitat = .38f + layout.KelpMask(at.x, at.y) * .26f + layout.RockMask(at.x, at.y) * .12f;
            float patches = Mathf.Lerp(.48f, 1f, ReefNoise.Fbm(at.x * .027f, at.y * .027f, layout.Seed + Stream, 2));
            return Mathf.Clamp01(habitat * patches);
        }

        static SeabedSalvageResource Choose(ReefLayout layout, Vector2 at, ref ReefRandom random,
            SeabedSalvageTuning tuning, int forcedHabitat)
        {
            var weights = tuning.open;
            if (forcedHabitat == 2) weights = tuning.station;
            else if (forcedHabitat == 1) weights = tuning.wreck;
            else
            {
                bool station = false, wreck = false, shells = false;
                foreach (var site in layout.Dungeons)
                {
                    float distance = Vector2.Distance(at, site.origin.XZ());
                    if (distance < site.radius + 12)
                    {
                        if (site.kind == DungeonKind.FloodedStation) station = true;
                        else wreck = true;
                    }
                }
                foreach (var site in layout.SurveySites)
                    if (Vector2.Distance(at, site.position.XZ()) < site.radius + 7) wreck = true;
                foreach (var site in layout.BoneGardens)
                    if (Vector2.Distance(at, site.position.XZ()) < site.radius + 5) shells = true;
                foreach (var site in layout.Shells)
                    if (Vector2.Distance(at, site.position.XZ()) < site.radius + 4) shells = true;
                if (station) weights = tuning.station;
                else if (wreck) weights = tuning.wreck;
                else if (shells) weights = tuning.shells;
                else if (layout.KelpMask(at.x, at.y) > .48) weights = tuning.kelp;
                else if (layout.RockMask(at.x, at.y) > .46) weights = tuning.rock;
            }
            float roll = random.Range(0, Mathf.Max(.001f, weights.biomass + weights.chitin + weights.scrap + weights.electronics));
            if ((roll -= weights.biomass) < 0) return SeabedSalvageResource.Biomass;
            if ((roll -= weights.chitin) < 0) return SeabedSalvageResource.Chitin;
            if ((roll -= weights.scrap) < 0) return SeabedSalvageResource.Scrap;
            return SeabedSalvageResource.Electronics;
        }

    }

    public static class SeabedSalvageVector
    {
        public static Vector2 XZ(this Vector3 value) => new(value.x, value.z);
    }
}
