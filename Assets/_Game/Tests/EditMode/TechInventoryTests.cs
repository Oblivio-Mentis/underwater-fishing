using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Raid.Tests
{
    public sealed class TechInventoryTests
    {
        static TeamProgress Team(params string[] equipment)
        {
            var state=new TeamProgress();
            foreach(string id in equipment)state.teamSkills.Add(SkillTreeDefinition.Id(TechCatalog.Find(id).Upgrade("unlock").Perk.Line,1));
            return state;
        }

        [Test] public void DroppedUnitMovesBetweenOwnersAtTheTeamLimitAndRollsBackFailedWrites()
        {
            string path=Path.Combine(Path.GetTempPath(),"nereid-loose-invention-"+Guid.NewGuid().ToString("N")+".json");
            try
            {
                var team=Team("trap");
                var owner=team.RegisterPlayer("sender");
                var receiver=team.RegisterPlayer("receiver");
                int limit=TechRig.TotalLimit(team,TechCatalog.Find("trap"));
                for(int i=0;i<limit;i++)
                    Assert.That(team.TakeTechFromRack(owner,"trap",i/team.TechStackLimit("trap"),()=>true,out _));
                int originalCount=owner.pocketStacks[0].count;
                int revision=owner.revision;
                var at=new Vector3(1,2,3);
                Assert.That(team.DropPocketInvention(owner,0,"trap",at,32,()=>false,out _),Is.False);
                Assert.That(owner.pocketStacks[0].count,Is.EqualTo(originalCount));
                Assert.That(owner.revision,Is.EqualTo(revision));
                Assert.That(team.lastRigSerial,Is.Zero);
                Assert.That(team.rigs,Is.Empty);
                bool Save(){TeamSave.Save(path,team);return true;}
                Assert.That(team.DropPocketInvention(owner,0,"trap",at,32,Save,out _));
                team=TeamSave.Load(path);
                owner=team.Player("sender");receiver=team.Player("receiver");
                var loose=team.rigs.Single();
                Assert.That(loose.mode,Is.EqualTo("dropped"));
                Assert.That(loose.position,Is.EqualTo(at));Assert.That(loose.yaw,Is.EqualTo(32f));
                Assert.That(owner.pocketStacks.Sum(s=>s.count)+team.rigs.Count,Is.EqualTo(limit));
                Assert.Throws<IOException>(()=>team.StoreTechInSlot(receiver,loose.serial,1,19,
                    ()=>throw new IOException("test write"),out _));
                Assert.That(team.rigs.Single(),Is.SameAs(loose));Assert.That(receiver.pocketStacks[1].count,Is.Zero);
                Assert.That(team.StoreTechInSlot(receiver,loose.serial,1,19,Save,out _));
                Assert.That(team.StoreTechInSlot(owner,loose.serial,0,18,Save,out _),Is.False);
                var loaded=TeamSave.Load(path);
                Assert.That(loaded.rigs,Is.Empty);
                Assert.That(loaded.Player("receiver").pocketStacks[1].kind,Is.EqualTo("trap"));
                Assert.That(loaded.Player("receiver").pocketStacks[1].count,Is.EqualTo(1));
                Assert.That(loaded.Player("sender").pocketStacks.Sum(s=>s.count),Is.EqualTo(limit-1));
            }
            finally{File.Delete(path);File.Delete(path+".bak");}
        }

        [Test] public void ChargeStockTurnsOverWhenOneChargeIsSpent()
        {
            var team=Team("charge");
            var owner=team.RegisterPlayer("thrower");
            team.biomass=1000;
            Assert.That(TechRig.HasTeamLimit("charge"),Is.False);
            for(int i=0;i<2;i++)
            {
                Assert.That(team.TakeTechFromRack(owner,"charge",0,()=>true,out _));
                Assert.That(team.DeployTechFromSlot(owner,0,Vector3.forward,i,
                    rig=>{rig.Detach();rig.mode="fuse";},()=>true,out _));
            }
            Assert.That(team.rigs.Count,Is.EqualTo(2));
            Assert.That(team.TakeTechFromRack(owner,"charge",0,()=>true,out _),Is.True);
            Assert.That(team.TakeTechFromRack(owner,"charge",0,()=>true,out _),Is.False);
            Assert.That(team.TakeTechFromRack(owner,"charge",1,()=>true,out _),Is.True);
            Assert.That(owner.pocketStacks[0].count,Is.EqualTo(1));
            Assert.That(owner.pocketStacks[1].count,Is.EqualTo(1));
        }

        [Test] public void ReleasingALoadedOrSharedRigKeepsItsSpecimensAndSerial()
        {
            var team=Team("cage");
            var rig=team.AddRig("cage",Vector3.zero,12);
            rig.helperId=17;
            var catchItem=new CatchItem(43,1,0,2,1,1,species:"Bristlefish");
            rig.contents.Add(catchItem);
            Assert.That(team.DropCarriedInvention(rig,12,Vector3.right,30,()=>true,out _));
            Assert.That(rig.operatorId,Is.EqualTo(17));Assert.That(rig.mode,Is.EqualTo("carried"));
            Assert.That(team.DropCarriedInvention(rig,17,Vector3.up,30,()=>false,out _),Is.False);
            Assert.That(rig.position,Is.EqualTo(Vector3.zero));Assert.That(rig.operatorId,Is.EqualTo(17));
            Assert.That(team.DropCarriedInvention(rig,17,Vector3.up,30,()=>true,out _));
            Assert.That(rig.mode,Is.EqualTo("captured"));Assert.That(rig.operatorId,Is.EqualTo(-1));
            Assert.That(rig.contents.Single(),Is.SameAs(catchItem));
            Assert.That(team.rigs.Single().serial,Is.EqualTo(1));
        }

        [Test] public void EachUnlockedInventionIsFreeAndOnlyTheChosenOwnersSlotChanges()
        {
            var ids=TechCatalog.Items.Select(r=>r.id).ToArray();
            foreach(string id in ids)
            {
                var team=Team(id);
                var owner=team.RegisterPlayer("one");
                var observer=team.RegisterPlayer("two");
                int limit=Math.Min(TechCatalog.Find(id).stackBase, TechCatalog.Find(id).limit);
                Assert.That(limit,Is.Positive,id);
                Assert.That(TechCatalog.Find(id).Upgrade("stack"),Is.Null,id);
                for(int i=0;i<limit;i++)Assert.That(team.TakeTechFromRack(owner,id,2,()=>true,out _),Is.True,id);
                Assert.That(team.TakeTechFromRack(owner,id,2,()=>true,out _),Is.False,id);
                bool extra = TechCatalog.Find(id).limit > limit;
                Assert.That(team.TakeTechFromRack(owner,id,1,()=>true,out _),Is.EqualTo(extra),id);
                Assert.That(owner.pocketStacks[2].count,Is.EqualTo(limit));
                Assert.That(owner.pocketStacks[1].count,Is.EqualTo(extra ? 1 : 0));
                Assert.That(observer.pocketStacks.All(slot=>slot.count==0));
                Assert.That(team.PublicView().players,Is.Empty);
                Assert.That(team.rigs,Is.Empty);Assert.That(team.Treasury,Is.EqualTo(default(MaterialCost)));
                Assert.That(team.teamRevision,Is.Zero);
                Assert.That(team.TakeTechFromRack(new PlayerProgress{key=owner.key},id,0,()=>true,out _),Is.False);
                team.Validate();
            }
        }

        [Test] public void TrapResearchIncreasesTeamLimitWithoutIncreasingPocketStack()
        {
            var team=Team("trap","charge");
            var profile=team.RegisterPlayer("owner");
            int baseStack=team.TechStackLimit("trap");
            Assert.That(team.TakeTechFromRack(profile,"trap",0,()=>true,out _),Is.True);
            Assert.That(team.TakeTechFromRack(profile,"trap",1,()=>true,out _),Is.False);
            team.Treasury=new MaterialCost(4000,4000,4000,4000);
            Assert.That(team.TryBuyTech("trap","limit"),Is.True);
            Assert.That(team.TechStackLimit("trap"),Is.EqualTo(baseStack));
            Assert.That(TechRig.TotalLimit(team,TechCatalog.Find("trap")),Is.EqualTo(2));
            Assert.That(team.TakeTechFromRack(profile,"trap",1,()=>true,out _),Is.True);
            Assert.That(team.TakeTechFromRack(profile,"trap",2,()=>true,out _),Is.False);
        }

        [Test] public void FailedAndRepeatedDeployOrReturnCannotDuplicateTheSlotOrFieldUnit()
        {
            var team=Team("charge");
            var owner=team.RegisterPlayer("one");
            team.biomass=SkillTreeDefinition.ChargePrice;
            Assert.That(team.TakeTechFromRack(owner,"charge",0,()=>false,out _),Is.False);
            Assert.That(owner.revision,Is.Zero);
            Assert.That(team.TakeTechFromRack(owner,"charge",0,()=>true,out _),Is.True);
            Assert.That(team.DeployTechFromSlot(owner,0,Vector3.one,8,()=>false,out _),Is.False);
            Assert.That(owner.pocketStacks[0].count,Is.EqualTo(1));
            Assert.That(team.rigs,Is.Empty);Assert.That(team.lastRigSerial,Is.Zero);
            Assert.That(team.DeployTechFromSlot(owner,0,Vector3.one,8,()=>true,out _),Is.True);
            Assert.That(owner.pocketStacks[0].count,Is.Zero);
            Assert.That(team.DeployTechFromSlot(owner,0,Vector3.one,8,()=>true,out _),Is.False);
            var rig=team.rigs.Single();
            Assert.That(team.StoreTechInSlot(owner,rig.serial,3,7,()=>true,out _),Is.False);
            rig.contents.Add(new CatchItem(51,1,1,1,1,1));
            Assert.That(team.StoreTechInSlot(owner,rig.serial,3,8,()=>true,out _),Is.False);
            rig.contents.Clear();rig.health=.5f;
            Assert.That(team.StoreTechInSlot(owner,rig.serial,3,8,()=>true,out _),Is.False);
            rig.health=1;
            Assert.Throws<IOException>(()=>team.StoreTechInSlot(owner,rig.serial,3,8,()=>throw new IOException("full"),out _));
            Assert.That(team.rigs.Single(),Is.SameAs(rig));Assert.That(owner.pocketStacks[3].count,Is.Zero);
            Assert.That(team.StoreTechInSlot(owner,rig.serial,3,8,()=>true,out _),Is.True);
            Assert.That(team.StoreTechInSlot(owner,rig.serial,3,8,()=>true,out _),Is.False);
            Assert.That(owner.pocketStacks[3].count,Is.EqualTo(1));
            Assert.That(team.rigs,Is.Empty);Assert.That(owner.revision,Is.EqualTo(3));
            Assert.That(team.teamRevision,Is.EqualTo(1));Assert.That(team.biomass,Is.Zero);
        }

        [Test] public void RackPreflightValidatesTheLiveOwnerSlotAndCapacityWithoutIssuingOrWriting()
        {
            var team=Team("charge");
            var owner=team.RegisterPlayer("one");
            Assert.That(team.CanTakeTechFromRack(null,"charge",0,out _),Is.False);
            Assert.That(team.CanTakeTechFromRack(new PlayerProgress{key="one"},"charge",0,out _),Is.False);
            Assert.That(team.CanTakeTechFromRack(owner,"charge",-1,out _),Is.False);
            Assert.That(team.CanTakeTechFromRack(owner,"charge",TechSlot.PocketCount,out _),Is.False);
            Assert.That(team.CanTakeTechFromRack(owner,"charge",TechSlot.PocketCount-1,out _),Is.True);
            Assert.That(team.CanTakeTechFromRack(owner,"cage",0,out _),Is.False);
            Assert.That(team.CanTakeTechFromRack(owner,"charge",0,out _),Is.True);
            Assert.That(owner.revision,Is.Zero);Assert.That(owner.pocketStacks.All(s=>s.count==0));
            owner.pocketStacks[0]=new TechSlot{kind="charge",count=team.TechStackLimit("charge")};
            Assert.That(team.CanTakeTechFromRack(owner,"charge",0,out _),Is.False);
            Assert.That(owner.revision,Is.Zero);Assert.That(team.teamRevision,Is.Zero);
            Assert.That(team.rigs,Is.Empty);Assert.That(team.Treasury,Is.EqualTo(default(MaterialCost)));
        }

        [Test] public void SchemaTenKeepsItemsOnTheirNumberKeysAndFreesTheSecondSlot()
        {
            string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
            try
            {
                var team=Team("charge");
                var diver=team.RegisterPlayer("diver");
                team.schemaVersion=10;
                diver.pocketStacks=new TechSlot[8];
                diver.pocketStacks[0]=new TechSlot{kind="charge",count=1};
                diver.pocketStacks[7]=new TechSlot{kind="charge",count=1};
                WriteEnvelope(path,JsonUtility.ToJson(team));
                var migrated=TeamSave.Load(path);
                var slots=migrated.Player("diver").pocketStacks;
                Assert.That(slots.Length,Is.EqualTo(9));
                Assert.That(slots[0].count,Is.Zero);
                Assert.That(slots[1].count,Is.EqualTo(1));
                Assert.That(slots[8].count,Is.EqualTo(1));
                var owner=migrated.Player("diver");
                Assert.That(migrated.DropPocketInvention(owner,8,"charge",Vector3.zero,0,()=>true,out _));
                Assert.That(migrated.StoreTechInSlot(owner,migrated.rigs.Single().serial,0,1,()=>true,out _));
                Assert.That(slots[0].kind,Is.EqualTo("charge"));
                Assert.That(slots[8].count,Is.Zero);
                TeamSave.Save(path,migrated);
                var restored=TeamSave.Load(path).Player("diver").pocketStacks;
                Assert.That(restored.Select(slot=>(slot.kind ?? "",slot.count)),
                    Is.EqualTo(slots.Select(slot=>(slot.kind ?? "",slot.count))));
            }
            finally{File.Delete(path);File.Delete(path+".bak");}
        }

        [Test] public void SchemaFiveMigratesUntouchedProgressAndWallet()
        {
            string path=Path.Combine(Path.GetTempPath(),"nereid-slots-"+Guid.NewGuid().ToString("N")+".json");
            try
            {
                var old=Team();
                old.schemaVersion=5;
                old.RegisterPlayer("legacy").revision=8;
                old.Treasury=new MaterialCost(17,9,3);
                string payload=Regex.Replace(JsonUtility.ToJson(old),@",?""pocketStacks"":\[[^\]]*\]","");
                string envelope=WriteEnvelope(path,payload);
                var migrated=TeamSave.Load(path);
                Assert.That(migrated.schemaVersion,Is.EqualTo(TeamProgress.CurrentSchema));
                var crew=migrated.Player("legacy");
                Assert.That(crew.revision,Is.EqualTo(8));
                Assert.That(crew.pocketStacks.Length,Is.EqualTo(TechSlot.PocketCount));
                Assert.That(crew.OccupiedPocketExtent,Is.Zero);
                Assert.That(migrated.Treasury,Is.EqualTo(old.Treasury));
                Assert.That(migrated.rigs,Is.Empty);
                Assert.That(File.ReadAllText(path),Is.EqualTo(envelope));
                TeamSave.Save(path,migrated);
                Assert.That(File.ReadAllText(path+".bak"),Is.EqualTo(envelope));
            }
            finally{File.Delete(path);File.Delete(path+".bak");}
        }

        [Test] public void OldPurchasedEquipmentNeedsAnExplicitMigrationAndSaveIsIntact()
        {
            string path=Path.Combine(Path.GetTempPath(),"nereid-v6-pockets-"+Guid.NewGuid().ToString("N")+".json");
            try
            {
                var old=Team();
                old.schemaVersion=6;
                old.techPurchases.Add(new TechPurchase { item="charge", upgrade="unlock", rank=1 });
                var first=old.RegisterPlayer("diver");
                first.pocketStacks=new TechSlot[]{default, default, default, new(){kind="charge",count=2}};
                string envelope=WriteEnvelope(path,LegacyV6Payload(old));
                Assert.Throws<InvalidDataException>(()=>TeamSave.Load(path));
                Assert.That(File.ReadAllText(path),Is.EqualTo(envelope));
            }
            finally{File.Delete(path);File.Delete(path+".bak");}
        }

        [TestCase(3)]
        [TestCase(5)]
        public void MalformedV6InventoryIsRejectedAndTheSourceIsPreserved(int length)
        {
            string path=Path.Combine(Path.GetTempPath(),"nereid-bad-pockets-"+Guid.NewGuid().ToString("N")+".json");
            try
            {
                var old=Team("charge");
                old.schemaVersion=6;
                old.RegisterPlayer("diver").pocketStacks=new TechSlot[length];
                string envelope=WriteEnvelope(path,LegacyV6Payload(old));
                Assert.Throws<InvalidDataException>(()=>TeamSave.Load(path));
                Assert.That(File.ReadAllText(path),Is.EqualTo(envelope));
            }
            finally{File.Delete(path);}
        }

        static string LegacyV6Payload(TeamProgress old) =>
            JsonUtility.ToJson(old).Replace("\"pocketStacks\":","\"techSlots\":");

        static string WriteEnvelope(string path,string payload)
        {
            using var sha=SHA256.Create();
            string envelope=JsonUtility.ToJson(new Envelope{format="RAID.TeamProgress",payload=payload,
                sha256=Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(payload)))});
            File.WriteAllText(path,envelope);
            return envelope;
        }

        [Test] public void APartiallyDrainedCompressorCannotRefillByPassingThroughAStack()
        {
            var team=Team("oxygen");
            team.teamSkills.Add(SkillTreeDefinition.Id(SkillLine.TechOxygenCapacity,1));
            var owner=team.RegisterPlayer("diver");
            var station=team.AddRig("oxygen",Vector3.zero,3);
            int capacity=team.TechUnitCapacity("oxygen");
            station.air=capacity-.25f;
            var view=team.PublicView();
            Assert.That(view.CanPackInvention(view.rigs.Single(),3,out string hint),Is.False);
            Assert.That(team.StoreTechInSlot(owner,station.serial,0,3,()=>true,out string reason),Is.False);
            Assert.That(hint,Is.EqualTo(reason));
            StringAssert.Contains("заправьте",reason);
            Assert.That(station.air,Is.EqualTo(capacity-.25f));
            Assert.That(team.rigs.Single(),Is.SameAs(station));
            Assert.That(owner.pocketStacks[0].count,Is.Zero);Assert.That(owner.revision,Is.Zero);
            station.air=capacity;
            view=team.PublicView();
            Assert.That(view.CanPackInvention(view.rigs.Single(),2,out _),Is.False);
            Assert.That(view.CanPackInvention(view.rigs.Single(),3,out _),Is.True);
            Assert.That(team.StoreTechInSlot(owner,station.serial,0,3,()=>true,out _),Is.True);
            Assert.That(owner.pocketStacks[0].count,Is.EqualTo(1));Assert.That(team.rigs,Is.Empty);
        }

        [Serializable] sealed class Envelope{public string format,payload,sha256;}
    }
}
