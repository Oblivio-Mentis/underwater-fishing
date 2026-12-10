using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Raid.Tests
{
    public sealed class ManualUpgradeTests
    {
        TeamProgress team;
        ProgressionTuning tuning;

        [SetUp]
        public void SetUp()
        {
            tuning = ScriptableObject.CreateInstance<ProgressionTuning>();
            team = new TeamProgress(tuning);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(tuning);

        void Process(PlayerProgress player, long id, int biomass)
        {
            int slot = TechSlot.FirstPocket + System.Array.FindIndex(player.pocketStacks, item => item.count == 0);
            player.carriedCatch.Add(new PocketCatch { slot=slot,
                fish=new CatchItem(id,biomass,0,1,1,1,species:"Lanternfish") });
            Assert.That(team.TryAcceptCatchBatch(player,slot,false,null,id,player.catchRevision,
                CatchDestination.Process,team.manualCycle.cycleId,"fish-"+id,()=>true,out _,out _,out _),Is.True);
        }

        bool Buy(PlayerProgress player, SkillLine line, int slot = -1, bool save = true) =>
            team.TryPurchase(player,SkillTreeDefinition.Id(line,1),team.teamRevision,player.revision,
                tuning,()=>save,out _,slot);

        [Test]
        public void FourFirstPurchasesSpendOnlyTheOwnersShare()
        {
            for (int i=0;i<4;i++) Process(team.RegisterPlayer("diver"+i),100+i,2);
            Assert.That(team.biomass,Is.EqualTo(8));
            Assert.That(team.totalReserved,Is.EqualTo(8));
            foreach (var player in team.players)
            {
                Assert.That(team.Spendable(player,true).biomass,Is.EqualTo(2));
                int revision=team.teamRevision;
                string snapshot=JsonUtility.ToJson(team);
                Assert.That(Buy(player,SkillLine.Fins,save:false),Is.False);
                Assert.That(JsonUtility.ToJson(team),Is.EqualTo(snapshot));
                Assert.That(Buy(player,SkillLine.Fins),Is.True);
                Assert.That(team.TryPurchase(player,SkillTreeDefinition.Id(SkillLine.Oxygen,1),
                    revision,player.revision,tuning,()=>true,out _),Is.False);
                Assert.That(Buy(player,SkillLine.Oxygen),Is.False);
                Assert.That(player.tutorialSteps,Does.Contain("22"));
                Assert.That(team.biomass,Is.EqualTo(team.totalReserved));
            }
            Assert.That(team.biomass,Is.Zero);
        }

        [Test]
        public void ReconnectedClaimYieldsPriorityToNewProcessorAndUsesNextRealIncome()
        {
            var a=team.RegisterPlayer("a");
            var b=team.RegisterPlayer("b");
            Process(a,11,2);
            Assert.That(team.SyncPresence(a,false,59,()=>true,out _),Is.True);
            Assert.That(team.totalReserved,Is.EqualTo(2));
            team.manualCycle.cycleId++;
            team.SyncPresence(a,false,0,()=>true,out _);
            Assert.That(team.totalReserved,Is.Zero);
            Assert.That(Buy(b,SkillLine.Fins),Is.True);
            team.SyncPresence(a,true,0,()=>true,out _);
            Assert.That(a.starter.pendingClaim,Is.True);
            Process(b,12,1);
            Assert.That(b.starter.reserveAmount,Is.Zero);
            Assert.That(a.starter.reserveAmount,Is.EqualTo(1));
            var c=team.RegisterPlayer("c");
            Process(c,13,2);
            Assert.That(c.starter.reserveAmount,Is.EqualTo(2));
            Assert.That(a.starter.reserveAmount,Is.EqualTo(1));
            Assert.That(team.TryCollectSeabedSalvage("salvage",new MaterialCost(1,0,0,0),()=>true,out _),Is.True);
            Assert.That(a.starter.reserveAmount,Is.EqualTo(2));
            Assert.That(team.biomass,Is.EqualTo(team.totalReserved));
        }

        [TestCase("net",SkillLine.TechNetUnlock)]
        [TestCase("vacuum",SkillLine.TechVacuumUnlock)]
        public void PaidDeviceSurvivesReloadAndOfflineReturn(string kind,SkillLine unlock)
        {
            var buyer=team.RegisterPlayer("buyer");
            team.biomass=12;
            Assert.That(Buy(buyer,unlock,save:false),Is.False);
            Assert.That(team.rigs,Is.Empty);
            Assert.That(Buy(buyer,unlock),Is.True);
            var paid=team.rigs[0];
            Assert.That(paid.mode,Is.EqualTo("pending"));
            Assert.That(team.TakeTechFromRack(buyer,kind,0,()=>false,out _),Is.False);
            Assert.That(paid.mode,Is.EqualTo("pending"));
            Assert.That(team.TakeTechFromRack(buyer,kind,0,()=>true,out _),Is.True);
            if (kind=="net")
                paid.contents.Add(new CatchItem(81,2,0,1,1,1,species:"Lanternfish"));
            string path=Path.Combine(Path.GetTempPath(),System.Guid.NewGuid().ToString("N")+".json");
            try
            {
                TeamSave.Save(path,team);
                team=TeamSave.Load(path,tuning);
                buyer=team.Player("buyer");
                team.SyncPresence(buyer,false,59,()=>true,out _);
                Assert.That(buyer.pocketStacks[0].serial,Is.EqualTo(paid.serial));
                Assert.That(team.SyncPresence(buyer,false,1,()=>false,out _),Is.False);
                Assert.That(buyer.pocketStacks[0].serial,Is.EqualTo(paid.serial));
                team.SyncPresence(buyer,false,1,()=>true,out _);
                var other=team.RegisterPlayer("other");
                Assert.That(team.TakeTechFromRack(other,kind,0,()=>true,out _),Is.True);
                Assert.That(team.TakeTechFromRack(other,kind,1,()=>true,out _),Is.False);
                Assert.That(other.pocketStacks[0].serial,Is.EqualTo(paid.serial));
                Assert.That(buyer.pocketStacks[0].count,Is.Zero);
                Assert.That(team.rigs,Has.Count.EqualTo(1));
                if (kind=="net") Assert.That(team.rigs[0].contents[0].id,Is.EqualTo(81));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void IncludedChargeAndRefillRespectWalletAndTeamLimit()
        {
            var buyer=team.RegisterPlayer("buyer");
            team.biomass=6;
            Assert.That(Buy(buyer,SkillLine.TechDynamiteUnlock,0),Is.True);
            Assert.That(buyer.pocketStacks[0].count,Is.EqualTo(1));
            Assert.That(team.TakeTechFromRack(buyer,"charge",0,()=>true,out _),Is.False);
            Process(team.RegisterPlayer("other"),42,2);
            Assert.That(team.TakeTechFromRack(buyer,"charge",0,()=>true,out _),Is.False);
            Process(buyer,43,3);
            int balance=team.biomass;
            Assert.That(team.TakeTechFromRack(buyer,"charge",0,()=>false,out _),Is.False);
            Assert.That(team.biomass,Is.EqualTo(balance));
            Assert.That(team.TakeTechFromRack(buyer,"charge",0,()=>true,out _),Is.True);
            Assert.That(team.biomass,Is.EqualTo(balance-1));
            Assert.That(buyer.pocketStacks[0].count,Is.EqualTo(2));
            Assert.That(team.TakeTechFromRack(buyer,"charge",1,()=>true,out _),Is.False);
        }
    }
}
