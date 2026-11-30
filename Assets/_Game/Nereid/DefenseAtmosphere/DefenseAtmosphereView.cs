using Raid.Vfx;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    [DisallowMultipleComponent, DefaultExecutionOrder(860)]
    public sealed partial class DefenseAtmosphereView : MonoBehaviour
    {
        internal const int SpeciesCount = 5;
        internal const int SlotCapacity = 60;
        internal const int LeadSlots = 10;
        const int PodCount = 8;
        internal const float WarningDrift = 30f;
        static readonly float[] PodBearings = { 0, -36, 52, -77, 97, 143, -142, 177 };
        static readonly float[] PodTiers = { .10f, -.31f, .56f, .18f, .83f, .42f, -.12f, .69f };
        const float Tau = 2 * Mathf.PI;
        static readonly string[] ModelNames = { "Rammer", "Remora", "Thief", "Abductor", "Stalker" };
        static readonly float[] SwimBeat = { 5.4f, 6.1f, 8.8f, 4.1f, 6.3f };
        static readonly float[] FinFlex = { .18f, .33f, .19f, .30f, .24f };
        static readonly int EyePass = Shader.PropertyToID("_EyePass");
        static readonly int Fade = Shader.PropertyToID("_Fade");
        static readonly int Glow = Shader.PropertyToID("_EyeGlow");
        static readonly int Range = Shader.PropertyToID("_Range");
        static readonly int Billow = Shader.PropertyToID("_Billow");
        static readonly int Motion = Shader.PropertyToID("_Motion");
        static DefenseAtmosphereSettings stock;

        [SerializeField] DefenseAtmosphereSettings settings;

        readonly Mesh[] meshes = new Mesh[SpeciesCount];
        Vector3 siphonPoint, siphonDirection;
        bool hasSiphon;
        readonly TripoSwimRig[] approachRigs=new TripoSwimRig[SpeciesCount];
        static readonly int SchoolStroke=Shader.PropertyToID("_RaidSchoolStroke");
        static readonly int SchoolForm=Shader.PropertyToID("_RaidSchoolForm");
        static readonly int Coverage=Shader.PropertyToID("_RaidPromotion");
        MaterialPropertyBlock approachBlock;
        readonly MeshRenderer[] swimmers = new MeshRenderer[SlotCapacity];
        readonly float[] nextSwimmerWake=new float[SlotCapacity];
        readonly MaterialPropertyBlock[,] blocks = new MaterialPropertyBlock[SpeciesCount,2];
        Material material;
        int raidSeed, phase;
        float phaseAge, appliedAt, swarmAge, sampledAt, shade;
        Vector3 anchor;
        Vector3 approachStart, approachEnd;
        float approachAge, approachSeconds, warningReveal, retreatElapsed, recoveryEntry;
        ulong promoted;
        bool hasSwarmClock, bound;

        public static DefenseAtmosphereSettings Stock
        {
            get
            {
                if (!stock) stock = Resources.Load<DefenseAtmosphereSettings>("DefenseAtmosphere/Atmosphere settings");
                if (!stock) stock = ScriptableObject.CreateInstance<DefenseAtmosphereSettings>();
                return stock;
            }
        }

        public DefenseAtmosphereSettings Settings => settings ? settings : Stock;
        public static int SwarmSlotCount => Mathf.Clamp(Stock.silhouetteCount, 35, SlotCapacity);
        public int VisibleCount { get; private set; }

        // Keep the silhouettes and their promoted counterparts the same size during the handoff.
        internal static float PredatorGrowth(DefenseSpecies species) => species switch {
            DefenseSpecies.Rammer=>1.72f, DefenseSpecies.Thief=>1.49f,
            DefenseSpecies.Abductor=>1.53f, DefenseSpecies.Stalker=>1.80f, _=>1f
        };

        public readonly struct OrbitPose
        {
            public readonly Vector3 Position, Forward, Velocity;
            public readonly float Scale, Bank;
            public readonly int Kind;
            public OrbitPose(Vector3 position, Vector3 velocity, float scale, float bank, int kind)
            {
                Position = position;
                Velocity = velocity;
                Forward = velocity.sqrMagnitude > .0001f ? velocity.normalized : Vector3.forward;
                Scale = scale;
                Bank = bank;
                Kind = kind;
            }
        }

        // The server promotes these exact poses. Keep a slot's identity and trajectory
        // independent of frame rate, view visibility, and the order in which peers connect.
        public static OrbitPose SampleSwimmer(int seed,int slot,float signalledAge,float closeSeconds,
            Vector3 center,Vector3 start,Vector3 end,float withdrawal=0,DefenseAtmosphereSettings profile=null)
        {
            if(!profile)profile=Stock;
            const float sampleStep=.10f;
            float closing=Mathf.Max(.5f,closeSeconds);
            uint key=SlotKey(seed,slot);
            int pod=slot<LeadSlots?0:1+(slot-LeadSlots)%(PodCount-1);
            uint podKey=SlotKey(seed,pod+607);
            Vector3 axis=Vector3.ProjectOnPlane(end-center,Vector3.up).normalized;
            if(axis.sqrMagnitude<.5f)axis=Vector3.forward;
            float initial=Mathf.Max(profile.orbitRadius+40,Vector3.ProjectOnPlane(start-center,Vector3.up).magnitude);
            float shelf=Mathf.Max(profile.orbitRadius,Vector3.ProjectOnPlane(end-center,Vector3.up).magnitude);
            float level=end.y-center.y;
            int rank=pod==0?slot/3:(slot-LeadSlots)/(PodCount-1);
            float lag=pod==0?rank*profile.strikeRankDelay+(slot%3)*.34f:rank*.27f;
            lag+=(Unit(key+41)-.5f)*.34f;
            float clock=signalledAge-lag;
            int lane=pod==0?LeadRun(slot):rank%3-1;
            var position=Path(clock,withdrawal,pod,lane,rank,podKey,key,closing,initial,shelf,level,axis,profile);
            var next=Path(clock+sampleStep,withdrawal>0?withdrawal+sampleStep:0,pod,lane,rank,podKey,key,
                closing,initial,shelf,level,axis,profile);
            var previous=Path(clock-sampleStep,Mathf.Max(0,withdrawal-sampleStep),pod,lane,rank,podKey,key,
                closing,initial,shelf,level,axis,profile);
            var velocity=(next-previous)/(2*sampleStep);
            float yaw=Vector3.SignedAngle(Vector3.ProjectOnPlane(position-previous,Vector3.up),
                Vector3.ProjectOnPlane(next-position,Vector3.up),Vector3.up);
            float bank=Mathf.Clamp(-yaw*11,-27,27);
            float scale=profile.bodyScale*Mathf.Lerp(1-profile.sizeVariation,1+profile.sizeVariation,Unit(key+17));
            return new OrbitPose(center+position,velocity,scale,bank,slot%SpeciesCount);
        }

        static uint SlotKey(int seed,int slot) => unchecked((uint)seed*0x9e3779b9u+(uint)slot*0x85ebca6bu);
        static float WithdrawalSpread(float age) => age>0?age-.9f*(1-Mathf.Exp(-age/.9f)):0;

        static Vector3 Path(float age,float withdrawal,int pod,int lane,int rank,uint podKey,uint key,float closing,float initial,float shelf,
            float level,Vector3 axis,DefenseAtmosphereSettings profile)
        {
            if(pod==0)return StrikeRun(age,withdrawal,lane,rank,podKey,key,closing,initial,shelf,level,axis,profile);
            float tier=PodTiers[pod];
            float angle=(PodBearings[pod]+(Unit(podKey+7)-.5f)*24)*Mathf.Deg2Rad;
            float individual=(Unit(key+19)-.5f)*2.6f+rank*.83f;
            float scatter=(Unit(key+23)-.5f)*1.6f+lane*(3.7f+.55f*rank);
            float depth=(Unit(key+29)-.5f)*2.0f+(rank%2==0?-1:1)*(1.35f+.24f*rank);
            float phase=Unit(podKey+31)*Tau;
            float turn=(pod==2 || pod==5 || pod==7?-1:1);
            float strength=Mathf.Lerp(.72f,1.22f,Unit(podKey+37));
            float speed=turn*profile.swimSpeed*strength*.080f;
            float radial,height;
            float bankAge=Mathf.Max(0,age+closing+WarningDrift);
            float pulse=Mathf.Sin(bankAge*.19f+phase);
            float berth=shelf+Mathf.Max(3,profile.radiusVariation*(.27f+tier*.63f));
            // Only the pods currently scouting the bay enter playable water. The other
            // reserve schools follow the inner face of the offshore bank.
            float patrol=.5f+.5f*Mathf.Cos((pod-1)*Tau/(PodCount-1)+bankAge*.095f);
            float offshore=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.22f,.83f,patrol));
            berth=Mathf.Lerp(berth,Mathf.Max(berth,.83f*profile.BankRadius),offshore);
            float entranceSpeed=-.7f;
            float tangentSpeed=turn*.043f;
            float approachStart=-closing-WarningDrift;
            float approachRadius=initial+5*tier;
            float halfway=Mathf.Lerp(berth,approachRadius,.28f);
            if(age<-closing)
            {
                float t=Mathf.InverseLerp(approachStart,-closing,age);
                radial=Hermite(approachRadius,halfway,0,-3.4f,t,WarningDrift);
                angle+=Hermite(-tangentSpeed*2,0,0,tangentSpeed*.44f,t,WarningDrift);
            }
            else if(age<=0)
            {
                float t=Mathf.InverseLerp(-closing,0,age);
                radial=Hermite(halfway,berth,-3.4f,entranceSpeed,t,closing);
                angle+=Hermite(0,tangentSpeed*closing*.70f,tangentSpeed*.44f,tangentSpeed,t,closing);
            }
            else
            {
                const float leave=5f;
                float orbit=berth+4.1f;
                float t=Mathf.Clamp01(age/leave);
                radial=Hermite(berth,orbit,entranceSpeed,0,t,leave);
                radial+=Mathf.SmoothStep(0,1,Mathf.InverseLerp(2,11,age))*
                    (4.4f*pulse+2.1f*Mathf.Sin(bankAge*.47f+phase));
                angle+=tangentSpeed*closing*.70f+
                    EasedTravel(tangentSpeed,speed,age,leave);
                angle+=Mathf.SmoothStep(0,1,t)*.11f*Mathf.Sin(bankAge*.17f+phase);
            }
            height=level+profile.heightVariation*tier+1.55f*Mathf.Sin(bankAge*.34f+phase);
            // The turn travels down the outer pod as each following rank reaches it.
            scatter+=3.6f*Mathf.Sin(bankAge*.23f+phase);
            height+=2.7f*Mathf.Sin(bankAge*.21f+phase+.8f);
            radial+=2.8f*Mathf.Sin(bankAge*.32f+phase);
            radial+=individual+.36f*Mathf.Sin(bankAge*.76f+Unit(key+59)*Tau);
            if(withdrawal>0)
            {
                float spread=WithdrawalSpread(withdrawal);
                radial+=spread*5.9f;
                height+=Mathf.Min(10,spread*.8f);
            }
            angle+=scatter/Mathf.Max(radial,12);
            var facing=axis*Mathf.Cos(angle)+Vector3.Cross(Vector3.up,axis)*Mathf.Sin(angle);
            return facing*radial+Vector3.up*(height+depth);
        }

        // Follow one side of the far school broadside, bank out of it in pairs, then
        // accelerate past the target. All headings, including at handoff, are tangents.
        static Vector3 StrikeRun(float age,float withdrawal,int lane,int rank,uint podKey,uint key,
            float closing,float initial,float shelf,float level,Vector3 axis,DefenseAtmosphereSettings profile)
        {
            int kind=(rank*3+lane+1)%SpeciesCount;
            float side=Unit(podKey+101)<.5f?-1:1;
            float shoulder=lane*.095f+(Unit(key+7)-.5f)*.16f;
            float pass=profile.handoffRadius+(kind==(int)DefenseSpecies.Abductor?8:0)+rank*1.3f;
            float first=-closing-WarningDrift;
            // The warning carries most of the long crossing. The final approach and
            // authoritative promotion still meet the original close-water path at speed.
            float leaving=Mathf.Min(initial-1,pass+closing*8.5f);
            float arc=profile.strikeBankArc*Mathf.Deg2Rad;
            float entryBearing=arc*.5f+shoulder;
            float finishBearing=shoulder*2.3f-.11f;
            float radius,bearing;
            if(age<first)
            {
                radius=initial;
                bearing=arc+shoulder+(age-first)*.030f;
            }
            else if(age< -closing)
            {
                float t=Mathf.InverseLerp(first,-closing,age);
                radius=Hermite(initial,leaving,0,-3.4f,t,WarningDrift);
                bearing=Hermite(arc+shoulder,entryBearing,.030f,-.050f,t,WarningDrift);
            }
            else if(age<=0)
            {
                float t=Mathf.InverseLerp(-closing,0,age);
                radius=Hermite(leaving,pass,-3.4f,-6.2f,t,closing);
                bearing=Hermite(entryBearing,finishBearing,-.050f,-.074f,t,closing);
            }
            else
            {
                // A miss carries the fish across the bow. Trade inward speed for a
                // lateral turn over the first two seconds, keeping the keel clear.
                const float bankTime=2.35f,turnTime=8.5f;
                float closest=pass-6.3f;
                radius=age<bankTime
                    ?Hermite(pass,closest,-6.2f,0,age/bankTime,bankTime)
                    :Hermite(closest,shelf+rank*2,0,0,Mathf.Clamp01((age-bankTime)/turnTime),turnTime);
                bearing=finishBearing-EasedTravel(.074f,.15f,Mathf.Min(age,bankTime),bankTime);
                if(age>bankTime)bearing-=EasedTravel(.15f,.066f,age-bankTime,turnTime);
            }
            float split=Mathf.SmoothStep(0,1,Mathf.InverseLerp(first,0,age));
            // Remoras skim low. Squid stay off the shoulder while rammers carry their
            // momentum across the bow. Undulation remains smaller than lateral travel.
            float station=kind switch {
                (int)DefenseSpecies.Remora=>-3.2f, (int)DefenseSpecies.Abductor=>5.1f,
                (int)DefenseSpecies.Thief=>-1.7f, (int)DefenseSpecies.Stalker=>2.4f, _=>.4f };
            float depth=level+(Unit(key+11)-.5f)*2.2f+station*split+
                1.45f*Mathf.Sin(age*.23f+Unit(podKey+15)*Tau-rank*.22f);
            float spread=WithdrawalSpread(withdrawal);
            radius+=spread*5.9f;
            depth+=Mathf.Min(10,spread*.8f);
            bearing*=side;
            return (axis*Mathf.Cos(bearing)+Vector3.Cross(Vector3.up,axis)*Mathf.Sin(bearing))*radius+Vector3.up*depth;
        }

        static float Hermite(float a,float b,float da,float db,float t,float duration)
        {
            float t2=t*t,t3=t2*t;
            return (2*t3-3*t2+1)*a+(t3-2*t2+t)*da*duration+(-2*t3+3*t2)*b+(t3-t2)*db*duration;
        }

        static int LeadRun(int slot) => slot%3-1;

        static float SwimmerEmergence(int seed,int slot,int pod,float warning)
        {
            // The glints emerge first. A slight lag across adjacent pods carries the
            // reveal around the boat, with variation inside each moving group.
            float lead=pod*.046f+Unit(SlotKey(seed,slot+153))*.19f;
            return Mathf.SmoothStep(0,1,Mathf.InverseLerp(lead,lead+.38f,warning));
        }

        // Integral of a cubic ease between angular velocities. The heading stays
        // tangent to the same continuous curve when the assault begins.
        static float EasedTravel(float from,float to,float age,float duration)
        {
            float t=Mathf.Clamp01(age/duration);
            return from*t*duration+(to-from)*duration*t*t*t*(1-.5f*t)+Mathf.Max(0,age-duration)*to;
        }

        static float Unit(uint number)
        {
            unchecked
            {
                number ^= number >> 16;
                number *= 0x7feb352du;
                number ^= number >> 15;
                number *= 0x846ca68bu;
                return ((number ^ (number >> 16)) & 0xffffff) / 16777215f;
            }
        }

        public void SetSwarmAge(float seconds)
        {
            hasSwarmClock = float.IsFinite(seconds) && seconds >= 0;
            swarmAge = hasSwarmClock ? seconds : 0;
            sampledAt = Time.time;
            clockFrame = Time.frameCount;
        }

        public void SetPromotedSlots(ulong mask) => promoted=mask;

        internal static Vector4 ApproachStroke(int kind,Bounds bounds,Vector4 motion) =>
            new(motion.x,motion.y,kind+1,FinFlex[kind]*bounds.size.z*.79f);

        public void SetApproach(Vector3 start,Vector3 end,float age,float closing,float anticipation)
        {
            approachStart=start;approachEnd=end;
            approachAge=age;
            approachSeconds=Mathf.Max(.5f,closing);
            warningReveal=Mathf.Clamp01(anticipation);
        }

        public void Apply(int seed,int phase,float phaseAge,Vector3 vesselCenter,float visibility)
        {
            if (seed != raidSeed && (phase == 0 || phase == 1) && Time.frameCount != clockFrame)
                hasSwarmClock = false;
            if(seed!=raidSeed || phase<4)retreatElapsed=recoveryEntry=0;
            if(phase==4)retreatElapsed=phaseAge;
            if(phase==5)
            {
                if(this.phase!=5 || seed!=raidSeed)recoveryEntry=this.phase==4?retreatElapsed:1.2f;
                retreatElapsed=recoveryEntry+phaseAge;
            }
            raidSeed = seed;
            this.phase = Mathf.Clamp(phase,0,5);
            this.phaseAge = Mathf.Max(0,phaseAge);
            appliedAt = Time.time;
            shade = Mathf.Clamp01(visibility);
            anchor = vesselCenter;
        }

        int clockFrame;

        void BindAssets()
        {
            if (bound) return;
            bound = true;
            approachBlock = new MaterialPropertyBlock();
            var profile = Settings;
            material = profile.silhouetteMaterial;
            for (int i = 0; i < SpeciesCount; i++)
            {
                approachRigs[i]=DefenseCreatureAssets.Rig((DefenseSpecies)i);
                if (profile.silhouetteMeshes != null && i < profile.silhouetteMeshes.Length)
                    meshes[i] = profile.silhouetteMeshes[i];
                if (!meshes[i])
                {
                    var model = Resources.Load<GameObject>("DefenseCreatures/Impostors/" + ModelNames[i]);
                    if (model && model.GetComponentInChildren<MeshFilter>() is MeshFilter filter)
                        meshes[i] = filter.sharedMesh;
                }
                blocks[i,0] = new MaterialPropertyBlock();
                blocks[i,1] = new MaterialPropertyBlock();
            }
            var squid=approachRigs[(int)DefenseSpecies.Abductor];
            var anatomy=CreaturePresentationProfile.Load("Abductor");
            if(squid && anatomy)
                foreach(var emitter in anatomy.anchors)
                {
                    if(emitter.part!=CreaturePart.JetOutlet || !emitter.enabled)continue;
                    var socket=squid.transform.Find(emitter.bone);
                    if(!socket)continue;
                    siphonPoint=squid.transform.InverseTransformPoint(socket.TransformPoint(emitter.position));
                    siphonDirection=squid.transform.InverseTransformDirection(
                        socket.TransformDirection(Quaternion.Euler(emitter.euler)*Vector3.forward)).normalized;
                    hasSiphon=true;
                    break;
                }
            if(!material)return;
            var pigmentAndEyes=new[]{material,material};
            var pigment=new[]{material};
            for(int i=0;i<swimmers.Length;i++)
            {
                int kind=i%SpeciesCount;
                var rig=approachRigs[kind];
                var mesh=rig ? rig.skin.sharedMesh : meshes[kind];
                if(!mesh)continue;
                var node=new GameObject("Incoming silhouette "+(i+1),typeof(MeshFilter),typeof(MeshRenderer));
                node.layer=gameObject.layer;
                node.transform.SetParent(transform,false);
                node.GetComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=swimmers[i]=node.GetComponent<MeshRenderer>();
                if(rig) renderer.sharedMaterial=rig.skin.sharedMaterial;
                else renderer.sharedMaterials=mesh.subMeshCount>1?pigmentAndEyes:pigment;
                // The tip travels outside the resting mesh bounds on a hard turn.
                var bounds=mesh.bounds;
                bounds.Expand(Mathf.Max(.5f,bounds.size.z*.28f));
                renderer.localBounds=bounds;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                renderer.lightProbeUsage=LightProbeUsage.Off;
                renderer.enabled=false;
            }
            BindCloud(profile);
        }

        void LateUpdate()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var look = UnderwaterLook.Instance;
            Camera eye = look ? look.DiverCamera : Camera.main;
            if (!eye || !eye.isActiveAndEnabled){HideSwarm();HideCloud();return;}
            var profile = Settings;
            float now = Time.time;
            float interpolation = Mathf.Clamp(now-appliedAt,0,.10f);
            float elapsed = phaseAge + interpolation;
            float orbitAge = hasSwarmClock ? swarmAge + Mathf.Clamp(now-sampledAt,0,.10f) : elapsed;
            float agedApproach = approachAge+interpolation;
            float retreat = phase>=4?retreatElapsed+interpolation:0;

            if (phase == 0){HideSwarm();HideCloud();return;}
            BindAssets();
            PresentCloud(profile,orbitAge,agedApproach,retreat);
            PresentBankCurrent(eye,profile);
            float reveal = phase == 1 ? Mathf.SmoothStep(0,1,warningReveal)
                : phase == 5 ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,4.4f,elapsed)) : 1;
            if (!material || reveal < .02f){HideSwarm();return;}
            RenderSwarm(profile,eye,orbitAge,agedApproach,retreat,reveal);
        }

        readonly float[] nextBankRoll=new float[SchoolCount];
        float nextCurrentSample;
        void PresentBankCurrent(Camera eye,DefenseAtmosphereSettings profile)
        {
            if(Time.time<nextCurrentSample || profile.schoolCurrentStrength<=0 || !cloudSeedReady)return;
            nextCurrentSample=Time.time+.26f;
            Vector3 eyeAt=eye.transform.position;
            int best=-1;
            float bestScore=0;
            // The first 21 representatives cover each school once. The wake is anchored
            // to its moving fish, including when the viewer turns or a new sortie starts.
            for(int school=0;school<SchoolCount;school++)
            {
                var pod=cloud[school%SpeciesCount];int index=school/SpeciesCount;
                if(pod==null || !pod.renderer.enabled || index>=pod.count || Time.time<nextBankRoll[school])continue;
                float emerge=Mathf.Repeat(pod.motion[index].z,1f);
                if(emerge<.33f)continue;
                var point=(Vector3)pod.points[index];
                var viewport=eye.WorldToViewportPoint(point);
                if(viewport.z<12 || viewport.x<.015f || viewport.x>.985f || viewport.y<.05f || viewport.y>.96f)continue;
                float score=(.85f+Mathf.Abs(pod.headings[index].w))/
                    (20+Vector3.Distance(eyeAt,point)+45*Mathf.Abs(viewport.x-.5f));
                if(score>bestScore){bestScore=score;best=school;}
            }
            if(best<0)return;
            var group=cloud[best%SpeciesCount];int i=best/SpeciesCount;
            var leader=group.points[i];var direction=(Vector3)group.headings[i];
            var flank=Vector3.Cross(Vector3.up,direction).normalized*(Mathf.Sin(group.motion[i].x)>0?1:-1);
            var tail=(Vector3)leader-direction*(1.2f*leader.w)+flank*(leader.w*.34f);
            float span=profile.schoolCurrentRadius*Mathf.Clamp(leader.w/3f,.82f,1.48f);
            FishingWake.SchoolRoll(tail,direction,flank,span,profile.schoolCurrentStrength,profile.BankViewDistance);
            nextBankRoll[best]=Time.time+1.85f;
        }

        void RenderSwarm(DefenseAtmosphereSettings profile,Camera eye,float orbitAge,float agedApproach,float retreat,float reveal)
        {
            VisibleCount=0;
            float range = Mathf.Lerp(profile.clearDrawingDistance,profile.darkDrawingDistance,shade);
            int slots = Mathf.Clamp(profile.silhouetteCount,35,SlotCapacity);
            var vessel=NereidVessel.Active;
            Vector3 scale=transform.lossyScale;
            var unit=new Vector3(1/scale.x,1/scale.y,1/scale.z);
            for(int species=0;species<SpeciesCount;species++)
            for(int surface=0;surface<2;surface++)
            {
                var block=blocks[species,surface];
                block.SetFloat(EyePass,surface);
                block.SetFloat(Glow,profile.eyeGlow);
                block.SetFloat(Range,range);
                block.SetVector(Billow,new Vector4(SwimBeat[species],FinFlex[species],0,0));
            }
            for (int i = 0; i < swimmers.Length; i++)
            {
                var swimmer=swimmers[i];
                if(!swimmer)continue;
                if(i>=slots || (promoted & (1UL << i)) != 0){swimmer.enabled=false;continue;}
                OrbitPose pose = SampleSwimmer(raidSeed,i,agedApproach,approachSeconds,anchor,approachStart,approachEnd,retreat,profile);
                Vector3 point = pose.Position;
                Vector3 heading = pose.Forward;
                if ((point-eye.transform.position).sqrMagnitude>(range+3)*(range+3)){swimmer.enabled=false;continue;}
                Vector3 view = eye.WorldToViewportPoint(point);
                if (view.z <= .01f || (view.z > 5f && (view.x < -.14f || view.x > 1.14f || view.y < -.18f || view.y > 1.18f)))
                {swimmer.enabled=false;continue;}
                Quaternion bank = Quaternion.LookRotation(heading) * Quaternion.AngleAxis(pose.Bank,Vector3.forward);
                if(vessel && !vessel.OutsideDefenseHull(point,heading,pose.Scale) ||
                    !SquidScenery.PredatorFits((DefenseSpecies)pose.Kind,point,bank,pose.Scale))
                {swimmer.enabled=false;continue;}
                swimmer.transform.SetPositionAndRotation(point,bank);
                swimmer.transform.localScale=unit*pose.Scale;
                float emerge=phase==1?SwimmerEmergence(raidSeed,i,i<LeadSlots?0:1+(i-LeadSlots)%(PodCount-1),warningReveal):1;
                var motion=SampleStroke(raidSeed,i,pose,orbitAge,agedApproach);
                var rig=approachRigs[pose.Kind];
                if(rig)
                {
                    var bounds=rig.skin.sharedMesh.bounds;
                    var stroke=ApproachStroke(pose.Kind,bounds,motion);
                    float amplitude=stroke.w;
                    approachBlock.SetVector(SchoolStroke,stroke);
                    float turnSheen=i<LeadSlots?Mathf.InverseLerp(4,24,Mathf.Abs(pose.Bank))*.72f:0;
                    approachBlock.SetVector(SchoolForm,new Vector4(bounds.min.z,1f/Mathf.Max(.01f,bounds.size.z),turnSheen,motion.x));
                    float rangeFade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(range*.79f,range,Vector3.Distance(eye.transform.position,point)));
                    approachBlock.SetFloat(Coverage,reveal*emerge*rangeFade);
                    swimmer.SetPropertyBlock(approachBlock);
                    if(profile.strokeWakeStrength>0 && reveal*emerge>.48f && (point-eye.transform.position).sqrMagnitude<74*74 &&
                        Time.time>=nextSwimmerWake[i])
                    {
                        bool squid=pose.Kind==(int)DefenseSpecies.Abductor;
                        float churn=Mathf.Clamp01(pose.Velocity.magnitude*.085f+Mathf.Abs(pose.Bank)*.019f);
                        float sweep=Mathf.Sin(motion.x-4.1f);
                        // A tail sheds a vortex near the end of each sweep, and the squid pumps on contraction.
                        if(squid?hasSiphon && Mathf.Cos(motion.x)>.62f:Mathf.Abs(sweep)>.74f)
                        {
                            var localTail=new Vector3(bounds.center.x+sweep*amplitude*motion.y,bounds.center.y,bounds.min.z);
                            var outlet=squid?siphonPoint:localTail;
                            var lateral=bank*Vector3.right;
                            var flow=squid?bank*siphonDirection:(-heading-lateral*(sweep*.48f)).normalized;
                            FishingWake.RaiderPulse(point+bank*(outlet*pose.Scale),flow,lateral,pose.Velocity,
                                pose.Scale*Mathf.Lerp(.22f,.40f,churn),profile.strokeWakeStrength*Mathf.Lerp(.40f,.86f,churn));
                            nextSwimmerWake[i]=Time.time+profile.strokeWakeSpacing*Mathf.Lerp(1.73f,1f,churn);
                        }
                    }
                }
                else
                {
                    for(int surface=0;surface<Mathf.Min(meshes[pose.Kind].subMeshCount,2);surface++)
                    {
                        var block=blocks[pose.Kind,surface];
                        block.SetFloat(Fade,reveal*emerge);
                        block.SetVector(Motion,motion);
                        swimmer.SetPropertyBlock(block,surface);
                    }
                }
                swimmer.enabled=true;
                VisibleCount++;
            }
        }

        internal static Vector4 SampleStroke(int seed,int slot,OrbitPose pose,float age,float approachTime=float.NegativeInfinity)
        {
            uint key=SlotKey(seed,slot);
            float rhythm=SwimBeat[pose.Kind]*Mathf.Lerp(.84f,1.16f,Unit(key+71));
            // Several tail beats drive a burst. On the following glide the body straightens
            // and the tail almost rests, while its phase stays continuous for promotion.
            float gait=age*(1.04f+Unit(key+89)*.48f)+Unit(key+79)*Tau;
            float drive=.5f+.5f*Mathf.Sin(gait);
            float stroke=age*rhythm+Unit(key+73)*Tau-.84f*Mathf.Cos(gait);
            float turnLoad=Mathf.Clamp01(Mathf.Abs(pose.Bank)*.033f);
            float effort=Mathf.Lerp(.40f,1.04f,Mathf.InverseLerp(.9f,9f,pose.Velocity.magnitude))*
                Mathf.Lerp(.29f+.28f*turnLoad,1f,Mathf.SmoothStep(0,1,drive));
            float alertCenter=slot<LeadSlots?-5.35f+LeadRun(slot)*.67f+(slot/3)*.28f:-4.40f+Unit(key+97)*1.7f;
            float flash=approachTime-alertCenter;
            float recruitment=Mathf.Exp(-(flash*flash)*(slot<LeadSlots?7.5f:18f));
            return new Vector4(stroke,effort,pose.Kind,Mathf.Lerp(.72f,1.08f,Unit(key+83))+
                recruitment*(slot<LeadSlots?.67f:.21f));
        }

        void HideSwarm()
        {
            if(VisibleCount>0)foreach(var swimmer in swimmers)if(swimmer)swimmer.enabled=false;
            VisibleCount=0;
        }

        void OnDisable()
        {
            HideCloud();
            HideSwarm();
        }
    }
}
