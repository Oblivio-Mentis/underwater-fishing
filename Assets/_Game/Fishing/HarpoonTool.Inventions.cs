using UnityEngine;

namespace Raid
{
    public sealed partial class HarpoonTool
    {
        public TechSlot InventionInSlot(int hotbarSlot) => Pocket(hotbarSlot).invention;

        // Saved indices are zero-based pockets. Only the harpoon precedes the pockets on the hotbar.
        internal void SyncInventionPockets(TechSlot[] saved)
        {
            if(!IsServerInitialized || saved==null || pockets.Count!=TechSlot.PocketCount)return;
            for(int i=0;i<pockets.Count;i++)
            {
                var item=pockets[i];
                if(item.id!=0 || item.ball || item.species!=null)continue;
                var stack=i<saved.Length?saved[i]:default;
                if(stack.count<=0 || string.IsNullOrEmpty(stack.kind))stack=default;
                if(item.invention.kind==stack.kind && item.invention.count==stack.count && item.invention.serial==stack.serial)continue;
                item.invention=stack;
                pockets[i]=item;
            }
            inventionPocketsRestored=true;
        }

        internal bool CanFitInvention(int hotbarSlot,string kind,int limit)
        {
            if(hotbarSlot<TechSlot.FirstPocket || hotbarSlot>=SlotCount || hotbarSlot-TechSlot.FirstPocket>=pockets.Count ||
                limit<=0 || string.IsNullOrEmpty(kind))return false;
            if(IsServerInitialized && RaidWorld.Instance!=null && !inventionPocketsRestored)return false;
            var item=Pocket(hotbarSlot);
            return !item.ball && item.id==0 && item.species==null &&
                (item.invention.count==0 || item.invention.kind==kind && item.invention.count<limit);
        }

        internal int FindInventionPocket(string kind,int limit)
        {
            int empty=-1;
            for(int slot=TechSlot.FirstPocket;slot<SlotCount;slot++)
            {
                if(!CanFitInvention(slot,kind,limit))continue;
                if(InventionInSlot(slot).count>0)return slot;
                if(empty<0)empty=slot;
            }
            return empty;
        }

        internal TechRig CarriedInvention
        {
            get
            {
                var world=RaidWorld.Instance;
                if(!world || !NetworkObject || OwnerId<0)return null;
                var rigs=(IsServerInitialized?world.Team:world.View)?.rigs;
                if(rigs==null)return null;
                foreach(var rig in rigs)
                    if(rig.Carrying(OwnerId))return rig;
                return null;
            }
        }

        internal bool CanDrawPocketInvention => MayHandleItems && !Motor.IsTrapped && !HandsFull &&
            !TetherActive && !HasBallLine && AssistTarget==null && HookedFish==null &&
            !RaidWorld.Instance.IsHoldingGosha(Motor) && !RaidWorld.Instance.GoshaBallInHands(Motor);

        int chargeSlot=-1;
        int chargeSerial;
        float chargeStarted;
        internal float ChargeWind => chargeSlot==ActiveSlot && chargeSlot>=0
            ?Mathf.Clamp01((Time.unscaledTime-chargeStarted)/.65f):0f;
        internal bool WindingCharge => chargeSlot>=0 && chargeSlot==ActiveSlot;
        internal float ChargeFollowThroughUntil {get;private set;}

        internal void CancelInventionGesture()
        {
            if(chargeSlot<0)return;
            chargeSlot=-1;
            Motor.CmdChargeGesture(chargeSerial,ChargeThrowAction.Cancel);
        }

        internal bool HandleInventionPointer(bool pressed,bool released)
        {
            if (pendingCatch != null) return true;
            if(!pressed && !released && chargeSlot<0)return false;
            var stack=InventionInSlot(ActiveSlot);
            if (OpenNet != null || stack.kind == "net") return true;
            bool available=stack.count>0 && CanDrawPocketInvention;
            var held=CarriedInvention;
            bool carrying=held!=null && held.operatorId==OwnerId && MayHandleItems && !Motor.IsTrapped;
            if(chargeSlot>=0)
            {
                bool stillHolding=chargeSerial==0?available && stack.kind=="charge":carrying && held.serial==chargeSerial;
                if(!stillHolding || chargeSlot!=ActiveSlot)
                {
                    CancelInventionGesture();
                    return false;
                }
                if(released)ReleasePocketCharge();
                return true;
            }
            if((!available && !carrying) || !pressed)return false;
            _primaryConsumedUntilRelease=true;
            if((carrying?held.kind:stack.kind)=="charge")
            {
                chargeSlot=ActiveSlot;
                chargeSerial=carrying?held.serial:0;
                chargeStarted=Time.unscaledTime;
                Motor.CmdChargeGesture(chargeSerial,ChargeThrowAction.WindUp);
                if(released)ReleasePocketCharge();
            }
            else if(carrying)Motor.CmdTechUse(held.serial,held.kind == "net" ? "use" : "carry");
            else Motor.PlaceSelectedInvention(ActiveSlot,stack.kind);
            return true;
        }

        void ReleasePocketCharge()
        {
            Motor.CmdChargeGesture(chargeSerial,ChargeThrowAction.Release);
            chargeSlot=-1;
            ChargeFollowThroughUntil=Time.unscaledTime+GoshaBallGrip.FollowThrough;
        }

        internal bool CanStowCarriedInvention(TechRig rig,out string reason)
        {
            var world=RaidWorld.Instance;
            var team=world?(IsServerInitialized?world.Team:world.View):null;
            reason=null;
            if(team==null || rig==null || rig.mode!="carried" || rig.operatorId!=OwnerId ||
                !MayHandleItems || Motor.IsTrapped)return false;
            if(!team.CanPackInvention(rig,OwnerId,out reason))return false;
            if(FindInventionPocket(rig.kind,team.TechStackLimit(rig.kind))>=0)return true;
            reason="В карманах нет места для оборудования";
            return false;
        }

        void TryStowCarriedInvention(TechRig rig)
        {
            if(!CanStowCarriedInvention(rig,out var reason))
            {
                if(!string.IsNullOrEmpty(reason))UI.UiRoot.Instance?.Toast(reason);
                return;
            }
            Motor.CmdTechStore(rig.serial);
        }
    }
}
