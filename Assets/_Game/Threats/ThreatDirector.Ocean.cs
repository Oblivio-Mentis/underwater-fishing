using System;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        readonly double[] oceanArrival = new double[Enum.GetValues(typeof(DefenseSpecies)).Length];
        System.Random oceanRandom;

        void ResetOceanPopulation()
        {
            Array.Clear(oceanArrival,0,oceanArrival.Length);
            oceanRandom=null;
            nextActorSnapshot=0;
        }

        void ClearOceanPredators()
        {
            for(int i=attackers.Count-1;i>=0;i--)
                if(attackers[i].data.ocean)RemoveOceanPredator(i,false,false);
            if(!DefenseActive)defenseActors.Clear();
            ResetOceanPopulation();
        }

        void TickOceanPredators(float dt)
        {
            if(DefenseActive || !reefState.Value.Active)return;
            oceanRandom??=MarineSpawn.NewStream(1907+depthTier);
            double now=DefenseClock;
            if(now>=nextActorSnapshot)
            {
                foreach(var card in defenseTuning.species)
                {
                    if(card==null || now<oceanArrival[(int)card.kind])continue;
                    oceanArrival[(int)card.kind]=now+2;
                    if(TryOceanArrival(card.kind,out var position))SpawnOceanPredator(card,position);
                }
                nextActorSnapshot=now+.1;
                PublishAttackers();
            }
            for(int i=attackers.Count-1;i>=0;i--)TickOceanPredator(i,dt);
        }

        bool TryOceanArrival(DefenseSpecies kind,out Vector3 position)
        {
            float spread=(float)oceanRandom.NextDouble()*26;
            float sector=(int)kind*72f+spread+(depthTier-1)*37f;
            var home=ExpeditionLayout.At(SpawnLayout?.anglerTerritories,0);
            for(int i=0;i<24;i++)
            {
                var heading=Quaternion.AngleAxis(sector+i*137.5f,Vector3.up)*Vector3.forward;
                var point=kind==DefenseSpecies.Remora && home && i<4
                    ?home.position+heading*(i*2f):DefenseCenter+heading*(23+i%4*6);
                if(!MarineSpawn.Floor(depthTier,point,out var ground))continue;
                point.y=Mathf.Clamp(DefenseCenter.y-4-i%3*2,ground.point.y+2.8f,
                    Mathf.Max(ground.point.y+2.8f,DefenseCenter.y+1.5f));
                if(!MarineSpawn.InOpenWater(depthTier,point,1.45f) ||
                    !OutsideAttackEntry(kind,point,heading,1.2f) || !ReefHabitats.CanArrive(point,7,10))continue;
                bool spaced=true;
                foreach(var a in attackers)
                    if((a.data.position-point).sqrMagnitude<81){spaced=false;break;}
                if(spaced){position=point;return true;}
            }
            position=default;
            return false;
        }

        DefenseAttacker SpawnOceanPredator(DefenseTuning.Species card,Vector3 point)
        {
            float scale=card.silhouetteScale*(card.kind==DefenseSpecies.Remora?.78f:1f);
            var heading=Vector3.ProjectOnPlane(DefenseCenter-point,Vector3.up).normalized;
            if(heading.sqrMagnitude<.01f)heading=Vector3.forward;
            var a=CreateAttacker(card,point,heading,scale,-1,0,0,card.health,Vector3.zero,true);
            oceanArrival[(int)card.kind]=double.PositiveInfinity;
            SetPose(a,AttackerPose.Approach,0);
            return a;
        }

        void TickOceanPredator(int index,float dt)
        {
            var a=attackers[index];
            a.life+=dt;
            if(a.hooks.Count>0 && TickDefenseHooks(index,a,dt))
            {
                if(a.data.victim>=0)TickOceanCapture(a,dt);
                return;
            }
            if(a.data.victim>=0){TickOceanCapture(a,dt);return;}
            if(a.oceanCatch.id>0)
            {
                Steer(a,a.goal,a.card.burstSpeed,dt);
                if(DefenseClock>=a.until)RemoveAttacker(index,false,true);
                return;
            }
            if(a.data.pose==AttackerPose.Retreat)
            {
                Steer(a,a.goal,a.card.kind==DefenseSpecies.Rammer?a.card.burstSpeed*.68f:a.card.speed,dt);
                if(DefenseClock>=a.until)SetPose(a,AttackerPose.Approach,0);
                return;
            }
            if(a.data.pose==AttackerPose.Stagger)
            {
                if(DefenseClock>=a.until)SetPose(a,AttackerPose.Approach,0);
                return;
            }
            if(a.data.pose==AttackerPose.Approach)
            {
                if(!EligibleVictim(a.target) || !CanPursue(a.target) ||
                    (a.target.transform.position-a.exit).sqrMagnitude>defenseTuning.oceanTerritoryRadius*defenseTuning.oceanTerritoryRadius)
                    a.target=null;
                if(!a.target && DefenseClock>=a.nextOceanThink)
                {
                    a.nextOceanThink=DefenseClock+.25;
                    float range=a.data.kind==DefenseSpecies.Abductor?SquidDetectionRange:defenseTuning.oceanHuntRadius;
                    var prey=ChooseDefenseVictim(a,range);
                    if(prey && (prey.transform.position-a.exit).sqrMagnitude<
                        defenseTuning.oceanTerritoryRadius*defenseTuning.oceanTerritoryRadius)a.target=prey;
                }
                if(!a.target)
                {
                    float turn=a.life*.24f+a.data.id;
                    var patrol=a.exit+new Vector3(Mathf.Cos(turn)*4,Mathf.Sin(turn*.57f)*.9f,Mathf.Sin(turn)*4);
                    bool lured=a.stockApproach.HasValue && DefenseClock<a.oceanLureUntil;
                    Steer(a,lured?a.stockApproach.Value:patrol,a.card.speed*(lured?.72f:.38f),dt);
                    return;
                }
            }
            TickOceanAttack(a,dt);
        }

        void TickOceanAttack(DefenseAttacker a,float dt)
        {
            var prey=a.target;
            if(!EligibleVictim(prey) && !(a.data.kind==DefenseSpecies.Rammer && a.data.pose==AttackerPose.Strike))
            {RetreatIntoOcean(a);return;}
            if(a.data.kind==DefenseSpecies.Abductor)
            {
                if(a.data.pose==AttackerPose.Approach)BeginTongueWindup(a,CaptiveChest(prey),dt);
                else TickTongue(a,dt);
                return;
            }
            Vector3 target=prey?CaptiveChest(prey):a.goal;
            if(a.data.pose==AttackerPose.Approach)
            {
                if(TryStalkerFlank(a))return;
                float trigger=a.data.kind==DefenseSpecies.Rammer?7f:3.2f;
                if((target-a.data.position).sqrMagnitude>trigger*trigger || !ClearDefenseLine(a.data.position,target,prey))
                {
                    if(a.data.kind==DefenseSpecies.Stalker && (target-a.data.position).sqrMagnitude>16)
                        target+=Vector3.Cross(Vector3.up,(target-a.data.position).normalized)*(a.data.id%2==0?1.6f:-1.6f);
                    Steer(a,target,a.card.speed,dt,prey:prey);
                    return;
                }
                a.goal=target;
                SetPose(a,AttackerPose.Windup,a.data.kind==DefenseSpecies.Remora?.17f:a.card.windup);
                return;
            }
            bool ram=a.data.kind==DefenseSpecies.Rammer;
            if(a.data.pose==AttackerPose.Windup)
            {
                if(!ram || a.until-DefenseClock>.36)a.goal=target;
                PrepareAttackStroke(a,a.goal,dt);
                if(DefenseClock<a.until)return;
                if(ram)
                {
                    Vector3 course=(a.goal-a.data.position).normalized;
                    if(course.sqrMagnitude<.01f)course=a.data.forward;
                    SetAttackerPosition(a,a.data.position,course);
                    a.goal+=course*defenseTuning.oceanRamRunout;
                }
                SetPose(a,AttackerPose.Strike,ram?(Vector3.Distance(a.data.position,a.goal)/a.card.burstSpeed+1):1.04f);
            }
            if(ram){TickOceanRam(a,dt);return;}
            float speed=a.data.kind==DefenseSpecies.Remora?defenseTuning.oceanRemoraLungeSpeed:a.card.burstSpeed;
            Steer(a,target,speed,dt,prey:prey);
            if((a.data.position-target).sqrMagnitude<=2.25f && ClearDefenseLine(a.data.position,target,prey))
            {
                if(a.data.kind==DefenseSpecies.Remora && CanSeatRemora(a,prey) && TryCapture(a,prey))
                {
                    SetPose(a,AttackerPose.Latch,0);
                    SetFaceLatch(a,prey);
                    return;
                }
                if(a.data.kind==DefenseSpecies.Thief && TryCapture(a,prey))
                {
                    a.goal=ThiefHideout(a);
                    return;
                }
                if(a.data.kind==DefenseSpecies.Stalker)
                {
                    prey.DamageFromCreature(a.card.diverDamage*a.data.scale);
                    prey.ApplyTetherMotion(a.data.forward*.52f);
                    RetreatIntoOcean(a);
                    return;
                }
            }
            if(DefenseClock>=a.until)RetreatIntoOcean(a);
        }

        void TickOceanRam(DefenseAttacker a,float dt)
        {
            var previous=a.data.position;
            var direction=a.data.forward;
            float speed=Mathf.MoveTowards(a.data.velocity.magnitude,a.card.burstSpeed,24*dt);
            float distance=Mathf.Min(speed*dt,Vector3.Distance(previous,a.goal));
            if(DefenseObstacle(previous,direction,distance+.05f,null,out var obstacle,passCrew:true))
                distance=Mathf.Clamp(obstacle.distance-.05f,0,distance);
            var next=previous+direction*distance;
            if(distance<.005f || !OutsideAttackEntry(a.data.kind,next,direction,a.data.scale))
            {RetreatIntoOcean(a);return;}
            a.data.velocity=(next-previous)/dt;
            SetAttackerPosition(a,next,direction);
            foreach(var diver in DiverMotor.ServerDivers)
            {
                if(!EligibleVictim(diver) || a.ramVictims.Contains(diver))continue;
                var chest=CaptiveChest(diver);
                float along=Mathf.Clamp(Vector3.Dot(chest-previous,direction),0,distance);
                if((previous+direction*along-chest).sqrMagnitude>1.35f)continue;
                a.ramVictims.Add(diver);
                diver.DamageFromCreature(a.card.diverDamage*a.data.scale);
                diver.ApplyTetherMotion(direction*.86f);
            }
            if((a.goal-next).sqrMagnitude<.3f || DefenseClock>=a.until)RetreatIntoOcean(a);
        }

        void RetreatIntoOcean(DefenseAttacker a)
        {
            if(a.data.kind!=DefenseSpecies.Rammer)a.target=null;
            a.baitId=0;
            a.goal=a.data.kind==DefenseSpecies.Rammer?a.data.position+a.data.forward*3:a.exit;
            SetPose(a,AttackerPose.Retreat,a.card.cooldown);
        }

        internal bool OceanAttackNear(Vector3 point)
        {
            foreach(var a in defenseActors)
                if(a.ocean && a.pose is (AttackerPose.Windup or AttackerPose.Strike or AttackerPose.Tongue) &&
                    (a.position-point).sqrMagnitude<Mathf.Pow(a.kind==DefenseSpecies.Abductor?SquidDetectionRange:defenseTuning.oceanHuntRadius,2))return true;
            return false;
        }

        internal bool OceanPredatorNear(Vector3 point,float radius)
        {
            if(state.Value.PredatorHealth>0 && (state.Value.PredatorPosition-point).sqrMagnitude<radius*radius)return true;
            foreach(var a in attackers)
                if(a.data.ocean && (a.data.position-point).sqrMagnitude<radius*radius)return true;
            return false;
        }

        void RemoveOceanPredator(int index,bool loot,bool fled,HarpoonTool catcher=null,
            Vector3? blastOrigin=null,float blastRadius=0)
        {
            var a=attackers[index];
            ReleaseVictim(a);
            ClearHooks(a,false);
            var world=RaidWorld.Instance;
            if(world && a.oceanCatch.id>0)world.FinishOceanBait(a.oceanCatch,a.data.position,fled);
            if(a.collider){a.collider.gameObject.SetActive(false);Destroy(a.collider.gameObject);}
            attackers.RemoveAt(index);
            oceanArrival[(int)a.data.kind]=DefenseClock+defenseTuning.oceanRespawnSeconds;
            if(world && loot)world.CreateDefenseCatch(a.data.kind,a.data.position,a.data.forward,catcher,blastOrigin,blastRadius);
        }
    }
}
