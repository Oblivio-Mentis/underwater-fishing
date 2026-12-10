namespace Raid
{
    internal enum VendorAction { Idle, Locked, Full, Ready, TeamLimit, Insufficient }

    public sealed partial class RaidWorld
    {
        internal InventionVendorDisplay AimedVendor => AimingAtVendingMachine ? rackDisplay : null;
        internal bool AimingAtVendingMachine { get; private set; }
        internal const string VendorTeamLimitReason="Достигнут лимит команды";

        internal void ClearVendingAim()
        {
            if(!AimingAtVendingMachine)return;
            AimingAtVendingMachine=false;
            if(rackDisplay)rackDisplay.PresentAim(null,VendorAction.Idle);
        }

        // A hit on the cabinet also consumes the primary input between products.
        internal bool PointAtVendingMachine(DiverMotor diver,bool clicked)
        {
            if(!IsClientInitialized || !diver || !diver.IsOwner || !AimAtCabinet(diver,true,out var product))
            {
                ClearVendingAim();
                return false;
            }
            AimingAtVendingMachine=true;
            var action=VendingAction(diver,product);
            if(rackDisplay)rackDisplay.PresentAim(product,action);
            if(clicked && action==VendorAction.Ready)diver.CmdRackTake(product.id);
            return true;
        }

        VendorAction VendingAction(DiverMotor diver,TechItem product)
        {
            if(product==null || view==null || LocalProgress==null || TravelRemaining>0)return VendorAction.Idle;
            if(!SkillTreeDefinition.ActiveDevice(product.id))return VendorAction.Idle;
            if(view.TechRank(product.id,"unlock")==0)return VendorAction.Locked;
            bool paid = view.rigs.Exists(r => r.kind == product.id && r.mode == "pending");
            if(!paid && TechRig.HasTeamLimit(product.id) && VendorIssuedCount(product.id)>=TechRig.TotalLimit(view,product))return VendorAction.TeamLimit;
            if (!paid && (product.id != "charge" || view.Spendable(null,false).biomass < SkillTreeDefinition.ChargePrice)) return VendorAction.Insufficient;
            return HasRoomForRackOrder(diver,view,product.id)?VendorAction.Ready:VendorAction.Full;
        }
    }
}
