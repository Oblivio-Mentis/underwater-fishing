using System;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        readonly double[] oceanArrival = new double[Enum.GetValues(typeof(DefenseSpecies)).Length];
        System.Random oceanRandom;
        bool angryPatrols;

        void ResetOceanPopulation()
        {
            Array.Clear(oceanArrival,0,oceanArrival.Length);
            oceanRandom=null;
            angryPatrols=false;
            coverTier=0;
            nextBasePulse=nextPressureSurvey=0;
            baseArrivalsRemaining=0;
            isolatedIssued.Clear();
            nextActorSnapshot=0;
        }

        void ClearOceanPredators(bool keepReinforcements=false)
        {
            for(int i=attackers.Count-1;i>=0;i--)
                if(attackers[i].data.ocean && (!keepReinforcements || attackers[i].populationRole==PopulationRole.Habitat))
                    RemoveOceanPredator(i,false,false);
            if(!DefenseActive)defenseActors.Clear();
            ResetOceanPopulation();
        }

        void TickOceanPredators(float dt, ref ThreatSnapshot main)
        {
            if(!reefState.Value.Active)return;
            oceanRandom??=MarineSpawn.NewStream(1907+depthTier);
            double now=DefenseClock;
            var world = RaidWorld.Instance;
            bool angry = world.KrakenAngry;
            if (angry != angryPatrols)
            {
                angryPatrols = angry;
                var tuning = world.progression.manualFeeding;
                oceanArrival[(int)DefenseSpecies.Stalker] = now + tuning.moodArrivalDelay;
                oceanArrival[(int)DefenseSpecies.Rammer] = now + tuning.moodArrivalDelay;
            }
            bool publish=!DefenseActive && now>=nextActorSnapshot;
            if(publish)
            {
                RefreshLabAmbushes();
                foreach(var card in defenseTuning.species)
                {
                    if(card==null || now<oceanArrival[(int)card.kind] ||
                        card.kind==DefenseSpecies.Stalker && SpawnLayout?.anglerEnabled==false)continue;
                    if(OutdoorPatrolFull(card.kind))
                    {
                        oceanArrival[(int)card.kind]=double.PositiveInfinity;
                        continue;
                    }
                    oceanArrival[(int)card.kind]=now+2;
                    if(TryOceanArrival(card.kind,out var position))SpawnOceanPredator(card,position);
                }
            }
            if (publish) nextActorSnapshot = now + .1;
            for(int i=attackers.Count-1;i>=0;i--)
            {
                var actor = attackers[i];
                if (!actor.data.ocean) continue;
                if (!angryPatrols && actor.moodPatrol && !actor.fleeingOcean && actor.data.victim < 0 &&
                    !actor.target && actor.hooks.Count == 0 && actor.oceanCatch.id == 0)
                    FleeOcean(actor, actor.data.position);
                TickOceanPredator(i, dt, ref main);
            }
            if(publish)PublishAttackers();
        }

        Vector3 OceanSpawnHeading(Vector3 point)
        {
            var heading=Vector3.ProjectOnPlane(DefenseCenter-point,Vector3.up).normalized;
            return heading.sqrMagnitude<.01f?Vector3.forward:heading;
        }

        int BasePatrolCapacity(DefenseSpecies kind)
        {
            var coast=depthTier==1 ? Nereid.ProceduralReef.Active : null;
            return coast && coast.Layout!=null && RovesOcean(kind) ? Mathf.Clamp(coast.Tuning.roamingPacks,1,3) : 1;
        }

        int OutdoorPatrolCount(DefenseSpecies kind)
        {
            int count=0;
            foreach(var actor in attackers)
                if(actor.data.ocean && actor.populationRole==PopulationRole.Habitat && actor.labRoom==null && actor.data.kind==kind)
                    count++;
            return count;
        }

        bool OutdoorPatrolFull(DefenseSpecies kind)
        {
            int capacity = BasePatrolCapacity(kind);
            if (angryPatrols)
            {
                int bonus = RaidWorld.Instance.progression.manualFeeding.extraPatrols;
                if ((kind == DefenseSpecies.Stalker && bonus >= 1) || (kind == DefenseSpecies.Rammer && bonus >= 2))
                    capacity++;
            }
            return OutdoorPatrolCount(kind) >= capacity;
        }

        DefenseAttacker SpawnOceanPredator(DefenseTuning.Species card,Vector3 point,PopulationRole role=PopulationRole.Habitat)
        {
            bool bonus = angryPatrols && role == PopulationRole.Habitat && OutdoorPatrolCount(card.kind) >= BasePatrolCapacity(card.kind);
            float scale=OceanScale(card);
            var a=CreateAttacker(card,point,OceanSpawnHeading(point),scale,-1,0,0,card.health,Vector3.zero,true);
            a.populationRole=role;
            a.moodPatrol=bonus;
            a.patrolPoint=a.previousPatrol=a.patrolLegStart=point;
            if(role==PopulationRole.Habitat)
                oceanArrival[(int)card.kind]=OutdoorPatrolFull(card.kind) ? double.PositiveInfinity : DefenseClock+9;
            SetPose(a,AttackerPose.Approach,0);
            return a;
        }

        void TickOceanPredator(int index,float dt,ref ThreatSnapshot main)
        {
            var a=attackers[index];
            a.life+=dt;
            if(a.hooks.Count>0 && TickDefenseHooks(index,a,dt))
            {
                if(a.data.victim>=0)TickOceanCapture(a,dt);
                return;
            }
            if(TickLabAmbush(a,dt,ref main))return;
            if(a.fleeingOcean){TickDefenseEscape(index,a,dt,false);return;}
            if(a.data.victim>=0){TickOceanCapture(a,dt);return;}
            if(a.populationRole==PopulationRole.Isolated && !RaidHuntsOutliers && a.oceanCatch.id==0 &&
                !a.target && !OffshoreEncounterInRange(a.data.position))
            {
                FleeOcean(a,a.target?CaptiveChest(a.target):a.exit);
                return;
            }
            if(a.oceanCatch.id>0)
            {
                Steer(a,a.goal,a.card.burstSpeed,dt);
                if(DefenseClock>=a.until)RemoveAttacker(index,false,true);
                return;
            }
            if(a.data.pose==AttackerPose.Retreat)
            {
                if(a.ramTurning){TickRamTurn(a,dt);return;}
                Steer(a,a.goal,a.card.kind==DefenseSpecies.Rammer?a.card.burstSpeed*.68f:a.card.speed,dt);
                if(DefenseClock>=a.until)SetPose(a,AttackerPose.Approach,0);
                return;
            }
            if(a.data.pose==AttackerPose.Stagger)
            {
                if(a.data.kind==DefenseSpecies.Rammer && DefenseClock>=a.until){FinishRamPass(a);return;}
                if(DefenseClock>=a.until)SetPose(a,AttackerPose.Approach,0);
                return;
            }
            if(a.data.pose==AttackerPose.Approach)
            {
                if(!OceanQuarryInReach(a,a.target))a.target=null;
                if(!a.target && DefenseClock>=a.nextOceanThink)
                {
                    a.nextOceanThink=DefenseClock+.25;
                    float range=a.data.kind switch {DefenseSpecies.Abductor=>SquidDetectionRange,
                        DefenseSpecies.Remora=>defenseTuning.remoraSightRange,DefenseSpecies.Stalker=>defenseTuning.oceanHuntRadius+4,_=>defenseTuning.oceanHuntRadius};
                    a.target=ChooseDefenseVictim(a,range);
                    if(a.target)
                    {
                        a.ramRetried=false;
                        a.orbitUntil=0;
                        if(a.data.kind is DefenseSpecies.Stalker or DefenseSpecies.Rammer &&
                            oceanRandom.NextDouble()<defenseTuning.oceanFlankChance)
                        {
                            a.orbitUntil=DefenseClock+4+3*oceanRandom.NextDouble();
                            a.orbitSign=oceanRandom.Next(2)==0?-1:1;
                        }
                    }
                }
                if(!a.target)
                {
                    bool lured=a.stockApproach.HasValue && DefenseClock<a.oceanLureUntil;
                    if(lured)Steer(a,a.stockApproach.Value,a.card.speed*.72f,dt);
                    else TickOceanPatrol(a,dt);
                    return;
                }
            }
            TickOceanAttack(a,dt,ref main);
        }

        static bool OffshoreEncounterInRange(Vector3 position)
        {
            foreach(var diver in DiverMotor.ServerDivers)
                if(diver && !diver.IsDead && !diver.IsInside &&
                    (diver.transform.position-position).sqrMagnitude<=OutlierPackRadius*OutlierPackRadius)return true;
            return false;
        }

        void TickOceanAttack(DefenseAttacker a,float dt,ref ThreatSnapshot main)
        {
            var prey=a.target;
            if(!OceanQuarryInReach(a,prey) &&
                !(a.data.kind==DefenseSpecies.Rammer && a.data.pose==AttackerPose.Strike))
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
                if(a.data.kind is DefenseSpecies.Stalker or DefenseSpecies.Rammer)
                {
                    if((a.data.position-target).sqrMagnitude<100 && ClearDefenseLine(a.data.position,target,prey))
                        WarnOceanPrey(a);
                    if(OrbitPrey(a,target,dt))return;
                }
                if(a.data.kind==DefenseSpecies.Remora && SwimRemoraArc(a,prey,dt))return;
                float trigger=a.data.kind==DefenseSpecies.Rammer?9f:a.data.kind==DefenseSpecies.Stalker?4.1f:3.2f;
                if((target-a.data.position).sqrMagnitude>trigger*trigger || !ClearDefenseLine(a.data.position,target,prey))
                {
                    if(a.data.kind==DefenseSpecies.Stalker && (target-a.data.position).sqrMagnitude>16)
                        target+=Vector3.Cross(Vector3.up,(target-a.data.position).normalized)*(a.data.id%2==0?1.6f:-1.6f);
                    Steer(a,target,a.card.speed,dt,prey:prey);
                    return;
                }
                a.goal=target;
                SetPose(a,AttackerPose.Windup,a.card.DiverWindup);
                a.until=System.Math.Max(a.until,a.warnedUntil);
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
                    if(!SetAttackerPosition(a,a.data.position,course)){RetreatIntoOcean(a);return;}
                    a.goal+=course*defenseTuning.oceanRamRunout;
                }
                SetPose(a,AttackerPose.Strike,ram?Vector3.Distance(a.data.position,a.goal)/defenseTuning.oceanRamSpeed+1.1f:1.04f);
            }
            if(ram){TickOceanRam(a,dt);return;}
            Vector3 from=a.data.position;
            float speed=a.data.kind==DefenseSpecies.Remora?defenseTuning.oceanRemoraLungeSpeed:a.card.burstSpeed;
            Steer(a,target,speed,dt,prey:prey);
            float biteReach=a.data.kind==DefenseSpecies.Remora?1.5f:Mathf.Max(1.5f,1.36f*a.data.scale);
            if((a.data.position-target).sqrMagnitude<=biteReach*biteReach && ClearDefenseLine(a.data.position,target,prey) &&
                SquidScenery.ClearTube(a.data.position,target,.18f))
            {
                if(a.data.kind==DefenseSpecies.Remora && CanSeatRemora(a,prey) && TryCapture(a,prey))
                {
                    SetPose(a,AttackerPose.Latch,0);
                    SetFaceLatch(a,prey);
                    MarkPredatorContact(a,target);
                    return;
                }
                if(a.data.kind==DefenseSpecies.Thief && TryCapture(a,prey))
                {
                    a.goal=ThiefHideout(a);
                    return;
                }
                if(a.data.kind==DefenseSpecies.Stalker)
                {
                    MarkPredatorContact(a,target);
                    main.BiteSequence++;
                    main.BiteVictim = prey.OwnerId;
                    main.BiteDirection = a.data.forward;
                    if(TryHunterLabCarry(a,prey))return;
                    HitDiver(a,prey,a.data.forward*2.7f+Vector3.up*.45f,from);
                    var side=Vector3.Cross(Vector3.up,a.data.forward)*(a.data.id%2==0?1:-1);
                    a.goal=a.data.position+side*5+a.data.forward*3+Vector3.up*.5f;
                    SetPose(a,AttackerPose.Retreat,2.15f);
                    return;
                }
            }
            if(DefenseClock>=a.until)RetreatIntoOcean(a);
        }

        void TickOceanRam(DefenseAttacker a,float dt)
        {
            if(!AdvanceRam(a,defenseTuning.oceanRamSpeed,dt,out var previous,out float distance))
            {StopRamAtWall(a);return;}
            foreach(var diver in DiverMotor.ServerDivers)
                if(OceanQuarryInReach(a,diver) && !a.ramVictims.Contains(diver) && RamTouches(a,diver,previous,distance))
                    LandRam(a,diver,previous);
            if((a.goal-a.data.position).sqrMagnitude<.3f || DefenseClock>=a.until)FinishRamPass(a);
        }

        bool AdvanceRam(DefenseAttacker a,float topSpeed,float dt,out Vector3 previous,out float distance)
        {
            previous=a.data.position;
            var direction=a.data.forward;
            float speed=Mathf.MoveTowards(a.data.velocity.magnitude,topSpeed,48*dt);
            distance=Mathf.Min(speed*dt,Vector3.Distance(previous,a.goal));
            if(DefenseObstacle(previous,direction,distance+.05f,null,out var obstacle,passCrew:true))
                distance=Mathf.Clamp(obstacle.distance-.05f,0,distance);
            var next=previous+direction*distance;
            if(distance<.005f || !OutsideAttackEntry(a.data.kind,next,direction,a.data.scale))
                return false;
            a.data.velocity=(next-previous)/dt;
            return SetAttackerPosition(a,next,direction);
        }

        bool RamTouches(DefenseAttacker a,DiverMotor diver,Vector3 previous,float distance)
        {
            var chest=CaptiveChest(diver);
            var direction=a.data.forward;
            float along=Mathf.Clamp(Vector3.Dot(chest-previous,direction),0,distance+a.data.scale*.68f);
            float width=Mathf.Max(1.12f,.76f*a.data.scale);
            return (previous+direction*along-chest).sqrMagnitude<width*width && ClearDefenseLine(previous,chest,diver) &&
                SquidScenery.ClearTube(previous,chest,.16f);
        }

        void LandRam(DefenseAttacker a,DiverMotor diver,Vector3 from)
        {
            a.ramVictims.Add(diver);
            MarkPredatorContact(a,CaptiveChest(diver));
            HitDiver(a,diver,a.data.forward*defenseTuning.ramImpulse+Vector3.up*1.65f,from);
        }

        static float DiverImpactDamage(DefenseAttacker a) => a.card.diverDamage*a.combatScale;

        static void MarkPredatorContact(DefenseAttacker a,Vector3 position)
        {
            a.data.contactSerial++;
            a.data.impactWorld=position;
        }

        void RetreatIntoOcean(DefenseAttacker a)
        {
            if(a.data.kind!=DefenseSpecies.Rammer)a.target=null;
            a.baitId=0;
            a.goal=a.data.kind==DefenseSpecies.Rammer?a.data.position+a.data.forward*3:a.exit;
            SetPose(a,AttackerPose.Retreat,a.card.cooldown);
        }

        bool TryGetOceanStalker(out AttackerSnapshot stalker)
        {
            foreach (var actor in defenseActors)
                if (actor.ocean && actor.kind == DefenseSpecies.Stalker)
                {
                    stalker = actor;
                    return true;
                }
            stalker = default;
            return false;
        }

        static bool OceanThreatening(AttackerSnapshot actor) =>
            actor.pose is AttackerPose.Windup or AttackerPose.Strike or AttackerPose.Tongue || actor.victim >= 0;

        internal bool OceanAttackNear(Vector3 point,int owner=-1)
        {
            foreach(var a in defenseActors)
                if(a.ocean && (owner>=0 && a.huntedOwnerPlusOne==owner+1 || OceanThreatening(a) &&
                    (a.position-point).sqrMagnitude<Mathf.Pow(a.kind==DefenseSpecies.Abductor?SquidDetectionRange:defenseTuning.oceanHuntRadius,2)))return true;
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
            if(a.populationRole==PopulationRole.Habitat && !RetireLabAmbush(a))oceanArrival[(int)a.data.kind]=DefenseClock+defenseTuning.oceanRespawnSeconds;
            if(world && loot)world.CreateDefenseCatch(a.data.kind,a.data.position,a.data.forward,catcher,blastOrigin,blastRadius);
        }
    }
}
