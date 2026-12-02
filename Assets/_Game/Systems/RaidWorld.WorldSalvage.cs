using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    // Salvage on the generated coast lies in its dungeons. A recovered piece returns to a free berth
    // after a while, never in front of a diver, so the wrecks are worth revisiting.
    public sealed partial class RaidWorld
    {
        readonly Dictionary<LootActor, float> salvageDue = new();
        readonly Dictionary<LootActor, int> salvageBerth = new();
        readonly List<LootActor> coastSalvage = new();
        float nextSalvageCheck;
        GameObject maintenancePrefab, instrumentPrefab;
        readonly RaycastHit[] salvageGround = new RaycastHit[16];

        Raid.World.ReefLayout Coast => CurrentDepthForSalvage == 1 && Nereid.ProceduralReef.Active ? Nereid.ProceduralReef.Active.Layout : null;
        int CurrentDepthForSalvage => pendingDepth;

        // Before the depth reset: every first-location piece moves to its own berth.
        void LayOutCoastSalvage()
        {
            salvageDue.Clear();
            salvageBerth.Clear();
            coastSalvage.Clear();
            var coast = Coast;
            if (coast == null || coast.Loot.Count == 0) return;
            var random = new Raid.World.ReefRandom(Nereid.ProceduralReef.Active.BuiltSeed, 31337 + team.feedingCycle);
            var stock = FindObjectsByType<LootActor>(FindObjectsSortMode.InstanceID);
            int maintenance = 0, instruments = 0, labs = 0;
            foreach (var site in coast.Dungeons)
                if (site.kind == World.DungeonKind.FloodedStation) labs++;
            foreach (var loot in stock)
            {
                if (loot.HomeDepth != 1) continue;
                if (loot.electronics > 0) instruments++;
                else maintenance++;
                coastSalvage.Add(loot);
            }
            // One instrument and two maintenance finds per laboratory, plus surface salvage.
            // Existing and carried stock count towards the target on every depth transition.
            int target = Mathf.Min(coast.Loot.Count, 32, labs * 3 + coast.Dungeons.Count);
            int cases = Mathf.Min(target, labs + target / 6);
            if (!maintenancePrefab) maintenancePrefab = Resources.Load<GameObject>("StationMaintenanceCargo");
            if (!instrumentPrefab) instrumentPrefab = Resources.Load<GameObject>("StationInstrumentCargo");
            AddStationStock(instrumentPrefab, Mathf.Max(0, cases - instruments), coast);
            AddStationStock(maintenancePrefab, Mathf.Max(0, target - cases - maintenance), coast);
            foreach (var loot in coastSalvage)
            {
                if (loot.CargoSecured || StoredInEquipment(loot.CargoId)) continue;
                int berth = FreeBerth(coast, loot, ref random, false);
                loot.HasStationBerth = berth >= 0;
                if (berth < 0) continue;
                salvageBerth[loot] = berth;
                loot.SetReefBerth(BerthPoint(coast, berth, loot));
            }
        }

        void AddStationStock(GameObject prefab, int missing, World.ReefLayout coast)
        {
            if (!prefab) return;
            for (int i = 0; i < missing && coastSalvage.Count < coast.Loot.Count; i++)
            {
                var item = Instantiate(prefab, coast.Loot[i].position, Quaternion.identity);
                ServerManager.Spawn(item);
                coastSalvage.Add(item.GetComponent<LootActor>());
            }
        }

        int FreeBerth(World.ReefLayout coast, LootActor loot, ref World.ReefRandom random, bool hidden)
        {
            bool instrument = loot.electronics > 0;
            int count = coast.Loot.Count, first = random.Next(count);
            int best = -1, bestScore = int.MaxValue;
            var occupancy = new Dictionary<int, int>();
            foreach (int assigned in salvageBerth.Values)
            {
                int site = coast.Loot[assigned].site;
                occupancy.TryGetValue(site, out int used);
                occupancy[site] = used + 1;
            }
            for (int i = 0; i < count; i++)
            {
                int berth = (first + i) % count;
                if (salvageBerth.ContainsValue(berth)) continue;
                var node = coast.Loot[berth];
                bool lab = node.site >= 0 && node.site < coast.Dungeons.Count &&
                    coast.Dungeons[node.site].kind == World.DungeonKind.FloodedStation;
                occupancy.TryGetValue(node.site, out int stocked);
                int score = stocked * 4 + (lab ? 0 : 7) + (instrument == node.electronics ? 0 : 3);
                if (score >= bestScore || hidden && !BerthHidden(node.position)) continue;
                best = berth;
                bestScore = score;
            }
            return best;
        }

        bool BerthHidden(Vector3 at)
        {
            float distance = Nereid.ProceduralReef.Active.Tuning.salvageHiddenDistance;
            foreach (var diver in DiverMotor.ServerDivers)
                if (diver && !diver.IsDead && (diver.transform.position - at).sqrMagnitude < distance * distance) return false;
            return ReefHabitats.CanArrive(at, distance, 60);
        }

        Vector3 BerthPoint(Raid.World.ReefLayout coast, int berth, LootActor loot)
        {
            var at = coast.Loot[berth].position;
            // Settle on whatever is under the berth: a container floor, a room slab or the sand.
            int hits = Physics.RaycastNonAlloc(at + Vector3.up * 1.2f, Vector3.down, salvageGround, 4f,
                Physics.DefaultRaycastLayers & ~(1 << ThreatDirector.RaiderLayer), QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < hits; i++)
            {
                var hit = salvageGround[i];
                if (hit.distance >= nearest || hit.collider.GetComponentInParent<LootActor>() ||
                    hit.collider.GetComponentInParent<FishActor>() || hit.collider.GetComponentInParent<DiverMotor>()) continue;
                nearest = hit.distance;
                at = hit.point;
            }
            return at + Vector3.up * loot.Clearance;
        }

        void TickCoastSalvage()
        {
            if (Time.time < nextSalvageCheck || transitionRemaining > 0 || CurrentDepth != 1) return;
            nextSalvageCheck = Time.time + 1f;
            var coast = Coast;
            if (coast == null) return;
            var tuning = Nereid.ProceduralReef.Active.Tuning;
            foreach (var loot in coastSalvage)
            {
                if (!loot) continue;
                if (!loot.IsSpent || StoredInEquipment(loot.CargoId))
                {
                    salvageDue.Remove(loot);
                    continue;
                }
                // The berth it came from is free again.
                salvageBerth.Remove(loot);
                if (!salvageDue.TryGetValue(loot, out float due)) { salvageDue[loot] = Time.time + tuning.salvageRespawnSeconds; continue; }
                if (Time.time < due) continue;
                var random = new Raid.World.ReefRandom(Nereid.ProceduralReef.Active.BuiltSeed, (int)(Time.time * 10) ^ coastSalvage.IndexOf(loot) * 7919);
                int berth = FreeBerth(coast, loot, ref random, true);
                if (berth < 0) { salvageDue[loot] = Time.time + 10; continue; }
                salvageBerth[loot] = berth;
                salvageDue.Remove(loot);
                loot.Restock(BerthPoint(coast, berth, loot), random.Range(0, 360));
            }
        }

        internal bool StoredInEquipment(long id)
        {
            if (id == 0 || team?.rigs == null) return false;
            foreach (var rig in team.rigs)
                if (rig?.contents != null && rig.contents.Exists(item => item.id == id)) return true;
            return false;
        }
    }
}
