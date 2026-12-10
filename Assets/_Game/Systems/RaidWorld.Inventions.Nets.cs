using System;
using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class HarpoonTool
    {
        internal TechRig OpenNet => RaidWorld.Instance?.NetHeldBy(Motor);
        internal bool NetInputContext => OpenNet != null || Motor && !Motor.IsInside && InventionInSlot(ActiveSlot).kind == "net" &&
            SelectedNet(RaidWorld.Instance?.View) == null;

        internal bool FreeNetHands(bool initiator) => CanDrawPocketInvention && !HasDefenseLine && !AssistingDiver &&
            !Motor.IsInside && !Motor.HandsInRaidGrip && !Motor.RemoraOnFace && !Motor.ThiefHolding &&
            GetComponent<RescueTool>()?.DisplayTargetOwnerId is not >= 0 &&
            (initiator || ActiveSlot == 0 || EmptySlotSelected);

        internal DiverMotor NetPartner(Vector3 direction,bool server)
        {
            DiverMotor best=null;
            float bestError=.62f;
            Vector3 eye=transform.position+Vector3.up*.6f;
            IReadOnlyList<DiverMotor> crew=server ? DiverMotor.ServerDivers : DiverMotor.VisibleCrew;
            foreach (var other in crew)
            {
                if (!other || other==Motor) continue;
                var delta=other.transform.position+Vector3.up*.45f-eye;
                float along=Vector3.Dot(delta,direction);
                float error=(delta-direction*along).magnitude;
                if (along<=0 || delta.sqrMagnitude>tuning.assistRange*tuning.assistRange || error>=bestError ||
                    !FriendLineVisible(other.GetComponent<HarpoonTool>())) continue;
                best=other; bestError=error;
            }
            return best;
        }

        internal Vector3 NetAim => Motor.GetComponentInChildren<Camera>() is Camera camera ? camera.transform.forward : Motor.AimDirection;

        void TryOpenSelectedNet()
        {
            var partner=NetPartner(NetAim,false);
            var stack=InventionInSlot(ActiveSlot);
            var rig=RaidWorld.Instance?.View?.rigs.Find(r=>r.serial==stack.serial && r.kind=="net");
            if (!partner || rig==null) { UI.UiRoot.Instance?.Toast("Нужен напарник"); return; }
            RequestNet(stack.serial,ActiveSlot,rig.catchRevision,partner.OwnerId,NetAim,Guid.NewGuid().ToString("N"));
        }

        [ServerRpc(RequireOwnership=true)]
        void RequestNet(int serial,int slot,long revision,int partner,Vector3 aim,string request) =>
            RaidWorld.Instance?.OpenFishingNet(this,serial,slot,revision,partner,aim,request);

        [ServerRpc(RequireOwnership=true)]
        void RequestFoldNet(int serial,long revision)
        {
            var rig=OpenNet;
            if (rig!=null && rig.serial==serial && revision>=rig.netOpenedRevision && revision<=rig.catchRevision)
                RaidWorld.Instance.FoldNet(rig);
        }
    }

    public sealed partial class RaidWorld
    {
        internal TechRig NetHeldBy(DiverMotor member)
        {
            if (!member || !NetworkObject || member.OwnerId<0) return null;
            var state=IsServerInitialized ? team : view;
            if (state?.rigs!=null) foreach (var rig in state.rigs) if (rig.HoldsNetEdge(member.OwnerId)) return rig;
            return null;
        }

        internal void OpenFishingNet(HarpoonTool tool,int serial,int slot,long revision,int partner,Vector3 aim,string request)
        {
            var owner=tool.Motor;
            if (!RigRequest(owner) || !Guid.TryParseExact(request,"N",out _) || slot!=tool.ActiveSlot ||
                slot<FirstCargoSlot || slot>=tool.SlotCount || !tool.FreeNetHands(true) || tool.InventionInSlot(slot).serial!=serial ||
                !(aim.sqrMagnitude is >.99f and <1.01f) || Vector3.Dot(owner.AimDirection,aim)<.85f) return;
            var helper=tool.NetPartner(aim,true);
            if (!helper || helper.OwnerId!=partner || !helper.GetComponent<HarpoonTool>().FreeNetHands(false) ||
                !RigRequest(helper,false) || Engaged(helper.OwnerId) || Engaged(owner.OwnerId))
            { SkillReply(owner.Owner,false,"Напарник занят"); return; }
            var rig=team.rigs.Find(r=>r.serial==serial);
            if (!team.OpenNetPair(team.Player(ProgressKey(owner)),slot-FirstCargoSlot,rig,revision,owner.OwnerId,partner,
                ProgressKey(helper),tool.HandAnchor,request,SaveTransaction))
            { SkillReply(owner.Owner,false,"Сеть недоступна"); return; }
            ResetNetSweep();
            Publish();
        }

        void DropPackedNetOnDeath(DiverMotor diver)
        {
            var owner=team.Player(ProgressKey(diver));
            if (owner==null) return;
            for (int i=0;i<owner.pocketStacks.Length;i++)
            {
                var slot=owner.pocketStacks[i];
                if (slot.kind!="net" || slot.serial<=0) continue;
                if (team.DropPocketInvention(owner,i,"net",PlaceItem(diver),0,SaveTransaction,out _))
                {
                    dropsDirty=true; SendProfile(diver.Owner,owner); Publish();
                }
                return;
            }
        }

        DiverMotor EdgeDiver(int id,string key)
        {
            foreach(var d in DiverMotor.ServerDivers)
                if (d && d.OwnerId==id && key!=null && ProgressKey(d)==key) return d;
            return null;
        }

        bool foldRequested;
        internal bool FoldNet(TechRig rig,bool recover=false)
        {
            foldRequested=true;
            var a=recover ? null : EdgeDiver(rig.operatorId,rig.netOwnerKey);
            var b=recover ? null : EdgeDiver(rig.helperId,rig.netHelperKey);
            bool drop=a && a.IsDead;
            if (!team.CloseNetPair(rig,drop,drop ? PlaceItem(a) : rig.position,SaveTransaction)) return false;
            ResetNetSweep();
            if (recover) return true;
            if (drop) { dropsDirty=true; SendProfile(a.Owner,team.Player(ProgressKey(a))); }
            Publish();
            string caught="Поймано неводом: "+TechRig.NetCatchCount(rig.contents.Count);
            if (a && a.Owner.IsActive) SkillReply(a.Owner,true,caught);
            if (b && b.Owner.IsActive) SkillReply(b.Owner,true,caught);
            return true;
        }

        SeinePanel previousPanel=new(), currentPanel=new();
        readonly Dictionary<long,Vector3> previousFish=new();
        readonly Dictionary<long,Vector3> currentFish=new();
        readonly List<FishActor> claimedActors=new();
        readonly List<CatchItem> claimedItems=new();
        CatchableSchool lastCaughtSchool;
        bool sampled;
        float overstretched;
        void ResetNetSweep() { previousFish.Clear(); currentFish.Clear(); lastCaughtSchool=null; sampled=foldRequested=false; overstretched=0; }

        void TickFishingNet(TechRig rig,float dt)
        {
            var a=EdgeDiver(rig.operatorId,rig.netOwnerKey);
            var b=EdgeDiver(rig.helperId,rig.netHelperKey);
            if (foldRequested || !a || !b || !CanHoldEdge(a) || !CanHoldEdge(b) || rig.contents.Count>=GearSlots(rig) ||
                lastCaughtSchool!=null && !lastCaughtSchool.HasWildFish())
            { FoldNet(rig); return; }
            var left=a.GetComponent<HarpoonTool>().HandAnchor;
            var right=b.GetComponent<HarpoonTool>().HandAnchor;
            float width=Vector3.Distance(left,right);
            float limit=TechCatalog.Find("net").range;
            overstretched=width>limit ? overstretched+dt : 0;
            if (overstretched>=Fishery.netOverstretchSeconds) { FoldNet(rig); return; }
            if (width>Fishery.netComfortMax)
                a.equipmentPace=b.equipmentPace=Mathf.Lerp(1,.55f,Mathf.InverseLerp(Fishery.netComfortMax,limit,width));
            rig.position=(left+right)*.5f;
            currentPanel.Sample(left,right);
            currentFish.Clear(); claimedActors.Clear(); claimedItems.Clear();
            foreach (var fish in FishActor.ServerSchool)
            {
                if (!fish || !fish.AvailableToSeine || fish.depthTier!=CurrentDepth) continue;
                long id=fish.CargoId;
                Vector3 point=fish.transform.position;
                currentFish[id]=point;
                if (!sampled || !previousFish.TryGetValue(id,out var before) ||
                    claimedItems.Count+rig.contents.Count>=GearSlots(rig) ||
                    !currentPanel.Crossed(previousPanel,before,point,limit)) continue;
                if (!fish.ClaimGearCatch(rig.serial,out var item)) continue;
                claimedActors.Add(fish); claimedItems.Add(item);
            }
            if (claimedItems.Count>0)
            {
                var owner = TutorialPlayer(a.Owner);
                var helper = TutorialPlayer(b.Owner);
                bool notifyOwner = owner != null && !owner.tutorialSteps.Contains(TutorialMilestones.Landing);
                bool notifyHelper = helper != null && !helper.tutorialSteps.Contains(TutorialMilestones.Landing);
                bool saved=false;
                try { saved=team.AppendSeineCatch(rig,claimedItems,SaveTransaction); }
                finally
                {
                    for (int i=0;i<claimedActors.Count;i++)
                    {
                        var fish=claimedActors[i];
                        if (saved && fish.CurrentSchool!=null) lastCaughtSchool=fish.CurrentSchool;
                        fish.EndGearClaim(rig.serial,claimedItems[i].id,saved);
                    }
                }
                if (saved && notifyOwner) SendTutorialProfile(a.Owner, owner);
                if (saved && notifyHelper) SendTutorialProfile(b.Owner, helper);
                if (saved && rig.contents.Count==GearSlots(rig)) { FoldNet(rig); return; }
                if (saved) Publish();
            }
            previousFish.Clear();
            foreach(var pair in currentFish) previousFish.Add(pair.Key,pair.Value);
            (previousPanel,currentPanel)=(currentPanel,previousPanel); sampled=true;
        }

        static bool CanHoldEdge(DiverMotor d) => !d.IsInside && !d.IsHelpless && !d.IsTrapped &&
            !d.HandsInRaidGrip && !d.RemoraOnFace && !d.ThiefHolding;
    }
}
