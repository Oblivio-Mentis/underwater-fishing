using System.Collections.Generic;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        readonly RaycastHit[] pursuitSurfaceHits=new RaycastHit[16];
        readonly Collider[] pursuitOverlaps=new Collider[16];
        sealed class DefenseHook
        {
            public HarpoonTool tool;
            public FishingLine line;
            public HarpoonContact contact;
            public float obstructed, tension;
            public Vector3 anchor;
            public float distance;
        }

        sealed class DefenseAttacker
        {
            public AttackerSnapshot data;
            public DefenseTuning.Species card;
            public World.RoomPlan labRoom;
            public World.DungeonPlan labStation;
            public Vector3[] carryRoute;
            public int carryLeg;
            public float carryBestDistance, carryStall;
            public Vector3 labPerch, labHeading;
            public double labShiftAt;
            public int labSocket, labCornerLayout;
            public int cost;
            public PopulationRole populationRole;
            public float combatScale;
            public float vitality, progress, windAim, latchTick, life, rescuePull, gripObstruction;
            public float captureDistance, patrolStall, fleeStall;
            public double until, nextRoute, captureUntil, captureStarted, recoilUntil, nextFleeSearch, nextSightTest, unseenSince=-1;
            public bool hasFleeRoute;
            public double backingUntil;
            public bool counter, attached, ramHit, breachPursuit, breachPursuitUsed,seekingStock;
            public bool sortieMember,finishedPass,openArrivalLane;
            public float arrivalBank;
            public int sortieRank;
            public Vector3 sortieBearing, ramContact, ramGate, ramLastPosition;
            public double nextRamCheck;
            public bool ramGateReached;
            public Vector3 latchMotionSample, latchMotionFacing, latchTurnout, rejectedLatch, latchStagingGate;
            public double latchSampleAt, latchSearchAt, nextLatchStaging, turnoutUntil, latchUnavailableAt=-1;
            public bool abandonedLatch;
            public Vector3[] latchPath;
            public int latchLeg, latchLegCount;
            public bool latchBackout;
            public Vector3 goal, waypoint, pathGoal, exit, fleeGoal;
            public Vector3? stockApproach;
            public bool moodPatrol;
            public DiverMotor target;
            public List<CatchItem> haul;
            public int fishToSnatch;
            public Vector3 stockPickup;
            public CapsuleCollider collider;
            public Collider[] hitShapes;
            public CharacterController captiveController;
            public readonly List<DefenseHook> hooks=new(4);
            public FishFightBrain fight;
            public Vector3 lineRunHeading;
            public double nextFightDeflection;
            public double nextOceanThink, oceanLureUntil, quarryLastSeen;
            public double nextFlank;
            public double orbitUntil, nextDodge, nextGrowl, warnedUntil;
            public float orbitSign;
            public Vector3 fleeOrigin, turnFrom, turnControl, turnEnd;
            public bool fleeingOcean, ramTurning, ramRetried;
            public Vector3 patrolPoint, previousPatrol, patrolHeading, patrolLegStart;
            public double patrolUntil, nextPatrolPick, counterAt;
            public bool patrolRecovering;
            public DiverMotor hookCounterTarget;
            public bool hookCounter;
            public bool flankingDiver;
            public Vector3? faceDamageSource;
            public long baitId;
            public DroppedItem oceanCatch;
            public HashSet<DiverMotor> ramVictims;
            public readonly List<CharacterController> passControllers=new();
        }

        bool TrySpawnAttacker(DefenseTuning.Species card,Vector3 point,int slot,int group,bool large)
        {
            float size=Mathf.Lerp(defenseTuning.small,defenseTuning.large,(float)raidRandom.NextDouble());
            if(large || AvailableBudget()>=card.cost+1 && activeRaid.budget>17 && raidRandom.NextDouble()<defenseTuning.titanChance)
                size=defenseTuning.large*1.16f;
            var swimmer=slot>=0?SampleDefenseSlot(slot):default;
            Vector3 heading=slot>=0?swimmer.Forward:(DefenseCenter-point).normalized;
            float scale=slot>=0?swimmer.Scale:size*card.silhouetteScale*DefenseAtmosphereView.Stock.bodyScale;
            // A remora must be able to pivot into its shield approach immediately.
            // Authored fallback lanes were checked with a nominal, rather than rolled, scale.
            if(card.kind==DefenseSpecies.Remora && !OutsideAttackEntry(card.kind,point,heading,scale))return false;
            if(card.kind==DefenseSpecies.Abductor && !SquidSpawnClear(point,heading,scale) ||
                !SquidScenery.PredatorFits(card.kind,point,Quaternion.LookRotation(heading),scale))return false;
            // Especially at the plated fore and aft joins, an empty position and a
            // clear centre-line ray can lead into a pocket with no wet exit for this body.
            DefenseAttacker plan=null;
            if(card.kind==DefenseSpecies.Remora)
            {
                plan=new DefenseAttacker{card=card,data=new AttackerSnapshot{kind=card.kind,position=point,forward=heading,scale=scale}};
                FreeLatchPoint(plan);
                if(plan.data.shieldContact==Vector3.zero)return false;
            }
            int cost=card.cost+(size>defenseTuning.large && AvailableBudget()>card.cost?1:0);
            var actor=CreateAttacker(card,point,heading,scale,slot,group,cost,card.health*size,
                slot>=0?swimmer.Velocity:Vector3.zero,false);
            if(plan!=null)
            {
                actor.latchPath=plan.latchPath;
                actor.latchLegCount=plan.latchLegCount;
                actor.latchBackout=plan.latchBackout;
                actor.data.shieldContact=plan.data.shieldContact;
            }
            var s=Defense;
            if(slot>=0)s.promoted|=1UL<<slot;
            if(group>0)
            {
                if(!s.waveTelemetryValid || s.wave!=group){s.wave=group;s.waveTotal=0;s.waveRemaining=0;}
                s.waveTelemetryValid=true;
                s.waveTotal++;
                s.waveRemaining++;
            }
            defenseState.Value=s;
            return true;
        }

        DefenseAttacker CreateAttacker(DefenseTuning.Species card,Vector3 point,Vector3 heading,float scale,
            int slot,int group,int cost,float vitality,Vector3 velocity,bool ocean)
        {
            var go=new GameObject(ocean?"Ocean predator":"Defense target");
            go.transform.SetParent(transform,true);
            go.transform.position=point;
            go.layer=Mathf.Max(0,RaiderLayer);
            var hit=go.AddComponent<CapsuleCollider>();
            hit.direction=2;
            hit.radius=card.kind switch {DefenseSpecies.Rammer=>.60f,DefenseSpecies.Abductor=>.72f,_=>.47f};
            hit.height=card.kind switch {DefenseSpecies.Remora=>2.47f,DefenseSpecies.Stalker=>2.86f,DefenseSpecies.Abductor=>3.75f,_=>2.56f};
            if(card.kind==DefenseSpecies.Abductor)hit.center=new Vector3(0,.10f,-.46f);
            if(card.kind is DefenseSpecies.Abductor or DefenseSpecies.Rammer)
            {
                var fins=go.AddComponent<CapsuleCollider>();
                fins.direction=0;
                fins.height=card.kind==DefenseSpecies.Abductor?2.18f:1.66f;
                fins.radius=card.kind==DefenseSpecies.Abductor?.23f:.26f;
                fins.center=new Vector3(0,card.kind==DefenseSpecies.Abductor?.04f:-.14f,-.23f);
            }
            var a=new DefenseAttacker {
                data=new AttackerSnapshot{id=++actorSerial,kind=card.kind,position=point,
                    forward=heading,
                    velocity=velocity,
                    scale=scale,
                    slot=slot,victim=-1,group=group,ocean=ocean,remoraPullOwner=-1},
                card=card,cost=cost,combatScale=scale/(ocean?DefenseAtmosphereView.PredatorGrowth(card.kind):DefenseAtmosphereView.Stock.bodyScale),
                vitality=vitality,collider=hit,exit=point,
                hitShapes=go.GetComponents<Collider>(),
                ramVictims=card.kind==DefenseSpecies.Rammer?new HashSet<DiverMotor>():null
            };
            go.transform.localScale=Vector3.one*a.data.scale;
            go.transform.rotation=Quaternion.LookRotation(a.data.forward);
            attackers.Add(a);
            return a;
        }

        void SetPose(DefenseAttacker a,AttackerPose pose,float seconds)
        {
            if(a.data.ocean && a.data.kind==DefenseSpecies.Rammer)
            {
                if(pose==AttackerPose.Strike && a.data.pose!=pose)
                {
                    foreach(var diver in DiverMotor.ServerDivers)
                        if(diver && diver.TryGetComponent<CharacterController>(out var controller) && controller.enabled &&
                            !Physics.GetIgnoreCollision(controller,a.collider))
                        {
                            foreach(var shape in a.hitShapes)Physics.IgnoreCollision(controller,shape,true);
                            a.passControllers.Add(controller);
                        }
                }
                else if(pose!=AttackerPose.Strike && a.passControllers.Count>0)
                {
                    foreach(var controller in a.passControllers)
                        if(controller && controller.enabled)
                            foreach(var shape in a.hitShapes)Physics.IgnoreCollision(controller,shape,false);
                    a.passControllers.Clear();
                }
            }
            a.data.pose=pose;
            a.flankingDiver=false;
            a.data.poseAt=DefenseClock;
            if(pose==AttackerPose.Strike){a.ramHit=false;a.ramVictims?.Clear();}
            if(pose==AttackerPose.Approach)a.data.tongueAim=default;
            if(!a.attached && pose is (AttackerPose.Approach or AttackerPose.Retreat or AttackerPose.Stagger))
                a.data.shieldContact=default;
            a.until=DefenseClock+seconds;
            a.nextRoute=0;
        }

        bool EligibleVictim(DiverMotor diver, bool ocean=false) =>
            diver && diver.IsServerInitialized && !diver.IsDead && !diver.IsInside && !diver.IsHelpless &&
            !diver.IsTrapped && !diver.IsHiddenFromPredators && (ocean || !diver.CheatNoclip);

        float RaidSearchRadius=>Mathf.Max(defenseTuning.squidTongueRange*2.8f,DefenseAtmosphereView.Stock.orbitRadius*1.25f);

        bool ExposedDiver(DiverMotor diver)=>EligibleVictim(diver) && !ReefHabitats.InShelter(CaptiveChest(diver)) &&
            !ShieldContains(CaptiveChest(diver)) && MarineSpawn.WithinExpedition(diver.transform.position);

        bool ExposedDefenseDiver(DiverMotor diver)=>ExposedDiver(diver) && !InOffshoreWaters(diver);

        DiverMotor ExposedCrewNear(Vector3 from)
        {
            DiverMotor best=null;
            float nearest=float.PositiveInfinity;
            foreach(var diver in DiverMotor.ServerDivers)
            {
                if(!ExposedDefenseDiver(diver) || !diver.CanBeRaidCaptive)continue;
                float distance=(diver.transform.position-from).sqrMagnitude;
                if(distance<nearest){nearest=distance;best=diver;}
            }
            return best;
        }

        bool IsPursuingExposedDiver(DefenseAttacker a)=>a.sortieMember && !a.finishedPass && a.hooks.Count==0 &&
            a.data.kind is (DefenseSpecies.Abductor or DefenseSpecies.Stalker) &&
            a.data.pose is (AttackerPose.Approach or AttackerPose.Windup or AttackerPose.Tongue or AttackerPose.Strike) &&
            ExposedDefenseDiver(a.target);

        DiverMotor ChooseDefenseVictim(DefenseAttacker a,float range)
        {
            DiverMotor choice=null;
            float best=range;
            foreach(var diver in DiverMotor.ServerDivers)
            {
                if(!EligibleVictim(diver,a.data.ocean) || (a.data.kind==DefenseSpecies.Abductor ||
                    a.data.ocean && a.data.kind is (DefenseSpecies.Remora or DefenseSpecies.Thief)) && !diver.CanBeRaidCaptive)continue;
                Vector3 point=diver.transform.position+Vector3.up*.55f;
                float score=Vector3.Distance(a.data.position,point);
                if(a.data.ocean && (score>range || !OceanQuarryInReach(a,diver)) ||
                    a.sortieMember && (score>range || !ExposedDefenseDiver(diver) || !TongueOutsideShield(a.data.position,point)))continue;
                if(a.data.kind==DefenseSpecies.Stalker || a.data.kind==DefenseSpecies.Abductor)
                {
                    var tool=diver.GetComponent<HarpoonTool>();
                    if(tool && (tool.HookedFish || tool.HasDefenseLine))score*=.67f;
                    if(Vector3.Dot(diver.AimDirection,(a.data.position-point).normalized)<.30f)score*=.79f;
                }
                if(score>=best || !ClearDefenseLine(a.data.position,point,diver))continue;
                best=score;choice=diver;
            }
            return choice;
        }

        bool ClearDefenseLine(Vector3 from,Vector3 to,DiverMotor endpoint=null)
        {
            var leg=to-from;
            float reach=leg.magnitude-.42f;
            if(reach<=0)return true;
            if(!endpoint)return !Physics.Raycast(from,leg.normalized,reach,obstacleMask,QueryTriggerInteraction.Ignore);
            int count=Physics.RaycastNonAlloc(from,leg.normalized,pursuitSurfaceHits,reach,obstacleMask,QueryTriggerInteraction.Ignore);
            if(count==pursuitSurfaceHits.Length)return false;
            for(int i=0;i<count;i++)
            {
                var collider=pursuitSurfaceHits[i].collider;
                if(collider.GetComponentInParent<DiverMotor>()!=endpoint && !collider.GetComponentInParent<FishActor>())return false;
            }
            return true;
        }

        bool DefensePathClear(Vector3 from,Vector3 to,DiverMotor prey=null,bool ignoreSwimmers=false)
        {
            var leg=to-from;
            if(leg.sqrMagnitude<.015f)return true;
            int steps=Mathf.Max(1,Mathf.CeilToInt(leg.magnitude/1.2f));
            var vessel=NereidVessel.Active;
            if(vessel)for(int i=1;i<=steps;i++)if(vessel.ContainsSealed(from+leg*((float)i/steps)))return false;
            return !DefenseObstacle(from,leg.normalized,leg.magnitude,prey,out _,passCrew:ignoreSwimmers);
        }

        bool DefenseObstacle(Vector3 from,Vector3 direction,float distance,DiverMotor prey,out RaycastHit nearest,bool passCrew=false)
        {
            var radius=defenseTuning.sceneryClearance;
            if(!prey && !passCrew)return Physics.SphereCast(from,radius,direction,out nearest,distance,obstacleMask,QueryTriggerInteraction.Ignore);
            int count=Physics.SphereCastNonAlloc(from,radius,direction,pursuitSurfaceHits,distance,obstacleMask,QueryTriggerInteraction.Ignore);
            if(count==pursuitSurfaceHits.Length)
                return Physics.SphereCast(from,radius,direction,out nearest,distance,obstacleMask,QueryTriggerInteraction.Ignore);
            nearest=default;
            float closest=float.PositiveInfinity;
            for(int i=0;i<count;i++)
            {
                var hit=pursuitSurfaceHits[i];
                if(hit.distance>=closest)continue;
                var diver=hit.collider.GetComponentInParent<DiverMotor>();
                if(diver && (passCrew || diver==prey) || hit.collider.GetComponentInParent<FishActor>())continue;
                closest=hit.distance;
                nearest=hit;
            }
            return nearest.collider;
        }

        bool DefenseOccupied(Vector3 point,DiverMotor prey,bool ignoreSwimmers=false)
        {
            float radius=defenseTuning.sceneryClearance;
            if(!prey && !ignoreSwimmers)return Physics.CheckSphere(point,radius,obstacleMask,QueryTriggerInteraction.Ignore);
            int count=Physics.OverlapSphereNonAlloc(point,radius,pursuitOverlaps,obstacleMask,QueryTriggerInteraction.Ignore);
            if(count==pursuitOverlaps.Length)return true;
            for(int i=0;i<count;i++)
            {
                var shape=pursuitOverlaps[i];
                var diver=shape.GetComponentInParent<DiverMotor>();
                if(diver && (diver==prey || ignoreSwimmers) || ignoreSwimmers && shape.GetComponentInParent<FishActor>())continue;
                return true;
            }
            return false;
        }

        bool DefenseSwimLegClear(Vector3 from,Vector3 to,DiverMotor prey,DefenseAttacker actor,bool ignoreSwimmers=false)
        {
            var leg=to-from;
            if(actor!=null && !actor.data.ocean && actor.data.kind==DefenseSpecies.Remora && !Defense.breached && leg.sqrMagnitude>.001f)
                return DefensePathClear(from,to,prey,ignoreSwimmers) &&
                    ClearPatrolLeg(actor.data.kind,from,to,leg.normalized,actor.data.scale);
            return (actor==null || !actor.data.ocean || MarineSpawn.WithinExpedition(to,actor.data.scale)) &&
                DefensePathClear(from,to,prey,ignoreSwimmers) && (actor==null || leg.sqrMagnitude<=.001f ||
                SquidScenery.PredatorFits(actor.data.kind,to,Quaternion.LookRotation(leg),actor.data.scale,leg));
        }

        bool FindPath(Vector3 from,Vector3 goal,out Vector3 next,DiverMotor prey=null,DefenseAttacker actor=null)
        {
            if(DefenseSwimLegClear(from,goal,prey,actor)){next=goal;return true;}
            var heading=(goal-from).normalized;
            for(int i=0;i<12;i++)
            {
                float angle=(i%6/2+1)*49*(i%2==0?1:-1);
                var detour=from+Quaternion.AngleAxis(angle,Vector3.up)*heading*(i<6?5f:3.4f)+
                    Vector3.up*(i<6?.65f:2.4f);
                if(DefenseSwimLegClear(from,detour,prey,actor) && MarineSpawn.Floor(depthTier,detour,out var bed) &&
                    detour.y>bed.point.y+defenseTuning.sceneryClearance)
                {next=detour;return true;}
            }
            next=from;return false;
        }

        // Measured from the head silhouette of the swimming meshes. MouthSocket sits inside the jaw.
        static Vector3 ShieldSnout(DefenseSpecies kind)
        {
            var rig=DefenseCreatureAssets.Rig(kind);
            if(rig)return rig.nose;
            return kind switch {
            DefenseSpecies.Rammer=>new(-.053f,-.018f,1.160f),
            DefenseSpecies.Remora=>new(.269f,-.245f,1.025f),
            DefenseSpecies.Thief=>new(.010f,-.212f,1.155f),
            DefenseSpecies.Abductor=>new(.413f,.147f,1.855f),
            _=>new(-.073f,.350f,1.275f)
            };
        }

        Vector3 ContactPosition(AttackerSnapshot actor,Vector3 point,out Vector3 outward)
        {
            if(fieldView)point=fieldView.ContactFrame(point,out outward);
            else outward=(point-DefenseCenter).normalized;
            return point+outward*.042f-Quaternion.LookRotation(-outward)*(ShieldSnout(actor.kind)*actor.scale);
        }

        bool FitsOutsideShield(AttackerSnapshot actor,Vector3 position,Quaternion rotation)
        {
            if(!fieldView || Defense.breached)return !ShieldContains(position);
            var nose=ShieldSnout(actor.kind)*actor.scale;
            var fore=position+rotation*nose;
            float beam=actor.scale*(actor.kind==DefenseSpecies.Abductor?.98f:.53f);
            float keel=actor.scale*(actor.kind==DefenseSpecies.Abductor?.61f:.37f);
            Vector3 side=rotation*Vector3.right*beam;
            Vector3 height=rotation*Vector3.up*keel;
            Vector3 cheek=Vector3.Lerp(position,fore,.62f);
            Vector3 tail=position-rotation*Vector3.forward*(1.22f*actor.scale);
            return !fieldView.ContainsWorld(position) && !fieldView.ContainsWorld(fore) &&
                !fieldView.ContainsWorld(cheek+side*.63f) && !fieldView.ContainsWorld(cheek-side*.63f) &&
                !fieldView.ContainsWorld(position+side) && !fieldView.ContainsWorld(position-side) &&
                !fieldView.ContainsWorld(position+height) && !fieldView.ContainsWorld(position-height) &&
                !fieldView.ContainsWorld(tail) && !fieldView.ContainsWorld(tail+side*.40f) &&
                !fieldView.ContainsWorld(tail-side*.40f);
        }

        bool OutsideAttackEntry(DefenseSpecies kind,Vector3 position,Vector3 direction,float scale)
        {
            if(direction.sqrMagnitude<.0001f)return false;
            var ship=NereidVessel.Active;
            float hullScale=scale*(kind==DefenseSpecies.Abductor?1.3f:1);
            return (!ship || ship.OutsideDefenseHull(position,direction,hullScale)) &&
                FitsOutsideShield(new AttackerSnapshot{kind=kind,scale=scale},position,Quaternion.LookRotation(direction));
        }

        static float SwimmingAcceleration(DefenseSpecies kind)=>kind switch {
            DefenseSpecies.Rammer=>10.8f,
            DefenseSpecies.Remora=>10.7f,
            DefenseSpecies.Thief=>14.5f,
            DefenseSpecies.Abductor=>8.9f,
            _=>13.0f
        };

        bool SetAttackerPosition(DefenseAttacker a,Vector3 position,Vector3 facing)
        {
            var rotation=Quaternion.LookRotation(facing);
            if(a.data.ocean && !MarineSpawn.WithinExpedition(position,a.data.scale) ||
                !SquidScenery.PredatorFits(a.data.kind,position,rotation,a.data.scale,position-a.data.position))
            {
                a.data.velocity=Vector3.zero;
                a.nextRoute=0;
                return false;
            }
            a.data.position=position;
            a.data.forward=facing;
            a.collider.transform.SetPositionAndRotation(position,rotation);
            return true;
        }

        // Open-water arrivals pay for a change of depth with a longer swimming arc.
        // Terminal runs and authoritatively planned remora socket corridors own their heading.
        static float ArrivalSlope(DefenseSpecies kind)=>kind switch {
            DefenseSpecies.Rammer=>.53f,
            DefenseSpecies.Thief=>.39f,
            DefenseSpecies.Abductor=>.34f,
            _=>.47f
        };

        bool TryBankedArrival(DefenseAttacker a,Vector3 goal,DiverMotor prey,out Vector3 waypoint)
        {
            Vector3 from=a.data.position,offset=goal-from;
            Vector3 flat=Vector3.ProjectOnPlane(offset,Vector3.up);
            float horizontal=flat.magnitude,vertical=Mathf.Abs(offset.y),slope=ArrivalSlope(a.data.kind);
            waypoint=default;
            if(vertical<=Mathf.Max(2.0f,horizontal*slope))return false;

            Vector3 radial=horizontal>.15f?flat/horizontal:-a.sortieBearing;
            if(radial.sqrMagnitude<.5f)return false;
            Vector3 tangent=Vector3.Cross(Vector3.up,radial);
            if(a.arrivalBank==0)
            {
                float entryTurn=Vector3.Dot(a.data.forward,tangent);
                a.arrivalBank=Mathf.Abs(entryTurn)>.24f?Mathf.Sign(entryTurn):((a.data.id&1)==0?1:-1);
            }
            float inward=Mathf.Clamp(horizontal*slope/vertical,.18f,1f);
            float across=Mathf.Sqrt(1-inward*inward);
            float run=Mathf.Min(6.5f,vertical/slope);
            for(int i=0;i<2;i++)
            {
                float side=i==0?a.arrivalBank:-a.arrivalBank;
                var course=radial*inward+tangent*(side*across)+Vector3.up*(Mathf.Sign(offset.y)*slope);
                var bend=from+course*run;
                if(!DefensePathClear(from,bend,prey) ||
                    !ClearPatrolLeg(a.data.kind,from,bend,course.normalized,a.data.scale))continue;
                waypoint=bend;
                a.arrivalBank=side;
                return true;
            }
            return false;
        }

        static Vector3 EaseArrivalPitch(Vector3 before,Vector3 next,float turn)
        {
            var flat=Vector3.ProjectOnPlane(next,Vector3.up);
            if(flat.sqrMagnitude<.0001f)flat=Vector3.ProjectOnPlane(before,Vector3.up);
            if(flat.sqrMagnitude<.0001f)return next;
            float pitch=Mathf.MoveTowards(Mathf.Asin(Mathf.Clamp(before.y,-1,1)),
                Mathf.Asin(Mathf.Clamp(next.y,-1,1)),turn);
            return flat.normalized*Mathf.Cos(pitch)+Vector3.up*Mathf.Sin(pitch);
        }

        bool Steer(DefenseAttacker a,Vector3 goal,float speed,float dt,bool mayCrossShield=false,
            DiverMotor prey=null,float arrival=.62f,Vector3 contactFacing=default)
        {
            if(a.data.kind is DefenseSpecies.Abductor or DefenseSpecies.Remora && a.data.pose!=AttackerPose.Strike)
                speed*=Mathf.Lerp(.55f,1.64f,PredatorPump(a.data,DefenseClock));
            bool freeArrival=a.sortieMember && !a.finishedPass && !a.data.ocean && !a.counter && !a.attached &&
                a.data.pose==AttackerPose.Approach && a.data.shieldContact==Vector3.zero && a.hooks.Count==0 &&
                Defense.phase==DefensePhase.Assault && !mayCrossShield && (goal-a.data.position).sqrMagnitude>36f;
            if(DefenseClock>=a.nextRoute || (a.data.position-a.waypoint).sqrMagnitude<.5f ||
                (a.pathGoal-goal).sqrMagnitude>2.25f || a.openArrivalLane && !freeArrival)
            {
                a.openArrivalLane=freeArrival && TryBankedArrival(a,goal,prey,out a.waypoint);
                if(!a.openArrivalLane)
                {
                    FindPath(a.data.position,goal,out a.waypoint,prey,a);
                    a.openArrivalLane=freeArrival && a.waypoint==goal;
                }
                a.pathGoal=goal;
                a.nextRoute=DefenseClock+.35;
            }
            Vector3 previous=a.data.position;
            Vector3 leg=a.waypoint-previous;
            float distance=leg.magnitude;
            if(distance<.015f)
            {
                a.data.velocity*=Mathf.Exp(-dt*9);
                return (goal-previous).sqrMagnitude<arrival*arrival;
            }

            float accel=SwimmingAcceleration(a.data.kind);
            float currentSpeed=a.data.velocity.magnitude;
            Vector3 intent=leg/distance;
            float rhythm=a.life*2.32f+a.data.id*1.83f;
            bool committing=a.data.pose==AttackerPose.Strike;
            if(distance>3.2f && a.data.pose==AttackerPose.Approach)
            {
                intent=Quaternion.AngleAxis(Mathf.Sin(rhythm)*5.5f,Vector3.up)*intent;
                intent=(intent+Vector3.up*(Mathf.Sin(rhythm*.74f)*.06f)).normalized;
                speed*=.96f+.08f*Mathf.Cos(rhythm);
                if(!a.data.ocean && !a.target && (previous-DefenseCenter).sqrMagnitude>100)
                    intent=SchoolApproach(a,intent);
            }
            float turnRate=Mathf.Lerp(5.6f,3.15f,Mathf.InverseLerp(1f,11f,currentSpeed));
            var before=currentSpeed>.20f?a.data.velocity/currentSpeed:a.data.forward;
            bool sweeping=freeArrival && a.openArrivalLane;
            if(sweeping)
            {
                float agility=a.data.kind==DefenseSpecies.Thief?2.7f:a.data.kind==DefenseSpecies.Abductor?1.55f:2.1f;
                turnRate=Mathf.Min(turnRate,agility*(.90f+.065f*(a.data.id%4)));
            }
            Vector3 heading=Vector3.RotateTowards(before,intent,turnRate*dt,0).normalized;
            if(sweeping)heading=EaseArrivalPitch(before,heading,turnRate*.42f*dt);
            float aligned=Mathf.InverseLerp(-.25f,.92f,Vector3.Dot(heading,intent));
            float stoppingSpeed=Mathf.Sqrt(2*accel*(committing?2.1f:1.45f)*distance);
            float desired=Mathf.Min(stoppingSpeed,speed)*Mathf.Lerp(.13f,1,aligned);
            float pace=Mathf.MoveTowards(currentSpeed,desired,accel*(desired<currentSpeed?1.85f:committing?2.75f:1f)*dt);
            float span=Mathf.Min(distance,pace*dt);
            if(DefenseObstacle(previous,heading,span+.035f,prey,out var obstacle))
            {
                span=Mathf.Max(0,obstacle.distance-.035f);
                pace*=.25f;
                a.nextRoute=0;
            }
            Vector3 candidate=previous+heading*span;
            float alignContact=contactFacing.sqrMagnitude>.1f?
                1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.25f,1.85f,Vector3.Distance(goal,previous))):0;
            Vector3 facing=Vector3.RotateTowards(a.data.forward,Vector3.Slerp(heading,contactFacing,alignContact),
                Mathf.Lerp(5.1f,8.4f,alignContact)*dt,0).normalized;
            var rotation=Quaternion.LookRotation(facing);
            var vessel=NereidVessel.Active;
            float hullScale=a.data.scale*(a.data.kind==DefenseSpecies.Abductor?1.30f:1f);
            if((vessel && !vessel.OutsideDefenseHull(candidate,facing,hullScale)) || DefenseOccupied(candidate,prey) ||
                !mayCrossShield && (!FitsOutsideShield(a.data,candidate,rotation) ||
                    span>.28f && !FitsOutsideShield(a.data,Vector3.Lerp(previous,candidate,.5f),rotation)))
            {
                a.data.velocity*=.18f;
                a.nextRoute=0;
                if(mayCrossShield || FitsOutsideShield(a.data,previous,rotation))
                    SetAttackerPosition(a,previous,facing);
                return (goal-previous).sqrMagnitude<arrival*arrival;
            }

            a.data.velocity=heading*Mathf.Min(pace,span/Mathf.Max(.0001f,dt));
            return SetAttackerPosition(a,candidate,facing) && (goal-candidate).sqrMagnitude<arrival*arrival;
        }

        Vector3 SchoolApproach(DefenseAttacker a,Vector3 course)
        {
            Vector3 spacing=Vector3.zero,alignment=Vector3.zero;
            int neighbors=0;
            foreach(var other in attackers)
            {
                if(other==a || other.data.pose!=AttackerPose.Approach || other.data.ocean)continue;
                var offset=a.data.position-other.data.position;
                float distance2=offset.sqrMagnitude;
                if(distance2>100 || distance2<.001f)continue;
                float distance=Mathf.Sqrt(distance2);
                float gap=1.2f*(a.data.scale+other.data.scale);
                if(distance<gap)
                    spacing+=offset*((1-distance/gap)/distance);
                if(a.data.group==other.data.group && Vector3.Dot(course,other.data.forward)>.35f)
                {alignment+=other.data.forward;neighbors++;}
            }
            var bend=Vector3.ClampMagnitude(spacing,1)*.9f;
            if(neighbors>0)bend+=alignment*(.22f/neighbors);
            return (course+Vector3.ProjectOnPlane(bend,course)).normalized;
        }

        bool ShieldLaneBusy(DefenseAttacker a,Vector3 contact)
        {
            foreach(var other in attackers)
            {
                if(other==a || other.target || other.data.shieldContact==Vector3.zero ||
                    other.data.pose is not (AttackerPose.Windup or AttackerPose.Strike))continue;
                float spacing=1.15f*(a.data.scale+other.data.scale);
                if((other.data.shieldContact-contact).sqrMagnitude<spacing*spacing)return true;
            }
            return false;
        }

        void TickAttacker(int index,float dt)
        {
            var a=attackers[index];
            a.life+=dt;
            a.seekingStock=false;
            if(Defense.breached && a.attached)
            {
                a.attached=false;
                RemoveAttacker(index,true,false,fallFromShield:true);
                return;
            }
            if(Defense.phase==DefensePhase.Assault && ((int)(a.life/.45f)!=(int)((a.life-dt)/.45f)))
                FishActor.ScatterFromDefense(a.data.position,3.8f,1.1f,depthTier);
            if(a.hooks.Count>0 && TickDefenseHooks(index,a,dt))
            {
                if(a.data.victim>=0)TickCapture(a,dt);
                return;
            }
            if(a.data.victim>=0){TickCapture(a,dt);return;}
            if(DefenseClock<a.recoilUntil)
            {
                Steer(a,a.goal,(float)(a.recoilUntil-DefenseClock)*8,dt,Defense.breached);
                return;
            }
            if(Defense.phase==DefensePhase.Resolution)
            {
                if(Defense.breached && TickBreachPursuit(a,dt))return;
                TickWithdrawal(index,a,dt);
                return;
            }
            if(a.abandonedLatch){TickDefenseEscape(index,a,dt,false);return;}
            if(a.sortieMember && !a.attached && !a.counter && a.data.pose!=AttackerPose.Stagger)
            {
                if(a.finishedPass)
                {
                    // A robber waits just off the hull for the shield to open. Other
                    // swimmers bank away and can still be hooked during their exit.
                    if(a.data.kind==DefenseSpecies.Thief && a.life<24 && a.data.pose!=AttackerPose.Fight)
                        ScreenShield(a,dt);
                    else TickDefenseEscape(index,a,dt,false);
                    return;
                }
                if(a.sortieRank>0 && a.data.shieldContact==Vector3.zero && a.data.pose==AttackerPose.Approach && a.life<a.sortieRank*.57f)
                {
                    // Keep the wing's momentum while the leader turns first.
                    Steer(a,a.goal,a.card.speed,dt);
                    return;
                }
                if(a.data.kind is (DefenseSpecies.Abductor or DefenseSpecies.Stalker) && a.data.pose==AttackerPose.Approach)
                {
                    if(!ExposedDefenseDiver(a.target))a.target=null;
                    if(DefenseClock>=a.nextOceanThink)
                    {
                        if(a.target)
                        {
                            var chest=CaptiveChest(a.target);
                            if(ClearDefenseLine(a.data.position,chest,a.target) && TongueOutsideShield(a.data.position,chest))
                                a.quarryLastSeen=DefenseClock;
                            else if(DefenseClock-a.quarryLastSeen>2.5)a.target=null;
                        }
                        if(!a.target)
                        {
                            a.target=ChooseDefenseVictim(a,RaidSearchRadius);
                            if(a.target)a.quarryLastSeen=DefenseClock;
                        }
                        a.nextOceanThink=DefenseClock+.32;
                    }
                    if(!a.target && a.data.kind==DefenseSpecies.Abductor){ScreenShield(a,dt);return;}
                }
            }
            if(a.life>43+Defense.budget*.45f && a.data.pose!=AttackerPose.Retreat)SetPose(a,AttackerPose.Retreat,4);
            if(a.data.pose==AttackerPose.Retreat && a.life>43+Defense.budget*.45f)
            {
                if(Steer(a,a.exit,a.card.burstSpeed,dt) || DefenseClock>=a.until)RemoveAttacker(index,false,false);
                return;
            }
            if(a.data.pose==AttackerPose.Stagger)
            {
                if(DefenseClock>=a.until)SetPose(a,AttackerPose.Approach,0);
                return;
            }

            if(a.data.kind==DefenseSpecies.Remora && a.data.pose==AttackerPose.Approach && !a.target && !a.counter &&
                RecoverLatchApproach(a,dt))return;
            if(a.sortieMember && a.data.kind==DefenseSpecies.Rammer && a.data.pose==AttackerPose.Approach &&
                !a.counter && !Defense.breached && ApproachRamGate(a,dt))return;
            var contact=a.data.kind==DefenseSpecies.Remora?FreeLatchPoint(a):
                a.ramContact!=Vector3.zero && !a.counter?a.ramContact:FieldContact(a.data.position);
            var outwards=(contact-DefenseCenter).normalized;
            if(a.data.pose==AttackerPose.Retreat)
            {
                Steer(a,a.goal,a.card.speed,dt);
                if(DefenseClock>=a.until)SetPose(a,AttackerPose.Approach,0);
                return;
            }
            if(a.data.pose==AttackerPose.Latch)
            {
                a.latchTick+=dt;
                if(a.latchTick>=.32f){HitField(a.card.shieldDamage*a.latchTick*a.combatScale,a.goal);a.latchTick=0;}
                return;
            }
            TickStrike(a,contact,outwards,dt);
        }

        void ScreenShield(DefenseAttacker a,float dt)
        {
            bool squid=a.data.kind==DefenseSpecies.Abductor;
            float side=(a.data.id&1)==0?1:-1;
            float turn=side*(Mathf.Sin(a.life*(squid?.23f:.39f))*(squid?23f:43f)+13f);
            float radius=squid?defenseTuning.squidTongueRange*.85f:9.5f+a.data.scale;
            var bearing=Quaternion.AngleAxis(turn,Vector3.up)*a.sortieBearing;
            var point=DefenseCenter+bearing*radius+Vector3.up*(squid?2.6f:-1.9f);
            if(a.data.pose!=AttackerPose.Approach)SetPose(a,AttackerPose.Approach,0);
            Steer(a,point,a.card.speed*(squid?.85f:1f),dt);
        }

        bool TickBreachPursuit(DefenseAttacker a,float dt)
        {
            if(a.breachPursuitUsed || a.haul!=null || a.data.kind!=DefenseSpecies.Abductor ||
                !a.breachPursuit && DefenseAge>8)return false;
            if(!EligibleVictim(a.target) || !a.target.CanBeRaidCaptive)
                a.target=ChooseDefenseVictim(a,SquidDetectionRange);
            if(!a.target)return false;
            if(!a.breachPursuit)
            {
                a.breachPursuit=true;
                SetPose(a,AttackerPose.Approach,0);
            }
            var contact=FieldContact(a.data.position);
            TickStrike(a,contact,(contact-DefenseCenter).normalized,dt);
            if(a.data.pose is AttackerPose.Carry or AttackerPose.Retreat || DefenseAge>=11)
                a.breachPursuitUsed=true;
            return true;
        }

        const int LatchSocketCount=41;

        Vector3 LatchSocket(DefenseAttacker a,int index)
        {
            if(index==0 || !fieldView)return FieldContact(a.data.position);
            var field=fieldView.transform;
            var local=field.InverseTransformPoint(a.data.position);
            int i=index-1;
            float side=(local.x<0?-1:1)*((i/5&1)==0?1:-1);
            float station=((i%5) switch {0=>.83f,1=>.44f,2=>0,3=>-.44f,_=>-.83f})*(local.z<0?-1:1);
            float depth=(i/10) switch {0=>.52f,1=>.30f,2=>.73f,_=>.90f};
            // Pick the actual exposed flank. Projecting a distant swimmer onto
            // this roughly rectangular field mostly selects the plated fore/aft join.
            var section=new Vector3(side*DefenseFieldView.BeamAtDepth(depth,station),
                -depth*DefenseFieldView.DepthAt(station),station);
            return field.TransformPoint(Vector3.up*fieldView.RimHeight+Vector3.Scale(section,fieldView.EnvelopeScale));
        }

        bool ApproachRamGate(DefenseAttacker a,float dt)
        {
            if(a.ramGateReached)return false;
            double now=DefenseClock;
            if(now>=a.nextRamCheck)
            {
                bool stalled=(a.data.position-a.ramLastPosition).sqrMagnitude<1;
                if(a.ramContact==Vector3.zero || stalled)ChooseRamGate(a,stalled?a.ramContact:Vector3.zero);
                a.ramLastPosition=a.data.position;
                a.nextRamCheck=now+2;
            }
            if(a.ramContact==Vector3.zero)return false;
            if((a.ramGate-a.data.position).sqrMagnitude<1.35f*1.35f)
            {
                a.ramGateReached=true;
                return false;
            }
            Steer(a,a.ramGate,a.card.speed,dt,arrival:1.35f);
            return true;
        }

        void ChooseRamGate(DefenseAttacker a,Vector3 previous)
        {
            // Keep the promoted swimmer in its visible shoal. The long approach uses
            // ordinary steering; only the last body-lengths form a straight striking lane.
            float best=float.PositiveInfinity;
            for(int i=0;i<LatchSocketCount;i++)
            {
                var cell=LatchSocket(a,i);
                if(previous!=Vector3.zero && (cell-previous).sqrMagnitude<1)continue;
                var body=ContactPosition(a.data,cell,out var normal);
                var gate=body+normal*4.2f;
                float cost=Vector3.Distance(a.data.position,gate);
                if(cost>=best || !OutsideAttackEntry(a.data.kind,body,-normal,a.data.scale) ||
                    !DefensePathClear(gate,body) || !ClearPatrolLeg(a.data.kind,gate,body,-normal,a.data.scale))continue;
                // A reachable near-side gate wins over a closer one hidden behind the keel.
                if(!DefensePathClear(a.data.position,gate))cost+=36;
                if(cost>=best)continue;
                best=cost;
                a.ramContact=cell;
                a.ramGate=gate;
                if(i==0 && best<36)return;
            }
        }

        Vector3 FreeLatchPoint(DefenseAttacker a)
        {
            if(a.data.shieldContact!=Vector3.zero)return a.data.shieldContact;
            if(a.data.pose!=AttackerPose.Approach || DefenseClock<a.latchSearchAt)return FieldContact(a.data.position);
            a.latchSearchAt=DefenseClock+.38;
            float closestGate=float.PositiveInfinity;
            a.latchStagingGate=default;
            for(int i=0;i<LatchSocketCount;i++)
            {
                var at=LatchSocket(a,i);
                if(a.rejectedLatch!=Vector3.zero && (at-a.rejectedLatch).sqrMagnitude<1.1f)continue;
                bool taken=false;
                foreach(var other in attackers)
                {
                    if(other==a || other.data.kind!=DefenseSpecies.Remora || other.data.shieldContact==Vector3.zero)continue;
                    if(other.attached || other.data.pose is AttackerPose.Windup or AttackerPose.Strike)
                        {
                            float spacing=.65f*(a.data.scale+other.data.scale);
                            if((other.data.shieldContact-at).sqrMagnitude<spacing*spacing){taken=true;break;}
                        }
                }
                if(taken)continue;
                Vector3 pose=ContactPosition(a.data,at,out var normal);
                Vector3 entry=LatchEntry(pose,normal);
                var facing=Quaternion.LookRotation(-normal);
                var ship=NereidVessel.Active;
                if((ship && (!ship.OutsideDefenseHull(pose,-normal,a.data.scale) ||
                    !ship.OutsideDefenseHull(entry,-normal,a.data.scale))) ||
                    !FitsOutsideShield(a.data,pose,facing) || !FitsOutsideShield(a.data,entry,facing) ||
                    DefenseOccupied(pose,null) || DefenseOccupied(entry,null) ||
                    !DefensePathClear(entry,pose) ||
                    !ClearPatrolLeg(a.data.kind,entry,pose,-normal,a.data.scale))continue;
                var gate=entry+normal*LatchTurnClearance(a);
                if(!DefensePathClear(gate,entry) || !ClearPatrolLeg(a.data.kind,gate,entry,-normal,a.data.scale))continue;
                float distance=(gate-a.data.position).sqrMagnitude;
                if(distance<closestGate){closestGate=distance;a.latchStagingGate=gate;}
                if(!PlanLatchRun(a,entry,normal))continue;
                a.data.shieldContact=at;
                a.latchUnavailableAt=-1;
                return at;
            }
            if(a.latchUnavailableAt<0)a.latchUnavailableAt=DefenseClock;
            else if(DefenseClock-a.latchUnavailableAt>=9)
            {
                a.abandonedLatch=true;
                a.finishedPass=true;
                SetPose(a,AttackerPose.Retreat,0);
            }
            return FieldContact(a.data.position);
        }

        static float LatchTurnClearance(DefenseAttacker a)=>Mathf.Max(3,a.data.scale*1.55f);

        float LatchKeelDepth(DefenseAttacker a)
        {
            float keel=fieldView?fieldView.transform.TransformPoint(Vector3.down*fieldView.DepthBelowCenter).y:
                DefenseCenter.y-fieldRadii.y;
            return keel-a.data.scale*1.4f-.45f;
        }

        bool PlanLatchRun(DefenseAttacker a,Vector3 entry,Vector3 normal)
        {
            // The entry lies just in front of the membrane. Align in open water
            // before entering that last metre; the tail needs space to swing.
            var start=a.data.position;
            float clearance=LatchTurnClearance(a);
            var outer=entry+normal*clearance;
            a.latchPath??=new Vector3[4];
            a.latchPath[0]=outer;
            a.latchPath[1]=entry;
            if(CheckLatchRun(a,2,false))return true;
            var near=FieldContact(start);
            ContactPosition(a.data,near,out var fromNormal);
            // Two exposed faces meet at a wet corner. Back straight out of the
            // first face if needed, round that corner, then enter the other face.
            var keel=Mathf.Min(start.y,outer.y,LatchKeelDepth(a));
            var flank=Vector3.ProjectOnPlane(outer-DefenseCenter,Vector3.up).normalized;
            for(int i=0;i<4;i++)
            {
                // Descend with the current attitude until the nose and tail clear the
                // adjoining armor. Traverse below the keel, then ascend outside the flank.
                var descent=start+flank*((i%2)*clearance);
                descent.y=keel-i/2*clearance;
                var traverse=outer;
                traverse.y=descent.y;
                a.latchPath[0]=descent;
                a.latchPath[1]=traverse;
                a.latchPath[2]=outer;
                a.latchPath[3]=entry;
                if(CheckLatchRun(a,4,true))return true;
            }
            for(int i=0;i<6;i++)
            {
                var back=start+fromNormal*(clearance+(i%3)*1.55f);
                var corner=outer+fromNormal*Mathf.Max(clearance,Vector3.Dot(back-outer,fromNormal)+1);
                corner.y=Mathf.Min(back.y,outer.y)-(i/2)*1.65f;
                int count=0;
                bool reverse=(i&1)==0;
                if(reverse)a.latchPath[count++]=back;
                a.latchPath[count++]=corner;
                a.latchPath[count++]=outer;
                a.latchPath[count++]=entry;
                if(CheckLatchRun(a,count,reverse))return true;
            }
            return false;
        }

        bool CheckLatchRun(DefenseAttacker a,int count,bool reverse)
        {
            var point=a.data.position;
            var facing=a.data.forward;
            for(int i=0;i<count;i++)
            {
                var end=a.latchPath[i];
                var leg=end-point;
                if(leg.sqrMagnitude<.01f)continue;
                var direction=i==0 && reverse?facing:leg.normalized;
                int turns=Mathf.CeilToInt(Vector3.Angle(facing,direction)/28f);
                for(int j=1;j<=turns;j++)
                {
                    var turn=Vector3.Slerp(facing,direction,j/(float)turns).normalized;
                    if(!OutsideAttackEntry(a.data.kind,point,turn,a.data.scale) ||
                        !SquidScenery.PredatorFits(a.data.kind,point,Quaternion.LookRotation(turn),a.data.scale))return false;
                }
                if(!DefensePathClear(point,end) || !ClearPatrolLeg(a.data.kind,point,end,direction,a.data.scale))return false;
                point=end;
                facing=direction;
            }
            a.latchLeg=0;
            a.latchLegCount=count;
            a.latchBackout=reverse;
            return true;
        }

        bool FollowLatchRun(DefenseAttacker a,float dt)
        {
            if(a.latchLeg>=a.latchLegCount)return true;
            var from=a.data.position;
            var leg=a.latchPath[a.latchLeg]-from;
            a.waypoint=a.latchPath[a.latchLeg];
            if(leg.sqrMagnitude<.025f){a.latchLeg++;return a.latchLeg>=a.latchLegCount;}
            var direction=leg.normalized;
            bool reverse=a.latchBackout && a.latchLeg==0;
            var facing=reverse?a.data.forward:Vector3.RotateTowards(a.data.forward,direction,dt*5.8f,0).normalized;
            float pace=Mathf.MoveTowards(a.data.velocity.magnitude,a.card.speed,dt*SwimmingAcceleration(a.data.kind));
            var step=reverse || Vector3.Dot(facing,direction)>.98f?Mathf.Min(leg.magnitude,pace*dt):0;
            var next=from+direction*step;
            if(OutsideAttackEntry(a.data.kind,next,facing,a.data.scale) && DefensePathClear(from,next) &&
                SetAttackerPosition(a,next,facing))
                a.data.velocity=(next-from)/Mathf.Max(.0001f,dt);
            return false;
        }

        bool RecoverLatchApproach(DefenseAttacker a,float dt)
        {
            var pos=a.data.position;
            double now=DefenseClock;
            if(now<a.turnoutUntil)
            {
                // Back out without swinging the tail across the membrane. Resume turning
                // only after there is enough water between the body and the hull.
                var next=Vector3.MoveTowards(pos,a.latchTurnout,a.card.speed*dt);
                if(OutsideAttackEntry(a.data.kind,next,a.data.forward,a.data.scale) &&
                    DefensePathClear(pos,next) && SetAttackerPosition(a,next,a.data.forward))
                    a.data.velocity=(next-pos)/Mathf.Max(.0001f,dt);
                else a.turnoutUntil=0;
                if((next-a.latchTurnout).sqrMagnitude<.02f)a.turnoutUntil=0;
                a.latchSampleAt=0;
                return true;
            }
            if(now<a.latchSampleAt)return false;
            bool stalled=a.latchSampleAt>0 && (pos-a.latchMotionSample).sqrMagnitude<.12f*.12f &&
                Vector3.Dot(a.latchMotionFacing,a.data.forward)>.986f;
            a.latchMotionSample=pos;
            a.latchMotionFacing=a.data.forward;
            a.latchSampleAt=now+.65;
            if(!stalled)return false;
            a.rejectedLatch=a.data.shieldContact;
            a.data.shieldContact=default;
            a.latchSearchAt=0;a.nextRoute=0;
            var at=FieldContact(pos);
            ContactPosition(a.data,at,out var normal);
            var tangent=Vector3.Cross(Vector3.up,normal);
            if(tangent.sqrMagnitude<.01f)tangent=Vector3.Cross(a.data.forward,normal);
            tangent.Normalize();
            for(int i=0;i<20;i++)
            {
                var away=i<9?normal+tangent*((i%3)-1)*.78f+Vector3.up*(i<3?-.42f:i<6?.30f:-.9f):
                    Quaternion.AngleAxis((i-9)*36f,Vector3.up)*Vector3.forward+Vector3.down*(i==19?3f:1.5f);
                var goal=pos+away.normalized*(i<6?2.4f+a.data.scale:1.1f);
                if(!ClearPatrolLeg(a.data.kind,pos,goal,a.data.forward,a.data.scale) || !DefensePathClear(pos,goal))continue;
                a.latchTurnout=goal;a.turnoutUntil=now+1.5;
                return true;
            }
            return false;
        }

        void StageBelowLatch(DefenseAttacker a)
        {
            if(DefenseClock<a.nextLatchStaging)return;
            a.nextLatchStaging=DefenseClock+.38;
            var from=a.data.position;
            var nextGate=a.latchStagingGate;
            if(from.y>LatchKeelDepth(a)+.45f)nextGate.y=LatchKeelDepth(a);
            var towards=(nextGate-from).normalized;
            var side=Vector3.Cross(Vector3.up,towards).normalized;
            for(int i=0;i<6;i++)
            {
                var direction=i==0?towards:i==1?Vector3.down:(towards+side*(i%2==0?1:-1)*(i<4?1f:2.2f)).normalized;
                var step=from+direction*Mathf.Min(2.7f,Vector3.Distance(from,nextGate));
                if((step-nextGate).sqrMagnitude>=(from-nextGate).sqrMagnitude ||
                    !DefensePathClear(from,step) || !ClearPatrolLeg(a.data.kind,from,step,a.data.forward,a.data.scale))continue;
                a.latchTurnout=step;
                a.turnoutUntil=DefenseClock+1.3;
                return;
            }
        }

        static Vector3 LatchEntry(Vector3 pose,Vector3 normal) => pose+normal*1.52f;

        bool SwimIntoLatch(DefenseAttacker a,Vector3 position,Vector3 normal,float speed,float dt)
        {
            // The disc lands flush against the surface. A free-swimming turn at
            // this distance sweeps the tail into the hull and overshoots the socket.
            var previous=a.data.position;
            var facing=Vector3.RotateTowards(a.data.forward,-normal,dt*7.2f,0).normalized;
            var next=Vector3.MoveTowards(previous,position,speed*dt);
            if(!OutsideAttackEntry(a.data.kind,next,facing,a.data.scale) ||
                !DefensePathClear(previous,next) || DefenseOccupied(next,null) ||
                !SetAttackerPosition(a,next,facing))return false;
            a.data.velocity=(next-previous)/Mathf.Max(dt,.0001f);
            return (next-position).sqrMagnitude<.01f && Vector3.Dot(facing,-normal)>.98f;
        }

        void PrepareAttackStroke(DefenseAttacker a,Vector3 look,float dt,Vector3 contactFacing=default)
        {
            Vector3 desired=contactFacing.sqrMagnitude>.1f?contactFacing:(look-a.data.position).normalized;
            if(desired.sqrMagnitude<.01f)desired=a.data.forward;
            var facing=Vector3.RotateTowards(a.data.forward,desired,dt*7.2f,0).normalized;
            float age=(float)(DefenseClock-a.data.poseAt);
            float progress=Mathf.Clamp01(age/Mathf.Max(.01f,(float)(a.until-a.data.poseAt)));
            float windPull=a.data.kind==DefenseSpecies.Rammer?.88f:.23f;
            var brake=-facing*(windPull*Mathf.Sin(progress*Mathf.PI));
            var glide=Vector3.MoveTowards(a.data.velocity,brake,dt*25f);
            var next=a.data.position+glide*dt;
            var vessel=NereidVessel.Active;
            if(DefensePathClear(a.data.position,next,a.target) &&
                !DefenseOccupied(next,a.target) &&
                (!vessel || vessel.OutsideDefenseHull(next,facing,a.data.scale)) &&
                FitsOutsideShield(a.data,next,Quaternion.LookRotation(facing)))
            {
                a.data.velocity=glide;
                SetAttackerPosition(a,next,facing);
                return;
            }
            a.data.velocity=Vector3.zero;
        }

        void TickStrike(DefenseAttacker a,Vector3 contact,Vector3 outwards,float dt)
        {
            double now=DefenseClock;
            if(a.data.pose==AttackerPose.Approach)
            {
                bool hunts=a.counter || a.data.kind is DefenseSpecies.Abductor or DefenseSpecies.Stalker;
                if(hunts && a.target==null)
                    a.target=ChooseDefenseVictim(a,a.data.kind==DefenseSpecies.Abductor?SquidDetectionRange:a.data.kind==DefenseSpecies.Remora?defenseTuning.remoraSightRange:a.counter?15f:10f);
                if(!EligibleVictim(a.target))a.target=null;
                if(TryStalkerFlank(a))return;
                if(a.target && a.data.kind==DefenseSpecies.Remora && SwimRemoraArc(a,a.target,dt))return;
                Vector3 approachNormal=Vector3.zero;
                Vector3 destination=a.target?a.target.transform.position+Vector3.up*.55f:
                    ContactPosition(a.data,contact,out approachNormal);
                if(a.data.kind==DefenseSpecies.Abductor && a.target)
                {
                    BeginTongueWindup(a,destination,dt);
                    return;
                }
                float trigger=a.data.kind==DefenseSpecies.Rammer?4.8f:a.data.kind==DefenseSpecies.Stalker?3.1f:a.target?3.1f:1.65f;
                bool settingLatch=a.data.kind==DefenseSpecies.Remora && !a.target && a.data.shieldContact!=Vector3.zero;
                if(a.data.kind==DefenseSpecies.Remora && !a.target && !settingLatch)
                {
                    if(a.latchStagingGate!=Vector3.zero && now>=a.turnoutUntil)
                        StageBelowLatch(a);
                    return;
                }
                if(settingLatch && !FollowLatchRun(a,dt))return;
                Vector3 approach=settingLatch?LatchEntry(destination,approachNormal):destination;
                if(a.sortieMember && !a.target && !settingLatch)
                {
                    // The ram takes the shortest run. Its wing follows the outer rail
                    // on an offset arc, then converges for the final unobstructed strike.
                    float distance=Vector3.Distance(approach,a.data.position);
                    float bend=Mathf.Sin(Mathf.PI*Mathf.InverseLerp(4,28,distance));
                    float side=(a.sortieRank&1)==0?-1:1;
                    var flank=Vector3.Cross(Vector3.up,a.sortieBearing);
                    float width=a.data.kind==DefenseSpecies.Rammer?.8f:a.data.kind==DefenseSpecies.Thief?4.7f:3.3f;
                    approach+=flank*(width*bend*side)+Vector3.up*(bend*(a.data.kind==DefenseSpecies.Thief?-1.35f:.65f));
                }
                float entryRadius=settingLatch?.48f:trigger;
                if((approach-a.data.position).sqrMagnitude>entryRadius*entryRadius)
                {
                    if(a.target && a.data.kind==DefenseSpecies.Stalker)
                    {
                        var side=Vector3.Cross(Vector3.up,(destination-a.data.position).normalized);
                        approach+=side*((a.data.id%2==0?1:-1)*Mathf.Min(2.35f,
                            Vector3.Distance(destination,a.data.position)*.28f));
                    }
                    Steer(a,approach,a.card.speed,dt,prey:a.target,contactFacing:-approachNormal);
                    return;
                }
                if(!a.target && ShieldLaneBusy(a,contact))
                {
                    var tangent=Vector3.Cross(Vector3.up,approachNormal);
                    float side=(a.data.id&1)==0?1:-1;
                    var turn=approach+approachNormal*(2.8f+.45f*a.data.scale)+tangent*(side*2.6f);
                    Steer(a,turn,a.card.speed*.80f,dt);
                    return;
                }
                a.goal=destination;
                if(!a.target)a.data.shieldContact=contact;
                a.windAim=a.data.kind==DefenseSpecies.Rammer?1:.62f;
                SetPose(a,AttackerPose.Windup,a.target?a.card.DiverWindup:a.card.windup);
                return;
            }
            if(a.data.kind==DefenseSpecies.Abductor && (a.data.pose==AttackerPose.Tongue ||
                a.data.pose==AttackerPose.Windup && a.target))
            {
                TickTongue(a,dt);
                return;
            }
            if(a.data.pose==AttackerPose.Windup)
            {
                if(now<a.until)
                {
                    if(a.target && a.windAim<1)a.goal=Vector3.Lerp(a.goal,a.target.transform.position+Vector3.up*.55f,dt*3f);
                    Vector3 faced=default;
                    if(!a.target && a.data.shieldContact!=Vector3.zero)
                    {
                        ContactPosition(a.data,a.data.shieldContact,out var outer);
                        faced=-outer;
                    }
                    PrepareAttackStroke(a,a.goal,dt,faced);
                    return;
                }
                SetPose(a,AttackerPose.Strike,1.1f);
            }
            var prior=a.data.position;
            bool strikingField=!a.target && a.data.shieldContact!=Vector3.zero && !Defense.breached;
            Vector3 normal=outwards;
            Vector3 destinationAtImpact=strikingField?ContactPosition(a.data,a.data.shieldContact,out normal):a.goal;
            float speed=strikingField && a.data.kind==DefenseSpecies.Remora?a.card.burstSpeed*.7f:a.card.burstSpeed;
            bool close=strikingField && a.data.kind==DefenseSpecies.Remora?
                SwimIntoLatch(a,destinationAtImpact,normal,speed,dt):
                Steer(a,destinationAtImpact,speed,dt,prey:a.target,arrival:strikingField?.24f:.62f,
                    contactFacing:strikingField?-normal:default);
            if(a.data.kind==DefenseSpecies.Rammer && a.target==null && !a.ramHit)
            {
                var sweep=a.data.position-prior;
                if(sweep.sqrMagnitude>.0001f)
                    foreach(var diver in DiverMotor.ServerDivers)
                    {
                        if(!EligibleVictim(diver))continue;
                        var chest=diver.transform.position+Vector3.up*.66f;
                        var nose=prior+Quaternion.LookRotation(a.data.forward)*(ShieldSnout(a.data.kind)*a.data.scale);
                        float along=Mathf.Clamp01(Vector3.Dot(chest-nose,sweep)/sweep.sqrMagnitude);
                        float contactRadius=.52f*a.data.scale+.52f;
                        if((nose+sweep*along-chest).sqrMagnitude>contactRadius*contactRadius)continue;
                        a.ramHit=true;
                        LandRam(a,diver,prior);
                        break;
                    }
            }
            if(!close && now<a.until)return;
            if(a.target)
            {
                var chest=a.target.transform.position+Vector3.up*.55f;
                var nose=a.data.position+Quaternion.LookRotation(a.data.forward)*(ShieldSnout(a.data.kind)*a.data.scale);
                var bodySegment=nose-a.data.position;
                var nearest=a.data.position+bodySegment*Mathf.Clamp01(Vector3.Dot(chest-a.data.position,bodySegment)/Mathf.Max(.001f,bodySegment.sqrMagnitude));
                float reach=.64f*a.data.scale+.62f;
                if(EligibleVictim(a.target) && (chest-nearest).sqrMagnitude<reach*reach && ClearDefenseLine(a.data.position,chest,a.target))
                {
                    if(a.data.kind==DefenseSpecies.Rammer)LandRam(a,a.target,prior);
                    else
                    {
                        MarkPredatorContact(a,CaptiveChest(a.target));
                        HitDiver(a,a.target,a.data.forward*2.7f,prior);
                    }
                }
            }
            else if(close && strikingField)
            {
                var vessel=NereidVessel.Active;
                bool fits=(!vessel || vessel.OutsideDefenseHull(destinationAtImpact,-normal,a.data.scale)) &&
                    DefensePathClear(a.data.position,destinationAtImpact) &&
                    FitsOutsideShield(a.data,destinationAtImpact,Quaternion.LookRotation(-normal)) &&
                    SetAttackerPosition(a,destinationAtImpact,-normal);
                if(!fits && now<a.until)return;
                if(fits)
                {
                    a.data.velocity=Vector3.zero;
                }
                if(a.data.kind==DefenseSpecies.Remora)
                {
                    if(fits)
                    {
                        a.goal=a.data.shieldContact;a.latchTick=0;a.attached=true;
                        a.finishedPass=a.sortieMember;
                        SetPose(a,AttackerPose.Latch,0);
                        return;
                    }
                }
                else if(fits)
                {
                    HitField(a.card.shieldDamage*a.combatScale,a.data.shieldContact);
                    if(Defense.breached)return;
                    if(a.data.kind==DefenseSpecies.Rammer)a.data.velocity=normal*(a.card.burstSpeed*.31f);
                }
            }
            if(a.sortieMember)a.finishedPass=true;
            a.counter=false;a.target=null;
            Vector3 sweepAway=Vector3.Cross(Vector3.up,normal)*((a.data.id%2==0?1:-1)*2.2f);
            a.goal=a.data.position+normal*(a.data.kind==DefenseSpecies.Stalker?8f:4.4f)+sweepAway+
                Vector3.up*(a.data.kind==DefenseSpecies.Stalker?-1.4f:.38f);
            SetPose(a,AttackerPose.Retreat,a.card.cooldown);
        }

        bool TryStalkerFlank(DefenseAttacker a)
        {
            if(a.data.kind!=DefenseSpecies.Stalker || !a.target || DefenseClock<a.nextFlank)return false;
            var offset=a.data.position-a.target.transform.position;
            if(offset.sqrMagnitude>=45 || Vector3.Dot(a.target.AimDirection,offset.normalized)<=.86f)return false;
            var flank=Vector3.Cross(Vector3.up,offset.normalized).normalized;
            float side=a.data.id%2==0?1:-1;
            var step=flank*(side*4.8f)+Vector3.up*.6f;
            if(!DefenseSwimLegClear(a.data.position,a.data.position+step,a.target,a))
            {
                step=Vector3.up*2.4f-step;
                if(!DefenseSwimLegClear(a.data.position,a.data.position+step,a.target,a))return false;
            }
            a.goal=a.data.position+step;
            a.nextFlank=DefenseClock+7f;
            SetPose(a,AttackerPose.Retreat,1.12f);
            a.flankingDiver=true;
            return true;
        }

        bool TryCapture(DefenseAttacker a,DiverMotor victim)
        {
            int able=0,held=0;
            foreach(var diver in DiverMotor.ServerDivers)
                if(diver && diver.IsServerInitialized && !diver.IsDead)able++;
            foreach(var actor in attackers)if(actor.data.victim>=0)held++;
            bool solo=able==1;
            double now=DefenseClock;
            bool soloEscape=solo && (!a.data.ocean || a.data.kind!=DefenseSpecies.Thief);
            byte oceanGrip=a.data.ocean?(byte)((int)a.data.kind+1):(byte)0;
            if(held>=Mathf.Clamp(able/2,1,2) || !victim.BeginRaidCarry(a.data.id,soloEscape,now,oceanGrip))return false;
            a.data.victim=victim.OwnerId;
            if(a.data.ocean && a.data.kind==DefenseSpecies.Remora)a.faceDamageSource=a.data.position;
            a.target=victim;
            a.captiveController=victim.GetComponent<CharacterController>();
            SetCaptiveCollisions(a,true);
            a.data.tongueAim=CaptiveChest(victim);
            a.data.tongueReleasedAt=0;
            a.captureDistance=Vector3.Distance(SquidMouth(a.data),a.data.tongueAim);
            float carry=solo?defenseTuning.soloCarrySeconds:defenseTuning.carrySeconds;
            a.captureStarted=now;
            a.data.tongueGripAt=a.captureStarted;
            a.captureUntil=a.data.ocean && a.data.kind==DefenseSpecies.Remora?double.PositiveInfinity:a.captureStarted+carry;
            a.rescuePull=0;
            a.gripObstruction=0;
            SetPose(a,AttackerPose.Carry,carry);
            return true;
        }

        void TickCapture(DefenseAttacker a,float dt)
        {
            var victim=a.target;
            if(!victim || !victim.IsServerInitialized || victim.IsDead || victim.IsInside || victim.RaidCaptive!=a.data.id ||
                DefenseClock>=a.captureUntil)
            {
                ReleaseVictim(a);
                a.goal=a.exit;SetPose(a,AttackerPose.Retreat,a.card.cooldown);
                return;
            }
            Vector3 chest=CaptiveChest(victim);
            Vector3 mouth=SquidMouth(a.data);
            bool linked=TonguePathClear(mouth,chest,victim);
            a.gripObstruction=linked?Mathf.Max(0,a.gripObstruction-dt*2):a.gripObstruction+dt;
            if(a.gripObstruction>=.95f || (mouth-chest).sqrMagnitude>Mathf.Pow(defenseTuning.squidTongueRange+2,2))
            {ReleaseVictim(a);SetPose(a,AttackerPose.Stagger,.8f);return;}
            if(!linked)return;
            float age=(float)(DefenseClock-a.captureStarted);
            var delta=mouth-chest;
            float remaining=delta.magnitude;
            float longPull=Mathf.InverseLerp(7,defenseTuning.squidTongueRange,remaining);
            float speed=Mathf.Lerp(defenseTuning.captiveCarrySpeed,defenseTuning.squidReelSpeed,longPull)*
                Mathf.SmoothStep(.37f,1,age/2.4f);
            bool teammateLine=victim.TryGetComponent<HarpoonTool>(out var harpoon) && harpoon.IsPulled;
            if(teammateLine && harpoon.TeammateReelsThisDiver)
                speed*=.27f;
            else if(a.rescuePull>0 && a.hooks.Count>0)
                speed*=.48f;
            else if(victim.CanBreakRaidGrip && victim.TryGetComponent<RescueTool>(out var rescue) &&
                rescue.DisplayTargetOwnerId==victim.OwnerId)
                speed*=Mathf.Lerp(1,.39f,rescue.DisplayProgress);
            float minimumPull=defenseTuning.squidMinimumPullSeconds+(DiverMotor.ServerDivers.Count>1?1.15f:0);
            if(remaining<=.37f && age>=minimumPull && !teammateLine)
            {
                ReleaseVictim(a);
                victim.ConsumeBySquid();
                EndTonguePass(a);
                return;
            }
            float fraction=Mathf.Clamp01(age/minimumPull);
            float approach=fraction*Mathf.Lerp(.24f,1,fraction);
            float clearance=Mathf.Lerp(a.captureDistance,.28f,approach);
            float movement=Mathf.Min(dt*speed,remaining-clearance);
            if(movement>0)victim.ApplyTetherMotion(delta*(movement/remaining));
        }

        void ReleaseVictim(DefenseAttacker a)
        {
            if(a.data.victim<0)return;
            SetCaptiveCollisions(a,false);
            a.captiveController=null;
            if(a.target)a.target.EndRaidCarry(a.data.id);
            if(a.target)a.data.tongueAim=CaptiveChest(a.target);
            a.data.tongueReleasedAt=DefenseClock;
            a.carryRoute=null;
            a.target=null;a.data.victim=-1;a.rescuePull=0;
        }

        static void SetCaptiveCollisions(DefenseAttacker a,bool ignore)
        {
            if(!a.captiveController || !a.captiveController.enabled || a.hitShapes==null)return;
            foreach(var shape in a.hitShapes)
                if(shape && shape.enabled)Physics.IgnoreCollision(a.captiveController,shape,ignore);
        }

        internal bool IsHeldBy(DiverMotor diver,Transform predator)
        {
            if(diver.RaidCaptive<=0)return false;
            foreach(var a in attackers)
                if(a.data.id==diver.RaidCaptive && a.collider.transform==predator &&
                    a.data.kind is DefenseSpecies.Abductor or DefenseSpecies.Thief or DefenseSpecies.Stalker)return true;
            return false;
        }

        internal bool RescueDefenseVictim(DiverMotor victim,bool harpoon=false)
        {
            if(!IsServerInitialized || !victim || victim.RaidCaptive<=0)return false;
            foreach(var a in attackers)
                if(a.data.id==victim.RaidCaptive && a.target==victim)
                {
                    if(a.data.ocean && (a.data.kind==DefenseSpecies.Remora ||
                        a.data.kind==DefenseSpecies.Thief && !harpoon))return false;
                    victim.PresentRaidReleasePose();
                    ReleaseVictim(a);
                    if(a.data.ocean)RetreatIntoOcean(a);
                    else SetPose(a,AttackerPose.Stagger,1.4f);
                    return true;
                }
            return false;
        }

        internal bool BreakSoloGrip(DiverMotor victim)
        {
            if(!IsServerInitialized || !victim || !victim.CanBreakRaidGrip)return false;
            foreach(var a in attackers)
            {
                if(a.data.id!=victim.RaidCaptive || a.target!=victim)continue;
                Vector3 away=(victim.transform.position-a.data.position).normalized;
                if(away.sqrMagnitude<.001f)away=-a.data.forward;
                ReleaseVictim(a);
                victim.PresentRaidBreak((Vector3.ProjectOnPlane(away,Vector3.up)+Vector3.up*.27f).normalized);
                a.goal=a.data.position-away*2.6f+Vector3.up*.5f;
                a.recoilUntil=DefenseClock+.58;
                SetPose(a,AttackerPose.Stagger,1.25f);
                return true;
            }
            return false;
        }

        void TickWithdrawal(int index,DefenseAttacker a,float dt)
        {
            if(a.haul!=null)
            {
                TickDefenseEscape(index,a,dt,true);
                return;
            }
            bool canCarry=Defense.breached && a.fishToSnatch>0;
            if(canCarry && a.data.pose!=AttackerPose.Retreat &&
                (DefenseAge<defenseTuning.theftSeconds || a.data.pose==AttackerPose.Snatch) &&
                activeRaid.UnclaimedFish>0)
            {
                a.seekingStock=true;
                var pickup=a.stockPickup;
                if(a.data.pose==AttackerPose.Snatch)
                {
                    float age=(float)(DefenseClock-a.data.poseAt);
                    if(age<defenseTuning.snatchSeconds)
                    {
                        if(age>=defenseTuning.snatchSeconds*.4f)
                            Steer(a,a.goal,a.card.burstSpeed*.55f,dt,true);
                        return;
                    }
                    int bite=a.fishToSnatch;
                    // With three fish left, take all three rather than leave a lone fish for a second bite.
                    if(bite==2 && activeRaid.UnclaimedFish==3 && defenseTuning.maximumFishPerBite>=3)bite=3;
                    a.haul=RaidWorld.Instance.TakeDefenseCatch(bite);
                    if(a.haul==null){SetPose(a,AttackerPose.Retreat,0);return;}
                    a.data.stolenId=a.haul[0].id;
                    a.data.stolenSpecies=a.haul[0].species;
                    // Show the fish protruding on either side of the jaws. Keep the
                    // complete, individually identified catch on the authority.
                    int visibleExtras=Mathf.Min(2,a.haul.Count-1);
                    if(visibleExtras>0)
                    {
                        a.data.accompanyingFish=new CarriedFish[visibleExtras];
                        for(int i=0;i<visibleExtras;i++)
                            a.data.accompanyingFish[i]=new CarriedFish{id=a.haul[i+1].id,species=a.haul[i+1].species};
                    }
                    a.data.stolenAt=DefenseClock;
                    SetPose(a,AttackerPose.Carry,0);
                    return;
                }
                if(a.stockApproach==null && !DefensePathClear(a.data.position,pickup) &&
                    TryStockChannel(a.data.position,pickup,a.exit,out var opening))a.stockApproach=opening;
                Vector3 facing=(pickup-a.data.position).normalized;
                float mouthReach=.8f*a.data.scale;
                Vector3 poised=pickup-facing*(mouthReach+.53f);
                if(!Steer(a,a.stockApproach??poised,Mathf.Lerp(a.card.speed,a.card.burstSpeed,.7f),dt,true))return;
                if(a.stockApproach.HasValue){a.stockApproach=null;a.nextRoute=0;return;}
                a.data.snatchPoint=pickup;
                a.goal=pickup-facing*mouthReach;
                SetPose(a,AttackerPose.Snatch,defenseTuning.snatchSeconds);
                return;
            }
            TickDefenseEscape(index,a,dt,false);
        }

        Vector3 TheftPickup()
        {
            float depth=fieldView?fieldView.DepthBelowCenter*.68f:.32f;
            var pickup=DefenseCenter+Vector3.down*depth;
            if(MarineSpawn.Floor(depthTier,pickup,out var floor))pickup.y=Mathf.Max(pickup.y,floor.point.y+.55f);
            return pickup;
        }

        bool TryStockChannel(Vector3 from,Vector3 pickup,Vector3 preferred,out Vector3 point)
        {
            Vector3 broadside=fieldAnchor?fieldAnchor.right:Vector3.right;
            float side=Vector3.Dot(preferred-pickup,broadside)<0?-1:1;
            float halfWidth=fieldView?fieldView.radii.x:fieldRadii.x;
            float distance=halfWidth+1.25f;
            for(int i=0;i<2;i++)
            for(int angle=0;angle<5;angle++)
            {
                float yaw=((angle+1)/2)*(angle%2==0?-20:20);
                var lane=Quaternion.AngleAxis(yaw,Vector3.up)*(broadside*side*(i==0?1:-1));
                var candidate=pickup+lane*distance;
                if(!MarineSpawn.InOpenWater(depthTier,candidate,defenseTuning.sceneryClearance+.1f) ||
                    !DefensePathClear(from,candidate) || !DefensePathClear(candidate,pickup))continue;
                point=candidate;
                return true;
            }
            point=default;
            return false;
        }

        void RemoveAttacker(int index,bool loot,bool fled,HarpoonTool catcher=null,Vector3? blastOrigin=null,float blastRadius=0,
            bool fallFromShield=false)
        {
            var a=attackers[index];
            if(a.data.ocean)
            {
                RemoveOceanPredator(index,loot,fled,catcher,blastOrigin,blastRadius);
                return;
            }
            var world=RaidWorld.Instance;
            int carriersBefore = activeRaid.remainingCarriers;
            int spentBefore = activeRaid.spent;
            if(activeRaid.breached && (a.data.kind is DefenseSpecies.Thief or DefenseSpecies.Stalker or DefenseSpecies.Abductor))
                activeRaid.remainingCarriers=Mathf.Max(0,activeRaid.remainingCarriers-1);
            activeRaid.spent=Mathf.Min(activeRaid.budget,activeRaid.spent+a.cost);
            bool saved=a.haul!=null?world.ResolveDefenseCatch(a.haul,fled):world.ArchiveDefense();
            if (!saved)
            {
                activeRaid.remainingCarriers = carriersBefore;
                activeRaid.spent = spentBefore;
                return;
            }
            ReleaseVictim(a);
            ClearHooks(a,false);
            var stateCopy=Defense;stateCopy.spent=activeRaid.spent;
            if(stateCopy.waveTelemetryValid && stateCopy.wave==a.data.group)
                stateCopy.waveRemaining=Mathf.Max(0,stateCopy.waveRemaining-1);
            defenseState.Value=stateCopy;
            if(a.collider)Destroy(a.collider.gameObject);
            attackers.RemoveAt(index);
            if(a.haul!=null)
            {
                var result=Defense;
                result.lost=activeRaid.lost;
                result.returned=activeRaid.Recovered;
                if(saved && !fled && loot)result.interceptedFish+=a.haul.Count;
                defenseState.Value=result;
            }
            if(saved && loot)world.CreateDefenseCatch(a.data.kind,a.data.position,a.data.forward,catcher,
                blastOrigin,blastRadius,fallFromShield);
        }

        void TearRemora(DefenseAttacker a)
        {
            if(inkClouds.Count>=4)inkClouds.RemoveAt(0);
            var surface=a.collider.transform;
            var jaw=surface.TransformPoint(ShieldSnout(a.data.kind));
            var rear=DefenseLineAnchor(a,surface.TransformPoint(new Vector3(0,-.08f,-.65f)));
            inkClouds.Add(new InkCloud{id=++inkSerial,at=DefenseClock,center=Vector3.Lerp(jaw,rear,.48f),
                forward=a.data.forward,head=jaw,tail=rear,scale=a.data.scale});
            a.attached=false;
            VentTornRemora(a.data.id,a.data.position,a.data.forward);
        }

        internal void BlastDefense(Vector3 origin,float radius,float damage)
        {
            if(!IsServerInitialized || radius<=0 || damage<=0)return;
            for(int i=attackers.Count-1;i>=0;i--)
            {
                var a=attackers[i];
                float intensity=1-Mathf.Clamp01(Vector3.Distance(a.data.position,origin)/radius);
                if(intensity<=0 || !ClearDefenseLine(origin,a.data.position))continue;
                a.vitality-=damage*Mathf.Lerp(.40f,1f,intensity);
                ReleaseVictim(a);
                if(a.vitality<=0){if(a.attached)TearRemora(a);RemoveAttacker(i,true,false,blastOrigin:origin,blastRadius:radius);}
                else if(a.hooks.Count==0)SetPose(a,AttackerPose.Stagger,1.7f);
            }
        }
    }
}
