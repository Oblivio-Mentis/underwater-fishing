using System.Collections.Generic;
using UnityEngine;

namespace Raid.Nereid
{
    [DefaultExecutionOrder(700)]
    public sealed partial class NereidCreatureMotion : MonoBehaviour
    {
        public Renderer[] eyes;

        [Tooltip("Projected screen height at which the distant bow silhouette takes over.")]
        [Range(.2f,.9f)] public float nearScreenHeight=.68f;

        [Header("Mantle and water")]
        [Tooltip("Seconds per quiet cycle, including movement of the gills and the exhalation.")]
        [Range(4f,14f)] public float breathingPeriod=7.95f;
        [Tooltip("Duration of the swallowing wave from the mouth to the back of the mantle.")]
        [Range(.8f,3f)] public float swallowTravel=1.65f;
        [Tooltip("Displacement of water and density of the air picked up by a gill jet.")]
        [Range(0,2)] public float waterResponse=1;
        [Tooltip("Distance from the creature's skin beyond which gill water stops emitting.")]
        [Range(8,48)] public float waterRange=40;

        [Tooltip("Relative amplitude of the free portion of the arms. The attached tips stay planted.")]
        [Range(.2f,1.4f)] public float armSweep=1f;
        [Tooltip("Axis shows the travelling contraction from throat to mantle during a confirmed meal.")]
        public AnimationCurve swallowPulse=new AnimationCurve(new Keyframe(0,0),new Keyframe(.36f,1),new Keyframe(1,0));

        static readonly int MantleResponse=Shader.PropertyToID("_NereidMantleResponse");
        static readonly int AlarmTravel=Shader.PropertyToID("_NereidAlarmTravel");
        static readonly int EyeClosure=Shader.PropertyToID("_NereidEyeClosure");
        static readonly int EyeResponse=Shader.PropertyToID("_NereidEyeResponse");
        static readonly int Tendon=Shader.PropertyToID("_AttachmentTissue");
        readonly List<Surface> articulated=new();
        readonly List<Coat> attachments=new();
        readonly List<Renderer> unskinnedEyes=new();
        MaterialPropertyBlock block;
        float swallowedAt=-100,burpedAt=-100,chargeUntil=-100,chargeDuration=.44f,burpSeverity=1;

        struct Surface
        {
            public SkinnedMeshRenderer renderer;
            public int inhale,reach,curl,lids,throatStroke,sacStroke;
            public bool responsive;
        }
        struct Coat
        {
            public Renderer renderer;
            public int slot;
        }

        void Awake()
        {
            block=new MaterialPropertyBlock();
            var lodMeshes = Resources.LoadAll<Mesh>("NereidBowDistance");
            var close = new List<Renderer>();
            var distant = new List<Renderer>();
            foreach(var filter in GetComponentsInChildren<MeshFilter>())
            {
                var mesh=filter.sharedMesh;
                var original=filter.GetComponent<MeshRenderer>();
                if (!original || !mesh || mesh.GetBlendShapeIndex("NereidInhale")<0) continue;
                var animated=CreateSurface("Breathing surface",filter.transform,mesh,original);
                close.Add(animated);
                var lodMesh=System.Array.Find(lodMeshes, m=>m.name==mesh.name);
                if (lodMesh && lodMesh.GetBlendShapeIndex("NereidInhale")>=0)
                    distant.Add(CreateSurface("Distant surface",filter.transform,lodMesh,original));
                else
                    distant.Add(animated);
                if(eyes!=null) for(int i=0;i<eyes.Length;i++) if(eyes[i]==original) eyes[i]=animated;
                original.enabled=false;
            }
            if (close.Count>0 && lodMeshes.Length>0)
            {
                var group=gameObject.AddComponent<LODGroup>();
                group.fadeMode=LODFadeMode.CrossFade;
                group.animateCrossFading=false;
                group.SetLODs(new[]{new LOD(nearScreenHeight,close.ToArray()) {fadeTransitionWidth=.15f},
                                    new LOD(0f,distant.ToArray())});
                group.RecalculateBounds();
            }
            if(eyes!=null)
                foreach(var eye in eyes)
                    if(eye && !(eye is SkinnedMeshRenderer)) unskinnedEyes.Add(eye);
            var vessel=GetComponentInParent<NereidVessel>();
            var hull=vessel ? vessel.transform.Find("NEREID_Rebuilt/PressureHull/Nereid pressure works") : null;
            if (!hull) return;
            foreach (var renderer in hull.GetComponentsInChildren<MeshRenderer>(true))
            {
                var coats=renderer.sharedMaterials;
                for (int i=0;i<coats.Length;i++)
                    if (coats[i] && coats[i].HasProperty(Tendon) && coats[i].GetFloat(Tendon)>.5f)
                        attachments.Add(new Coat {renderer=renderer,slot=i});
            }
        }

        SkinnedMeshRenderer CreateSurface(string label,Transform parent,Mesh mesh,MeshRenderer original)
        {
            var go=new GameObject(label);
            go.transform.SetParent(parent,false);
            var animated=go.AddComponent<SkinnedMeshRenderer>();
            animated.sharedMesh=mesh;
            animated.sharedMaterials=original.sharedMaterials;
            animated.shadowCastingMode=original.shadowCastingMode;
            animated.receiveShadows=original.receiveShadows;
            var limits=mesh.bounds;
            limits.Expand(Vector3.one*3);
            animated.localBounds=limits;
            articulated.Add(new Surface { renderer=animated, inhale=mesh.GetBlendShapeIndex("NereidInhale"),
                reach=mesh.GetBlendShapeIndex("NereidReach"),curl=mesh.GetBlendShapeIndex("NereidCurl"),
                lids=mesh.GetBlendShapeIndex("NereidLids"),throatStroke=mesh.GetBlendShapeIndex("NereidSwallowNeck"),
                sacStroke=mesh.GetBlendShapeIndex("NereidSwallowSac"),
                responsive=original.sharedMaterial && original.sharedMaterial.HasProperty(MantleResponse) });
            return animated;
        }

        public void ConfirmedSwallow() { swallowedAt=Time.time; swallowWaterStep=0; }
        public void PrepareBurp(float duration)
        {
            chargeDuration=Mathf.Max(.2f,duration);
            chargeUntil=Time.time+chargeDuration;
        }
        public void ConfirmedBurp(float strength=1)
        {
            burpedAt=Time.time;
            chargeUntil=-100;
            burpSeverity=Mathf.Clamp(strength,1,2.35f);
            releaseWaterStep=0;
        }
        public void ClearFeedingReaction()
        {
            swallowedAt=burpedAt=chargeUntil=-100;
            swallowWaterStep=releaseWaterStep=3;
        }

        void LateUpdate()
        {
            var world=RaidWorld.Instance;
            bool networked=world && world.NetworkObject!=null && world.IsClientInitialized;
            double clock=networked ? world.BreathClock : Time.timeAsDouble;
            double cycles=clock/Mathf.Max(1,breathingPeriod);
            float phase=(float)(cycles-System.Math.Floor(cycles))*Mathf.PI*2;
            float inhale=.5f+.5f*Mathf.Sin(phase);
            float armPhase=(float)(cycles*.72%1.0)*Mathf.PI*2;
            float mealAge=Time.time-swallowedAt;
            float burpAge=Time.time-burpedAt;
            float swallow=mealAge>=0 && mealAge<.55f ? Mathf.Sin(mealAge/.55f*Mathf.PI) : 0;
            float release=burpAge>=0 && burpAge<1.5f ? Mathf.Sin(Mathf.Clamp01(burpAge/.65f)*Mathf.PI)*Mathf.Exp(-burpAge*.7f)*Mathf.Sqrt(burpSeverity) : 0;
            float charge=chargeUntil>Time.time ? Mathf.Clamp01(1-(chargeUntil-Time.time)/chargeDuration) : 0;
            float meal=EnvelopePhase(mealAge,swallowTravel);
            float alarm=EnvelopePhase(burpAge,1.35f);
            float alarmGain=alarm<0 ? 0 : Mathf.Clamp01((burpSeverity-.55f)/1.4f);
            float blinkTime=(float)(clock % 18.5) - 7f;
            float blink=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0f,.6f,blinkTime)) *
                (1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.75f,1.5f,blinkTime)));
            float lidClosure=Mathf.Clamp01(Mathf.Max(blink,.07f*inhale+.56f*swallow+.40f*charge+.72f*release));
            block.SetFloat(EyeClosure,lidClosure);

            float eyeGain=1;
            if(networked && world.View!=null)
                eyeGain=world.FeedingRoute.active && world.FeedingRoute.feeding ? 1.59f : world.View.gamePhase==GameCyclePhase.Feeding ? 1.29f : 1;
            block.SetFloat(EyeResponse,eyeGain+.26f*swallow+.38f*charge+.59f*release);
            block.SetVector(MantleResponse,new Vector4(inhale,meal,charge,alarmGain));
            block.SetFloat(AlarmTravel,alarm);
            float neckWave=meal<0 ? 0f : swallowPulse.Evaluate(Mathf.Clamp01(meal/.61f));
            float sacWave=meal<0 ? 0f : swallowPulse.Evaluate(Mathf.Clamp01((meal-.28f)/.72f));
            foreach(var s in articulated)
            {
                s.renderer.SetBlendShapeWeight(s.inhale,inhale*94+charge*28);
                s.renderer.SetBlendShapeWeight(s.reach,(Mathf.Sin(armPhase+swallow*.31f)*64+(charge-release)*24)*armSweep);
                s.renderer.SetBlendShapeWeight(s.curl,(Mathf.Cos(armPhase-2.2f*release)*68+charge*15)*armSweep);
                if(s.throatStroke>=0)s.renderer.SetBlendShapeWeight(s.throatStroke,(neckWave*.95f+charge*.38f-release*.59f)*100);
                if(s.sacStroke>=0)s.renderer.SetBlendShapeWeight(s.sacStroke,(sacWave+charge*.73f-release*.58f)*100);
                if(s.lids>=0) s.renderer.SetBlendShapeWeight(s.lids,Mathf.Clamp01(lidClosure)*100);
                if(s.responsive) s.renderer.SetPropertyBlock(block);
            }
            foreach(var eye in unskinnedEyes) eye.SetPropertyBlock(block);
            foreach(var coat in attachments)
                if(coat.renderer.enabled && coat.renderer.isVisible) coat.renderer.SetPropertyBlock(block,coat.slot);

            PresentGillWater(phase,inhale,meal,alarm,alarmGain);
        }

        static float EnvelopePhase(float age,float duration) => age>=0 && age<=duration ? age/duration : -2;

        void OnDisable()
        {
            ClearFeedingReaction();
            if(block==null) return;
            foreach(var s in articulated) if(s.responsive && s.renderer) s.renderer.SetPropertyBlock(null);
            foreach(var eye in unskinnedEyes) if(eye) eye.SetPropertyBlock(null);
            foreach(var coat in attachments) if(coat.renderer) coat.renderer.SetPropertyBlock(null,coat.slot);
        }
    }
}
