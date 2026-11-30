using UnityEngine.Rendering.Universal;
using UnityEngine;

namespace Raid.Nereid
{
    // Additive owned-camera response after DiverMotor's ordinary view update. Never moves a player or changes aim input.
    [DisallowMultipleComponent, RequireComponent(typeof(Camera)), DefaultExecutionOrder(950)]
    public sealed class NereidFeedingCameraImpulse : MonoBehaviour
    {
        public float AppliedPeakMetres {get;private set;}
        public float AppliedPeakDegrees {get;private set;}
        public Vector3 CurrentOffset {get;private set;}
        public bool AppliedThisFrame {get;private set;}
        public int AppliedOwnerId {get;private set;}=-1;
        DiverMotor owner;
        Vector3 origin;

        void Awake() => owner=GetComponentInParent<DiverMotor>();
        float swallowAt=-10,releaseAt=-10,chargeUntil=-10,chargeDuration=.44f,severity=1;
        // RAID-018 one-shot impacts: a single kick per server-confirmed hook, tug or bite.
        float hitAt=-10, hitMetres, hitDegrees, hitDirection;
        float kickAt=-10,kickStrength,kickSide;
        bool secondKick;
        float blastAt=-10,blastStrength,blastSide;
        float fieldAt=-10,fieldStrength,fieldDuration;
        bool fieldBreak;
        Vector3 fieldPoint;

        Vector3 blastPoint;
        float refractionStrength;
        Camera eye;
        MeshRenderer refraction;
        Material refractionMaterial;

        public void Blast(Vector3 point,float radius)
        {
            var delta=transform.position-point;
            float distance=delta.magnitude;
            float strength=Mathf.Pow(1-Mathf.Clamp01(distance/radius),1.15f);
            if(strength<=.01f || Time.unscaledTime-blastAt<.12f && strength<refractionStrength)return;
            blastAt=Time.unscaledTime+WaterPressureFx.BlastArrival(distance,radius);
            blastPoint=point;
            refractionStrength=strength;
            blastStrength=strength*shakeScale;
            blastSide=Vector3.Dot(transform.right,delta.normalized);
        }
        internal bool FieldImpact(Vector3 point,float strength,bool breach,float age)
        {
            if(!owner)return false;
            float radius=breach?23:owner.IsInside?18:13;
            float distance=Vector3.Distance(transform.position,point);
            float power=Mathf.Pow(Mathf.Clamp01(1-distance/radius),.85f)*Mathf.Clamp01(strength);
            float start=Time.unscaledTime-age+distance/(owner.IsInside?78:45);
            float duration=breach?.55f:owner.IsInside?.26f:.32f;
            if(power<.025f || age>.7f || !breach && start-fieldAt<.19f && power<fieldStrength)return false;
            fieldAt=start;
            fieldPoint=point;
            fieldStrength=power;
            fieldBreak=breach;
            fieldDuration=duration;
            return true;
        }

        void DisplayRefraction(float age, float fieldAge=-1)
        {
            var options=UI.UiRoot.Instance?.Settings;
            bool blast=age>=0 && age<1;
            bool breach=fieldBreak && fieldAge>=0 && fieldAge<fieldDuration && shakeScale>.001f &&
                options?.reduceInterfaceMotion!=true;
            bool active=owner && !owner.IsInside && (blast || breach) && !UI.UiInputGate.Modal;
            if(!active){if(refraction)refraction.enabled=false;return;}
            if(!refraction)
            {
                var shader=Resources.Load<Shader>("RaidBlastRefraction");
                if(!shader)return;
                eye=GetComponent<Camera>();
                eye.GetUniversalAdditionalCameraData().requiresColorTexture=true;
                var glass=GameObject.CreatePrimitive(PrimitiveType.Quad);
                glass.name="Local seawater refraction";
                glass.layer=2;
                glass.transform.SetParent(transform,false);
                var collider=glass.GetComponent<Collider>();
                collider.enabled=false;
                Destroy(collider);
                refraction=glass.GetComponent<MeshRenderer>();
                refraction.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                refraction.receiveShadows=false;
                refractionMaterial=new Material(shader);
                refraction.sharedMaterial=refractionMaterial;
            }
            float distance=eye.nearClipPlane+.04f;
            float height=2*distance*Mathf.Tan(eye.fieldOfView*Mathf.Deg2Rad*.5f);
            var pane=refraction.transform;
            pane.localPosition=Vector3.forward*distance;
            pane.localScale=new Vector3(height*eye.aspect*1.03f,height*1.03f,1);
            Vector3 origin=breach?fieldPoint:blastPoint;
            var center=eye.WorldToViewportPoint(origin);
            if(center.z<.1f)center=new Vector3(.5f-Vector3.Dot(eye.transform.right,(origin-transform.position).normalized)*.55f,.50f,0);
            float waveAge=breach?fieldAge/fieldDuration:age;
            float wavePower=breach?fieldStrength*.64f*shakeScale:refractionStrength;
            refractionMaterial.SetVector("_Wave",new Vector4(Mathf.Clamp(center.x,-.4f,1.4f),
                Mathf.Clamp(center.y,-.2f,1.2f),waveAge,wavePower));
            refraction.enabled=true;
        }

        void OnDestroy()
        {
            if(refractionMaterial)Destroy(refractionMaterial);
        }

        /// <summary>One short directional shake. Called only for a locally observed confirmed event.</summary>
        public void Hit(float metres,float degrees,float direction)
        {
            float impulse=uiShake;
            if(impulse<=.001f)return;
            hitMetres=Mathf.Max(hitMetres,Mathf.Max(0,metres)*impulse);
            hitDegrees=Mathf.Max(hitDegrees,Mathf.Max(0,degrees)*impulse);
            hitDirection=direction;hitAt=Time.unscaledTime;
        }

        internal void FishingSideKick(float power,float direction)
        {
            if(Time.unscaledTime-kickAt<.85f || Random.value>.25f || uiShake<=.001f)return;
            kickAt=Time.unscaledTime;
            kickStrength=Mathf.Lerp(.65f,1,Mathf.Clamp01(power))*uiShake;
            kickSide=Mathf.Abs(direction)>.1f?Mathf.Sign(direction):Random.value<.5f?-1:1;
            secondKick=Random.value<.42f;
        }

        static float LateralPulse(float age,float duration) => age>0 && age<duration?Mathf.Sin(Mathf.PI*age/duration):0;
        static float uiShake
        {
            get { var ui=UI.UiRoot.Instance; return ui==null?1:Mathf.Clamp01(ui.Settings.hitImpulse*ui.Settings.cameraShake); }
        }
        static float shakeScale => UI.UiRoot.Instance==null?1:Mathf.Clamp01(UI.UiRoot.Instance.Settings.cameraShake);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        float backgroundQaUntil;
        public void BeginBackgroundQa(float seconds)
        {
            var ui=UI.UiRoot.Instance;
            if(ui==null||!ui.Context.Connected||ui.Page!=UI.UiPage.None||UI.UiInputGate.Modal)return;
            backgroundQaUntil=Time.unscaledTime+Mathf.Clamp(seconds,0,60);
        }
#endif
        public void Swallow(Vector3 point){origin=point;swallowAt=Time.time;}
        public void Anticipate(Vector3 point,float seconds){origin=point;chargeDuration=Mathf.Max(.2f,seconds);chargeUntil=Time.time+chargeDuration;}
        public void Release(Vector3 point,float strength)
        {origin=point;severity=Mathf.Clamp(strength,1,2.35f);releaseAt=Time.time;chargeUntil=-10;AppliedPeakMetres=AppliedPeakDegrees=0;}
        public void Cancel() => swallowAt=releaseAt=chargeUntil=-10;
        float strain, strainTarget;
        /// <summary>0..1 sustained fishing strain for this frame; decays on its own when not set.</summary>
        public void SetStrain(float amount) => strainTarget=Mathf.Clamp01(amount);

        void LateUpdate()
        {
            AppliedThisFrame=false;
            CurrentOffset=Vector3.zero;
            AppliedOwnerId=-1;
            var ui=UI.UiRoot.Instance;
            bool focused=Application.isFocused;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            focused|=Time.unscaledTime<backgroundQaUntil;
#endif
            if(!focused || ui==null || ui.Page!=UI.UiPage.None || UI.UiInputGate.Modal ||
                owner==null || owner!=ui.Context.Player || !ui.Context.Connected || owner.IsHelpless)
            {
                DisplayRefraction(-1);
                return;
            }

            float age=Time.time-releaseAt;
            float release=age>=0&&age<1.75f?Mathf.SmoothStep(0,1,age/.045f)*Mathf.Exp(-age*1.7f)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.1f,1.75f,age))):0;
            float gulpAge=Time.time-swallowAt;
            float gulp=gulpAge>=0&&gulpAge<.38f?Mathf.Sin(gulpAge/.38f*Mathf.PI):0;
            float charge=chargeUntil>Time.time?1-(chargeUntil-Time.time)/chargeDuration:0;
            float distance=Mathf.Clamp01(1-Vector3.Distance(transform.position,origin)/36);
            strain=Mathf.Lerp(strain,strainTarget,1-Mathf.Exp(-Time.unscaledDeltaTime*7));strainTarget*=Mathf.Exp(-Time.unscaledDeltaTime*4);
            float amplitude=(release*.055f*Mathf.Pow(severity,.78f)+gulp*.006f+charge*.008f)*distance*shakeScale+strain*strain*.0075f*shakeScale;
            float hitAge=Time.unscaledTime-hitAt;
            float hit=hitAge>=0 && hitAge<.42f ? Mathf.Exp(-hitAge*7.5f) : 0;
            float kickAge=Time.unscaledTime-kickAt;
            float kick=kickSide*kickStrength*(LateralPulse(kickAge,.16f)-(secondKick?.74f*LateralPulse(kickAge-.17f,.19f):0));
            float blastAge=Time.unscaledTime-blastAt;
            float fieldAge=Time.unscaledTime-fieldAt;
            DisplayRefraction(blastAge,fieldAge);
            float shock=blastAge>=0 && blastAge<1f
                ?blastStrength*Mathf.SmoothStep(0,1,blastAge/.036f)*Mathf.Exp(-5.1f*blastAge):0;
            if(hitAge>=.42f){hitMetres=hitDegrees=0;}
            owner.RaidStrugglePose(out float brace,out float escape);
            float grapple=(brace*.52f+escape)*shakeScale;
            float field=0;
            if(fieldAge>=0 && fieldAge<fieldDuration)
            {
                float fraction=fieldAge/fieldDuration;
                field=fieldStrength*uiShake*Mathf.Sin(fraction*Mathf.PI*2.5f)*Mathf.Pow(1-fraction,1.9f);
            }
            if(amplitude<.00001f && hit<=0 && shock<=0 && grapple<=0 && Mathf.Abs(field)<.0001f && Mathf.Abs(kick)<.0001f)return;
            float t=Time.time;Vector3 noise=new Vector3(Mathf.Sin(t*47)+.35f*Mathf.Sin(t*79+.3f),Mathf.Sin(t*61+.7f)+.3f*Mathf.Sin(t*97),Mathf.Sin(t*37)*.35f)/1.35f;
            // DiverMotor has already written the live eye pose for this frame. Apply it once here.
            var eyeRotation=transform.localRotation;
            Vector3 fieldDirection=(transform.position-fieldPoint).normalized;
            float fieldSide=Vector3.Dot(transform.right,fieldDirection);
            CurrentOffset=noise*(amplitude+.077f*shock)+transform.parent.InverseTransformDirection(fieldDirection)*(field*(fieldBreak?.10f:.07f))
                + eyeRotation * (Vector3.right*(hit*hitMetres*hitDirection+kick*.046f) + Vector3.up*(hit*hitMetres*.35f)
                + new Vector3(Mathf.Sin(t*10.5f)*.02f,.028f*escape,-.062f*escape)*grapple);
            Vector3 angles=new Vector3(noise.y,-noise.x,noise.z)*(amplitude*17+shock*6.7f)
                + new Vector3(-hit*hitDegrees,hit*hitDegrees*hitDirection,hit*hitDegrees*.4f*hitDirection)
                + new Vector3(0,kick*2.1f,kick*.66f)+shock*new Vector3(-4.4f,blastSide*2.6f,blastSide*3.2f)
                + field*new Vector3(-1.6f,fieldSide*1.85f,fieldSide*(fieldBreak?4.2f:2.6f))
                + grapple*new Vector3(3.2f*brace-9*escape,1.95f*Mathf.Sin(t*7.8f),5.8f*Mathf.Sin(t*10.5f));
            var rotation=eyeRotation*Quaternion.Euler(angles);
            transform.SetLocalPositionAndRotation(transform.localPosition+CurrentOffset,rotation);
            AppliedThisFrame=true;
            AppliedOwnerId=owner.OwnerId;
            AppliedPeakMetres=Mathf.Max(AppliedPeakMetres,CurrentOffset.magnitude);
            AppliedPeakDegrees=Mathf.Max(AppliedPeakDegrees,Quaternion.Angle(eyeRotation,rotation));
        }

    }
}
