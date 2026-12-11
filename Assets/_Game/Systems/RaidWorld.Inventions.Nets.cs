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

        // The panel and both sets of gloves share this point, including when a diver pitches down.
        internal Vector3 NetAnchor(bool presentation)
        {
            var head = presentation ? Motor.HelmetLampOrigin : FishingAnchor;
            var orientation = presentation ? Motor.ViewRotation : Quaternion.LookRotation(Motor.AimDirection, transform.up);
            return head + orientation * new Vector3(.28f, -.34f, .43f);
        }

        internal bool FreeNetHands() => CanDrawPocketInvention && !HasDefenseLine && !AssistingDiver &&
            !Motor.IsInside && !Motor.HandsInRaidGrip && !Motor.RemoraOnFace && !Motor.ThiefHolding &&
            GetComponent<RescueTool>()?.DisplayTargetOwnerId is not >= 0;

        internal bool FreeHandsForNet()
        {
            var salvage = CarriedSalvage;
            if (salvage && !salvage.DropAtFeet(Motor)) return false;
            if (HoldingHeavyCatch && !DropOneCatch()) return false;
            ReleaseBallLineOnServer();
            DetachDefenseLine();
            ReleaseOutgoingFriend();
            DetachGrip();
            ToolOf(_assistant.Value)?.DetachGrip();
            if (_fish) _fish.ReleaseHook(this);
            RaidWorld.Instance.CancelBallWind(Motor);
            return true;
        }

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
                slot<FirstCargoSlot || slot>=tool.SlotCount || !tool.FreeNetHands() || tool.InventionInSlot(slot).serial!=serial ||
                !(aim.sqrMagnitude is >.99f and <1.01f) || Vector3.Dot(owner.AimDirection,aim)<.85f) return;
            var helper=tool.NetPartner(aim,true);
            if (!helper || helper.OwnerId!=partner || !RigRequest(helper,false) || !CanHoldEdge(helper) || Engaged(owner.OwnerId)) return;
            var rig=team.rigs.Find(r=>r.serial==serial);
            if (rig==null || rig.kind!="net" || rig.mode!="stored" || rig.catchRevision!=revision || rig.contents.Count!=0 ||
                rig.lastNetRequest==request || team.TechRank("net","unlock")==0) return;
            var previousNet=NetHeldBy(helper);
            if (previousNet!=null && !FoldNet(previousNet)) return;
            var helperTool=helper.GetComponent<HarpoonTool>();
            if (!helperTool || !helperTool.FreeHandsForNet()) return;
            if (Engaged(helper.OwnerId)) ReleaseAssignedRigs(helper.OwnerId);
            if (!team.OpenNetPair(team.Player(ProgressKey(owner)),slot-FirstCargoSlot,rig,revision,owner.OwnerId,partner,
                ProgressKey(helper),tool.NetAnchor(false),request,SaveTransaction))
            { SkillReply(owner.Owner,false,"Сеть недоступна"); return; }
            sweeps[rig.serial] = new NetSweep();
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

        sealed class NetSweep
        {
            public SeinePanel previousPanel=new(), currentPanel=new();
            public readonly Dictionary<long,Vector3> previousFish=new(), currentFish=new();
            public CatchableSchool lastCaughtSchool;
            public bool sampled, foldRequested;
            public float overstretched;
        }
        readonly Dictionary<int,NetSweep> sweeps=new();
        internal bool FoldNet(TechRig rig,bool recover=false)
        {
            if (sweeps.TryGetValue(rig.serial,out var sweep)) sweep.foldRequested=true;
            var a=recover ? null : EdgeDiver(rig.operatorId,rig.netOwnerKey);
            var b=recover ? null : EdgeDiver(rig.helperId,rig.netHelperKey);
            bool drop=a && a.IsDead;
            if (!team.CloseNetPair(rig,drop,drop ? PlaceItem(a) : rig.position,SaveTransaction)) return false;
            sweeps.Remove(rig.serial);
            if (recover) return true;
            if (drop) { dropsDirty=true; SendProfile(a.Owner,team.Player(ProgressKey(a))); }
            Publish();
            if (rig.contents.Count == 0) return true;
            string caught="Поймано неводом: "+TechRig.NetCatchCount(rig.contents.Count);
            if (a && a.Owner.IsActive) SkillReply(a.Owner,true,caught);
            if (b && b.Owner.IsActive) SkillReply(b.Owner,true,caught);
            return true;
        }

        readonly List<FishActor> claimedActors=new();
        readonly List<CatchItem> claimedItems=new();
        void TickFishingNet(TechRig rig,float dt)
        {
            if (!sweeps.TryGetValue(rig.serial,out var sweep)) sweeps[rig.serial]=sweep=new NetSweep();
            var a=EdgeDiver(rig.operatorId,rig.netOwnerKey);
            var b=EdgeDiver(rig.helperId,rig.netHelperKey);
            if (sweep.foldRequested || !a || !b || !CanHoldEdge(a) || !CanHoldEdge(b) || rig.contents.Count>=GearSlots(rig) ||
                sweep.lastCaughtSchool!=null && !sweep.lastCaughtSchool.HasWildFish())
            { FoldNet(rig); return; }
            var left=a.GetComponent<HarpoonTool>().NetAnchor(false);
            var right=b.GetComponent<HarpoonTool>().NetAnchor(false);
            float width=Vector3.Distance(left,right);
            float limit=TechCatalog.Find("net").range;
            sweep.overstretched=width>limit ? sweep.overstretched+dt : 0;
            if (sweep.overstretched>=Fishery.netOverstretchSeconds) { FoldNet(rig); return; }
            if (width>Fishery.netComfortMax)
                a.equipmentPace=b.equipmentPace=Mathf.Lerp(1,.55f,Mathf.InverseLerp(Fishery.netComfortMax,limit,width));
            rig.position=(left+right)*.5f;
            sweep.currentPanel.Sample(left,right);
            sweep.currentFish.Clear(); claimedActors.Clear(); claimedItems.Clear();
            foreach (var fish in FishActor.ServerSchool)
            {
                if (!fish || !fish.AvailableToSeine || fish.depthTier!=CurrentDepth) continue;
                long id=fish.CargoId;
                Vector3 point=fish.transform.position;
                sweep.currentFish[id]=point;
                if (!sweep.sampled || !sweep.previousFish.TryGetValue(id,out var before) ||
                    claimedItems.Count+rig.contents.Count>=GearSlots(rig) ||
                    !sweep.currentPanel.Crossed(sweep.previousPanel,before,point,limit)) continue;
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
                        if (saved && fish.CurrentSchool!=null) sweep.lastCaughtSchool=fish.CurrentSchool;
                        fish.EndGearClaim(rig.serial,claimedItems[i].id,saved);
                    }
                }
                if (saved && notifyOwner) SendTutorialProfile(a.Owner, owner);
                if (saved && notifyHelper) SendTutorialProfile(b.Owner, helper);
                if (saved && rig.contents.Count==GearSlots(rig)) { FoldNet(rig); return; }
                if (saved) Publish();
            }
            sweep.previousFish.Clear();
            foreach(var pair in sweep.currentFish) sweep.previousFish.Add(pair.Key,pair.Value);
            (sweep.previousPanel,sweep.currentPanel)=(sweep.currentPanel,sweep.previousPanel); sweep.sampled=true;
        }

        static bool CanHoldEdge(DiverMotor d) => !d.IsInside && !d.IsHelpless && !d.IsTrapped &&
            !d.HandsInRaidGrip && !d.RemoraOnFace && !d.ThiefHolding;
    }
}
