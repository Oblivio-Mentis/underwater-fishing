using System.IO;
using NUnit.Framework;
using Raid.World;
using UnityEngine;

namespace Raid.Tests
{
    // The generated coast must be identical on every peer and stable across sessions of one campaign.
    public sealed class ReefLayoutTests
    {
        static ReefLayout Make(int seed) => ReefLayout.Generate(seed, new ReefLayoutSettings());

        [TestCase(-1480706813)]
        [TestCase(7919)]
        public void DockApproachRemainsLevelAcrossTheSeabedGrid(int seed)
        {
            var reef = Make(seed);
            foreach (var station in reef.Dungeons)
            {
                if (station.kind != DungeonKind.FloodedStation) continue;
                var front = station.rooms[0].size.y*.5f;
                // Include the terrain vertices beside the axis that support a capsule
                // on an obliquely rotated dock, especially over a deep side vault.
                for (int z = -1; z <= 12; z++)
                for (int x = -2; x <= 2; x += 2)
                {
                    var p = station.World(x,0,front+z);
                    Assert.That(reef.Height(p.x,p.z),Is.EqualTo(station.origin.y-.16f).Within(.12f));
                }
            }
        }

        [Test]
        public void AmbientDriftSheltersFloodedRoomsAndResumesAboveTheirRoofs()
        {
            var reef = Make(424242);
            foreach (var station in reef.Dungeons)
            {
                if (station.kind != DungeonKind.FloodedStation) continue;
                foreach (var room in station.rooms)
                {
                    var inside = station.World(room.centre.x, room.height * .5f, room.centre.y);
                    Assert.That(reef.AmbientCurrent(inside, .16f), Is.EqualTo(Vector3.zero));
                }
                var open = station.World(0, 40, 0);
                var drift = reef.AmbientCurrent(open, .16f);
                Assert.That(drift.y, Is.Zero);
                Assert.That(drift.magnitude, Is.InRange(.12f,.18f));
                Assert.That(reef.AmbientCurrent(open,0), Is.EqualTo(Vector3.zero));
            }
        }

        [Test]
        public void SameSeedGivesTheSameCoast()
        {
            Assert.That(Make(424242).Fingerprint(), Is.EqualTo(Make(424242).Fingerprint()));
            Assert.That(Make(-1480706813).Fingerprint(), Is.EqualTo(Make(-1480706813).Fingerprint()));
        }

        [Test]
        public void DifferentSeedsGiveDifferentCoasts()
        {
            Assert.That(Make(1).Fingerprint(), Is.Not.EqualTo(Make(2).Fingerprint()));
        }

        [Test]
        public void VesselKeepsSwimClearanceAndOnlyTheCargoBerthIsLevel()
        {
            for (int seed = 1; seed <= 12; seed++)
            {
                var coast = Make(seed * 7919);
                var s = coast.Settings;
                float lowest = float.PositiveInfinity, highest = float.NegativeInfinity;
                // The runners span the centreline. A diver can swim beneath them along the hull.
                for (float x = -12; x <= 12; x += 2)
                for (float z = -60; z <= 16; z += 2)
                {
                    float h = coast.Height(x, z);
                    lowest = Mathf.Min(lowest, h);
                    highest = Mathf.Max(highest, h);
                }
                Assert.That(-11.3f - highest, Is.GreaterThan(9f), "too little water under the hull for seed " + seed);
                Assert.That(highest - lowest, Is.GreaterThan(2f), "flat shelf under the hull for seed " + seed);
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * Mathf.PI / 6;
                    var edge = s.cargoBerth + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (s.cargoBerthRadius - .1f);
                    Assert.That(coast.Height(edge.x, edge.y), Is.EqualTo(s.plateauHeight).Within(.02f));
                }
            }
        }

        [Test]
        public void LandmarksKeepClearOfTheHullAndInsideTheMap()
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                var coast = Make(seed * 104729);
                var s = coast.Settings;
                Assert.That(coast.Dungeons.Count, Is.InRange(1, s.dungeons.y), "dungeons for seed " + seed);
                Assert.That(coast.KelpForests.Count, Is.GreaterThan(3));
                Assert.That(coast.Loot.Count, Is.GreaterThanOrEqualTo(6), "salvage berths for seed " + seed);
                Assert.That(coast.Zones.Count, Is.InRange(4, 24));
                Assert.That(coast.Zones.Exists(z => z.entry));
                foreach (var d in coast.Dungeons)
                {
                    var p = new Vector2(d.origin.x, d.origin.z);
                    Assert.That(ReefLayout.HullDistance(p), Is.GreaterThan(s.hullClearance));
                    Assert.That(p.magnitude + d.radius, Is.LessThan(s.radius));
                }
                foreach (var list in new[] { coast.Caves, coast.Arches })
                foreach (var f in list)
                    Assert.That(ReefLayout.HullDistance(new Vector2(f.position.x, f.position.z)), Is.GreaterThan(s.hullClearance));
                foreach (var node in coast.Loot)
                    Assert.That(new Vector2(node.position.x, node.position.z).magnitude, Is.LessThan(s.radius));
            }
        }

        [Test]
        public void TributariesJoinTheFaultAndLeadToUsableSites()
        {
            for (int seed = 1; seed <= 12; seed++)
            {
                var layout = Make(seed * 7919);
                foreach (var arm in layout.Rifts)
                {
                    if (!arm.tributary) continue;
                    Assert.IsTrue(layout.Rifts.Exists(r => !r.tributary &&
                        System.Array.IndexOf(r.points, arm.points[0]) >= 0), "Detached tributary");
                }
                Assert.That(layout.Chains.Count, Is.InRange(layout.Settings.chains.x, layout.Settings.chains.y));
                var station = layout.Dungeons.Find(d => d.inRift);
                Assert.IsNotNull(station, "Missing fissure station for seed " + seed);
                var door = new Vector2(0, station.rooms[0].size.y * .5f);
                Assert.IsTrue(station.gaps.Exists(g => g.at == door && g.bottom == 0 && g.width >= 2.4f));
                var threshold = station.World(0, 0, door.y + 1);
                Assert.LessOrEqual(layout.Height(threshold.x, threshold.z), station.origin.y + .2f);
                Assert.IsTrue(layout.Caves.Exists(c => c.opensIntoRift), "No lateral grotto for seed " + seed);
                Assert.IsTrue(layout.Dungeons.Exists(d => !d.inRift));
            }
        }

        [Test]
        public void FloodedStationsHaveAReachableGalleryAndSeparateServiceRooms()
        {
            for (int seed = 0; seed < 16; seed++)
            {
                var layout = Make(seed * 6151 + 3);
                foreach (var station in layout.Dungeons)
                {
                    if (station.kind != DungeonKind.FloodedStation) continue;
                    var hall = station.rooms[0];
                    Assert.IsTrue(hall.hasGallery);
                    Assert.Greater(hall.height - hall.galleryDeck, 3f);
                    Assert.IsTrue(station.rooms.Exists(r => r.size.sqrMagnitude < hall.size.sqrMagnitude * .67f && r.height < hall.galleryDeck + 1));
                    var upper = station.World(hall.upperLocker.x, hall.galleryDeck + 1.04f, hall.upperLocker.y);
                    Assert.IsTrue(layout.Loot.Exists(n => n.position == upper && n.electronics));
                    foreach (var room in station.rooms)
                    {
                        var tray = station.World(room.salvageTray.x, 1.18f, room.salvageTray.y);
                        Assert.IsTrue(layout.Loot.Exists(n => n.position == tray));
                    }
                }
            }
        }

        [TestCase(7919)]
        [TestCase(-303110086)]
        [TestCase(int.MaxValue)]
        public void LaboratoryRoomsHaveAConnectedLoopAndClearSlabs(int seed)
        {
            var coast = Make(seed);
            foreach (var station in coast.Dungeons)
            {
                if (station.kind != DungeonKind.FloodedStation) continue;
                var rooms = station.rooms;
                Assert.That(rooms.Count, Is.InRange(3, 5));
                Assert.Greater(rooms[0].size.x, 23f);
                Assert.Greater(rooms[0].size.y, 17f);
                Assert.Greater(rooms[0].galleryDeck, 5.5f);
                int sharedDoors = 0;
                var linked = new bool[rooms.Count, rooms.Count];
                foreach (var door in station.gaps)
                {
                    if (door.bottom != 0) continue;
                    int first = -1;
                    for (int i = 0; i < rooms.Count; i++)
                    {
                        var room = rooms[i];
                        int normal = door.axis, along = 1 - normal;
                        var offset = door.at - room.centre;
                        if (Mathf.Abs(Mathf.Abs(offset[normal]) - room.size[normal] * .5f) > .05f ||
                            Mathf.Abs(offset[along]) + door.width * .5f > room.size[along] * .5f + .05f) continue;
                        if (first < 0) first = i;
                        else
                        {
                            Assert.GreaterOrEqual(door.width, 3f);
                            linked[first, i] = linked[i, first] = true;
                            sharedDoors++;
                        }
                    }
                }
                Assert.That(sharedDoors, Is.GreaterThanOrEqualTo(rooms.Count), "Missing return route");
                Assert.IsTrue(linked[0, 1] && linked[0, 2] && linked[1, 2], "No hatch between the two wings");
                for (int i = 0; i < rooms.Count; i++)
                {
                    var room = rooms[i];
                    if (i > 0) Assert.IsTrue(linked[0, i], "Disconnected compartment " + i);
                    for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                    {
                        var local = room.centre + Vector2.Scale(room.size * .47f, new Vector2(x, z));
                        Assert.Less(local.magnitude, station.radius);
                        var p = station.World(local.x, 0, local.y);
                        Assert.LessOrEqual(coast.Height(p.x, p.z), p.y + .05f, "Sediment above the slab");
                    }
                }
            }
        }

        [Test]
        public void WeatheringCutsBanksAndDepositsAtTheirFeet()
        {
            var coast=Make(424242);
            float eroded=0, deposited=0;
            for (int z=-190;z<=190;z+=4)
            for (int x=-190;x<=190;x+=4)
            {
                float shift=coast.SedimentShift(x,z);
                eroded=Mathf.Min(eroded,shift);
                deposited=Mathf.Max(deposited,shift);
            }
            Assert.Less(eroded,-1f);
            Assert.Greater(deposited,1f);
            var intact=ReefLayout.Generate(424242,new ReefLayoutSettings { weathering=0 });
            Assert.AreEqual(0,intact.SedimentShift(89,-134));
        }

        [Test]
        public void ExpeditionHasDifferentGeographiesAndTwoUsableStationPorts()
        {
            var forms=new System.Collections.Generic.HashSet<ShelfForm>();
            var stations=new System.Collections.Generic.HashSet<StationType>();
            int slides=0;
            for (int seed=1;seed<=12;seed++)
            {
                var coast=Make(seed*7919);
                forms.Add(coast.Form);
                foreach(var site in coast.Dungeons)
                {
                    if (site.lostFreight!=null)
                    {
                        slides++;
                        Assert.IsTrue(site.lostFreight.open);
                        Assert.IsTrue(coast.Loot.Exists(n=>Vector3.Distance(n.position,site.lostFreight.centre)<1));
                    }
                    if (site.kind!=DungeonKind.FloodedStation) continue;
                    stations.Add(site.stationType);
                    Assert.AreNotSame(site.escapeRoom,site.rooms[0]);
                    Assert.IsTrue(site.gaps.Exists(g=>g.at==site.EscapeDoor && g.axis==1 && g.top-g.bottom>=2.9f));
                    for(float z=site.EscapeDoor.y;z>=site.EscapeOutlet;z-=1)
                    {
                        var p=site.World(site.EscapeDoor.x,site.EscapeSill,z);
                        Assert.Less(coast.Height(p.x,p.z),p.y+.7f,"rear outlet bed");
                    }
                }
            }
            Assert.AreEqual(3,forms.Count);
            Assert.AreEqual(3,stations.Count);
            Assert.Greater(slides,0);
        }

        [TestCase(int.MinValue)]
        [TestCase(int.MaxValue)]
        [TestCase(424242)]
        public void OpenWaterBeyondTheHeadlandsReturnsEvenAFastSwimmer(int seed)
        {
            var coast=Make(seed);
            Assert.AreEqual(Vector2.zero,coast.BoundaryCurrent(Vector2.zero,out _));
            int straits=0, headlands=0;
            for(int i=0;i<32;i++)
            {
                var heading=Quaternion.Euler(0,i*360f/32,0)*Vector3.forward;
                var horizontal=new Vector2(heading.x,heading.z);
                float relief=coast.OuterCoastRelief(horizontal*(coast.Settings.radius+coast.Settings.wallStart+coast.Settings.wallRise*.68f));
                if(relief>8) headlands++;
                if(relief<-5) straits++;
                float last=0;
                for(int r=-42;r<=52;r+=2)
                {
                    coast.BoundaryCurrent(horizontal*(coast.Settings.radius+r),out float strength);
                    Assert.GreaterOrEqual(strength,last);
                    last=strength;
                }
                Assert.AreEqual(1,last);
                var edge=heading*(coast.Settings.radius+52);
                var swim=coast.ApplyBoundaryCurrent(edge,heading*25+Vector3.up*2);
                Assert.AreEqual(2,swim.y);
                Assert.Less(Vector3.Dot(swim,heading),-2);
                Assert.Less(Vector3.Dot(coast.ApplyBoundaryCurrent(edge,Vector3.zero),heading),-2);
            }
            Assert.Greater(straits,2);
            Assert.Greater(headlands,2);
        }

        [TestCase(int.MinValue)]
        [TestCase(int.MaxValue)]
        [TestCase(7919)]
        public void GalleriesHaveTwoMouthsAndAReachableLaboratoryThreshold(int seed)
        {
            var coast=Make(seed);
            Assert.AreEqual(coast.Caves.Count,coast.CaveRoutes.Count);
            var gallery=coast.CaveRoutes.Find(c=>c.leadsToStation);
            var station=coast.Dungeons.Find(d=>d.inRift && d.kind==DungeonKind.FloodedStation);
            Assert.IsNotNull(gallery);
            var door=station.World(0,0,station.rooms[0].size.y*.5f);
            Assert.That(Vector3.Distance(door,gallery.floor[gallery.floor.Length-1]),Is.InRange(4f,6f));
            Assert.IsTrue(coast.CaveRoutes.Exists(c=>c.splitLevel));
            foreach(var cave in coast.CaveRoutes)
            {
                Assert.Greater(Vector3.Distance(cave.floor[0],cave.floor[cave.floor.Length-1]),12);
                for(int i=0;i<cave.floor.Length;i++)
                {
                    Assert.Greater(cave.widths[i],2);
                    Assert.Greater(cave.heights[i],3);
                    Assert.IsTrue(coast.InPassage(new Vector2(cave.floor[i].x,cave.floor[i].z),0));
                }
            }
        }

        [Test]
        public void CampaignKeepsItsSeedThroughASave()
        {
            string path = Path.Combine(Path.GetTempPath(), "raid-world-seed-" + System.Guid.NewGuid().ToString("N") + ".json");
            var tuning = ScriptableObject.CreateInstance<ProgressionTuning>();
            try
            {
                var team = new TeamProgress(tuning) { worldSeed = -1480706813 };
                TeamSave.Save(path, team);
                Assert.That(TeamSave.Load(path, tuning).worldSeed, Is.EqualTo(-1480706813));
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
                Object.DestroyImmediate(tuning);
            }
        }
    }
}
