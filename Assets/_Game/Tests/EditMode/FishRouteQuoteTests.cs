using NUnit.Framework;
namespace Raid.Tests
{
    public class FishRouteQuoteTests
    {
        [Test] public void EqualCountReplacementInvalidatesFishConfirmation()
        {
            var a=new CatchItem(11,2,0,3,1,1);var b=new CatchItem(12,6,1,4,1,2);
            long quote=FishRouteQuote.Compute(new[]{a,b},12);
            Assert.AreNotEqual(quote,FishRouteQuote.Compute(new[]{a,new CatchItem(13,6,1,4,1,2)},12));
        }
        [Test] public void YieldChangeAndNewFoodRequirementInvalidateConfirmation()
        {
            var fish=new CatchItem(11,2,0,3,1,1);long quote=FishRouteQuote.Compute(new[]{fish},12);
            fish.biomass=8;Assert.AreNotEqual(quote,FishRouteQuote.Compute(new[]{fish},12));
            fish.biomass=2;Assert.AreNotEqual(quote,FishRouteQuote.Compute(new[]{fish},18));
        }
        [Test] public void DraftQuoteTracksExactDestinationsAndExcludesHoldAndCommitted()
        {
            var a=new CatchItem(11,2,0,3,1,1){destination=CatchDestination.Process};
            var b=new CatchItem(12,6,1,4,1,2){destination=CatchDestination.Feed};
            var held=new CatchItem(13,3,0,2,1,1);
            long quote=FishRouteQuote.ComputeDraft(new[]{a,b,held});
            long processOnly=FishRouteQuote.ComputeDraft(new[]{a,b,held},CatchDestination.Process);
            Assert.AreEqual(processOnly,FishRouteQuote.ComputeDraft(new[]{a},CatchDestination.Process));
            Assert.AreNotEqual(quote,processOnly);
            Assert.AreEqual(0,FishRouteQuote.ComputeDraft(new[]{a,held},CatchDestination.Feed));
            Assert.AreEqual(quote,FishRouteQuote.ComputeDraft(new[]{b,a}));
            b.destination=CatchDestination.Process;
            Assert.AreNotEqual(quote,FishRouteQuote.ComputeDraft(new[]{a,b,held}));
            a.dispatchCommitted=b.dispatchCommitted=true;
            Assert.AreEqual(0,FishRouteQuote.ComputeDraft(new[]{a,b,held}));
            Assert.IsTrue(a.PublicCopy().dispatchCommitted);
        }

        [Test] public void SharedBatchRetainsCatchIdentityAndRejectsRacingOrFailedWrites()
        {
            var team = new TeamProgress();
            var a = new CatchItem(11,2,0,3,1,1,species:"Needlefish");
            var b = new CatchItem(12,6,1,4,1,1,species:"Needlefish");
            var c = new CatchItem(13,0,2,1,1,1,species:"Bristlefish");
            team.tank.AddRange(new[] { b,c,a });
            Assert.IsTrue(team.TrySetFishQuantity("Needlefish", 0, 1, _ => true, () => true, out _));
            Assert.AreEqual(CatchDestination.Selected, a.destination);
            Assert.IsFalse(a.dispatchCommitted);
            Assert.IsFalse(team.TrySetFishQuantity("Needlefish", 0, 2, _ => true, () => true, out var reason));
            Assert.AreEqual("changed", reason);
            Assert.IsFalse(team.TrySetFishQuantity("Needlefish", 1, 2, _ => true, () => false, out reason));
            Assert.AreEqual("unavailable", reason);
            Assert.AreEqual(1, team.reservoirSelectionRevision);
            Assert.AreEqual(CatchDestination.Hold, b.destination);
            Assert.AreEqual(CatchDestination.Hold, c.destination);
            Assert.AreNotEqual(FishRouteQuote.ComputeSelection(new[]{a},CatchDestination.Feed),
                FishRouteQuote.ComputeSelection(new[]{a},CatchDestination.Process));
            Assert.AreEqual(CatchDestination.Selected, team.PublicView().tank.Find(f => f.id == a.id).destination);
        }

        [Test] public void DiversCanPlanTheSameStockWithoutReservingItOrOverwritingEachOther()
        {
            var team = new TeamProgress();
            var a = team.RegisterPlayer("a");
            var b = team.RegisterPlayer("b");
            var shared = new CatchItem(11,2,0,3,1,1,species:"Needlefish");
            var personal = new CatchItem(12,2,0,3,1,1,species:"Needlefish") { caughtBy = new[] { "a" } };
            team.tank.AddRange(new[] { shared,personal });
            Assert.True(team.TryPlanForPlayer(a,"Needlefish",0,1,0,()=>true,out _));
            Assert.True(team.TryPlanForPlayer(b,"Needlefish",0,2,0,()=>true,out _));
            CollectionAssert.AreEqual(new[] {12L},a.reservoirDraft);
            CollectionAssert.AreEquivalent(new[] {11L,12L},b.reservoirDraft);
            Assert.AreEqual(CatchDestination.Hold,personal.destination);
            Assert.AreEqual(0,team.reservoirSelectionRevision);
            Assert.IsEmpty(team.PublicView().players);
            Assert.False(team.TryPlanForPlayer(b,"Needlefish",2,1,0,()=>true,out _));
            Assert.False(team.TryPlanForPlayer(a,"Needlefish",1,2,1,()=>false,out var reason));
            Assert.AreEqual("unavailable",reason);
            CollectionAssert.AreEqual(new[] {12L},a.reservoirDraft);
            long previous = FishRouteQuote.ComputeSelection(team.tank,CatchDestination.Process,b.draftRevision);
            personal.dispatchCommitted=true;
            personal.destination=CatchDestination.Process;
            Assert.AreNotEqual(previous,FishRouteQuote.ComputeSelection(team.tank,CatchDestination.Process,b.draftRevision));
            Assert.False(team.TryPlanForPlayer(b,"Needlefish",2,1,1,()=>true,out _));
            Assert.True(team.TryPlanForPlayer(b,"Needlefish",1,0,1,()=>true,out _));
            Assert.IsEmpty(b.reservoirDraft);
        }

        [Test] public void FirstAllocationReplacesThePreviousSpeciesAndRejectsBulkOrContendedStock()
        {
            var team = new TeamProgress();
            var host = team.RegisterPlayer("host");
            var guest = team.RegisterPlayer("guest");
            team.tank.Add(new CatchItem(11,2,0,3,1,1,species:"Needlefish"));
            team.tank.Add(new CatchItem(12,2,0,3,1,1,species:"Bristlefish"));
            team.tank.Add(new CatchItem(13,2,0,3,1,1,species:"Bristlefish"));

            Assert.True(team.TryPlanForPlayer(host,"Needlefish",0,1,0,()=>true,out _,f=>true));
            Assert.False(team.TryPlanForPlayer(guest,"Needlefish",0,1,0,()=>true,out _,f=>!host.reservoirDraft.Contains(f.id)));
            Assert.False(team.TryPlanForPlayer(host,"Bristlefish",0,2,1,()=>true,out _,f=>true));
            Assert.False(team.TryPlanForPlayer(host,"Bristlefish",0,1,1,()=>false,out _,f=>true));
            CollectionAssert.AreEqual(new[] {11L},host.reservoirDraft);
            Assert.True(team.TryPlanForPlayer(host,"Bristlefish",0,1,1,()=>true,out _,f=>true));
            CollectionAssert.AreEqual(new[] {12L},host.reservoirDraft);
            Assert.True(team.TryPlanForPlayer(guest,"Bristlefish",0,1,0,()=>true,out _,f=>!host.reservoirDraft.Contains(f.id)));
            CollectionAssert.AreEqual(new[] {13L},guest.reservoirDraft);
            Assert.True(team.TryPlanForPlayer(host,"Bristlefish",1,0,2,()=>true,out _,f=>true));
            Assert.IsEmpty(host.reservoirDraft);
            Assert.True(team.TryPlanForPlayer(guest,"Needlefish",0,1,1,()=>true,out _,f=>!host.reservoirDraft.Contains(f.id)));
            CollectionAssert.AreEqual(new[] {11L},guest.reservoirDraft);
        }

        [Test] public void ACommittedOrLostFishCannotReturnToSomeoneElsesOldDraft()
        {
            var team = new TeamProgress();
            var observer = team.RegisterPlayer("observer");
            var reserved = new CatchItem(11,2,0,3,1,1,species:"Needlefish");
            var remaining = new CatchItem(12,2,0,3,1,1,species:"Needlefish");
            team.tank.AddRange(new[] { reserved, remaining });
            Assert.True(team.TryPlanForPlayer(observer,"Needlefish",0,2,0,()=>true,out _));
            reserved.dispatchCommitted=true;
            Assert.True(team.PrunePlayerDraft(observer));
            reserved.dispatchCommitted=false;
            Assert.False(team.PrunePlayerDraft(observer));
            CollectionAssert.AreEqual(new[] {12L},observer.reservoirDraft);
            team.tank.Clear();
            Assert.True(team.PrunePlayerDraft(observer));
            Assert.IsEmpty(observer.reservoirDraft);
            Assert.AreEqual(3,observer.draftRevision);
        }

        [Test] public void OldLaneAndSpeciesDraftsMergeButFishAlreadyInPipeKeepTheirRoute()
        {
            var team = new TeamProgress();
            var a = new CatchItem(11,2,0,3,1,1,species:"A"){destination=CatchDestination.Feed};
            var b = new CatchItem(12,6,1,4,1,1,species:"B"){destination=CatchDestination.Process};
            var c = new CatchItem(13,6,1,4,1,1,species:"B"){destination=CatchDestination.Process,dispatchCommitted=true};
            var d = new CatchItem(14,2,0,3,1,1,species:"A");
            team.tank.AddRange(new[]{a,b,c,d});
            team.reservoirSelection.Add(new ReservoirSpeciesSelection{species="A",count=1});
            team.MigrateReservoirSelection();
            team.MigrateReservoirSelection();
            Assert.IsEmpty(team.reservoirSelection);
            Assert.IsTrue(a.IsValid && b.IsValid && c.IsValid && d.IsValid);
            foreach (var item in new[]{a,b,d}) Assert.AreEqual(CatchDestination.Selected,item.destination);
            Assert.AreEqual(CatchDestination.Process,c.destination);
            Assert.IsTrue(c.dispatchCommitted);
        }

        [Test] public void DisplayOrderAndUnrelatedTechnicalStockDoNotInvalidateFishConfirmation()
        {
            var a=new CatchItem(11,2,0,3,1,1);var b=new CatchItem(12,6,1,4,1,2);
            long quote=FishRouteQuote.Compute(new[]{a,b},12);
            Assert.AreEqual(quote,FishRouteQuote.Compute(new[]{b,new CatchItem(99,0,0,0,1,2,4,2),a},12));
        }
    }
}
