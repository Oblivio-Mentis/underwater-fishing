using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class DiverMotor
    {
        Vector3 swimVelocity;
        internal Vector3 SwimmingVelocity => swimVelocity;
        bool resolvingSwimContacts;

        internal Vector3 AmbientCurrentAt(Vector3 position, bool abyss)
        {
            float speed = tuning ? tuning.ambientCurrentSpeed : .16f;
            var coast = Nereid.ProceduralReef.Active;
            if (!abyss && coast && coast.Layout != null) return coast.Layout.AmbientCurrent(position, speed);
            float heading = (abyss ? 128f : 24f) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(heading), 0, Mathf.Cos(heading)) * (speed * (abyss ? .7f : 1f));
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (!resolvingSwimContacts) return;
            float inward = Vector3.Dot(swimVelocity, hit.normal);
            if (inward < 0) swimVelocity -= hit.normal * inward;
        }
        float dashUntil,dashReadyAt,reserveSeconds,reserveReadyAt;
        bool usedReserve,rearmedAtDeck;
        const float DryRearmSeconds=2f;
        const float ReserveCooldownSeconds=30f;
        float dryDuration;
        HarpoonTool skillEquipment;
        bool cloakSpent;
        float cloakEnds;
        internal bool IsHiddenFromPredators => Time.time < cloakEnds;

        void CheckEmergencyCloak(float healthBefore, float healthAfter)
        {
            var world = RaidWorld.Instance;
            var settings = world?.progression;
            if (settings == null || IsInside || cloakSpent || healthAfter <= 0 ||
                healthBefore <= 100 * settings.cloakHealthThreshold ||
                healthAfter > 100 * settings.cloakHealthThreshold) return;
            int rank = world.SkillRank(this,SkillLine.SuitCloak);
            if (rank == 0) return;
            var perk = SkillTreeDefinition.Find("suit.exp");
            cloakSpent = true;
            cloakEnds = Time.time + perk.values[rank - 1];
            float loss = settings.cloakBaseCatchLoss * (1 - perk.secondary[rank - 1] * .01f);
            int fish = skillEquipment?.CatchCount ?? 0;
            for (int i = 0; i < fish; i++)
                if (Random.value < loss) skillEquipment.DropOneCatch();
        }
        float Personal(SkillLine line) => RaidWorld.Instance?.SkillFactor(this,line) ?? 0;

        public float AirReserveRemaining => _state.Value.ReserveAir;
        public bool AirReserveSpent => _state.Value.ReserveSpent;
        public int AirReserveCooldown => _state.Value.ReserveCooldown;

        [ServerRpc]
        void StartHydroDash()
        {
            if(IsHelpless || IsTrapped || IsInside || UsesIndoorWalking(transform.position) ||
                RaidWorld.Instance==null || Nereid.NereidAirlock.Active?.Contains(transform.position)==true ||
                Time.time<dashReadyAt || !RaidWorld.Instance.HasSkill(this,SkillLine.HydroDash))return;
            dashUntil=Time.time+RaidWorld.Instance.progression.hydroSeconds;
            dashReadyAt=Time.time+RaidWorld.Instance.progression.hydroCooldown;
        }

        void TickExpeditionSkills(bool inside,float dt)
        {
            if(!inside){dryDuration=0;rearmedAtDeck=false;return;}
            dashUntil=0;
            if(rearmedAtDeck && !usedReserve)return;
            dryDuration+=dt;
            if(dryDuration<DryRearmSeconds || Nereid.NereidAirlock.Active?.Contains(transform.position)==true)return;
            if(!rearmedAtDeck)
            {
                rearmedAtDeck=true;
                cloakSpent=false;
                cloakEnds=0;
                skillEquipment?.RearmPocketShield();
            }
            if(Time.time>=reserveReadyAt)
            {
                usedReserve=false;
                reserveSeconds=0;
            }
        }

        bool ReserveBreath(bool inside,float oxygen,float dt)
        {
            if(inside || oxygen>0)return false;
            if(!usedReserve)
            {
                if(Time.time<reserveReadyAt)return false;
                reserveSeconds=Mathf.Clamp(RaidWorld.Instance?.SkillValue(this,SkillLine.EmergencyAir)??0,0,9);
                if(reserveSeconds<=0)return false;
                usedReserve=true;
                reserveReadyAt=Time.time+ReserveCooldownSeconds;
            }
            if(reserveSeconds<=0)return false;
            reserveSeconds=Mathf.Max(0,reserveSeconds-dt);
            return true;
        }
    }
}
