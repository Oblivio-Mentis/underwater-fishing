using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        bool CanSeatRemora(DefenseAttacker a,DiverMotor victim)
        {
            FaceLatchPose(a,victim,out var root,out var facing);
            return OutsideAttackEntry(DefenseSpecies.Remora,root,facing,a.data.scale) &&
                !DefenseOccupied(root,victim) && DefensePathClear(a.data.position,root,victim);
        }

        static void FaceLatchPose(DefenseAttacker a,DiverMotor victim,out Vector3 root,out Vector3 facing)
        {
            var aim=victim.AimDirection;
            facing=-aim;
            root=FaceLatchRoot(CaptiveChest(victim),aim,a.data.scale,out _);
        }

        static Vector3 FaceLatchRoot(Vector3 eye,Vector3 aim,float scale,out Quaternion rotation)
        {
            rotation=Quaternion.LookRotation(-aim);
            return eye+aim*.18f-rotation*(ShieldSnout(DefenseSpecies.Remora)*scale);
        }

        void SetFaceLatch(DefenseAttacker a,DiverMotor victim,float dt=0)
        {
            var aim=victim.AimDirection;
            var facing=dt<=0?-aim:Vector3.RotateTowards(a.data.forward,-aim,dt*5.8f,0).normalized;
            var root=CaptiveChest(victim)+aim*.18f-Quaternion.LookRotation(facing)*(ShieldSnout(DefenseSpecies.Remora)*a.data.scale);
            a.data.velocity=Vector3.zero;
            SetAttackerPosition(a,root,facing);
        }

        void TickOceanCapture(DefenseAttacker a,float dt)
        {
            if(a.data.kind==DefenseSpecies.Abductor){TickCapture(a,dt);return;}
            var victim=a.target;
            if(!victim || !victim.IsServerInitialized || victim.IsDead || victim.IsInside ||
                victim.RaidCaptive!=a.data.id || DefenseClock>=a.captureUntil)
            {
                ReleaseVictim(a);
                RetreatIntoOcean(a);
                return;
            }
            if(a.data.kind==DefenseSpecies.Remora)
            {
                SetFaceLatch(a,victim,dt);
                float before=victim.Health;
                victim.DamageFromFaceLatch(defenseTuning.oceanRemoraDamagePerSecond*dt);
                if(a.faceDamageSource.HasValue && victim.Health<before)
                {
                    SendPredatorImpact(victim,a.faceDamageSource.Value);
                    a.faceDamageSource=null;
                }
                return;
            }
            if(a.data.kind==DefenseSpecies.Stalker){TickHunterLabCarry(a,victim,dt);return;}
            TickThiefCarry(a,victim,dt);
        }

        Vector3 ThiefHideout(DefenseAttacker thief)
        {
            var from=thief.data.position;
            Vector3 best=thief.exit;
            float nearest=float.PositiveInfinity;
            foreach(var other in attackers)
            {
                if(other==thief || !other.data.ocean)continue;
                Vector3 leg=other.data.position-from;
                float distance=leg.magnitude;
                if(distance<5 || distance>=nearest)continue;
                Vector3 site=other.data.position-leg.normalized*2.4f;
                if(!DefensePathClear(from,site,thief.target))continue;
                best=site;
                nearest=distance;
            }
            return best;
        }

        void TickThiefCarry(DefenseAttacker a,DiverMotor victim,float dt)
        {
            var world=RaidWorld.Instance;
            Vector3 chest=CaptiveChest(victim);
            Vector3 goal=a.goal;
            if(a.baitId!=0)
            {
                if(world && world.TryOceanBait(a.baitId,out var bait))
                {
                    var mouth=a.collider.transform.TransformPoint(ShieldSnout(a.data.kind));
                    if((bait.position-mouth).sqrMagnitude<=Mathf.Pow(defenseTuning.oceanBaitReach,2) &&
                        DefensePathClear(mouth,bait.position,victim))
                    {
                        TakeThiefBait(a,victim,bait,world);
                        return;
                    }
                    goal=bait.position;
                }
                else a.baitId=0;
            }
            float speed=defenseTuning.captiveCarrySpeed*(a.hooks.Count>0?.48f:1);
            if(!Steer(a,goal,speed,dt,prey:victim) && a.baitId==0 &&
                (a.data.position-chest).sqrMagnitude>defenseTuning.oceanBaitRange*defenseTuning.oceanBaitRange)
            {ReleaseVictim(a);RetreatIntoOcean(a);return;}
            Vector3 hold=a.collider.transform.TransformPoint(ShieldSnout(a.data.kind))+
                a.data.forward*.42f-Vector3.up*.22f;
            bool linked=DefensePathClear(chest,hold,victim);
            a.gripObstruction=linked?Mathf.Max(0,a.gripObstruction-2*dt):a.gripObstruction+dt;
            if(a.gripObstruction>.95f){ReleaseVictim(a);RetreatIntoOcean(a);return;}
            if(linked)victim.ApplyTetherMotion(Vector3.ClampMagnitude(hold-chest,(speed+2.5f)*dt));
        }

        internal void OfferOceanBait(DiverMotor thrower,long id)
        {
            var world=RaidWorld.Instance;
            if(!IsServerInitialized || DefenseActive || !thrower || thrower.IsInside || !world ||
                !world.TryOceanBait(id,out var item))return;
            DefenseAttacker nearest=null;
            float best=defenseTuning.oceanBaitRange*defenseTuning.oceanBaitRange;
            foreach(var a in attackers)
            {
                if(!a.data.ocean || a.data.kind!=DefenseSpecies.Thief || a.data.victim<0 || !a.target)continue;
                float distance=(item.position-a.data.position).sqrMagnitude;
                if(distance>=best || !DefensePathClear(a.data.position,item.position,a.target))continue;
                nearest=a;
                best=distance;
            }
            if(nearest!=null)nearest.baitId=id;
        }

        void TakeThiefBait(DefenseAttacker a,DiverMotor victim,DroppedItem bait,RaidWorld world)
        {
            world.RemoveDropProjection(bait.id);
            a.oceanCatch=bait;
            a.data.stolenId=bait.id;
            a.data.stolenSpecies=bait.defenseSpecies>0
                ?DefenseCreatureAssets.Key((DefenseSpecies)(bait.defenseSpecies-1)):bait.SpeciesKey;
            a.data.stolenAt=DefenseClock;
            a.data.snatchPoint=bait.position;
            victim.PresentRaidReleasePose();
            ReleaseVictim(a);
            var away=(a.data.position-victim.transform.position).normalized;
            if(away.sqrMagnitude<.01f)away=-a.data.forward;
            a.goal=a.data.position+away*defenseTuning.oceanRamRunout+Vector3.up;
            if(!DefensePathClear(a.data.position,a.goal,victim))a.goal=a.exit;
            SetPose(a,AttackerPose.Carry,defenseTuning.oceanBaitEscapeSeconds);
        }
    }
}
