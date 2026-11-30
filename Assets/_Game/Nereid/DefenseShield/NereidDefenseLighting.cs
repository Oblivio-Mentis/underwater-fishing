using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Raid.Nereid
{
    [DisallowMultipleComponent]
    public sealed class NereidDefenseLighting : MonoBehaviour
    {
        const int LampCount=4;
        static readonly int Origins=Shader.PropertyToID("_RaidLampOrigins");
        static readonly int Directions=Shader.PropertyToID("_RaidLampDirections");
        static readonly int Optics=Shader.PropertyToID("_RaidLampOptics");
        static readonly int InnerCone=Shader.PropertyToID("_RaidLampInnerCos");
        static readonly int Activity=Shader.PropertyToID("_RaidLampsActive");
        [SerializeField] internal Light[] searchlights;
        [SerializeField] internal MeshRenderer[] volumes;
        [SerializeField] internal Light[] alarmLights;
        [Min(0)] public float alarmIntensity=44;
        [Min(0)] public float searchIntensity=2150;
        [Min(15)] public float searchRange=190;
        [Min(1)] public float turnSpeed=96;
        [Tooltip("Fraction of normal cabin light retained during the assault.")]
        [Range(.02f,.5f)] public float emergencyWorkLight=.12f;
        readonly Vector4[] origins=new Vector4[LampCount];
        readonly Vector4[] directions=new Vector4[LampCount];
        readonly Vector4[] optics=new Vector4[LampCount];
        readonly float[] lampGains=new float[LampCount];
        Vector4 innerCos;
        [Range(.30f,.9f)] public float cabinEmergencyGain=.65f;
        readonly List<(Light source,float intensity,bool cabin)> workLights=new();
        readonly List<(Renderer renderer,int slot,Color color,MaterialPropertyBlock original,bool cabin)> lightPanels=new();
        MaterialPropertyBlock emissionBlock;
        bool workLightsCached;
        static readonly int Emission=Shader.PropertyToID("_EmissionColor");
        public Vector3 Target {get;private set;}
        public bool AlarmActive {get;private set;}
        public float WorkLightGain {get;private set;}=1;

        void Awake()
        {
            emissionBlock=new MaterialPropertyBlock();
            var optical=new MaterialPropertyBlock();
            for(int i=0;i<volumes.Length;i++)
            {
                optical.SetFloat("_FloodIndex",i);
                optical.SetFloat("_DefenseBeam",1);
                volumes[i].SetPropertyBlock(optical);
                var lamp=searchlights[i];
                var tint=QualitySettings.activeColorSpace==ColorSpace.Linear?lamp.color.linear:lamp.color;
                optics[i]=new Vector4(tint.r,tint.g,tint.b,Mathf.Cos(lamp.spotAngle*.5f*Mathf.Deg2Rad));
                innerCos[i]=Mathf.Cos(lamp.innerSpotAngle*.5f*Mathf.Deg2Rad);
                lampGains[i]=.54f;
                lamp.range=Mathf.Max(lamp.range,searchRange);
                var scale=lamp.transform.lossyScale;
                float radius=lamp.range*Mathf.Tan(lamp.spotAngle*.5f*Mathf.Deg2Rad);
                volumes[i].transform.localScale=new Vector3(radius/scale.x,radius/scale.y,lamp.range/scale.z);
            }
        }

        public void Present(DefensePhase phase,Vector3 target,Vector3 flankTarget,double clock,float darkness,float phaseAge)
        {
            AlarmActive=phase is DefensePhase.Encirclement or DefensePhase.Assault or DefensePhase.Resolution;
            Target=target;
            float release=1f-Mathf.SmoothStep(0f,1f,phaseAge/2.8f);
            float alert=phase switch {
                DefensePhase.Encirclement => Mathf.SmoothStep(0,1,phaseAge/1.8f),
                DefensePhase.Assault or DefensePhase.Resolution => 1f,
                DefensePhase.Recovery => release,
                _ => 0f
            };
            PresentWorkLights(darkness);
            float focusSide=transform.InverseTransformPoint(target).x<0?-1:1;
            float alarmPhase=(float)(clock%2.8)*(2f*Mathf.PI/2.8f);
            foreach(var lamp in alarmLights)
            {
                lamp.enabled=alert>.001f;
                float signedSide=transform.InverseTransformPoint(lamp.transform.position).x*focusSide;
                float sideWeight=Mathf.InverseLerp(-3.8f,3.8f,signedSide);
                float crest=.5f+.5f*Mathf.Cos(alarmPhase-(1-sideWeight)*2.4f);
                float flash=Mathf.Lerp(.15f,1f,crest*crest);
                float bearing=Mathf.Lerp(.28f,1f,sideWeight);
                lamp.intensity=alarmIntensity*alert*flash*bearing;
            }
            float flankSide=transform.InverseTransformPoint(flankTarget).x<0?-1:1;
            int leadIndex=TrackingMount(target,focusSide);
            int flankIndex=TrackingMount(flankTarget,flankSide);
            if(flankIndex==leadIndex)flankIndex^=1;
            var eye=UnderwaterLook.Instance?UnderwaterLook.Instance.DiverCamera:Camera.main;
            bool depth=eye && eye.TryGetComponent<UniversalAdditionalCameraData>(out var data) && data.requiresDepthTexture;
            bool anyBeam=false;
            for(int i=0;i<searchlights.Length;i++)
            {
                var lamp=searchlights[i];
                var axis=lamp.transform;
                float side=i<2?-1:1;
                bool lead=i==leadIndex;
                bool flank=i==flankIndex;
                // The spotter picks up the front first. The other projectors fan out as it closes.
                float ignition=lead?.12f:flank?.26f:.39f;
                float power=Mathf.SmoothStep(0,1,Mathf.InverseLerp(ignition,.96f,darkness));
                if(phase==DefensePhase.Idle)power=0;
                if(phase==DefensePhase.Recovery)power*=release;
                bool selected=power>.001f;
                anyBeam|=selected;
                lamp.enabled=selected;
                float gain=lead?1f:flank?.82f:.54f;
                lampGains[i]=Mathf.MoveTowards(lampGains[i],gain,Time.deltaTime*1.5f);
                lamp.intensity=searchIntensity*power*lampGains[i];
                volumes[i].enabled=selected&&depth;
                Vector3 outward=transform.right*side;
                float sweep=Mathf.Sin((float)clock*(i%2==0?.36f:.51f)+i*1.76f);
                Vector3 scan=Quaternion.AngleAxis((i%2==0?-28:34)+sweep*22,Vector3.up)*outward;
                Vector3 desired=scan*(searchRange*.72f)+Vector3.up*(1.8f+(i%2)*8+sweep*4);
                Vector3 focus=lead?target:flankTarget;
                if((lead || flank) && CanTrack(i,side,focus))
                    desired=focus-axis.position;
                if(selected && desired.sqrMagnitude>.01f)
                    axis.rotation=Quaternion.RotateTowards(axis.rotation,Quaternion.LookRotation(desired),turnSpeed*Time.deltaTime);
                var pos=axis.position;var direction=axis.forward;
                origins[i]=new Vector4(pos.x,pos.y,pos.z,selected?lamp.range:0);
                directions[i]=new Vector4(direction.x,direction.y,direction.z,selected?lamp.intensity:0);
            }
            Shader.SetGlobalFloat(Activity,anyBeam?1:0);
            Shader.SetGlobalVectorArray(Origins,origins);
            Shader.SetGlobalVectorArray(Directions,directions);
            Shader.SetGlobalVectorArray(Optics,optics);
            Shader.SetGlobalVector(InnerCone,innerCos);
        }

        int TrackingMount(Vector3 focus,float side)
        {
            int stern=side<0?0:2;
            return CanTrack(stern,side,focus)?stern:stern+1;
        }

        bool CanTrack(int index,float side,Vector3 focus)
        {
            Vector3 ray=(focus-searchlights[index].transform.position).normalized;
            float outward=Vector3.Dot(ray,transform.right)*side;
            // The bow and stern mounts can rake shallow angles along their own end of the hull.
            // Beyond that sector the housing would throw its beam through the cabin.
            float towardEnd=Vector3.Dot(ray,transform.forward)*(index%2==0?-1:1);
            return outward>.10f || outward>-.12f && towardEnd>.77f;
        }

        void PresentWorkLights(float darkness)
        {
            if(darkness>.005f && !workLightsCached)
            {
                var ship=GetComponentInParent<NereidVessel>();
                if(!ship)return;
                workLightsCached=true;
                var returns=ship.GetComponentInChildren<NereidWatchLighting03>(true);
                foreach(var lamp in ship.GetComponentsInChildren<Light>(true))
                    if(lamp && !lamp.transform.IsChildOf(transform) && lamp.type!=LightType.Directional &&
                       (!returns || !lamp.transform.IsChildOf(returns.transform)))
                        workLights.Add((lamp,lamp.intensity,ship.ContainsSealed(lamp.transform.position-ship.transform.up*.35f)));
                var materials=new List<Material>();
                foreach(var renderer in ship.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if(renderer.transform.IsChildOf(transform))continue;
                    renderer.GetSharedMaterials(materials);
                    for(int slot=0;slot<materials.Count;slot++)
                    {
                        var material=materials[slot];
                        if(!material || !material.IsKeywordEnabled("_EMISSION") || !material.HasProperty(Emission))continue;
                        var emission=material.GetColor(Emission);
                        if(emission.maxColorComponent<.12f)continue;
                        var saved=new MaterialPropertyBlock();
                        renderer.GetPropertyBlock(saved,slot);
                        lightPanels.Add((renderer,slot,emission,saved,ship.ContainsSealed(renderer.bounds.center)));
                    }
                }
            }
            float gain=Mathf.Lerp(1,emergencyWorkLight,darkness);
            if(Mathf.Abs(gain-WorkLightGain)<.004f && gain<.999f || gain==1 && WorkLightGain==1)return;
            WorkLightGain=gain;
            float cabinGain = Mathf.Lerp(1,cabinEmergencyGain,darkness);
            foreach(var lamp in workLights)if(lamp.source)lamp.source.intensity=lamp.intensity*(lamp.cabin?cabinGain:gain);
            foreach(var panel in lightPanels)
            {
                if(!panel.renderer)continue;
                if(gain>=.999f){panel.renderer.SetPropertyBlock(panel.original,panel.slot);continue;}
                panel.renderer.GetPropertyBlock(emissionBlock,panel.slot);
                emissionBlock.SetColor(Emission,panel.color*(panel.cabin?cabinGain:gain));
                panel.renderer.SetPropertyBlock(emissionBlock,panel.slot);
            }
            if(gain==1){workLightsCached=false;workLights.Clear();lightPanels.Clear();}
        }

        void OnDisable()
        {
            PresentWorkLights(0);
            foreach(var lamp in searchlights)if(lamp)lamp.enabled=false;
            foreach(var volume in volumes)if(volume)volume.enabled=false;
            foreach(var alarm in alarmLights)if(alarm)alarm.enabled=false;
            AlarmActive=false;
            Shader.SetGlobalFloat(Activity,0);
        }
    }
}
