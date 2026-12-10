using System.Collections.Generic;
using UnityEngine;

namespace Raid.Nereid
{
    // Presents confirmed meals and the bow creature’s reaction to a swallowed charge.
    [DefaultExecutionOrder(650)]
    public sealed partial class NereidFeedingReaction : MonoBehaviour
    {
        [Header("Presentation")]
        [Min(.2f)] public float burpDelay=.44f;
        public Factory.FactoryVisuals factory;
        [Header("Oral performance")]
        [Min(.25f)] public float swallowTravelTime=.79f;
        [Min(.3f)] public float waterPulseDuration=.88f;
        public AnimationCurve swallowTravel=AnimationCurve.EaseInOut(0,0,1,1);
        public Material waterSurface;
        [ColorUsage(true,true)] public Color flushWater=new(.27f,.59f,.61f,.48f);

        public long SwallowedFishObserved {get;private set;}
        public int BurpCount {get;private set;}
        public int LastBurpSequence {get;private set;}=int.MinValue;
        public bool IsBurping => BurpAge>=0&&BurpAge<burstDuration;
        public float LastBurpTime {get;private set;}=-1;
        public float BurpAge => LastBurpTime<0?-1:Time.time-LastBurpTime;
        public float PeakCaptureDelay => .25f;
        public float AnticipationRemaining => burpAt<0?0:Mathf.Max(0,burpAt-Time.time);
        public float JawOpeningMetres {get;private set;}
        public float ThroatWaveAmount {get;private set;}
        public int PeakParticleCount {get;private set;}
        public int LastBurpFood {get;private set;}
        public int LastBurpRequired {get;private set;}
        public float LastBurpHungerRemaining {get;private set;}
        public float LastBurpSeverity {get;private set;}=1;
        public bool LastBurpWasOverfed => LastBurpFood>LastBurpRequired&&LastBurpRequired>0;
        public float AppliedCameraPeakMetres => CameraImpulse?.AppliedPeakMetres ?? 0;
        public float AppliedCameraPeakDegrees => CameraImpulse?.AppliedPeakDegrees ?? 0;
        public bool CameraImpulseAppliedThisFrame => CameraImpulse?.AppliedThisFrame == true;
        public int BurstParticleCount => (mist==null?0:mist.particleCount)+(drops==null?0:drops.particleCount)+(bubbles==null?0:bubbles.particleCount);

        Transform mouth,throat;
        Vector3 upperPosition,lowerPosition,upperScale,lowerScale,throatScale;
        readonly List<OrganicPart> dentition=new();
        struct OrganicPart {public Transform transform;public Vector3 position,scale;public Quaternion rotation;public bool upper,tongue;}
        AnchoredLip upperLip,lowerLip;
        MeshFilter throatFilter;
        Mesh originalThroat,animatedThroat;
        MeshRenderer throatSurface,throatBarrier;
        Material originalThroatMaterial,deepThroatMaterial;
        bool barrierWasVisible;
        Vector3[] throatRest,throatWork;
        bool throatWasDeformed;
        ParticleSystem mist,drops,bubbles;
        const int Runnels=3, WaterSections=13;
        static readonly int OralSignal=Shader.PropertyToID("_OralSignal");
        FacetedFlowMesh water;
        bool shaderMuscles;
        readonly List<Renderer> oralSurfaces=new();
        MaterialPropertyBlock tissueResponse;
        Vector4 previousOral=new(-3,0,0,0);
        Light pressureLight;
        NereidCreatureMotion creature;
        NereidFeedingCameraImpulse CameraImpulse => UI.UiRoot.Instance?.Context.Player?.CameraImpulse;
        Material particleMaterial,mistMaterial,dropMaterial,bubbleMaterial;
        Texture2D mistTexture,dropTexture,bubbleTexture;
        RaidWorld observedWorld;
        bool ready,hasSnapshot,wasActive,wasFeeding;
        int sequence,completed,lastScheduled=int.MinValue,pendingSequence=int.MinValue,foodPeak,foodRequired;
        float swallowAt=-10,burpAt=-1,nextBind,jetUntil,burstDuration=1.7f,maxLowerTravel=.3f;

        void Awake(){TryBind();}
        void OnEnable()
        {
            if(mist!=null)mist.Play();if(drops!=null)drops.Play();if(bubbles!=null)bubbles.Play();
            ShowLivingThroat();
        }
        bool TryBind()
        {
            if(NereidVessel.Active==null||NereidVessel.Active.gameObject.scene!=gameObject.scene)return false;
            if(factory==null)factory=Object.FindAnyObjectByType<Factory.FactoryVisuals>();
            if(factory==null||factory.gameObject.scene!=gameObject.scene||factory.upperJaw==null||factory.lowerJaw==null)return false;
            mouth=factory.upperJaw.parent;throat=mouth.Find("Deep living throat");
            upperPosition=factory.upperJaw.localPosition;lowerPosition=factory.lowerJaw.localPosition;
            upperScale=factory.upperJaw.localScale;lowerScale=factory.lowerJaw.localScale;
            var lowerMesh=factory.lowerJaw.GetComponent<MeshFilter>();
            if(lowerMesh!=null&&lowerMesh.sharedMesh!=null)
            {
                float floor=mouth.TransformPoint(lowerPosition+Vector3.up*(lowerMesh.sharedMesh.bounds.min.y*lowerScale.y)).y;
                maxLowerTravel=Mathf.Max(.035f,(floor-.06f)/Mathf.Max(.001f,Mathf.Abs(mouth.lossyScale.y)));
            }
            tissueResponse=new MaterialPropertyBlock();
            RegisterTissue(factory.upperJaw);
            RegisterTissue(factory.lowerJaw);
            upperLip=new AnchoredLip(factory.upperJaw);
            lowerLip=new AnchoredLip(factory.lowerJaw);
            creature=Object.FindAnyObjectByType<NereidCreatureMotion>();
            foreach(Transform child in mouth)
            {
                bool fang=child.name.Contains("fang"),tongue=child.name=="Curved muscular tongue",palate=child.name.StartsWith("Palate muscular fold");
                if(!fang&&!tongue&&!palate)continue;
                if(tongue || palate)RegisterTissue(child);
                var filter=child.GetComponent<MeshFilter>();
                bool upper=palate||(!tongue&&filter!=null&&filter.sharedMesh!=null&&filter.sharedMesh.bounds.center.y>0);
                dentition.Add(new OrganicPart{transform=child,position=child.localPosition,scale=child.localScale,rotation=child.localRotation,upper=upper,tongue=tongue});
            }
            if(throat!=null)
            {
                throatScale=throat.localScale;throatFilter=throat.GetComponent<MeshFilter>();
                if(throatFilter!=null&&throatFilter.sharedMesh!=null)
                {
                    originalThroat=throatFilter.sharedMesh;
                    throatSurface=throat.GetComponent<MeshRenderer>();
                    var barrier=mouth.Find("Mouth concealed throat barrier");
                    if(barrier)throatBarrier=barrier.GetComponent<MeshRenderer>();
                    barrierWasVisible=throatBarrier && throatBarrier.enabled;
                    var materialShader=Resources.Load<Shader>("RaidKrakenGullet");
                    if(throatSurface && materialShader)
                    {
                        originalThroatMaterial=throatSurface.sharedMaterial;
                        var layout=RaidWorld.Instance?RaidWorld.Instance.expeditionLayout:null;
                        deepThroatMaterial=layout && layout.gulletMaterial?new Material(layout.gulletMaterial):new Material(materialShader);
                        animatedThroat=layout && layout.gulletMesh?Instantiate(layout.gulletMesh):KrakenGullet.Build();
                    }
                    else animatedThroat=Instantiate(originalThroat);
                    shaderMuscles=deepThroatMaterial && deepThroatMaterial.HasProperty(OralSignal);
                    if(!shaderMuscles)
                    {
                        animatedThroat.MarkDynamic();throatRest=animatedThroat.vertices;throatWork=new Vector3[throatRest.Length];
                    }
                    var bounds=animatedThroat.bounds;bounds.Expand(.8f);animatedThroat.bounds=bounds;
                    ShowLivingThroat();
                }
            }
            var source=Resources.Load<Material>("NereidBubbles");
            if(source!=null&&factory.bubbleMesh!=null)
            {
                particleMaterial=new Material(source);particleMaterial.SetColor("_BaseColor",Color.white);particleMaterial.SetColor("_Color",Color.white);
                mistTexture=ParticleTexture(0);dropTexture=ParticleTexture(1);bubbleTexture=ParticleTexture(2);
                mistMaterial=ParticleMaterial("Soft turbulent condensation",mistTexture);
                dropMaterial=ParticleMaterial("Clear rounded water drops",dropTexture);
                bubbleMaterial=ParticleMaterial("Hollow wet foam highlights",bubbleTexture);
                mist=Emitter("Burp condensation pressure cloud",new Color(.87f,.9f,.92f,.23f),.58f,1.25f,6.0f,9.5f,1.0f,1.9f,0,true);
                drops=Emitter("Burp compact wet spray",new Color(.82f,.91f,.97f,.78f),.13f,.24f,9,15,.65f,1.15f,.7f);
                bubbles=Emitter("Burp hollow aerated foam",new Color(.88f,.95f,1,.8f),.12f,.32f,5,9,.9f,1.5f,-.05f);
                if(!waterSurface)waterSurface=Resources.Load<Material>("NereidPressureWater");
                water=new FacetedFlowMesh(transform,"Water from lower oral folds",Runnels,WaterSections,7,waterSurface);
            }
            var flash=new GameObject("Actual burp warm reflected light");flash.transform.SetParent(mouth,false);flash.transform.localPosition=new Vector3(0,0,-.6f);
            pressureLight=flash.AddComponent<Light>();pressureLight.type=LightType.Point;pressureLight.color=new Color(1,.79f,.51f);pressureLight.range=12;pressureLight.intensity=0;pressureLight.shadows=LightShadows.None;
            ready=true;return true;
        }

        void LateUpdate()
        {
            if(!ready){if(Time.unscaledTime>=nextBind){nextBind=Time.unscaledTime+.4f;TryBind();}return;}
            var world=RaidWorld.Instance;
            if(world==null||world.NetworkObject==null||!world.IsClientInitialized||world.View==null)
            {if(hasSnapshot)ResetObservation();AnimateMouth();return;}
            var route=world.FeedingRoute;
            if(!hasSnapshot||observedWorld!=world)
            {ResetObservation();observedWorld=world;hasSnapshot=true;Baseline(route);PresentFieryBurp(world);AnimateMouth();return;}
            if(route.sequence!=sequence)
            {if(route.sequence<sequence){ResetObservation();observedWorld=world;hasSnapshot=true;}Baseline(route);}
            else
            {
                if(route.feeding&&route.completed>completed)Swallow(route.completed-completed);
                if(wasActive&&!route.active&&wasFeeding&&route.feeding&&route.completed>0&&lastScheduled!=route.sequence)
                {
                    pendingSequence=route.sequence;lastScheduled=route.sequence;burpAt=Time.time+burpDelay;
                    if(creature!=null)creature.PrepareBurp(burpDelay);
                    CameraImpulse?.Anticipate(mouth.position,burpDelay);
                }
                completed=route.completed;wasActive=route.active;wasFeeding=route.feeding;
            }
            if(route.feeding&&(route.active||burpAt>=0))ObserveFood(world);
            if(burpAt>=0&&Time.time>=burpAt)Burp();
            PresentFieryBurp(world);AnimateMouth();UpdateBurst();
        }
        void Baseline(FishRouteState route)
        {sequence=route.sequence;completed=route.completed;wasActive=route.active;wasFeeding=route.feeding;foodPeak=0;foodRequired=0;if(route.feeding)ObserveFood(observedWorld);if(!route.active)lastScheduled=route.sequence;}
        void ObserveFood(RaidWorld world)
        {
            if(world==null||world.View==null||world.progression==null)return;
            foodPeak=Mathf.Max(foodPeak,world.View.offeringPoints);
            foodRequired=world.View.CurrentFoodRequirement(world.progression);
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void BeginBackgroundCameraQa(float seconds){CameraImpulse?.BeginBackgroundQa(seconds);}
#endif
        internal void ManualMeal(int count, bool satisfied, int required)
        {
            if (!ready && !TryBind()) return;
            Swallow(count);
            if (!satisfied) return;
            foodPeak = foodRequired = required;
            pendingSequence = BurpCount + 1;
            burpAt = Time.time + burpDelay;
            creature?.PrepareBurp(burpDelay);
            CameraImpulse?.Anticipate(mouth.position, burpDelay);
        }

        internal void HoldSurplusMeal(float seconds)
        {
            if (!ready && !TryBind()) return;
            // Delay the existing fullness reaction until the last fish of this volley.
            burpAt = -1;
            pendingSequence = int.MinValue;
            PlaySwallow();
            creature?.PrepareBurp(seconds);
        }

        internal void SpitSurplusMeal(int count)
        {
            if (!ready && !TryBind()) return;
            foodRequired = Mathf.Max(1, foodRequired);
            foodPeak = foodRequired + count;
            pendingSequence = BurpCount + 1;
            Burp();
        }

        void Swallow(int count)
        {
            SwallowedFishObserved+=count;
            PlaySwallow();
        }
        public void BiteDiver()
        {
            if(ready)PlaySwallow();
        }
        void PlaySwallow()
        {
            swallowAt=Time.time;
            if(creature!=null)creature.ConfirmedSwallow();
            CameraImpulse?.Swallow(mouth.position);
            var point=mouth.TransformPoint(new Vector3(0,-.12f,-.48f));
            RaidWorld.Instance?.Sounds?.Shot(WorldSound.FeedingWake, point);
            RaidWorld.Instance?.Sounds?.Shot(WorldSound.FeedGulp, point);
            if(drops)
            {
                for(int i=0;i<5;i++)
                {
                    float angle=i*2.39f+.67f*BurpCount;
                    var offset=mouth.right*(Mathf.Cos(angle)*.51f)+mouth.up*(Mathf.Sin(angle)*.29f);
                    var sip=new ParticleSystem.EmitParams{position=point+offset,velocity=mouth.forward*2.2f-offset*2.1f,
                        startSize=.062f+.016f*(i%3),startLifetime=.31f};
                    drops.Emit(sip,1);
                }
            }
        }
        void Burp()
        {
            RaidWorld.Instance?.Sounds?.Shot(WorldSound.FeedEnd, mouth.position);
            LastBurpFood=foodPeak;LastBurpRequired=Mathf.Max(1,foodRequired);
            LastBurpHungerRemaining=observedWorld!=null&&observedWorld.View!=null?observedWorld.View.hungerRemaining:0;
            float surplus=Mathf.Clamp01((LastBurpFood-LastBurpRequired)/(float)LastBurpRequired);
            LastBurpSeverity=1+1.35f*Mathf.Sqrt(surplus);float visualGain=Mathf.Lerp(1,1.55f,(LastBurpSeverity-1)/1.35f);
            burpAt=-1;LastBurpSequence=pendingSequence;pendingSequence=int.MinValue;BurpCount++;LastBurpTime=Time.time;jetUntil=Time.time+.42f;PeakParticleCount=0;burstDuration=1.7f+(LastBurpSeverity-1)*.35f;
            if(creature!=null)creature.ConfirmedBurp(LastBurpSeverity);
            CameraImpulse?.Release(mouth.position,LastBurpSeverity);
            PlaceEmitter(mist);PlaceEmitter(drops);PlaceEmitter(bubbles);
            foreach(var ps in new[]{mist,drops,bubbles})if(ps!=null)
            {var main=ps.main;float low=ps==mist?.58f:ps==drops?.13f:.12f,high=ps==mist?1.25f:ps==drops?.24f:.32f;main.startSize=new ParticleSystem.MinMaxCurve(low*visualGain,high*visualGain);}
            if(mist!=null)mist.Emit(Mathf.RoundToInt(9*visualGain));if(drops!=null)drops.Emit(Mathf.RoundToInt(31*visualGain));if(bubbles!=null)bubbles.Emit(Mathf.RoundToInt(3*visualGain));
        }

        void RegisterTissue(Transform tissue)
        {
            if(tissue.TryGetComponent<Renderer>(out var surface) && surface.sharedMaterial && surface.sharedMaterial.HasProperty(OralSignal))
                oralSurfaces.Add(surface);
        }

        void SetOralResponse(Vector4 signal)
        {
            if((previousOral-signal).sqrMagnitude<.000003f)return;
            previousOral=signal;
            if(shaderMuscles)deepThroatMaterial.SetVector(OralSignal,signal);
            foreach(var surface in oralSurfaces)
            {
                if(!surface)continue;
                surface.GetPropertyBlock(tissueResponse);
                tissueResponse.SetVector(OralSignal,signal);
                surface.SetPropertyBlock(tissueResponse);
            }
        }

        void AnimateMouth()
        {
            if(factory==null||factory.upperJaw==null||factory.lowerJaw==null)return;
            if(!factory.isActiveAndEnabled){RestoreMouth();return;}
            ShowLivingThroat();
            float swallowAge=Time.time-swallowAt;
            float swallow=swallowAge>=0&&swallowAge<.52f?Mathf.Sin(swallowAge/.52f*Mathf.PI):0;
            float charge=burpAt>=0?Mathf.Clamp01(1-(burpAt-Time.time)/Mathf.Max(.2f,burpDelay)):0;
            float age=BurpAge;
            float release=age>=0&&age<burstDuration?Mathf.SmoothStep(0,1,age/.075f)*Mathf.Exp(-age*.9f)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.8f,burstDuration,age))):0;
            float opening=swallow*.17f+release*.46f*Mathf.Sqrt(LastBurpSeverity)-charge*.11f
                + incomingFishGape + fieryOpening;
            float lowerOpening=Mathf.Min(opening,maxLowerTravel),upperOpening=opening*.65f+Mathf.Max(0,opening-lowerOpening)*.8f;
            JawOpeningMetres=Mathf.Max(0,(lowerOpening+upperOpening)*Mathf.Abs(mouth.lossyScale.y));
            factory.upperJaw.localPosition=upperPosition+Vector3.up*upperOpening;
            factory.lowerJaw.localPosition=lowerPosition+Vector3.down*lowerOpening;
            float widen=swallow*.045f+release*.07f-charge*.022f+Mathf.Max(0,fieryOpening)*.12f;
            upperLip?.Deform(upperOpening,widen);
            lowerLip?.Deform(-lowerOpening,widen*1.25f);
            foreach(var part in dentition)if(part.transform!=null)
            {
                float travel=(part.upper?upperOpening:-lowerOpening)*(part.tongue?1:AnchoredLip.Flex(part.position.x));
                part.transform.localPosition=part.position+Vector3.up*travel+(part.tongue?Vector3.forward*(swallow*.13f-release*.16f):Vector3.zero);
                part.transform.localScale=Vector3.Scale(part.scale,new Vector3(1+widen*(part.upper?1:1.25f),1,part.tongue?1-swallow*.12f:1));
                if(part.tongue)
                {
                    float sweep=swallow*Mathf.Cos(swallowAge*7.9f);
                    part.transform.localRotation=part.rotation*Quaternion.Euler(3*incomingFishGape-5*swallow+3*release,3.8f*sweep,1.9f*sweep);
                }
            }
            ThroatWaveAmount=swallow*.14f+release*.19f+charge*.08f;
            if(throat!=null)throat.localScale=Vector3.Scale(throatScale,new Vector3(1+charge*.08f,1+charge*.09f,1-charge*.06f));
            float phase=swallowAge/Mathf.Max(.25f,swallowTravelTime);
            float traveling=phase>=0 && phase<=1 ? Mathf.Lerp(-.16f,1.18f,swallowTravel.Evaluate(phase)) : -2;
            SetOralResponse(new Vector4(traveling,fireInhale,release,fireLight));
            if(!shaderMuscles)DeformThroat(swallowAge,swallow,release,charge);
            if(pressureLight!=null)
                pressureLight.intensity=swallow*3.2f+charge*2.8f+fireInhale*8+fireLight*10+release*8.5f;
        }
        void DeformThroat(float swallowAge,float swallow,float release,float charge)
        {
            if(animatedThroat==null||throatRest==null)return;
            bool active=swallow>0||release>0||charge>0;if(!active&&!throatWasDeformed)return;
            float min=originalThroat.bounds.min.z,length=Mathf.Max(.1f,originalThroat.bounds.size.z);
            for(int i=0;i<throatRest.Length;i++)
            {
                Vector3 p=throatRest[i];float z=Mathf.Clamp01((p.z-min)/length);
                float travelling=Mathf.Exp(-Mathf.Pow((z-swallowAge/.55f)/.23f,2))*swallow*.19f;
                float ripple=release*(.12f+.065f*Mathf.Sin(z*10-Time.time*18))+charge*.07f;
                if(deepThroatMaterial)
                {
                    var center=KrakenGullet.Center(p.z);
                    float effect=(travelling+ripple)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.80f,2.5f,p.z)));
                    p.x+=(p.x-center.x)*effect;p.y+=(p.y-center.y)*effect;
                }
                else {p.x*=1+travelling+ripple;p.y*=1+travelling+ripple;}
                throatWork[i]=p;
            }
            animatedThroat.vertices=throatWork;animatedThroat.RecalculateNormals();throatWasDeformed=active;
        }
        void UpdateBurst()
        {
            bool jet=Time.time<jetUntil&&IsBurping;
            float gain=Mathf.Lerp(1,1.55f,(LastBurpSeverity-1)/1.35f);
            SetRate(mist,jet?11*gain:0);SetRate(drops,jet?52*gain:0);SetRate(bubbles,jet?5*gain:0);
            float progress=BurpAge/Mathf.Max(.3f,waterPulseDuration);
            if(water!=null && progress>=0 && progress<1)
            {
                var origin=mouth.TransformPoint(new Vector3(0,-.24f,.08f));
                water.Place(origin,Quaternion.LookRotation(-mouth.forward,mouth.up));
                float front=Mathf.Min(1,progress*3.15f);
                float tail=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.36f,1,progress));
                for(int strand=0;strand<Runnels;strand++)
                {
                    float lane=strand-1;
                    float push=1-.16f*Mathf.Abs(lane)+.055f*lane;
                    for(int section=0;section<WaterSections;section++)
                    {
                        float u=section/(float)(WaterSections-1);
                        float flight=Mathf.Lerp(tail,front,u);
                        float taper=Mathf.Sin(Mathf.PI*u);
                        float oscillation=Mathf.Sin(10.3f*flight-6.1f*progress+strand*1.72f);
                        float z=flight*4.4f*push*Mathf.Sqrt(gain);
                        var center=new Vector3(lane*(.19f+.27f*flight)+oscillation*.13f*flight,
                            flight*(.84f-2.85f*flight)+lane*.072f+.085f*oscillation*flight,z);
                        float sectionWidth=(.047f+.13f*taper)*(1+.19f*oscillation)*(1-tail)*Mathf.SmoothStep(0,1,progress*14);
                        Color tint=Color.Lerp(flushWater,new Color(.72f,.91f,.93f,.52f),.15f+.32f*taper+.09f*oscillation);
                        tint.a*=Mathf.Clamp01((1-u)*7)*Mathf.Clamp01((1-progress)*5);
                        water.Ring(strand,section,center,sectionWidth*(1+.6f*taper),sectionWidth*(.44f+.3f*flight),lane*.59f+oscillation*.31f,tint);
                    }
                }
                water.Draw();
            }
            else water?.Hide();
            if(IsBurping)PeakParticleCount=Mathf.Max(PeakParticleCount,BurstParticleCount);
        }
        static void SetRate(ParticleSystem ps,float rate){if(ps!=null){var emission=ps.emission;emission.rateOverTime=rate;}}

        ParticleSystem Emitter(string name,Color tint,float minSize,float maxSize,float minSpeed,float maxSpeed,float minLife,float maxLife,float gravity,bool vapour=false)
        {
            var go=new GameObject(name);go.transform.SetParent(transform,false);var scale=transform.lossyScale;
            go.transform.localScale=new Vector3(1/Mathf.Max(.001f,scale.x),1/Mathf.Max(.001f,scale.y),1/Mathf.Max(.001f,scale.z));
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.playOnAwake=false;main.loop=true;main.simulationSpace=ParticleSystemSimulationSpace.World;main.scalingMode=ParticleSystemScalingMode.Hierarchy;main.maxParticles=200;
            main.startColor=new ParticleSystem.MinMaxGradient(new Color(tint.r*.78f,tint.g*.83f,tint.b*.88f,tint.a*.7f),tint);main.startSize=new ParticleSystem.MinMaxCurve(minSize,maxSize);main.startSpeed=new ParticleSystem.MinMaxCurve(minSpeed,maxSpeed);
            main.startLifetime=new ParticleSystem.MinMaxCurve(minLife,maxLife);main.gravityModifier=gravity;
            var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Cone;shape.angle=vapour?16:23;shape.radius=vapour?1.1f:1.25f;
            var emission=ps.emission;emission.rateOverTime=0;
            var color=ps.colorOverLifetime;color.enabled=true;var gradient=new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(new Color(1,.96f,.89f),0),new GradientColorKey(new Color(.83f,.9f,1),1)},
                new[]{new GradientAlphaKey(.72f,0),new GradientAlphaKey(1,.09f),new GradientAlphaKey(.75f,.48f),new GradientAlphaKey(0,1)});color.color=gradient;
            var size=ps.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,vapour?.65f:.8f),new Keyframe(.4f,1),new Keyframe(1,vapour?1.55f:.45f)));
            var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=bubbleMaterial;renderer.renderMode=ParticleSystemRenderMode.Billboard;
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>{ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Normal,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV});
            renderer.sortMode=ParticleSystemSortMode.Distance;
            if(vapour)
            {
                renderer.sharedMaterial=mistMaterial;
                main.startRotation=new ParticleSystem.MinMaxCurve(-Mathf.PI,Mathf.PI);
                var noise=ps.noise;noise.enabled=true;noise.strength=.65f;noise.frequency=.85f;noise.scrollSpeed=.6f;noise.octaveCount=2;noise.damping=true;
                var limit=ps.limitVelocityOverLifetime;limit.enabled=true;limit.limit=4.5f;limit.dampen=.15f;
            }
            else if(gravity>.5f)
            {renderer.sharedMaterial=dropMaterial;renderer.renderMode=ParticleSystemRenderMode.Billboard;renderer.alignment=ParticleSystemRenderSpace.View;main.startRotation=new ParticleSystem.MinMaxCurve(-.65f,.65f);}
            else
            {var noise=ps.noise;noise.enabled=true;noise.strength=.25f;noise.frequency=1.15f;noise.scrollSpeed=.8f;}
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;PlaceEmitter(ps);ps.Play();return ps;
        }
        Material ParticleMaterial(string name,Texture2D texture)
        {
            var material=new Material(particleMaterial);material.name=name;material.SetTexture("_BaseMap",texture);
            material.SetColor("_BaseColor",Color.white);material.SetColor("_Color",Color.white);return material;
        }
        // Independent neutral textures prevent opaque bubble disks and the broad stretched cloud boards.
        // Each puff has its own rotating, scalloped density field; bubbles keep only a thin rim and glints.
        static Texture2D ParticleTexture(int kind)
        {
            const int n=96;var texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);
            texture.name=kind==0?"Authored billowing condensation":kind==1?"Authored clear droplet highlights":"Authored hollow bubble rim";
            var pixels=new Color[n*n];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                float u=(x+.5f)/n,v=(y+.5f)/n,px=u*2-1,py=v*2-1,r=Mathf.Sqrt(px*px+py*py);
                float a,luminance;
                if(kind==0)
                {
                    float noise=Mathf.PerlinNoise(u*5.7f+7.1f,v*5.7f+2.3f)*.65f+Mathf.PerlinNoise(u*11.3f,v*11.3f)*.35f;
                    float edge=Mathf.Clamp01((1-r-(noise-.5f)*.28f)*1.25f);
                    a=Mathf.Pow(edge,1.7f)*Mathf.Lerp(.32f,1,noise);luminance=.72f+noise*.28f;
                }
                else if(kind==1)
                {
                    // Compact rounded teardrop sprite. Every texel outside its outline is transparent.
                    float qy=(py+.05f)/.82f,width=.62f*(1-.22f*qy);
                    float radius=Mathf.Sqrt(Mathf.Pow(px/Mathf.Max(.15f,width),2)+qy*qy);
                    float edge=Mathf.Clamp01((1-radius)*8);
                    float glint=Mathf.Exp(-Mathf.Pow((px+.22f)/.12f,2)-Mathf.Pow((py-.27f)/.18f,2));
                    float rim=Mathf.Exp(-Mathf.Pow((radius-.82f)/.075f,2));
                    a=edge*(.08f+rim*.28f+glint*.85f);luminance=.73f+rim*.12f+glint*.3f;
                }
                else
                {
                    float rim=Mathf.Exp(-Mathf.Pow((r-.82f)/.046f,2));
                    float glint=Mathf.Exp(-Mathf.Pow((px+.36f)/.13f,2)-Mathf.Pow((py-.55f)/.095f,2));
                    float lower=Mathf.Exp(-Mathf.Pow((r-.68f)/.055f,2))*Mathf.Clamp01(-py)*.24f;
                    a=(rim*(.3f+.5f*Mathf.Clamp01(py+.45f))+glint*.95f+lower)*Mathf.Clamp01((1-r)*12);
                    luminance=.75f+.25f*Mathf.Clamp01(glint+py*.35f);
                }
                pixels[y*n+x]=new Color(luminance,luminance,luminance,Mathf.Clamp01(a));
            }
            texture.SetPixels(pixels);texture.wrapMode=TextureWrapMode.Clamp;texture.filterMode=FilterMode.Bilinear;texture.Apply(false,true);return texture;
        }
        void PlaceEmitter(ParticleSystem ps)
        {if(ps==null||mouth==null)return;ps.transform.position=mouth.TransformPoint(new Vector3(0,-.12f,-.48f));ps.transform.rotation=Quaternion.LookRotation(-mouth.forward,mouth.up);}
        void ResetObservation()
        {
            ResetFieryBurp();
            hasSnapshot=false;observedWorld=null;burpAt=-1;pendingSequence=int.MinValue;lastScheduled=int.MinValue;swallowAt=-10;LastBurpTime=-1;jetUntil=0;JawOpeningMetres=ThroatWaveAmount=0;
            if(mist!=null){SetRate(mist,0);mist.Clear();}if(drops!=null){SetRate(drops,0);drops.Clear();}if(bubbles!=null){SetRate(bubbles,0);bubbles.Clear();}
            water?.Hide();if(pressureLight!=null)pressureLight.intensity=0;
            if(creature!=null)creature.ClearFeedingReaction();
            CameraImpulse?.Cancel();
        }
        void ShowLivingThroat()
        {
            if(!throatFilter || !animatedThroat || throatFilter.sharedMesh==animatedThroat)return;
            throatFilter.sharedMesh=animatedThroat;
            if(!deepThroatMaterial)return;
            throatSurface.sharedMaterial=deepThroatMaterial;
            if(throatBarrier)throatBarrier.enabled=false;
        }

        void RestoreMouth()
        {
            if(factory!=null&&factory.upperJaw!=null){factory.upperJaw.localPosition=upperPosition;factory.upperJaw.localScale=upperScale;}
            if(factory!=null&&factory.lowerJaw!=null){factory.lowerJaw.localPosition=lowerPosition;factory.lowerJaw.localScale=lowerScale;}
            upperLip?.Restore();lowerLip?.Restore();
            SetOralResponse(new Vector4(-2,0,0,0));
            if(throat!=null)throat.localScale=throatScale;
            foreach(var part in dentition)if(part.transform!=null){part.transform.localPosition=part.position;part.transform.localScale=part.scale;part.transform.localRotation=part.rotation;}
            if(throatFilter && originalThroat)throatFilter.sharedMesh=originalThroat;
            if(deepThroatMaterial && throatSurface)throatSurface.sharedMaterial=originalThroatMaterial;
            if(throatBarrier)throatBarrier.enabled=barrierWasVisible;
        }
        void OnDisable(){ResetObservation();if(ready)RestoreMouth();}
        void OnDestroy()
        {
            water?.Dispose();
            DestroyFieryBurp();
            RestoreMouth();if(animatedThroat!=null)Destroy(animatedThroat);
            if(deepThroatMaterial)Destroy(deepThroatMaterial);
            upperLip?.Dispose();lowerLip?.Dispose();
            if(particleMaterial!=null)Destroy(particleMaterial);if(mistMaterial!=null)Destroy(mistMaterial);if(mistTexture!=null)Destroy(mistTexture);
            if(dropMaterial!=null)Destroy(dropMaterial);if(bubbleMaterial!=null)Destroy(bubbleMaterial);
            if(dropTexture!=null)Destroy(dropTexture);if(bubbleTexture!=null)Destroy(bubbleTexture);
        }
    }
}
