using System;
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        public DefenseTuning defenseTuning;

        public struct DefenseSnapshot
        {
            public DefensePhase phase;
            public FieldCondition condition;
            public int seed, budget, spent, wave, lost, returned, impact, sortieFocusSlot;
            public int waveTotal, waveRemaining, initialStock;
            // Counts only successful interceptions in this live raid. A failed escape save also restores stock.
            public int interceptedFish;
            public bool waveTelemetryValid, initialStockValid;
            public ulong promoted;
            public float integrity, maximum, severity, impactStrength, initialBlackout;
            public double phaseAt, beginsAt, impactAt, assaultAt, blackoutFadeAt, sortieAt;
            public Vector3 impactPoint, approachStart, approachEnd, sortieFocusPoint;
            public bool breached, provoked, formingSortie;
            public float Ratio => maximum>0?Mathf.Clamp01(integrity/maximum):1;
        }

        public struct CarriedFish
        {
            public long id;
            public string species;
        }

        public struct AttackerSnapshot
        {
            public int id, victim, group, slot, remoraPullOwner, contactSerial, huntedOwnerPlusOne;
            public int huntedObjectId;
            public double huntObservedAt;
            public DefenseSpecies kind;
            public AttackerPose pose;
            public FishBehaviour fightPhase;
            public int fightTug;
            public DefenseUrgency urgency;
            public Vector3 position, forward, impactOffset, snatchPoint, tongueAim, remoraPull;
            public Vector3 velocity, shieldContact, remoraGrip, impactWorld;
            public bool shieldAttached, ocean, ceilingPerched;
            public float scale, effort, fightRemaining, remoraPeel;
            public byte hookCount;
            public double poseAt, stolenAt, tongueGripAt, tongueReleasedAt, fightAt;
            public string stolenSpecies;
            public long stolenId;
            public CarriedFish[] accompanyingFish;
        }

        readonly SyncVar<DefenseSnapshot> defenseState=new(new SyncTypeSettings(.08f));
        readonly SyncList<AttackerSnapshot> defenseActors=new(new SyncTypeSettings(.115f));
        readonly List<DefenseAttacker> attackers=new();
        public struct InkCloud
        {
            public int id;
            public double at;
            public Vector3 center, forward, head, tail;
            public float scale;
        }
        readonly SyncList<InkCloud> inkClouds=new();
        int inkSerial;
        DefenseRecord activeRaid;
        System.Random raidRandom;
        bool ownsDefenseTuning;
        double nextGroupAt, nextActorSnapshot;
        double passDeadline;
        readonly HashSet<int> repelledGroups=new();
        readonly HashSet<int> withdrawingEscorts=new();
        bool oppositeCounterFlank;
        int actorSerial, groupSerial;
        Vector3 fieldRadii=new(2.52f,1.28f,4.88f);
        Transform fieldAnchor;

        public DefenseSnapshot Defense => defenseState.Value;
        public bool DefenseActive => Defense.phase!=DefensePhase.Idle;
        internal int SonarActorCount => defenseActors.Count;
        public int DefenseActorCount
        {
            get
            {
                if(!DefenseActive)return 0;
                int count=0;
                while(count<defenseActors.Count && !defenseActors[count].ocean)count++;
                return count;
            }
        }
        int AssaultActorCount()
        {
            int count=0;
            foreach(var actor in attackers)if(!actor.data.ocean)count++;
            return count;
        }
        public AttackerSnapshot DefenseActorAt(int index) => defenseActors[index];
        public float DefenseAge => Mathf.Max(0,(float)(DefenseClock-Defense.phaseAt));
        public float SwarmAge => Mathf.Max(0,(float)(DefenseClock-Defense.beginsAt));
        public float DefenseCountdown => Defense.phase is DefensePhase.Warning or DefensePhase.Encirclement
            ? Mathf.Max(0,(float)(Defense.assaultAt-DefenseClock)) : 0;
        public bool DefenseAlarm => Defense.phase is DefensePhase.Encirclement or DefensePhase.Assault or DefensePhase.Resolution;
        public float DefenseBlackout
        {
            get
            {
                var snapshot = Defense;
                if (snapshot.phase is DefensePhase.Warning or DefensePhase.Encirclement)
                {
                    double duration = Math.Max(.01, snapshot.assaultAt - snapshot.beginsAt);
                    float progress = (float)((DefenseClock - snapshot.beginsAt) / duration);
                    return Mathf.SmoothStep(snapshot.initialBlackout, 1f, progress);
                }
                if (snapshot.phase is DefensePhase.Assault or DefensePhase.Resolution) return 1f;
                if (snapshot.blackoutFadeAt <= 0 || !defenseTuning) return 0f;
                float elapsed = (float)(DefenseClock - snapshot.blackoutFadeAt);
                return 1f - Mathf.SmoothStep(0f, 1f, elapsed / Mathf.Max(.25f, defenseTuning.blackoutFadeSeconds));
            }
        }
        internal Vector3 DefenseApproachFocus
        {
            get
            {
                var raid=Defense;
                if(raid.phase==DefensePhase.Idle)return DefenseCenter;
                if(raid.phase==DefensePhase.Assault && !raid.formingSortie && raid.wave>0)
                {
                    foreach(var actor in defenseActors)
                        if(actor.group==raid.wave && !actor.ocean && actor.pose!=AttackerPose.Retreat)
                            return actor.position;
                    return raid.sortieFocusPoint;
                }
                return raid.sortieFocusSlot<0?raid.sortieFocusPoint:SampleDefenseSlot(raid.sortieFocusSlot).Position;
            }
        }
        public Vector3 DefenseCenter => fieldAnchor?fieldAnchor.position:
            NereidVessel.Active?NereidVessel.Active.transform.TransformPoint(new Vector3(0,-1.195f,-2)):tuning.reservoirPoint;
        public double DefenseClock => !NetworkObject || TimeManager==null?Time.timeAsDouble:
            TimeManager.TicksToTime(TimeManager.Tick)+TimeManager.GetTickElapsedAsDouble();
        public float DefenseConcealment => defenseTuning?DefenseBlackout*defenseTuning.concealment:0;

        DefenseAtmosphereView.OrbitPose SampleDefenseSlot(int slot)
        {
            var snapshot=Defense;
            float approachAge=(float)(DefenseClock-snapshot.assaultAt);
            return DefenseAtmosphereView.SampleSwimmer(snapshot.seed,slot,approachAge,defenseTuning.encirclementSeconds,
                DefenseCenter,snapshot.approachStart,snapshot.approachEnd);
        }

        void LoadDefenseSettings()
        {
            if(!defenseTuning)defenseTuning=Resources.Load<DefenseTuning>("ExpeditionDefense");
            if(!defenseTuning){defenseTuning=ScriptableObject.CreateInstance<DefenseTuning>();ownsDefenseTuning=true;}
        }

        void ResetDefense(double blackoutFadeAt=0,bool keepOcean=false)
        {
            for(int i=attackers.Count-1;i>=0;i--)
            {
                var a=attackers[i];
                if(keepOcean && a.data.ocean)continue;
                ReleaseVictim(a);ClearHooks(a,false);
                if(a.collider)Destroy(a.collider.gameObject);
                attackers.RemoveAt(i);
            }
            if(!keepOcean)defenseActors.Clear();
            inkClouds.Clear();activeRaid=null;
            ResetOceanPopulation();
            defenseState.Value=new DefenseSnapshot{integrity=ProgressionIntegrity,
                maximum=ProgressionIntegrity,blackoutFadeAt=blackoutFadeAt};
        }

        partial void ApplyNextTrialSeed(ref int seed);

        internal bool BeginDefense(HungerReport report,bool provoked=false)
        {
            var world=RaidWorld.Instance;
            if(!BaseRaidsEnabled || !IsServerInitialized || world?.Team==null || !NereidVessel.Active || WaveActive || !report.Attack ||
                SpawnLayout?.raiderEnabled==false)return false;
            int crew=0;
            foreach(var diver in DiverMotor.ServerDivers)if(diver && !diver.IsDead)crew++;
            int budget=defenseTuning.Budget(report.deficit,report.required,world.progression.foodRequired*TeamProgress.FoodScale,crew,report.mitigation);
            if(budget<=0)return false;
            int seed=UnityEngine.Random.Range(1,int.MaxValue);
            ApplyNextTrialSeed(ref seed);
            var record=new DefenseRecord{
                seed=seed,budget=budget,appetite=report.required,deficit=report.deficit,
                mitigation=report.mitigation,integrity=ProgressionIntegrity,provoked=provoked,
                initialStock=world.Team.tank.FindAll(item=>item!=null&&!item.IsSalvage).Count,initialStockValid=true
            };
            world.Team.ongoingDefense=record;
            StartDefense(record);
            world.ArchiveDefense();
            return true;
        }

        internal void ResumeDefense(DefenseRecord record)
        {
            if(!BaseRaidsEnabled || !IsServerInitialized || !WorldReady || record==null || DefenseActive || !NereidVessel.Active)return;
            var world=RaidWorld.Instance;
            world.Team.tank.AddRange(record.inTransit);
            record.inTransit.Clear();
            StartDefense(record);
            if(record.breached && !record.resolutionComplete)
                LaunchTheftSchool(record.UnclaimedFish>0?record.remainingCarriers:0);
            world.ArchiveDefense();
        }

        void StartDefense(DefenseRecord record)
        {
            ClearOceanPredators(keepReinforcements:true);
            activeRaid=record;
            raidRandom=new System.Random(record.seed ^ record.spent);
            double now=DefenseClock;
            SelectDefenseApproach(record.seed,out var approachStart,out var approachEnd);
            bool withdrawing=record.breached || record.spent>=record.budget;
            defenseState.Value=new DefenseSnapshot {
                seed=record.seed, budget=record.budget, spent=record.spent, lost=record.lost, returned=record.Recovered,
                integrity=Mathf.Clamp(record.integrity,0,ProgressionIntegrity),maximum=ProgressionIntegrity,
                severity=record.deficit, phase=record.resolutionComplete?DefensePhase.Recovery:withdrawing?DefensePhase.Resolution:DefensePhase.Warning,
                initialBlackout=DefenseBlackout,
                breached=record.breached, provoked=record.provoked, beginsAt=now,phaseAt=now,
                blackoutFadeAt=record.resolutionComplete?now+defenseTuning.blackoutHoldSeconds:0,
                assaultAt=now+defenseTuning.warningSeconds+defenseTuning.encirclementSeconds,
                approachStart=approachStart,approachEnd=approachEnd,
                initialStock=record.initialStock,initialStockValid=record.initialStockValid,
                condition=record.breached?FieldCondition.Broken:FieldCondition.Normal
            };
            nextActorSnapshot=0;
            groupSerial=0;
            passDeadline=0;
            repelledGroups.Clear();
            withdrawingEscorts.Clear();
            oppositeCounterFlank=false;
            if(!withdrawing && !record.resolutionComplete)FishActor.ScatterFromDefense(DefenseCenter,19f,3.5f,depthTier);
        }

        void SelectDefenseApproach(int seed,out Vector3 start,out Vector3 end)
        {
            var vessel=NereidVessel.Active;
            var center=DefenseCenter;
            Vector3 broadside=vessel.transform.right*((seed&1)==0?1:-1);
            Vector3 extent=fieldView?fieldView.transform.lossyScale:Vector3.one;
            float hullSide=fieldView?fieldView.radii.x*extent.x:10;
            Vector3 higher=center+Vector3.up*(defenseTuning.schoolHeight*extent.y);
            var school=DefenseAtmosphereView.Stock;
            float finishDistance=Mathf.Max(school.orbitRadius,Mathf.Max(hullSide+6,defenseTuning.arrivalDistance));
            float startDistance=Mathf.Max(Mathf.Max(finishDistance+48,defenseTuning.schoolTravelDistance+40),school.BankRadius);
            Vector3 bestStart=higher+broadside*startDistance;
            Vector3 bestEnd=higher+broadside*finishDistance;
            float bestScore=-1;
            var markers=SpawnLayout?.defenseApproaches;
            if(markers!=null)for(int i=0;i<markers.Length;i++)
            {
                var marker=markers[(i+(seed&int.MaxValue)%markers.Length)%markers.Length];
                if(!marker)continue;
                var horizontal=Vector3.ProjectOnPlane(marker.position-center,Vector3.up);
                if(horizontal.sqrMagnitude<1)continue;
                var near=higher+horizontal.normalized*finishDistance;
                var far=higher+horizontal.normalized*startDistance+Vector3.up*1.25f;
                Consider(far,near,.06f);
            }
            for(int height=0;height<3;height++)
            for(int i=0;i<18;i++)
            {
                int lane=i%9;
                float angle=((lane+1)/2)*13*(lane%2==0?-1:1);
                Vector3 heading=Quaternion.AngleAxis(angle,Vector3.up)*broadside*(i<9?1:-1);
                Vector3 altitude=higher+Vector3.up*(height*2.7f);
                Vector3 near=altitude+heading*finishDistance-Vector3.up*.12f;
                Vector3 far=altitude+heading*(startDistance-height*4f)+Vector3.up*1.25f;
                Consider(far,near,0);
            }
            start=bestStart;
            end=bestEnd;

            void Consider(Vector3 far,Vector3 near,float markerPreference)
            {
                if(!MarineSpawn.InOpenWater(depthTier,near,.9f) || !DefensePathClear(far,near))return;
                TryDefenseWindow(near,far,out _,out float opening);
                float score=opening+markerPreference;
                if(score<=bestScore)return;
                bestScore=score;
                bestStart=far;
                bestEnd=near;
            }
        }

        internal bool TryDefenseWindow(Vector3 near,Vector3 far,out Vector3 bestEye)
            => TryDefenseWindow(near,far,out bestEye,out _);

        bool TryDefenseWindow(Vector3 near,Vector3 far,out Vector3 bestEye,out float best)
        {
            bestEye=default;
            best=0;
            var vessel=NereidVessel.Active;
            var room=vessel?vessel.ObservationRoom():null;
            if(!room)return false;
            int side=Vector3.Dot(near-DefenseCenter,vessel.transform.right)<0?-1:1;
            var outward=vessel.transform.right*side;
            var forward=room.forward;
            for(int index=1;index<=3;index++)
            {
                var window=room.Find((side<0?"Port":"Starboard")+" observation window "+index);
                if(!window)continue;
                Vector3 aboveDeck=window.position-outward*1.22f+Vector3.up*.6f;
                int floors=Physics.RaycastNonAlloc(aboveDeck,Vector3.down,escapeSightHits,4,obstacleMask,QueryTriggerInteraction.Ignore);
                float nearest=float.PositiveInfinity;
                for(int floor=0;floor<floors;floor++)
                {
                    var hit=escapeSightHits[floor];
                    if(hit.normal.y>=.8f && hit.collider.transform.IsChildOf(room))
                        nearest=Mathf.Min(nearest,hit.distance);
                }
                if(!float.IsFinite(nearest))continue;
                // The standing view is 0.60 m above the diver's centred 1.80 m capsule.
                Vector3 eye=aboveDeck+Vector3.up*(1.51f-nearest);
                if(!vessel.ContainsSealed(eye) || !WindowRay(window,eye,outward,near,out float nearScore) ||
                    !WindowRay(window,eye,outward,far,out float farScore))continue;
                Vector3 centre=Vector3.Lerp(near,far,.45f);
                float roomToEitherSide=0;
                if(WindowRay(window,eye,outward,centre-forward*15,out _))roomToEitherSide+=.46f;
                if(WindowRay(window,eye,outward,centre+forward*15,out _))roomToEitherSide+=.46f;
                if(WindowRay(window,eye,outward,centre+Vector3.up*11,out _))roomToEitherSide+=.28f;
                float score=nearScore*.65f+farScore*.35f+roomToEitherSide;
                if(score<=best)continue;
                best=score;
                bestEye=eye;
            }
            return best>0;
        }

        bool WindowRay(Transform window,Vector3 eye,Vector3 outward,Vector3 target,out float score)
        {
            score=0;
            Vector3 ray=target-eye;
            float outwardTravel=Vector3.Dot(ray,outward);
            if(outwardTravel<4)return false;
            float intercept=Vector3.Dot(window.position-eye,outward)/outwardTravel;
            var local=window.InverseTransformPoint(eye+ray*intercept);
            if(Mathf.Abs(local.y)>1.26f || Mathf.Abs(local.z)>1.57f)return false;

            int count=Physics.RaycastNonAlloc(eye,ray.normalized,escapeSightHits,ray.magnitude-.45f,
                obstacleMask,QueryTriggerInteraction.Ignore);
            if(count==escapeSightHits.Length)return false;
            for(int index=0;index<count;index++)
            {
                var surface=escapeSightHits[index].collider;
                if(!IsObservationGlass(surface.transform) && !surface.GetComponentInParent<DiverMotor>())return false;
            }
            score=1-.36f*Mathf.Abs(local.y)-.23f*Mathf.Abs(local.z);
            return true;
        }

        void AdvanceDefense(DefensePhase phase)
        {
            var current=Defense;
            current.phase=phase;
            current.phaseAt=DefenseClock;
            current.formingSortie=false;
            if(phase==DefensePhase.Resolution && activeRaid!=null)
            {
                activeRaid.repelled=RepelledThreat.None;
                activeRaid.defendedBearing=0;
            }
            if(phase==DefensePhase.Recovery)current.blackoutFadeAt=current.phaseAt+defenseTuning.blackoutHoldSeconds;
            defenseState.Value=current;
        }

        void TickDefense(float dt)
        {
            var vessel=NereidVessel.Active;
            if(vessel && !fieldView)
            {
                LocateDefenseField();
                if(!fieldAnchor)fieldAnchor=vessel.authoredRail?vessel.authoredRail.aquarium:null;
            }
            double now=DefenseClock;
            if(inkClouds.Count>0 && now-inkClouds[0].at>=defenseTuning.inkSeconds)inkClouds.RemoveAt(0);
            if(!BaseRaidsEnabled || !DefenseActive || activeRaid==null)return;
            var snapshot=Defense;
            float age=(float)(now-snapshot.phaseAt);
            switch(snapshot.phase)
            {
                case DefensePhase.Warning:
                    if(now>=snapshot.assaultAt-defenseTuning.encirclementSeconds)AdvanceDefense(DefensePhase.Encirclement);
                    break;
                case DefensePhase.Encirclement:
                    if(now>=snapshot.assaultAt)
                    {
                        nextGroupAt=now;
                        AdvanceDefense(DefensePhase.Assault);
                    }
                    break;
                case DefensePhase.Assault:
                    if(age>=defenseTuning.maximumAssaultSeconds || activeRaid.spent>=activeRaid.budget && AssaultActorCount()==0)
                        AdvanceDefense(DefensePhase.Resolution);
                    else if(now>=nextGroupAt)
                    {
                        TickSorties(now);
                    }
                    break;
                case DefensePhase.Resolution:
                    if(AssaultActorCount()==0)
                    {
                        activeRaid.resolutionComplete=true;
                        AdvanceDefense(DefensePhase.Recovery);
                        RaidWorld.Instance?.ArchiveDefense();
                    }
                    break;
                case DefensePhase.Recovery:
                    var recovering=Defense;
                    recovering.condition=FieldCondition.Restoring;
                    recovering.integrity=Mathf.Lerp(activeRaid.integrity,recovering.maximum,Mathf.Clamp01(age/defenseTuning.restorationSeconds));
                    defenseState.Value=recovering;
                    if(age>=defenseTuning.restorationSeconds)
                    {
                        var world=RaidWorld.Instance;
                        if(world?.Team!=null)world.Team.ongoingDefense=null;
                        ResetDefense(recovering.blackoutFadeAt,keepOcean:true);
                        world?.ArchiveDefense();
                    }
                    break;
            }
            for(int i=attackers.Count-1;i>=0;i--)
            {
                if(i>=attackers.Count)continue;
                var attacker=attackers[i];
                if(attacker.data.ocean)continue;
                if(Defense.phase==DefensePhase.Assault && withdrawingEscorts.Contains(attacker.data.id) &&
                    attacker.hooks.Count==0 && attacker.data.victim<0)
                {
                    attacker.life+=dt;
                    TickDefenseEscape(i,attacker,dt,false);
                }
                else TickAttacker(i,dt);
                if(attacker.collider && attacker.data.forward.sqrMagnitude>.001f)
                    attacker.collider.transform.rotation=Quaternion.LookRotation(attacker.data.forward);
            }
            if(now>=nextActorSnapshot)
            {
                nextActorSnapshot=now+.1;
                PublishAttackers();
            }
            RefreshFieldCondition();
        }

        int AvailableBudget()
        {
            int planned=activeRaid.spent;
            foreach(var attacker in attackers)planned+=attacker.cost;
            return activeRaid.budget-planned;
        }

        enum Sortie { Breach, Infiltrate, Hunt, Probe }

        // Award a break only for a landed catch. A snapped line, a free-swimming remora,
        // a wild patrol or a casualty after the field fails cannot disorganise this wing.
        void RepelSortie(DefenseAttacker landed)
        {
            if(activeRaid==null || !landed.sortieMember || landed.data.ocean || Defense.phase!=DefensePhase.Assault ||
                Defense.breached || landed.hooks.Count==0)return;
            var kind=landed.data.kind;
            if(kind!=DefenseSpecies.Rammer && !(kind==DefenseSpecies.Remora && landed.attached))return;
            foreach(var hook in landed.hooks)hook.tool?.ConfirmShieldDefense();
            if(!repelledGroups.Add(landed.data.group))return;
            foreach(var wing in attackers)
            {
                if(wing==landed || !wing.sortieMember || wing.data.group!=landed.data.group || wing.attached ||
                    wing.hooks.Count>0 || wing.data.victim>=0 || wing.haul!=null ||
                    wing.data.pose is AttackerPose.Strike or AttackerPose.Tongue)continue;
                withdrawingEscorts.Add(wing.data.id);
                wing.finishedPass=true;
                wing.counter=false;
                wing.target=null;
                SetPose(wing,AttackerPose.Retreat,0);
                wing.unseenSince=-1;
            }
            // One bank change may be pending at a time; catching more fish never stacks the pause.
            if(activeRaid.repelled!=RepelledThreat.None)return;
            var bearing=Vector3.ProjectOnPlane((landed.attached?landed.data.shieldContact:landed.data.position)-DefenseCenter,Vector3.up);
            if(bearing.sqrMagnitude<1f)bearing=landed.sortieBearing;
            activeRaid.repelled=kind==DefenseSpecies.Rammer?RepelledThreat.Rammer:RepelledThreat.LatchedRemora;
            activeRaid.defendedBearing=Mathf.Atan2(bearing.x,bearing.z)*Mathf.Rad2Deg;
            oppositeCounterFlank=false;
            nextGroupAt=Math.Max(nextGroupAt,DefenseClock+Mathf.Max(3.5f,defenseTuning.retreatSeconds));
            var s=Defense;
            s.formingSortie=false;
            s.sortieAt=0;
            defenseState.Value=s;
        }

        Sortie SortieFor(int group)
        {
            if(activeRaid.repelled==RepelledThreat.Rammer)return Sortie.Infiltrate;
            if(activeRaid.repelled==RepelledThreat.LatchedRemora)return Sortie.Probe;
            if(group==1 || (group-1)%3==0)return Sortie.Breach;
            bool ambushFirst=(activeRaid.seed&1)!=0;
            return ((group-1)%3==1)==ambushFirst?Sortie.Hunt:Sortie.Infiltrate;
        }

        static DefenseSpecies SortieRole(Sortie plan,int rank)=>plan switch {
            Sortie.Breach=>rank switch {0=>DefenseSpecies.Rammer,1=>DefenseSpecies.Remora,2=>DefenseSpecies.Stalker,_=>DefenseSpecies.Rammer},
            Sortie.Infiltrate=>rank switch {0=>DefenseSpecies.Remora,1=>DefenseSpecies.Thief,2=>DefenseSpecies.Remora,_=>DefenseSpecies.Rammer},
            Sortie.Probe=>rank==0?DefenseSpecies.Thief:DefenseSpecies.Stalker,
            _=>rank switch {0=>DefenseSpecies.Abductor,1=>DefenseSpecies.Stalker,2=>DefenseSpecies.Thief,_=>DefenseSpecies.Stalker}
        };

        void TickSorties(double now)
        {
            var snapshot=Defense;
            bool responding=activeRaid.repelled!=RepelledThreat.None;
            if((groupSerial>0 || responding) && !snapshot.formingSortie)
            {
                // Wait for this shoal to make contact. A grapple or a latched remora is an
                // ongoing player interaction, so it does not block the next free-swimming shoal.
                bool approaching=false;
                foreach(var a in attackers)
                {
                    if(!a.sortieMember || a.data.group!=groupSerial || a.finishedPass || a.attached ||
                        a.hooks.Count>0 || a.data.victim>=0)continue;
                    if(now<passDeadline || a.data.pose is AttackerPose.Strike or AttackerPose.Windup or AttackerPose.Tongue)
                        approaching=true;
                    else if(!IsPursuingExposedDiver(a) || a.life>38f)a.finishedPass=true;
                }
                if(approaching || AvailableBudget()<=0 || AssaultActorCount()>=SortieCapacity()){nextGroupAt=now+.40;return;}
                int slot=FindSortieFocus(groupSerial+1,out var focus);
                nextGroupAt=now+Mathf.Lerp(defenseTuning.firstGroupGap,defenseTuning.lateGroupGap,
                    Mathf.Clamp01((activeRaid.budget-5f)/29f));
                // Hold the replacement sector in space while its swimmers orbit through it.
                // A single moving silhouette could cross back into the sector the crew just defended.
                snapshot.sortieFocusSlot=responding?-1:slot;
                snapshot.sortieFocusPoint=focus;
                snapshot.sortieAt=nextGroupAt;
                snapshot.formingSortie=true;
                defenseState.Value=snapshot;
                return;
            }
            if(LaunchGroup(now))return;
            if(responding)
            {
                // If this flank has become blocked, telegraph the alternative before releasing any swimmers.
                oppositeCounterFlank=!oppositeCounterFlank;
                snapshot.formingSortie=false;
                defenseState.Value=snapshot;
            }
            nextGroupAt=now+1.25;
        }

        int FindSortieFocus(int group,out Vector3 fallback)
        {
            Vector3 previous=Vector3.ProjectOnPlane(Defense.sortieFocusPoint-DefenseCenter,Vector3.up).normalized;
            float turn=((group+activeRaid.seed)&1)==0?108:-128;
            var direction=Quaternion.AngleAxis(turn,Vector3.up)*previous;
            var plan=SortieFor(group);
            if(activeRaid.repelled!=RepelledThreat.None)
            {
                float turnSign=((group+activeRaid.seed)&1)==0?1:-1;
                if(oppositeCounterFlank)turnSign=-turnSign;
                direction=Quaternion.AngleAxis(activeRaid.defendedBearing+turnSign*116f,Vector3.up)*Vector3.forward;
            }
            else if(plan==Sortie.Hunt)
            {
                foreach(var diver in DiverMotor.ServerDivers)
                {
                    if(!EligibleVictim(diver))continue;
                    var flank=Vector3.ProjectOnPlane(diver.transform.position-DefenseCenter,Vector3.up);
                    if(flank.sqrMagnitude>16)direction=Vector3.Slerp(direction,flank.normalized,.48f);
                    break;
                }
            }
            fallback=DefenseCenter+direction*defenseTuning.arrivalDistance;
            int focus=-1;
            float best=float.NegativeInfinity;
            var lead=SortieRole(plan,0);
            for(int slot=0;slot<DefenseAtmosphereView.SwarmSlotCount;slot++)
            {
                if((Defense.promoted&(1UL<<slot))!=0)continue;
                var position=SampleDefenseSlot(slot).Position-DefenseCenter;
                if(!ClearOfDefendedSide(position))continue;
                float alignment=Vector3.Dot(Vector3.ProjectOnPlane(position,Vector3.up).normalized,direction);
                float score=alignment+(slot%DefenseAtmosphereView.SpeciesCount==(int)lead ? .22f : 0);
                if(score<=best)continue;
                best=score;
                focus=slot;
            }
            if(activeRaid.repelled!=RepelledThreat.None && focus>=0)fallback=SampleDefenseSlot(focus).Position;
            return focus;
        }

        bool ClearOfDefendedSide(Vector3 fromCenter,Vector3 announced=default)
        {
            if(activeRaid.repelled==RepelledThreat.None || activeRaid.breached || Defense.phase!=DefensePhase.Assault)return true;
            float angle=Mathf.Atan2(fromCenter.x,fromCenter.z)*Mathf.Rad2Deg;
            return Mathf.Abs(Mathf.DeltaAngle(activeRaid.defendedBearing,angle))>=65f &&
                (announced==Vector3.zero || Vector3.Dot(Vector3.ProjectOnPlane(fromCenter,Vector3.up).normalized,announced)>.36f);
        }

        int SortieCapacity()
        {
            int crew=0;
            foreach(var diver in DiverMotor.ServerDivers)if(diver && !diver.IsDead && !diver.IsHelpless)crew++;
            return Mathf.Clamp(defenseTuning.baseActive+Mathf.Max(0,crew-1)*defenseTuning.activePerExtraDiver,1,defenseTuning.maximumActive);
        }

        bool LaunchGroup(double now)
        {
            int cap=SortieCapacity();
            int group=groupSerial+1;
            int extra=Mathf.Max(0,cap-defenseTuning.baseActive)/Mathf.Max(1,defenseTuning.activePerExtraDiver);
            int size=Mathf.Min(defenseTuning.maximumGroup,cap-AssaultActorCount(),2+extra+(group>1 && activeRaid.budget>=12?1:0));
            bool responding=activeRaid.repelled!=RepelledThreat.None;
            bool opening=group==1 && !responding;
            if(responding)size=Mathf.Min(size,2);
            int lane=opening?raidRandom.Next(DefenseAtmosphereView.LeadSlots):Mathf.Max(0,Defense.sortieFocusSlot);
            var plan=SortieFor(group);
            int count=0,firstSlot=-1;
            Vector3 focus=opening?SampleDefenseSlot(lane).Position:DefenseApproachFocus;
            Vector3 bearing=Vector3.ProjectOnPlane(focus-DefenseCenter,Vector3.up).normalized;
            // An exposed diver gives one swimmer a hunting role. A repelled wing still
            // obeys its lighter counter-flank plan and a sheltered crew draws the normal raid.
            var quarry=responding?null:ExposedCrewNear(DefenseCenter);
            int hunterRank=-1;
            var hunterCard=defenseTuning.For(DefenseSpecies.Abductor);
            if(hunterCard==null || AvailableBudget()<hunterCard.cost)hunterCard=defenseTuning.For(DefenseSpecies.Stalker);
            var ram=defenseTuning.For(DefenseSpecies.Rammer);
            if(quarry && hunterCard!=null && AvailableBudget()>=hunterCard.cost &&
                !attackers.Exists(x=>!x.data.ocean && !x.finishedPass && x.data.kind==hunterCard.kind))
                hunterRank=opening && size>1 && ram!=null && AvailableBudget()>=ram.cost+hunterCard.cost+1 ? 1:0;
            float travel=0;
            for(int i=0;i<size && AvailableBudget()>0;i++)
            {
                var role=i==hunterRank?hunterCard.kind:SortieRole(plan,i);
                var card=ChooseAttacker(role,AvailableBudget(),i==hunterRank);
                bool hunter=quarry && card!=null && card.kind is (DefenseSpecies.Abductor or DefenseSpecies.Stalker);
                if(card==null || !TryArrival(lane,card.kind,out var point,out var slot,bearing,
                    (entry,index)=>TrySpawnAttacker(card,entry,index,group,false),hunter?quarry:null))continue;
                var actor=attackers[^1];
                actor.sortieMember=true;
                actor.sortieBearing=bearing;
                if(count==0)
                {
                    firstSlot=slot;
                    focus=point;
                    bearing=Vector3.ProjectOnPlane(point-DefenseCenter,Vector3.up).normalized;
                    actor.sortieBearing=bearing;
                }
                actor.sortieRank=count++;
                actor.goal=point+actor.data.forward*(2.2f+1.5f*actor.sortieRank);
                travel=Mathf.Max(travel,Vector3.Distance(point,DefenseCenter)/Mathf.Max(1,card.speed));
            }
            if(count==0)return false;
            groupSerial=group;
            passDeadline=now+travel+defenseTuning.sortieContactSeconds;
            nextGroupAt=now+Mathf.Max(2,travel*.50f);
            var snapshot=Defense;
            snapshot.wave=group;
            snapshot.sortieFocusSlot=firstSlot;
            snapshot.sortieFocusPoint=focus;
            snapshot.formingSortie=false;
            snapshot.sortieAt=now;
            defenseState.Value=snapshot;
            if(responding)
            {
                activeRaid.repelled=RepelledThreat.None;
                activeRaid.defendedBearing=0;
                RaidWorld.Instance?.ArchiveDefense();
            }
            return true;
        }

        DefenseTuning.Species ChooseAttacker(DefenseSpecies wanted,int remaining,bool hunting=false)
        {
            DefenseTuning.Species fallback=null;
            int eligible=0;
            foreach(var card in defenseTuning.species)
            {
                if(card==null || card.cost<=0 || card.cost>remaining || activeRaid.budget<8 &&
                    (card.kind==DefenseSpecies.Remora || card.kind==DefenseSpecies.Abductor && !hunting))continue;
                if(activeRaid.repelled!=RepelledThreat.None && card.kind is (DefenseSpecies.Rammer or DefenseSpecies.Abductor) ||
                    activeRaid.repelled==RepelledThreat.LatchedRemora && card.kind==DefenseSpecies.Remora)continue;
                int count=0;
                foreach(var actor in attackers)if(!actor.data.ocean && actor.data.kind==card.kind)count++;
                if(count>=card.simultaneous)continue;
                if(card.kind==wanted)return card;
                if(raidRandom.Next(++eligible)==0)fallback=card;
            }
            return fallback;
        }

        bool TryArrival(int lane,DefenseSpecies species,out Vector3 point,out int slot,Vector3 bearing=default,
            System.Func<Vector3,int,bool> accept=null,DiverMotor huntingNear=null)
        {
            Vector3 center=DefenseCenter;
            if(Defense.phase==DefensePhase.Assault)
            {
                int count=DefenseAtmosphereView.SwarmSlotCount;
                int lead=DefenseAtmosphereView.LeadSlots;
                // Promote visible bodies from one sector. Other legal entries remain available
                // if that sector is obstructed or its matching silhouettes have been spent.
                bool opening=groupSerial==0 && (activeRaid.breached || activeRaid.repelled==RepelledThreat.None);
                if(huntingNear)
                {
                    // Use an existing swimmer on the diver's side of the boat, ideally beyond
                    // tongue range so the crew sees the approach. Never materialise it at the prey.
                    float best=float.PositiveInfinity;
                    int nearest=-1;
                    var chest=CaptiveChest(huntingNear);
                    for(int i=0;i<count;i++)
                    {
                        if((Defense.promoted&(1UL<<i))!=0 || i%DefenseAtmosphereView.SpeciesCount!=(int)species)continue;
                        var swimmer=SampleDefenseSlot(i);
                        float distance=Vector3.Distance(swimmer.Position,chest);
                        var offShip=Vector3.ProjectOnPlane(chest-center,Vector3.up).normalized;
                        float seaward=Vector3.Dot(offShip,(swimmer.Position-chest).normalized);
                        float score=Mathf.Abs(distance-defenseTuning.squidTongueRange*1.55f)+Mathf.Max(0,.35f-seaward)*18;
                        if(score>=best || distance>RaidSearchRadius || !ClearDefenseLine(swimmer.Position,chest,huntingNear) ||
                            !TongueOutsideShield(swimmer.Position,chest) || !OutsideAttackEntry(species,swimmer.Position,swimmer.Forward,swimmer.Scale) ||
                            !MarineSpawn.InOpenWater(depthTier,swimmer.Position,.55f*swimmer.Scale))continue;
                        nearest=i;best=score;
                    }
                    if(nearest>=0)
                    {
                        var p=SampleDefenseSlot(nearest).Position;
                        if(accept==null || accept(p,nearest)){slot=nearest;point=p;return true;}
                    }
                    bearing=Vector3.ProjectOnPlane(chest-center,Vector3.up).normalized;
                }
                int passes=opening && !huntingNear || bearing==Vector3.zero?1:2;
                for(int pass=0;pass<passes;pass++)
                for(int i=0;i<count;i++)
                {
                    slot=opening
                        ? i<lead ? (lane+i)%lead : lead+(lane+i-lead)%(count-lead)
                        : (lane+i)%count;
                    if((Defense.promoted&(1UL<<slot))!=0 || slot%DefenseAtmosphereView.SpeciesCount!=(int)species)continue;
                    var pose=SampleDefenseSlot(slot);
                    if(!ClearOfDefendedSide(pose.Position-center,bearing))continue;
                    if(passes>1 && pass==0 && Vector3.Dot(bearing,Vector3.ProjectOnPlane(pose.Position-center,Vector3.up).normalized)<.63f)continue;
                    if(!OutsideAttackEntry(species,pose.Position,pose.Forward,pose.Scale) ||
                        !MarineSpawn.InOpenWater(depthTier,pose.Position,.55f*pose.Scale) ||
                        species is not (DefenseSpecies.Remora or DefenseSpecies.Rammer) && !FindPath(pose.Position,FieldContact(pose.Position),out _) ||
                        accept!=null && !accept(pose.Position,slot))continue;
                    point=pose.Position;return true;
                }
            }
            float entryScale=defenseTuning.large*1.16f*defenseTuning.For(species).silhouetteScale*DefenseAtmosphereView.Stock.bodyScale;
            var authored=SpawnLayout?.defenseApproaches;
            if(authored!=null)
            {
                for(int i=0;i<authored.Length;i++)
                {
                    var marker=authored[(i+lane)%authored.Length];
                    if(marker && ClearOfDefendedSide(marker.position-center,bearing) && Vector3.Distance(marker.position,center)>=7 && MarineSpawn.InOpenWater(depthTier,marker.position,.4f) &&
                        OutsideAttackEntry(species,marker.position,(center-marker.position).normalized,entryScale) &&
                        !CrewSeesEscape(marker.position,DefenseAtmosphereView.Stock.darkDrawingDistance) &&
                        ReefHabitats.CanArrive(marker.position,7,12) &&
                        (species is DefenseSpecies.Remora or DefenseSpecies.Rammer || FindPath(marker.position,FieldContact(marker.position),out _)) &&
                        (accept==null || accept(marker.position,-1)))
                    {point=marker.position;slot=-1;return true;}
                }
            }
            // A wave can outlast its available silhouettes. Search for covered approach lanes.
            for(int attempt=0;attempt<15;attempt++)
            {
                Vector3 direction=bearing==Vector3.zero
                    ?Quaternion.AngleAxis(lane*29+attempt*137.5f,Vector3.up)*Vector3.forward
                    :Quaternion.AngleAxis(attempt*137.5f,Vector3.up)*bearing;
                var candidate=center+direction*(27+attempt%3*9)+Vector3.up*(2+attempt%4*1.7f);
                if(!ClearOfDefendedSide(candidate-center,bearing))continue;
                if(!MarineSpawn.InOpenWater(depthTier,candidate,.7f) ||
                    !OutsideAttackEntry(species,candidate,(center-candidate).normalized,entryScale) ||
                    CrewSeesEscape(candidate,DefenseAtmosphereView.Stock.darkDrawingDistance) ||
                    species is not (DefenseSpecies.Remora or DefenseSpecies.Rammer) && !FindPath(candidate,FieldContact(candidate),out _) ||
                    accept!=null && !accept(candidate,-1))continue;
                point=candidate;slot=-1;return true;
            }
            point=default;slot=-1;
            return false;
        }

        void PublishAttackers()
        {
            int published=0;
            // HUD and defense telemetry read the leading sortie; sonar and harpoons read both groups.
            for(int ocean=DefenseActive?0:1;ocean<=1;ocean++)
            foreach(var actor in attackers)
            {
                var data=actor.data;
                if(data.ocean!=(ocean==1))continue;
                data.shieldAttached=actor.attached;
                data.hookCount=(byte)actor.hooks.Count;
                var quarry=VisibleQuarry(actor);
                data.huntedOwnerPlusOne=quarry?quarry.OwnerId+1:0;
                data.huntedObjectId=quarry?quarry.ObjectId:-1;
                data.huntObservedAt=quarry?DefenseClock:0;
                data.fightRemaining=1-Mathf.Clamp01(actor.progress/FightWork(actor));
                data.urgency=actor.data.victim>=0?DefenseUrgency.Rescue:
                    data.ocean?DefenseUrgency.None:
                    actor.haul!=null || actor.seekingStock?DefenseUrgency.Stock:
                    actor.attached || Defense.phase==DefensePhase.Assault && !actor.target && data.hookCount==0 &&
                    data.pose is AttackerPose.Approach or AttackerPose.Windup or AttackerPose.Strike
                        ?DefenseUrgency.Shield:DefenseUrgency.None;
                if(published<defenseActors.Count)defenseActors[published]=data;
                else defenseActors.Add(data);
                published++;
            }
            while(defenseActors.Count>published)defenseActors.RemoveAt(defenseActors.Count-1);
        }

        internal bool RaidHunterTargets(int owner)
        {
            if(Defense.phase!=DefensePhase.Assault)return false;
            foreach(var actor in defenseActors)
                if(actor.huntedOwnerPlusOne==owner+1)return true;
            return false;
        }

        internal bool TryDefenseFight(int id,out AttackerSnapshot target)
        {
            if(id>0)foreach(var actor in defenseActors)
                if(actor.id==id){target=actor;return true;}
            target=default;
            return false;
        }

        public bool TryDefenseAnchor(int id,out Vector3 position)
        {
            if(id>0)
            {
                if(IsServerInitialized)foreach(var a in attackers)if(a.data.id==id){position=a.data.position+Quaternion.LookRotation(a.data.forward)*a.data.impactOffset;return true;}
                foreach(var a in defenseActors)if(a.id==id){position=a.position+Quaternion.LookRotation(a.forward)*a.impactOffset;return true;}
            }
            position=default;return false;
        }

        bool ShieldContains(Vector3 point)
        {
            if(!NereidVessel.Active || Defense.breached && Defense.phase!=DefensePhase.Recovery)return false;
            if(fieldView)return fieldView.ContainsWorld(point);
            Vector3 local=fieldAnchor?fieldAnchor.InverseTransformPoint(point):point-DefenseCenter;
            return new Vector3(local.x/fieldRadii.x,local.y/fieldRadii.y,local.z/fieldRadii.z).sqrMagnitude<1;
        }

        internal Vector3 FieldContact(Vector3 from,float outwardOffset=0)
        {
            if(fieldView)
            {
                Vector3 localPoint=fieldView.transform.InverseTransformPoint(from);
                localPoint.y=Mathf.Min(localPoint.y,fieldView.RimHeight-.92f);
                return fieldView.ContactWorld(fieldView.transform.TransformPoint(localPoint),outwardOffset);
            }
            Vector3 center=DefenseCenter;
            Quaternion rotation=fieldAnchor?fieldAnchor.rotation:Quaternion.identity;
            var local=fieldAnchor?fieldAnchor.InverseTransformPoint(from):from-center;
            if(local.sqrMagnitude<.01f)local=Vector3.down;
            local.y=Mathf.Min(local.y,-.18f);
            var normalized=new Vector3(local.x/fieldRadii.x,local.y/fieldRadii.y,local.z/fieldRadii.z);
            var surface=local/Mathf.Max(.001f,normalized.magnitude);
            Vector3 contact=fieldAnchor?fieldAnchor.TransformPoint(surface):center+rotation*surface;
            return contact+(contact-center).normalized*outwardOffset;
        }

        float ProgressionIntegrity => defenseTuning.maximumIntegrity *
            (1 + (RaidWorld.Instance?.Team?.TeamFactor(SkillLine.CargoDefense) ?? 0));

        void HitField(float amount,Vector3 impact)
        {
            if(Defense.phase!=DefensePhase.Assault || Defense.breached || !Finite(amount) || amount<=0)return;
            var value=Defense;
            value.integrity=Mathf.Max(0,value.integrity-amount);
            value.impact++;
            value.impactAt=DefenseClock;
            value.impactPoint=impact;
            value.impactStrength=Mathf.Clamp(Mathf.Sqrt(amount/8f),.13f,1.25f);
            activeRaid.integrity=value.integrity;
            defenseState.Value=value;
            if(value.integrity>0)return;
            activeRaid.breached=true;
            value.breached=true;value.condition=FieldCondition.Broken;
            var world=RaidWorld.Instance;
            activeRaid.lossLimit=world.DefenseLossLimit(value.severity,defenseTuning);
            defenseState.Value=value;
            AdvanceDefense(DefensePhase.Resolution);
            LaunchTheftSchool(defenseTuning.TheftSchoolSize(activeRaid.lossLimit));
            world.ArchiveDefense();
        }

        // A breach mobilises the whole school on the same server tick. Only a
        // swimmer that reaches the reservoir can reserve its own share of the catch.
        void LaunchTheftSchool(int wanted)
        {
            int quota=activeRaid.UnclaimedFish;
            var school=new List<DefenseAttacker>();
            foreach(var a in attackers)
            {
                if(a.data.ocean)continue;
                if(a.data.kind is DefenseSpecies.Thief or DefenseSpecies.Stalker or DefenseSpecies.Abductor)
                    school.Add(a);
                if(a.hooks.Count==0 && a.data.victim<0)SetPose(a,AttackerPose.Carry,0);
            }
            var thief=defenseTuning.For(DefenseSpecies.Thief);
            int group=groupSerial=Mathf.Max(groupSerial,Defense.wave)+1;
            int laneOffset=raidRandom.Next(16);
            var pickup=TheftPickup();
            for(int i=0;thief!=null && school.Count<wanted && i<wanted*2;i++)
            {
                if(!TryTheftEntry(thief,i+laneOffset,group,pickup))continue;
                var a=attackers[^1];
                SetPose(a,AttackerPose.Approach,0);
                school.Add(a);
            }
            var axis=fieldAnchor?fieldAnchor.forward:Vector3.forward;
            var side=fieldAnchor?fieldAnchor.right:Vector3.right;
            int remaining=quota;
            for(int i=0;i<school.Count;i++)
            {
                var a=school[i];
                a.data.group=group;
                var berth=pickup+axis*((a.data.id%7-3)*.52f)+side*(Vector3.Dot(a.exit-pickup,side)<0?-1.35f:1.35f);
                a.stockPickup=MarineSpawn.InOpenWater(depthTier,berth,.45f)?berth:pickup;
                int share=Mathf.CeilToInt((float)remaining/(school.Count-i));
                a.fishToSnatch=Mathf.Clamp(share,2,Mathf.Clamp(defenseTuning.maximumFishPerBite,2,16));
                remaining=Mathf.Max(0,remaining-a.fishToSnatch);
            }
            if(school.Count>0)
            {
                var state=Defense;
                state.wave=group;
                state.waveRemaining=state.waveTotal=school.Count;
                state.waveTelemetryValid=true;
                defenseState.Value=state;
            }
            activeRaid.remainingCarriers=school.Count;
            PublishAttackers();
        }

        bool TryTheftEntry(DefenseTuning.Species thief,int lane,int group,Vector3 pickup)
        {
            Vector3 axis=fieldAnchor?fieldAnchor.right:Vector3.right;
            for(int attempt=0;attempt<6;attempt++)
            {
                int sector=lane+attempt*7;
                float angle=((sector/2*37)%95)-47;
                Vector3 outward=Quaternion.AngleAxis(angle,Vector3.up)*axis*((sector&1)==0?1:-1);
                var entry=pickup+outward*(27+(sector%5)*3.1f)+Vector3.up*(sector%3-1)*1.25f;
                if(!MarineSpawn.InOpenWater(depthTier,entry,.75f) || CrewSeesEscape(entry) ||
                    !DefensePathClear(entry,pickup,null,true) || !TheftEntrySpaced(entry))continue;
                if(TrySpawnAttacker(thief,entry,-1,group,false))return true;
            }
            return TryArrival(lane,thief.kind,out _,out _,accept:(p,slot)=>
                TheftEntrySpaced(p) && TrySpawnAttacker(thief,p,slot,group,false));
        }

        bool TheftEntrySpaced(Vector3 point)
        {
            foreach(var a in attackers)
                if((a.data.position-point).sqrMagnitude<9)return false;
            return true;
        }

        void RefreshFieldCondition()
        {
            var value=Defense;
            var status=value.phase==DefensePhase.Recovery?FieldCondition.Restoring:
                value.breached?FieldCondition.Broken:
                value.Ratio<=defenseTuning.critical?FieldCondition.Critical:
                value.Ratio<=defenseTuning.damaged?FieldCondition.Damaged:
                value.impact>0 && DefenseClock-value.impactAt<.85?FieldCondition.UnderAttack:FieldCondition.Normal;
            if(value.condition==status)return;
            value.condition=status;defenseState.Value=value;
        }

        internal void StopDefense() => ResetDefense();
    }
}
