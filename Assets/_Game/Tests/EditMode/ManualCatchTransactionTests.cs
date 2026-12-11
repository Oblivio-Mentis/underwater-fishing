using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Raid.Tests
{
    public sealed class ManualCatchTransactionTests
    {
        TeamProgress team;
        PlayerProgress actor;
        ProgressionTuning tuning;
        const int Pocket = TechSlot.FirstPocket;

        [SetUp]
        public void SetUp()
        {
            tuning = ScriptableObject.CreateInstance<ProgressionTuning>();
            team = new TeamProgress(tuning);
            team.manualCycle.started = true;
            actor = team.RegisterPlayer("lan:operator");
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(tuning);

        static CatchItem Fish(long id, int biomass = 2, int food = 1) =>
            new(id, biomass, 1, food, 1, 1, species:"Lanternfish") { caughtBy = new[] { "another-fisher" } };

        bool Submit(long id, long revision, CatchDestination destination, string request, Func<bool> persist,
            int slot = Pocket, long cycle = 1, TechRig net = null) =>
            team.TryAcceptCatchBatch(actor, slot, false, net, id, revision, destination, cycle, request,
                persist, out _, out _, out _);

        [Test]
        public void SelectedHeadSurvivesFailedSaveAndIsSpentOnceAcrossReload()
        {
            actor.carriedCatch.Add(new PocketCatch { slot = Pocket, fish = Fish(11) });
            actor.carriedCatch.Add(new PocketCatch { slot = Pocket + 1, fish = Fish(22, 7) });
            actor.carriedCatch.Add(new PocketCatch { slot = Pocket + 1, fish = Fish(23) });
            team.looseCatches.Add(new LooseCatch { fish = Fish(44, 9), depth = 1, position = Vector3.left, handDropped = true });
            string before = JsonUtility.ToJson(team);
            Assert.That(Submit(22,0,CatchDestination.Process,"receipt",()=>false,Pocket+1), Is.False);
            Assert.That(JsonUtility.ToJson(team), Is.EqualTo(before));
            Assert.That(Submit(23,0,CatchDestination.Process,"wrong-head",()=>true,Pocket+1), Is.False);
            string path = Path.Combine(Path.GetTempPath(), $"raid-hand-{Guid.NewGuid():N}.json");
            try
            {
                Assert.That(Submit(22,0,CatchDestination.Process,"receipt",() =>
                { TeamSave.Save(path,team); return true; },Pocket+1), Is.True);
                team = TeamSave.Load(path,tuning);
                actor = team.Player(actor.key);
                Assert.That(team.HeldCatch(actor,Pocket,false).fish.id, Is.EqualTo(11));
                Assert.That(team.HeldCatch(actor,Pocket+1,false).fish.id, Is.EqualTo(23));
                Assert.That(team.looseCatches[0].fish.biomass, Is.EqualTo(9));
                Assert.That(team.looseCatches[0].position, Is.EqualTo(Vector3.left));
                Assert.That(team.biomass, Is.EqualTo(14));
                Assert.That(actor.starter.reserveAmount, Is.EqualTo(2));
                Assert.That(actor.tutorialSteps, Does.Contain("practice.processed"));
                Assert.That(team.manualCycle.processedFishThisCycle, Is.EqualTo(1));
                Assert.That(Submit(23,1,CatchDestination.Feed,"receipt",()=>true,Pocket+1), Is.False);
                Assert.That(Submit(22,0,CatchDestination.Feed,"other",()=>true,Pocket+1), Is.False);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void LinkedNetFeedsRemainingQuotaThenProcessesItsExactRemainder()
        {
            var net = team.AddRig("net",Vector3.zero,-1);
            net.mode = "stored";
            actor.pocketStacks[0] = new TechSlot { kind = "net", count = 1, serial = net.serial };
            for (int i=1;i<=10;i++) net.contents.Add(Fish(i,3,i==1?0:1));
            team.manualCycle.requiredFish = 4;
            team.manualCycle.TryFeed(1,2);
            string before = JsonUtility.ToJson(team);
            Assert.That(Submit(1,0,CatchDestination.Feed,"wrong-slot",()=>true,Pocket+1,net:net), Is.False);
            Assert.That(Submit(1,0,CatchDestination.Feed,"stale",()=>true,cycle:0,net:net), Is.False);
            Assert.That(Submit(1,0,CatchDestination.Feed,"retry",()=>false,net:net), Is.False);
            Assert.That(JsonUtility.ToJson(team), Is.EqualTo(before));
            Assert.That(Submit(1,0,CatchDestination.Feed,"retry",()=>true,net:net), Is.True);
            Assert.That(net.contents.ConvertAll(f=>f.id), Is.EqualTo(new long[]{1,4,5,6,7,8,9,10}));
            Assert.That(Submit(1,1,CatchDestination.Feed,"full",()=>true,net:net), Is.False);
            Assert.That(Submit(1,1,CatchDestination.Process,"retry",()=>true,net:net), Is.False);
            Assert.That(Submit(1,1,CatchDestination.Process,"remaining",()=>true,cycle:0,net:net), Is.True);
            Assert.That(team.biomass, Is.EqualTo(48));
            Assert.That(team.manualCycle.processedFishThisCycle, Is.EqualTo(7));
            Assert.That(net.contents, Is.Empty);
            Assert.That(actor.pocketStacks[0].serial, Is.EqualTo(net.serial));
        }

        TechRig BuySeine(PlayerProgress helper)
        {
            team.biomass=10;
            Assert.That(team.TryPurchase(actor,SkillTreeDefinition.Id(SkillLine.TechNetUnlock,1),team.teamRevision,
                actor.revision,tuning,()=>true,out _,0),Is.True);
            Assert.That(helper.pocketStacks[0].count,Is.Zero);
            return team.rigs[0];
        }

        [Test]
        public void OpenSeineRejectsAThirdEdgeAndKeepsPartialCatchOnHelperDeparture()
        {
            var helper=team.RegisterPlayer("lan:helper");
            var third=team.RegisterPlayer("lan:third");
            var net=BuySeine(helper);
            int serial=net.serial;
            string request=Guid.NewGuid().ToString("N");
            bool Open(string key,int id,Func<bool> save) =>
                team.OpenNetPair(actor,0,net,net.catchRevision,1,id,key,Vector3.zero,request,save);
            string before=JsonUtility.ToJson(team);
            Assert.That(Open(helper.key,2,()=>false),Is.False);
            Assert.That(JsonUtility.ToJson(team),Is.EqualTo(before));
            Assert.That(Open(helper.key,2,()=>true),Is.True);
            Assert.That(Open(third.key,3,()=>true),Is.False);
            Assert.That(net.helperId,Is.EqualTo(2));
            Assert.That(actor.pocketStacks[0].serial,Is.EqualTo(serial));
            var fish=new System.Collections.Generic.List<CatchItem>{Fish(90)};
            before=JsonUtility.ToJson(team);
            Assert.That(team.AppendSeineCatch(net,fish,()=>false),Is.False);
            Assert.That(JsonUtility.ToJson(team),Is.EqualTo(before));
            Assert.That(team.AppendSeineCatch(net,fish,()=>true),Is.True);
            Assert.That(team.AppendSeineCatch(net,fish,()=>true),Is.False);
            Assert.That(team.SyncPresence(helper,false,0,()=>true,out _),Is.True);
            before=JsonUtility.ToJson(team);
            Assert.That(team.CloseNetPair(net,false,net.position,()=>false),Is.False);
            Assert.That(JsonUtility.ToJson(team),Is.EqualTo(before));
            Assert.That(team.CloseNetPair(net,false,net.position,()=>true),Is.True);
            Assert.That(net.mode,Is.EqualTo("stored"));
            Assert.That(net.helperId,Is.EqualTo(-1));
            Assert.That(helper.pocketStacks[0].count,Is.Zero);
            Assert.That(net.contents[0].id,Is.EqualTo(90));
            Assert.That(net.serial,Is.EqualTo(serial));
            Assert.That(Submit(90,net.catchRevision,CatchDestination.Process,"settle",()=>true,net:net),Is.True);
            Assert.That(team.AppendSeineCatch(net,fish,()=>true),Is.False);
            Assert.That(Open(third.key,3,()=>true),Is.False);
            Assert.That(team.OpenNetPair(actor,0,net,net.catchRevision,1,3,third.key,Vector3.zero,
                Guid.NewGuid().ToString("N"),()=>true),Is.True);
            Assert.That(team.AppendSeineCatch(net,fish,()=>true),Is.False);
            Assert.That(team.CloseNetPair(net,true,Vector3.left,()=>true),Is.True);
            Assert.That(net.mode,Is.EqualTo("dropped"));
            Assert.That(net.position,Is.EqualTo(Vector3.left));
            Assert.That(actor.pocketStacks[0].count,Is.Zero);
            Assert.That(team.rigs,Has.Count.EqualTo(1));
        }

        [Test]
        public void HostReloadFoldsTenRealIdsIntoReservedPocketBeforePartialFeedAndProcess()
        {
            var helper=team.RegisterPlayer("lan:helper");
            var net=BuySeine(helper);
            int serial=net.serial;
            Assert.That(team.OpenNetPair(actor,0,net,net.catchRevision,1,2,helper.key,Vector3.zero,
                Guid.NewGuid().ToString("N"),()=>true),Is.True);
            var fish=new System.Collections.Generic.List<CatchItem>();
            for(int i=1;i<=10;i++) fish.Add(Fish(i));
            Assert.That(team.AppendSeineCatch(net,fish,()=>true),Is.True);
            string path=Path.Combine(Path.GetTempPath(),$"raid-seine-{Guid.NewGuid():N}.json");
            try
            {
                TeamSave.Save(path,team);
                team=TeamSave.Load(path,tuning);
                actor=team.Player(actor.key);
                net=team.rigs[0];
                Assert.That(team.netIntroductionStarted,Is.True);
                Assert.That(net.serial,Is.EqualTo(serial));
                Assert.That(net.mode,Is.EqualTo("stored"));
                Assert.That(net.operatorId,Is.EqualTo(-1));
                Assert.That(actor.pocketStacks[0].serial,Is.EqualTo(serial));
                Assert.That(net.contents.ConvertAll(item=>item.id),Is.EqualTo(fish.ConvertAll(item=>item.id)));
                Assert.That(net.contents[0].caughtBy,Is.EqualTo(new[]{actor.key,helper.key}));
                team.manualCycle.requiredFish=4;
                Assert.That(Submit(1,net.catchRevision,CatchDestination.Feed,"feed",()=>true,net:net),Is.True);
                Assert.That(net.contents,Has.Count.EqualTo(6));
                long revision=net.catchRevision;
                Assert.That(Submit(5,revision,CatchDestination.Process,"process",()=>true,net:net),Is.True);
                Assert.That(Submit(5,revision,CatchDestination.Process,"retry",()=>true,net:net),Is.False);
                Assert.That(team.deliveredIds,Is.EqualTo(fish.ConvertAll(item=>item.id)));
                Assert.That(team.biomass,Is.EqualTo(24));
                Assert.That(net.contents,Is.Empty);
                Assert.That(actor.pocketStacks[0].serial,Is.EqualTo(serial));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void StoredManifestRoundTripsAndRetainsItsSerialWhenDropped()
        {
            var unlock = TechCatalog.Find("net").Upgrade("unlock").Perk.Line;
            team.teamSkills.Add(SkillTreeDefinition.Id(unlock,1));
            var net = team.AddRig("net",Vector3.zero,7);
            net.contents.Add(Fish(84,19));
            Assert.That(team.StoreTechInSlot(actor,net.serial,0,7,()=>false,out _), Is.False);
            Assert.That(net.mode, Is.EqualTo("carried"));
            string path = Path.Combine(Path.GetTempPath(), $"raid-net-{Guid.NewGuid():N}.json");
            try
            {
                Assert.That(team.StoreTechInSlot(actor,net.serial,0,7,() =>
                { TeamSave.Save(path,team); return true; },out _), Is.True);
                team = TeamSave.Load(path,tuning);
                actor = team.Player(actor.key);
                Assert.That(actor.pocketStacks[0].serial, Is.EqualTo(net.serial));
                Assert.That(actor.carriedCatch, Is.Empty);
                Assert.That(team.DropPocketInvention(actor,0,"net",Vector3.left,42,()=>false,out _), Is.False);
                Assert.That(team.rigs[0].mode, Is.EqualTo("stored"));
                Assert.That(team.DropPocketInvention(actor,0,"net",Vector3.left,42,()=>true,out _), Is.True);
                Assert.That(actor.pocketStacks[0].count, Is.Zero);
                Assert.That(team.rigs, Has.Count.EqualTo(1));
                Assert.That(team.rigs[0].serial, Is.EqualTo(net.serial));
                Assert.That(team.rigs[0].contents[0].biomass, Is.EqualTo(19));
                Assert.That(team.rigs[0].position, Is.EqualTo(Vector3.left));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void TwoOperatorsKeepIndependentSourcesAcrossTheDeadline()
        {
            var second = team.RegisterPlayer("lan:second");
            second.carriedCatch.Add(new PocketCatch { slot = Pocket, heavy = true, fish = Fish(72,4) });
            actor.carriedCatch.Add(new PocketCatch { slot = Pocket, fish = Fish(71) });
            team.manualCycle.remainingSeconds = 0;
            Assert.That(Submit(71,0,CatchDestination.Process,"expired",()=>true), Is.False);
            team.manualCycle.Next(2,2,tuning);
            Assert.That(Submit(71,0,CatchDestination.Feed,"stale",()=>true), Is.False);
            Assert.That(Submit(71,0,CatchDestination.Process,"first",()=>true), Is.True);
            Assert.That(team.TryAcceptCatchBatch(second,Pocket,true,null,72,0,CatchDestination.Process,1,"second",
                ()=>true,out var earned,out int count,out _), Is.True);
            Assert.That(count, Is.EqualTo(1));
            Assert.That(earned.biomass, Is.EqualTo(8));
            Assert.That(team.manualCycle.processedFishThisCycle, Is.EqualTo(2));
            Assert.That(team.catchReceipt, Is.EqualTo(2));
            Assert.That(second.carriedCatch, Is.Empty);
        }

        [Test]
        public void OccupiedNetCannotBeSubmittedByAnotherProfileOrFromTheSeabed()
        {
            var owner = team.RegisterPlayer("lan:owner");
            var net = team.AddRig("net",Vector3.zero,-1);
            net.mode = "stored";
            net.contents.Add(Fish(63));
            owner.pocketStacks[0] = new TechSlot { kind = "net", count = 1, serial = net.serial };
            Assert.That(Submit(63,0,CatchDestination.Process,"other",()=>true,net:net), Is.False);
            actor = owner;
            net.mode = "placed";
            Assert.That(Submit(63,0,CatchDestination.Process,"remote",()=>true,net:net), Is.False);
            Assert.That(team.catchReceipt, Is.Zero);
            Assert.That(net.contents, Has.Count.EqualTo(1));
        }

        [Test]
        public void OperatorsFirstReservePrecedesOlderClaimsAndSpentClaimsStaySpent()
        {
            var waiting = team.RegisterPlayer("lan:waiting");
            waiting.starter = new StarterClaim { incomeSeen = true, pendingClaim = true };
            actor.carriedCatch.Add(new PocketCatch { slot = Pocket, fish = Fish(55,3) });
            Assert.That(Submit(55,0,CatchDestination.Process,"first",()=>true), Is.True);
            Assert.That(actor.starter.reserveAmount, Is.EqualTo(2));
            Assert.That(waiting.starter.reserveAmount, Is.EqualTo(1));
            Assert.That(team.totalReserved, Is.EqualTo(3));
            actor = team.RegisterPlayer("lan:buyer");
            actor.starter.purchaseDone = true;
            actor.carriedCatch.Add(new PocketCatch { slot = Pocket, fish = Fish(56,2) });
            Assert.That(Submit(56,0,CatchDestination.Process,"next",()=>true), Is.True);
            Assert.That(actor.starter.reserveAmount, Is.Zero);
            Assert.That(waiting.starter.reserveAmount, Is.EqualTo(2));
        }
    }
}
