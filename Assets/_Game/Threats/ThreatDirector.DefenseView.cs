using System.Collections.Generic;
using Raid.Nereid;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        sealed class VisibleAttacker
        {
            public Transform root, body, tail, tip, left, right, jaw, mouth, cargo;
            public Quaternion tailRest,tipRest,leftRest,rightRest,jawRest,cargoRotation;
            public Quaternion bodyRotation;
            public Vector3 bodyRest, currentHeading,cargoOrigin,bodyOrigin,tailOrigin,tipOrigin;
            public float phase, stroke, turn, jawAngle, jet, previousJet;
            public CreatureVfxRig waterRig;
            public bool sampledWater;
            public int lastVictim=-1;
            public long lastCargo;
            public float nextWake, nextHookWake;
            public Vector3 lastHookTip;
            public int hookStrokeSign, hookTug;
            public bool samplingHook;
            public Vector3 lastTongueTip, tongueWakeAt;
            public float nextIntake;
            public int bowPulse;
            public Vector3 wakeVelocity,wakeHeading;
            public float wakeTurbulence;
            public Vector3 swimFrom, swimTo, swimDeparture, swimArrival;
            public float swimReceived=-1, swimInterval=.115f;
            public int contactSerial;
            public DefenseSignal signal;
            public SquidTongueView tongue;
            public DiverMotor tongueVictim;
            public SkinnedMeshRenderer squidSkin;
            public TripoSwimRig squidRig;
            public bool captiveCamera;
            public int faceVictim=-1;
            public Vector3 faceEntrySnout;
            public Quaternion faceEntryRotation;
            public float faceEntryAt;
            public float faceClearance;
            public Renderer[] remoraSkin;
            public MaterialPropertyBlock remoraMaterial;
            public RemoraStretch remora;
            public float peelGlow;
            public readonly List<(Transform joint,Quaternion rest,Vector3 scale,float side,int index)> arms=new();
            public long stolen;
            public AttackerPose lastPose;
        }

        readonly Dictionary<int,VisibleAttacker> visibleAttackers=new();

        internal bool TryCaptiveViewTarget(int id,out Vector3 point,out DefenseSpecies species)
        {
            point=default;
            species=default;
            if(!TryDefenseFight(id,out var actor))return false;
            species=actor.kind;
            var head=actor.kind==DefenseSpecies.Abductor ? .40f*SquidBeak : .46f*ShieldSnout(actor.kind);
            if(visibleAttackers.TryGetValue(id,out var view) && view.root)
                point=view.root.TransformPoint(head);
            else
                point=actor.position+Quaternion.LookRotation(actor.forward)*(head*actor.scale);
            return true;
        }
        readonly HashSet<int> visibleIds=new();
        readonly List<int> retiredViews=new();
        DefenseFieldView fieldView;
        NereidDefenseLighting defenseLighting;
        WetCargoShoal raidCargoShoal;
        sealed class InkView
        {
            public Transform root, front, rear;
            public Renderer[] lobes;
        }
        readonly Dictionary<int,InkView> inkViews=new();
        readonly List<int> retiredInk=new();
        readonly HashSet<int> liveInk=new();
        Material inkMaterial;
        MaterialPropertyBlock inkProperties;
        DefenseAtmosphereView atmosphere;
        ulong presentedSlots, committedSlots;
        float committedAt;
        int presentedRaid;
        int trackedFlank;
        internal int VisibleDefenseSwarm => atmosphere?atmosphere.VisibleCount:0;
        internal int DefenseCloudCount => atmosphere?atmosphere.CloudCount:0;
        static readonly int InkDensity=Shader.PropertyToID("_Density");
        static readonly int InkSeed=Shader.PropertyToID("_FlowSeed");
        static readonly int EncounterClearance=Shader.PropertyToID("_EncounterClearance");
        static readonly int PeelGrip=Shader.PropertyToID("_PeelGrip");
        static readonly int PeelAnchor=Shader.PropertyToID("_PeelAnchor");
        static readonly int PeelTint=Shader.PropertyToID("_PeelTint");
        static readonly int PeelRadius=Shader.PropertyToID("_PeelRadius");

        DefenseFieldView LocateDefenseField()
        {
            var vessel=NereidVessel.Active;
            if(!vessel)return null;
            if(fieldView)return fieldView;
            fieldView=vessel.GetComponentInChildren<DefenseFieldView>(true);
            if(!fieldView)
            {
                var source=Resources.Load<GameObject>("DefenseShield/Field");
                if(!source)return null;
                var rail=vessel.authoredRail;
                var anchor=rail && rail.aquarium?rail.aquarium:vessel.transform;
                var installed=Instantiate(source,anchor,false);
                installed.name="Поле защиты улова";
                if(anchor==vessel.transform)installed.transform.localPosition=new Vector3(0,-1.195f,-2);
                fieldView=installed.GetComponent<DefenseFieldView>();
            }
            if(fieldView)
            {
                fieldAnchor=fieldView.transform;fieldRadii=Vector3.Max(fieldView.radii,Vector3.one*.05f);
                defenseLighting=fieldView.GetComponentInChildren<NereidDefenseLighting>(true);
            }
            return fieldView;
        }

        void PresentDefense()
        {
            if(!NereidVessel.Active || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            var snapshot=Defense;
            var field=LocateDefenseField();
            if(field)
            {
                float formation=snapshot.phase==DefensePhase.Recovery && snapshot.breached
                    ?Mathf.SmoothStep(0,1,DefenseAge/defenseTuning.restorationSeconds)
                    :snapshot.breached?1-Mathf.SmoothStep(0,1,DefenseAge/1.65f):1;
                float impactAge=snapshot.impact==0?100:(float)(DefenseClock-snapshot.impactAt);
                PresentShieldContacts(field);
                float breach=snapshot.breached && snapshot.phase!=DefensePhase.Recovery?Mathf.Clamp01(DefenseAge/1.65f):-1;
                field.Apply(snapshot.Ratio,formation,snapshot.impact,snapshot.impactPoint,Mathf.Max(0,impactAge),
                    snapshot.impactStrength,breach);
                if(defenseLighting)PresentDefenseSearchlights(snapshot);
            }
            PresentRaidPressure(snapshot,field);
            PresentRaidInk();
            if(presentedRaid!=snapshot.seed)
            {
                presentedRaid=snapshot.seed;
                presentedSlots=committedSlots=0;
            }
            visibleIds.Clear();
            foreach(var current in defenseActors)
            {
                visibleIds.Add(current.id);
                if(!visibleAttackers.TryGetValue(current.id,out var visual) || !visual.root)
                {
                    var model=DefenseCreatureAssets.Model(current.kind,transform);
                    if(!model)continue;
                    var root=model.transform;
                    var start=current.position;
                    var heading=current.forward;
                    float bank=0, stroke=current.id*2.17f, effort=0;
                    if(current.slot>=0 && (presentedSlots&(1UL<<current.slot))==0)
                    {
                        var swimmer=SampleDefenseSlot(current.slot);
                        if((swimmer.Position-start).sqrMagnitude<6.25f)
                        {
                            start=swimmer.Position;
                            heading=swimmer.Forward;
                            bank=swimmer.Bank;
                            var motion=DefenseAtmosphereView.SampleStroke(snapshot.seed,current.slot,swimmer,SwarmAge,
                                (float)(DefenseClock-snapshot.assaultAt));
                            stroke=motion.x;
                            effort=motion.y;
                            if(root.TryGetComponent<TripoSwimRig>(out var rig))
                                rig.ContinueApproach(DefenseAtmosphereView.ApproachStroke((int)current.kind,rig.skin.sharedMesh.bounds,motion));
                        }
                    }
                    Quaternion rotation=heading.sqrMagnitude>.01f?Quaternion.LookRotation(heading):Quaternion.identity;
                    root.SetPositionAndRotation(start,rotation*Quaternion.AngleAxis(bank,Vector3.forward));
                    root.localScale=Vector3.one*current.scale;
                    visual=new VisibleAttacker{root=root,body=root.Find("Body"),tail=root.Find("Tail"),left=root.Find("FinLeft"),
                        right=root.Find("FinRight"),jaw=root.Find("Jaw"),mouth=root.Find("MouthSocket"),lastPose=current.pose,contactSerial=current.contactSerial};
                    visual.waterRig=CreatureVfxRig.GetOrBind(root,current.kind.ToString());
                    visual.tip=visual.tail?visual.tail.Find("TailTip"):null;
                    visual.tailRest=visual.tail?visual.tail.localRotation:Quaternion.identity;
                    visual.tipRest=visual.tip?visual.tip.localRotation:Quaternion.identity;
                    visual.bodyRest=visual.body?visual.body.localScale:Vector3.one;
                    if(visual.body){visual.bodyRotation=visual.body.localRotation;visual.bodyOrigin=visual.body.localPosition;}
                    if(visual.tail)visual.tailOrigin=visual.tail.localPosition;
                    if(visual.tip)visual.tipOrigin=visual.tip.localPosition;
                    visual.currentHeading=root.forward;
                    visual.phase=stroke;
                    visual.stroke=effort;
                    visual.leftRest=visual.left?visual.left.localRotation:Quaternion.identity;
                    visual.rightRest=visual.right?visual.right.localRotation:Quaternion.identity;
                    visual.jawRest=visual.jaw?visual.jaw.localRotation:Quaternion.identity;
                    SetPredatorSkin(root,current.kind);
                    if(current.kind==DefenseSpecies.Abductor)
                    {
                        visual.tongue=SquidTongueView.Attach(root);
                        visual.squidSkin=root.GetComponent<SkinnedMeshRenderer>();
                        visual.squidRig=root.GetComponent<TripoSwimRig>();
                        AddArms(visual,visual.left,-1);
                        AddArms(visual,visual.right,1);
                    }
                    if(current.kind==DefenseSpecies.Remora)
                    {
                        visual.remoraSkin=root.GetComponentsInChildren<Renderer>();
                        visual.remoraMaterial=new MaterialPropertyBlock();
                        foreach(var skin in visual.remoraSkin)
                        {
                            var bounds=skin.localBounds;
                            bounds.Expand(2*defenseTuning.remoraStretchMetres/Mathf.Max(.35f,current.scale)+1);
                            skin.localBounds=bounds;
                        }
                    }
                    visibleAttackers[current.id]=visual;
                }
                UpdateAttackModel(current,visual);
                if(visual.contactSerial!=current.contactSerial)
                {
                    visual.contactSerial=current.contactSerial;
                    if(current.kind is DefenseSpecies.Rammer or DefenseSpecies.Stalker)
                        ScatterContactWater(current.impactWorld,-visual.root.forward,visual.root.right,
                            Mathf.Clamp(current.scale,.62f,1.55f),current.kind==DefenseSpecies.Rammer?1.15f:.72f);
                }
                PresentCreatureContacts(visual,current);
                bool danger=current.urgency!=DefenseUrgency.None;
                var local=UI.UiRoot.Instance?.Context?.Player;
                if(local && current.victim==local.OwnerId)danger=false;
                if(danger && !visual.signal)visual.signal=DefenseSignal.Attach(visual.root);
                if(visual.signal)visual.signal.Present(danger,current.urgency==DefenseUrgency.Rescue,visual.remora);
            }
            retiredViews.Clear();
            foreach(var pair in visibleAttackers)
                if(!visibleIds.Contains(pair.Key))
                {
                    if(pair.Value.root)Destroy(pair.Value.root.gameObject);
                    retiredViews.Add(pair.Key);
                }
            foreach(int id in retiredViews)visibleAttackers.Remove(id);
            PresentDefenseAtmosphere(snapshot);
        }

        void PresentShieldContacts(DefenseFieldView field)
        {
            if(Defense.breached)return;
            foreach(var actor in defenseActors)
            {
                if(!actor.shieldAttached)continue;
                float pressure=.69f+.27f*Mathf.Clamp01(actor.remoraPull.magnitude);
                field.StageRaiderContact(actor.id,actor.shieldContact,.53f*actor.scale,pressure);
            }
        }

        static void AddArms(VisibleAttacker view,Transform group,float side)
        {
            if(!group)return;
            for(int i=0;i<group.childCount;i++)
            {
                var arm=group.GetChild(i);
                view.arms.Add((arm,arm.localRotation,arm.localScale,side,i));
            }
        }

        void PresentDefenseSearchlights(DefenseSnapshot snapshot)
        {
            if(snapshot.phase is DefensePhase.Idle or DefensePhase.Recovery)
            {
                trackedFlank=0;
                defenseLighting.Present(snapshot.phase,defenseLighting.Target,defenseLighting.Target,DefenseClock,DefenseBlackout,DefenseAge);
                return;
            }
            Vector3 primary=DefenseApproachFocus;
            Vector3 secondary=SampleDefenseSlot(DefenseAtmosphereView.LeadSlots+2).Position;
            if(snapshot.phase is DefensePhase.Assault or DefensePhase.Resolution)
            {
                // The lead lamp stays with the forming sector and then with its live sortie.
                // The other operator follows rescues first, even when the new wing is still offshore.
                var center=DefenseCenter;
                var bearing=(primary-center).normalized;
                float best=float.NegativeInfinity;
                int nextFlank=0;
                foreach(var attacker in defenseActors)
                {
                    if(attacker.ocean || attacker.pose==AttackerPose.Retreat && attacker.urgency==DefenseUrgency.None)continue;
                    var point=attacker.position;
                    if(attacker.urgency==DefenseUrgency.Rescue && visibleAttackers.TryGetValue(attacker.id,out var view) &&
                        view.tongueVictim && view.tongueVictim.OwnerId==attacker.victim)
                        point=view.tongueVictim.PresentedPosition+Vector3.up*.62f;
                    if((primary-point).sqrMagnitude<2.25f)continue;
                    float separation=1f-Vector3.Dot(bearing,(point-center).normalized);
                    float score=(int)attacker.urgency*3f+separation+(trackedFlank==attacker.id?.22f:0);
                    if(score>best)
                    {
                        secondary=point;
                        best=score;
                        nextFlank=attacker.id;
                    }
                }
                trackedFlank=nextFlank;
            }
            defenseLighting.Present(snapshot.phase,primary,secondary,DefenseClock,DefenseBlackout,DefenseAge);
        }

        void PresentDefenseAtmosphere(DefenseSnapshot snapshot)
        {
            if(!atmosphere)
            {
                var art=Resources.Load<GameObject>("DefenseAtmosphere/Atmosphere");
                if(!art)return;
                atmosphere=Instantiate(art,transform,false).GetComponent<DefenseAtmosphereView>();
            }
            atmosphere.SetSwarmAge(SwarmAge);
            atmosphere.SetApproach(snapshot.approachStart,snapshot.approachEnd,(float)(DefenseClock-snapshot.assaultAt),
                defenseTuning.encirclementSeconds,1-Mathf.InverseLerp(defenseTuning.encirclementSeconds,
                    defenseTuning.encirclementSeconds+DefenseAtmosphereView.WarningDrift,DefenseCountdown));
            // The list and the raid mask can be delivered on different network ticks.
            // Hold a slot until its active model is ready, or until the mask settles.
            if(committedSlots!=snapshot.promoted)
            {
                committedSlots=snapshot.promoted;
                committedAt=Time.time;
            }
            foreach(var a in defenseActors)
            {
                if(a.slot>=0 && visibleAttackers.ContainsKey(a.id))presentedSlots|=1UL<<a.slot;
            }
            if(Time.time-committedAt>.35f)presentedSlots|=committedSlots;
            atmosphere.SetPromotedSlots(presentedSlots);
            atmosphere.Apply(snapshot.seed,(int)snapshot.phase,DefenseAge,DefenseCenter,DefenseConcealment);
        }

        // Network positions arrive roughly ten times a second. Interpolate the
        // cruising body between samples and keep the contact poses on their anchors.
        static Vector3 CruisePosition(AttackerSnapshot actor,VisibleAttacker view)
        {
            float now=Time.time;
            bool fresh=view.swimReceived<0 || view.lastPose!=actor.pose || now-view.swimReceived>.36f;
            if(fresh || view.swimTo!=actor.position)
            {
                var from=view.root.position;
                if(!fresh)view.swimInterval=Mathf.Lerp(view.swimInterval,Mathf.Clamp(now-view.swimReceived,.055f,.19f),.45f);
                // Limit the tangents to this segment so a stopped or abruptly turning
                // fish cannot swing back out of its approach lane between two packets.
                float tangentLimit=1.20f*Vector3.Distance(from,actor.position);
                view.swimDeparture=Vector3.ClampMagnitude((fresh?actor.velocity:view.swimArrival)*view.swimInterval,tangentLimit);
                view.swimArrival=actor.velocity;
                view.swimFrom=from;
                view.swimTo=actor.position;
                view.swimReceived=now;
            }
            float t=Mathf.Clamp01((now-view.swimReceived)/view.swimInterval);
            float t2=t*t,t3=t2*t;
            var endTangent=Vector3.ClampMagnitude(view.swimArrival*view.swimInterval,1.20f*Vector3.Distance(view.swimFrom,view.swimTo));
            return Vector3.LerpUnclamped(view.swimFrom,view.swimTo,3*t2-2*t3)+
                (t3-2*t2+t)*view.swimDeparture+(t3-t2)*endTangent;
        }

        void UpdateAttackModel(AttackerSnapshot snapshot,VisibleAttacker view)
        {
            var root=view.root;
            float blend=1-Mathf.Exp(-Time.deltaTime*14);
            Vector3 next=Vector3.Lerp(root.position,snapshot.position,blend);
            var vessel=NereidVessel.Active;
            float hullScale=snapshot.scale*(snapshot.kind==DefenseSpecies.Abductor?1.30f:1f);
            bool attached=snapshot.shieldAttached && !Defense.breached;
            bool faceLatch=snapshot.ocean && snapshot.kind==DefenseSpecies.Remora && snapshot.victim>=0;
            if(!faceLatch)view.faceVictim=-1;
            if(!snapshot.ocean && !attached && snapshot.hookCount==0 && snapshot.pose is (AttackerPose.Approach or AttackerPose.Retreat))
                next=CruisePosition(snapshot,view);
            else view.swimReceived=-1;
            Quaternion attachedRotation=Quaternion.identity;
            bool facePinned=false;
            if(attached)
            {
                next=ContactPosition(snapshot,snapshot.shieldContact,out var normal);
                attachedRotation=Quaternion.LookRotation(-normal);
            }
            else if(snapshot.ceilingPerched && snapshot.hookCount==0 && snapshot.victim<0)
            {
                facePinned=true;
                float coil=snapshot.pose==AttackerPose.Windup
                    ? Mathf.SmoothStep(0,1,(float)(DefenseClock-snapshot.poseAt)/.69f):0;
                attachedRotation=Quaternion.LookRotation(snapshot.forward,Vector3.down)*Quaternion.Euler(-14*coil,0,0);
                next=snapshot.position-Vector3.up*(.11f*coil);
            }
            else if(faceLatch && ViewFaceLatch(snapshot,view,blend,out var faceAt,out var faceRotation))
            {
                facePinned=true;
                next=faceAt;
                attachedRotation=faceRotation;
            }
            else if(vessel && !vessel.OutsideDefenseHull(next,snapshot.forward,hullScale))
                next=snapshot.position;
            float frame=Mathf.Max(.0001f,Time.deltaTime);
            float pace=Mathf.InverseLerp(.15f,8f,snapshot.velocity.magnitude);
            bool carrying=snapshot.stolenId>0;
            float bite=snapshot.pose==AttackerPose.Snatch
                ?Mathf.Clamp01((float)(DefenseClock-snapshot.poseAt)/defenseTuning.snatchSeconds):0;
            float fightAge=Mathf.Max(0,(float)(DefenseClock-snapshot.fightAt));
            var fight=snapshot.fightPhase;
            float fightingStroke=fight switch {
                FishBehaviour.HookShock=>Mathf.Lerp(.80f,.33f,Mathf.Clamp01(fightAge/.18f)),
                FishBehaviour.SurgeWindup=>.28f,
                FishBehaviour.Surge or FishBehaviour.LastEscape=>Mathf.Lerp(.75f,1,snapshot.effort),
                FishBehaviour.Weakened=>Mathf.Lerp(.10f,.25f,pace),
                _=>Mathf.Lerp(.36f,.74f,pace)
            };
            float strength=snapshot.pose switch {
                AttackerPose.Latch=>.10f,
                AttackerPose.Windup=>.43f,
                AttackerPose.Strike=>1f,
                AttackerPose.Snatch=>Mathf.Lerp(.24f,1,bite),
                AttackerPose.Carry when carrying=>1,
                AttackerPose.Approach when snapshot.huntedOwnerPlusOne!=0=>Mathf.Lerp(.54f,.94f,pace),
                AttackerPose.Fight=>fightingStroke,
                _=>Mathf.Lerp(.20f,.84f,pace)
            };
            if(snapshot.ceilingPerched && snapshot.hookCount==0)strength=snapshot.pose==AttackerPose.Windup?.36f:.055f;
            bool freeSwim=!snapshot.ocean && snapshot.huntedOwnerPlusOne==0 && !attached && !facePinned && snapshot.hookCount==0 &&
                snapshot.pose is (AttackerPose.Approach or AttackerPose.Retreat);
            float drive=1;
            if(freeSwim)
            {
                float cycle=(float)(DefenseClock%3600)*(1.19f+.071f*(snapshot.id%5))+snapshot.id*2.37f;
                drive=Mathf.SmoothStep(0,1,.5f+.5f*Mathf.Sin(cycle));
                strength*=Mathf.Lerp(.30f,1,drive);
            }
            view.stroke=Mathf.MoveTowards(view.stroke,strength,frame*4f);
            float frequency=carrying?Mathf.Lerp(9,15,pace):
                snapshot.pose is AttackerPose.Strike or AttackerPose.Fight?Mathf.Lerp(4,13,view.stroke):Mathf.Lerp(3.6f,9,pace);
            view.phase=Mathf.Repeat(view.phase+frame*frequency*Mathf.Lerp(.74f,1,drive),Mathf.PI*2);
            float finWave=CatchFishModel.SwimWave(view.phase,.39f,view.stroke);
            Quaternion rotation=root.rotation;
            if(attached || facePinned)
            {
                view.currentHeading=attachedRotation*Vector3.forward;
                view.turn=0;
                rotation=attachedRotation;
            }
            else if(snapshot.forward.sqrMagnitude>.01f)
            {
                float yaw=Vector3.SignedAngle(Vector3.ProjectOnPlane(view.currentHeading,Vector3.up),
                    Vector3.ProjectOnPlane(snapshot.forward,Vector3.up),Vector3.up);
                view.turn=Mathf.Lerp(view.turn,Mathf.Clamp(yaw*1.75f,-28,28),blend);
                view.currentHeading=Vector3.Slerp(view.currentHeading,snapshot.forward,blend);
                float bank=finWave*(snapshot.kind==DefenseSpecies.Abductor?3:freeSwim?4.5f:11);
                var look=Quaternion.LookRotation(view.currentHeading)*Quaternion.Euler(0,0,-view.turn+bank);
                rotation=Quaternion.Slerp(root.rotation,look,blend);
            }
            if(!attached && !facePinned && !FitsOutsideShield(snapshot,next,rotation))
            {
                next=snapshot.position;
                rotation=Quaternion.LookRotation(snapshot.forward);
            }
            if(!attached && !facePinned && !SquidScenery.PredatorFits(snapshot.kind,next,rotation,snapshot.scale,next-root.position))
            {
                next=snapshot.position;
                rotation=Quaternion.LookRotation(snapshot.forward);
            }
            float poseAge=Mathf.Max(0,(float)(DefenseClock-snapshot.poseAt));
            if(snapshot.ocean && snapshot.kind==DefenseSpecies.Rammer && snapshot.pose==AttackerPose.Stagger)
                rotation*=Quaternion.Euler(0,22*Mathf.Sin(poseAge*34)*Mathf.Exp(-poseAge*4.5f),0);
            root.SetPositionAndRotation(next,rotation);
            float compression=snapshot.pose==AttackerPose.Windup?Mathf.SmoothStep(0,.15f,poseAge/.95f):
                snapshot.pose==AttackerPose.Strike?-.17f*Mathf.Exp(-poseAge*2.9f):0;
            if(snapshot.pose==AttackerPose.Fight && snapshot.kind!=DefenseSpecies.Remora)
                compression=fight switch {
                    FishBehaviour.HookShock=>.13f*Mathf.Exp(-fightAge*12),
                    FishBehaviour.SurgeWindup=>Mathf.SmoothStep(0,.16f,Mathf.Clamp01(fightAge/.35f)),
                    FishBehaviour.Surge=>-.12f*Mathf.Exp(-fightAge*6),
                    _=>0
                };
            float gripAge=carrying?Mathf.Max(0,(float)(DefenseClock-snapshot.stolenAt)):0;
            float tipWave=CatchFishModel.SwimWave(view.phase,1,view.stroke);
            PresentPredatorStroke(snapshot,view,pace,poseAge,compression,attached || faceLatch);
            PresentPredatorJaw(snapshot,view,poseAge,bite,carrying || snapshot.kind==DefenseSpecies.Stalker && snapshot.victim>=0);
            if(view.tongue)PresentSquid(snapshot,view,poseAge,view.jet);
            if(view.remoraSkin!=null)PresentRemoraStretch(snapshot,view,blend);
            if(view.squidRig)
            {
                view.squidRig.mantlePhase=view.phase;
                view.squidRig.mantleEffort=Mathf.Lerp(.23f,1,pace);
            }
            PresentRaiderWake(view,snapshot,pace);

            if(snapshot.stolenId!=view.stolen)
            {
                view.stolen=snapshot.stolenId;
                if(view.cargo)Destroy(view.cargo.gameObject);
                if(carrying)
                {
                    var mouth=view.mouth?view.mouth:root;
                    if(!raidCargoShoal)
                    {
                        var world=RaidWorld.Instance;
                        if(world && world.container)raidCargoShoal=world.container.GetComponentInChildren<WetCargoShoal>();
                    }
                    var caught=GripModel(snapshot.stolenId,snapshot.stolenSpecies,mouth,!snapshot.ocean,out bool detached);
                    view.cargo=caught;
                    view.cargoOrigin=detached?Vector3.MoveTowards(mouth.position,caught.position,2.3f*root.lossyScale.x):snapshot.snatchPoint;
                    view.cargoRotation=detached?caught.rotation:mouth.rotation*Quaternion.Euler(31,64,52);
                    if(snapshot.accompanyingFish!=null)
                    {
                        for(int i=0;i<snapshot.accompanyingFish.Length;i++)
                        {
                            var fish=snapshot.accompanyingFish[i];
                            var extra=GripModel(fish.id,fish.species,mouth,true,out _);
                            extra.SetParent(caught,true);
                            float side=i==0?-1:1;
                            extra.localPosition=new Vector3(.10f*side,.075f*side,-.11f);
                            extra.localRotation=Quaternion.Euler(11*side,26*side,18*side);
                        }
                    }
                }
            }
            if(carrying && view.cargo)
            {
                var mouth=view.mouth?view.mouth:root;
                float t=Mathf.SmoothStep(0,1,gripAge/.32f);
                float wriggle=Mathf.Sin(gripAge*39)*Mathf.Exp(-gripAge*2.7f);
                Vector3 hold=mouth.TransformPoint(new Vector3(.015f,-.055f,view.mouth?.045f:.76f));
                Vector3 grab=Vector3.Lerp(view.cargoOrigin,hold,t)+Vector3.up*(Mathf.Sin(t*Mathf.PI)*.17f);
                var orientation=mouth.rotation*Quaternion.Euler(wriggle*15,83+wriggle*12,13+wriggle*21+tipWave*4);
                view.cargo.SetPositionAndRotation(grab,Quaternion.Slerp(view.cargoRotation,orientation,t));
            }
        }

        Transform GripModel(long id,string species,Transform mouth,bool fromTank,out bool detached)
        {
            var model=fromTank && raidCargoShoal?raidCargoShoal.DetachRaidCatch(id):null;
            detached=model!=null;
            if(detached)
            {
                model.SetParent(mouth,true);
                return model;
            }
            var predator=DefenseCreatureAssets.ReadKey(species,out var kind)?DefenseCreatureAssets.Model(kind,mouth):null;
            model=(predator?predator:CatchFishModel.Create(mouth,species,id)).transform;
            model.localScale=Vector3.one*.84f;
            return model;
        }

        static bool ViewFaceLatch(AttackerSnapshot snapshot,VisibleAttacker view,float blend,out Vector3 root,out Quaternion rotation)
        {
            var crew=UI.UiRoot.Instance?.Context?.Players;
            if(crew!=null)
            {
                foreach(var diver in crew)
                {
                    if(!diver || diver.OwnerId!=snapshot.victim || diver.IsDead)continue;
                    var aim=diver.ViewHeading*Vector3.forward;
                    var eye=diver.PresentedPosition+Vector3.up*.62f;
                    var snout=ShieldSnout(DefenseSpecies.Remora)*snapshot.scale;
                    if(view.faceVictim!=snapshot.victim)
                    {
                        view.faceVictim=snapshot.victim;
                        view.faceEntryAt=Time.unscaledTime;
                        view.faceEntryRotation=view.root.rotation;
                        view.faceEntrySnout=view.root.position+view.root.rotation*snout-eye;
                    }
                    float seat=Mathf.SmoothStep(0,1,(Time.unscaledTime-view.faceEntryAt)/
                        Mathf.Max(.05f,diver.tuning.remoraEnterSeconds*.82f));
                    var follow=Quaternion.Slerp(view.root.rotation,Quaternion.LookRotation(snapshot.forward),blend);
                    rotation=Quaternion.Slerp(view.faceEntryRotation,follow,seat);
                    // Track the snout around the helmet even when contact came from behind.
                    root=eye+Vector3.Slerp(view.faceEntrySnout,aim*.18f,seat)-rotation*snout;
                    return true;
                }
            }
            root=default;
            rotation=default;
            return false;
        }

        void PresentSquid(AttackerSnapshot s,VisibleAttacker view,float poseAge,float wave)
        {
            float charge=s.pose==AttackerPose.Windup && s.tongueAim!=Vector3.zero?Mathf.SmoothStep(0,1,poseAge/.58f):0;
            bool gripping=s.victim>=0;
            bool firing=s.pose==AttackerPose.Tongue;
            float sinceRelease=s.tongueReleasedAt>0?(float)(DefenseClock-s.tongueReleasedAt):1;
            float reach=gripping?1:firing?TongueTravel(poseAge/defenseTuning.squidTongueSeconds):
                1-Mathf.SmoothStep(0,1,sinceRelease/.38f);
            var crew=UI.UiRoot.Instance?.Context?.Players;
            if(gripping && crew!=null)
                foreach(var diver in crew)
                {
                    if(!diver || diver.OwnerId!=s.victim)continue;
                    view.tongueVictim=diver;
                    break;
                }
            var captive=view.tongueVictim;
            if(captive && (captive.IsDead || gripping && captive.OwnerId!=s.victim))captive=null;
            float wrap=0;
            if(captive)
                wrap=gripping?Mathf.SmoothStep(0,1,(float)(DefenseClock-s.tongueGripAt)/.35f):
                    1-Mathf.SmoothStep(0,1,sinceRelease/.23f);
            if(!gripping && reach<=0)view.tongueVictim=null;
            Vector3 target=captive?captive.transform.position+Vector3.up*.36f:s.tongueAim;
            var mouth=view.mouth?view.mouth.position:view.root.TransformPoint(SquidBeak);
            if (view.squidRig && view.squidRig.ArmMotion)
                view.squidRig.ArmMotion.SetIntent(charge, firing, gripping, wave,
                    gripping || firing || charge > 0 ? target - mouth : Vector3.zero);
            var player=UI.UiRoot.Instance?.Context?.Player;
            bool firstPerson=gripping && player && player.OwnerId==s.victim;
            if(view.squidSkin && view.captiveCamera!=firstPerson)
            {
                view.captiveCamera=firstPerson;
                var properties=new MaterialPropertyBlock();
                view.squidSkin.GetPropertyBlock(properties);
                properties.SetFloat(EncounterClearance,firstPerson?.91f:0);
                view.squidSkin.SetPropertyBlock(properties);
            }
            view.tongue.Present(mouth,Vector3.Lerp(mouth,target,reach),captive,wrap,view.phase,firstPerson);
            if(view.jaw)
                view.jaw.localRotation=view.jawRest*Quaternion.Euler(gripping?23+wave*7:firing?44:-12+charge*48,0,0);
            if (view.squidRig && view.squidRig.ArmMotion) return;
            foreach(var arm in view.arms)
            {
                float phase=view.phase*.82f-arm.index*1.02f+arm.side*.46f;
                float beat=Mathf.Sin(phase);
                float kick=Mathf.Sin(phase-1.24f)*(.4f+.6f*wave);
                float fan=gripping?-11:firing?32:Mathf.Lerp(35,-26,wave)+charge*18;
                float curl=arm.index*(fan*.51f+10*beat);
                arm.joint.localRotation=arm.rest*Quaternion.Euler(beat*(gripping?9:28)+curl,
                    -arm.side*(fan+beat*14),arm.side*(kick*19+fan*.64f));
                float extension=gripping?.95f:firing?1.14f:Mathf.Lerp(.84f,1.085f,wave)+.045f*beat;
                arm.joint.localScale=arm.scale*extension;
            }
        }

        void PresentRemoraStretch(AttackerSnapshot actor,VisibleAttacker view,float blend)
        {
            Vector3 jaw=view.root.TransformPoint(ShieldSnout(DefenseSpecies.Remora));
            Vector3 grip=view.root.TransformPoint(actor.remoraGrip);
            Vector3 pull=Vector3.Lerp(view.remora.displacement,actor.remoraPull,blend);
            float length=Mathf.Lerp(view.remora.displacement.magnitude,actor.remoraPull.magnitude,blend);
            var crew=UI.UiRoot.Instance?.Context?.Players;
            if(actor.remoraPullOwner>=0 && crew!=null)
                foreach(var diver in crew)
                {
                    if(!diver || diver.OwnerId!=actor.remoraPullOwner || !diver.TryGetComponent<HarpoonTool>(out var tool))continue;
                    pull=RemoraStretch.PullToward(jaw,grip,tool.FishingAnchor,length);
                    break;
                }
            var stretch=RemoraStretch.Between(jaw,grip,pull);
            var cameraOwner=UI.UiRoot.Instance?.Context?.Player;
            var subject=cameraOwner && cameraOwner.IsDead?cameraOwner.Spectating:cameraOwner;
            bool nearEye=subject && actor.ocean && actor.victim==subject.OwnerId && subject.RemoraOnFace;
            view.faceClearance=Mathf.MoveTowards(view.faceClearance,nearEye?1.28f:0,Time.unscaledDeltaTime*3.2f);
            bool attached=actor.shieldAttached || actor.ocean && actor.victim>=0;
            view.peelGlow=Mathf.Lerp(view.peelGlow,attached?actor.remoraPeel:0,blend);
            Vector3 point=stretch.Point(grip);
            var spot=new Vector4(point.x,point.y,point.z,view.peelGlow);
            foreach(var part in view.remoraSkin)
            {
                if(!part)continue;
                part.GetPropertyBlock(view.remoraMaterial);
                stretch.Apply(view.remoraMaterial);
                view.remoraMaterial.SetFloat(EncounterClearance,view.faceClearance);
                // Keep the emitting patch in the skin's frame before its vertices are stretched.
                view.remoraMaterial.SetVector(PeelAnchor,part.transform.InverseTransformPoint(grip));
                view.remoraMaterial.SetVector(PeelGrip,spot);
                view.remoraMaterial.SetColor(PeelTint,defenseTuning.remoraPeelTint);
                view.remoraMaterial.SetFloat(PeelRadius,actor.scale*defenseTuning.remoraPeelRadius);
                part.SetPropertyBlock(view.remoraMaterial);
            }
            view.remora=stretch;
        }

        internal Vector3 DeformDefenseContact(int id,Vector3 world) =>
            visibleAttackers.TryGetValue(id,out var visual)?visual.remora.Point(world):world;

        public bool TryDefenseVisualAnchor(int id,out Vector3 position)
        {
            if(visibleAttackers.TryGetValue(id,out var seen))
                foreach(var actor in defenseActors)
                    if(actor.id==id)
                    {
                        position=seen.remora.Point(seen.root.position+seen.root.rotation*actor.impactOffset);
                        return true;
                    }
            return TryDefenseAnchor(id,out position);
        }

        internal bool TryDefenseSurface(int id,out Transform surface)
        {
            if(visibleAttackers.TryGetValue(id,out var visual) && visual.root){surface=visual.root;return true;}
            if(IsServerInitialized)foreach(var a in attackers)
                if(a.data.id==id && a.collider){surface=a.collider.transform;return true;}
            surface=null;return false;
        }

        public float DefenseInkAt(Vector3 point)
        {
            if(!defenseTuning)return 0;
            float density=0;
            foreach(var cloud in inkClouds)
            {
                float age=(float)(DefenseClock-cloud.at);
                if(age<0 || age>=defenseTuning.inkSeconds)continue;
                float spread=Mathf.Lerp(.32f,1,Mathf.SmoothStep(0,1,age/1.1f));
                float distance=Vector3.Distance(cloud.center-cloud.forward*age*.26f+Vector3.up*age*.14f,point);
                float fog=Mathf.SmoothStep(1,0,Mathf.InverseLerp(defenseTuning.inkRadius*.20f*spread,
                    defenseTuning.inkRadius*spread,distance))*Mathf.Clamp01((defenseTuning.inkSeconds-age)/1.4f);
                density=Mathf.Max(density,fog);
            }
            return density;
        }

        InkView FindInk(InkCloud cloud)
        {
            if(inkViews.TryGetValue(cloud.id,out var alive))return alive;
            if(!inkMaterial)
            {
                var shader=Resources.Load<Shader>("ExpeditionInk");
                if(!shader)return null;
                inkMaterial=new Material(shader){name="Remora ink"};
                inkProperties=new MaterialPropertyBlock();
            }
            var cloudRoot=new GameObject("Remora ink plume");
            cloudRoot.transform.SetParent(transform,false);
            var ink=new InkView{root=cloudRoot.transform,lobes=new Renderer[3]};
            for(int i=0;i<ink.lobes.Length;i++)
            {
                var bubble=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bubble.name="Suspended ink";
                var collider=bubble.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
                bubble.transform.SetParent(ink.root,false);
                var fog=ink.lobes[i]=bubble.GetComponent<MeshRenderer>();
                fog.sharedMaterial=inkMaterial;
                fog.shadowCastingMode=ShadowCastingMode.Off;
                fog.receiveShadows=false;
            }
            inkViews.Add(cloud.id,ink);
            var front=DefenseCreatureAssets.RemoraFragment(true,transform);
            var rear=DefenseCreatureAssets.RemoraFragment(false,transform);
            if(front && rear)
            {
                ink.front=front.transform;ink.rear=rear.transform;
                var clearance=new MaterialPropertyBlock();
                foreach(var fragment in new[]{front,rear})
                {
                    if(!fragment.TryGetComponent<MeshRenderer>(out var renderer))continue;
                    renderer.GetPropertyBlock(clearance);
                    clearance.SetFloat(EncounterClearance,1.45f);
                    renderer.SetPropertyBlock(clearance);
                }
            }
            return ink;
        }

        void PresentRaidInk()
        {
            liveInk.Clear();
            foreach(var cloud in inkClouds)
            {
                float age=Mathf.Max(0,(float)(DefenseClock-cloud.at));
                if(age>=defenseTuning.inkSeconds)continue;
                var ink=FindInk(cloud);
                if(ink==null)continue;
                liveInk.Add(cloud.id);
                var direction=cloud.forward.sqrMagnitude>.01f?-cloud.forward:Vector3.forward;
                ink.root.SetPositionAndRotation(cloud.center,Quaternion.LookRotation(direction));
                float tearSpan=Vector3.Distance(cloud.head,cloud.tail);
                float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(defenseTuning.inkSeconds-2,defenseTuning.inkSeconds,age));
                for(int i=0;i<ink.lobes.Length;i++)
                {
                    var lobe=ink.lobes[i];
                    float time=Mathf.Max(0,age-i*.085f);
                    float spread=Mathf.Lerp(.16f,1,1-Mathf.Exp(-time*1.8f));
                    float radius=defenseTuning.inkRadius*spread*(i==0?.95f:.57f);
                    lobe.transform.localPosition=new Vector3((i==1?-.56f:i==2?.64f:0)*spread,-.28f*spread+i*.41f*spread,
                        time*(i==0?.28f:.48f)+i*.16f*spread);
                    lobe.transform.localRotation=Quaternion.Euler(-18+i*17,6+i*34,time*(i==1?-21:15));
                    lobe.transform.localScale=new Vector3(radius*.83f,radius*.65f,radius*1.40f+tearSpan*.7f*spread);
                    inkProperties.SetFloat(InkDensity,Mathf.SmoothStep(0,1,time/.23f)*fade*(i==0?1:.71f));
                    inkProperties.SetFloat(InkSeed,cloud.id*.79f+i*2.17f);
                    lobe.SetPropertyBlock(inkProperties);
                }
                if(ink.front && ink.rear)
                {
                    float debris=Mathf.Clamp01(age/1.4f);
                    var forward=cloud.forward.sqrMagnitude>.01f?cloud.forward:Vector3.forward;
                    var rotation=Quaternion.LookRotation(forward);
                    var peel=(cloud.tail-cloud.head).normalized;
                    var headRotation=rotation*Quaternion.Euler(debris*55,0,debris*38);
                    var tailRotation=rotation*Quaternion.Euler(-debris*42,0,-debris*60);
                    float size=cloud.scale*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.55f,1,debris)));
                    ink.front.SetPositionAndRotation(cloud.head-peel*debris*.85f+Vector3.up*debris*.42f-
                        headRotation*(ShieldSnout(DefenseSpecies.Remora)*size),headRotation);
                    ink.rear.SetPositionAndRotation(cloud.tail+peel*debris*.62f-Vector3.up*debris*.78f-
                        tailRotation*(new Vector3(0,-.08f,-.65f)*size),tailRotation);
                    ink.front.localScale=ink.rear.localScale=Vector3.one*size;
                }
            }
            retiredInk.Clear();
            foreach(var pair in inkViews)if(!liveInk.Contains(pair.Key)){RemoveInk(pair.Value);retiredInk.Add(pair.Key);}
            foreach(int id in retiredInk)inkViews.Remove(id);
        }

        void RemoveInk(InkView ink)
        {
            if(ink.root)Destroy(ink.root.gameObject);
            if(ink.front)Destroy(ink.front.gameObject);
            if(ink.rear)Destroy(ink.rear.gameObject);
        }

        void StopDefensePresentation()
        {
            lastImpactVictim=null;
            foreach(var v in visibleAttackers.Values)if(v.root)Destroy(v.root.gameObject);
            visibleAttackers.Clear();
            if(fieldView)fieldView.Apply(1,1,0,default,100);
            foreach(var ink in inkViews.Values)RemoveInk(ink);
            inkViews.Clear();
            if(inkMaterial){Destroy(inkMaterial);inkMaterial=null;}
            if(atmosphere){Destroy(atmosphere.gameObject);atmosphere=null;}
            ReleasePredatorCrests();
            ClearRaidPressure();
        }
    }
}
