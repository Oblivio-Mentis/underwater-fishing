using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Raid
{
    public struct KrakenBreathState
    {
        public const float Ignite=.86f, Extinguish=2.23f, Roar=2.39f, End=3.55f, Reach=12f;
        public int sequence;
        public double startedAt;
        public Vector3 origin, forward;

        public Vector3 Direction(float age)
        {
            float phase=Mathf.InverseLerp(Ignite,Extinguish,age);
            return Quaternion.AngleAxis(Mathf.Sin(phase*Mathf.PI*1.6f)*11-4,Vector3.up)*forward;
        }

        public float Flame(float age) =>
            Mathf.SmoothStep(0,1,(age-Ignite)/.18f)*(1-Mathf.SmoothStep(0,1,(age-Extinguish+.24f)/.24f));

        public float FlameReach(float age) => Reach*Mathf.SmoothStep(.11f,1,(age-Ignite)/.26f);

        public float Exposure(Vector3 point,float age)
        {
            if(Flame(age)<=.03f)return 0;
            var direction=Direction(age);
            var offset=point-origin;
            float along=Vector3.Dot(direction,offset);
            if(along<0 || along>FlameReach(age))return 0;
            float width=.72f+along*.165f;
            float radial=(offset-direction*along).magnitude;
            if(radial>width)return 0;
            return Mathf.Lerp(1,.72f,along/Reach)*Mathf.Lerp(1,.79f,radial/width);
        }
    }

    public sealed partial class RaidWorld
    {
        readonly SyncVar<KrakenBreathState> krakenBreath=new();
        readonly HashSet<DiverMotor> singedDivers=new();
        Factory.FactoryVisuals bowFactory;
        int breathSequence;

        internal KrakenBreathState BowBreath => krakenBreath.Value;
        internal double BreathClock => TimeManager==null?Time.timeAsDouble:
            TimeManager.TicksToTime(TimeManager.Tick)+TimeManager.GetTickElapsedAsDouble();

        void ResetKrakenBreath()
        {
            krakenBreath.Value=default;
            singedDivers.Clear();
        }

        bool TrySwallowCharge(TechRig charge,Vector3 travel,RaycastHit obstacle)
        {
            if(!Nereid.NereidVessel.Active || transitionRemaining>0)return false;
            if(!bowFactory)bowFactory=FindAnyObjectByType<Factory.FactoryVisuals>();
            var mouth=bowFactory && bowFactory.upperJaw?bowFactory.upperJaw.parent:null;
            if(!mouth)return false;
            var outlet=expeditionLayout?expeditionLayout.flameOutlet:null;
            if (!MouthContact(mouth, charge.position, travel, ThrownChargeRadius, obstacle, out float fraction)) return false;

            charge.mode="spent";
            if(!SaveTransaction()){charge.mode="fuse";return false;}
            charge.anchor=Vector3.zero;
            charge.position+=travel*fraction;
            if(BowBreath.sequence!=0)return true;
            singedDivers.Clear();
            krakenBreath.Value=new KrakenBreathState
            {
                sequence=++breathSequence,startedAt=BreathClock,
                origin=outlet?outlet.position:mouth.TransformPoint(new Vector3(0,-.12f,-1.03f)),
                forward=outlet?outlet.forward:(-mouth.forward-mouth.up*.25f).normalized
            };
            return true;
        }

        bool MouthContact(Transform mouth, Vector3 start, Vector3 travel, float radius, RaycastHit obstacle, out float fraction)
        {
            var aperture = expeditionLayout ? expeditionLayout.chargeAperture : null;
            Vector3 entrance = aperture ? aperture.position : mouth.TransformPoint(new Vector3(0, -.12f, -.84f));
            var inverse = Quaternion.Inverse(aperture ? aperture.rotation : mouth.rotation);
            // The marker has unit world scale. Its enclosing lips scale with the factory.
            Vector3 scale = mouth.lossyScale;
            float width = (expeditionLayout ? expeditionLayout.apertureHalfWidth : 1.04f) * Mathf.Abs(scale.x) + radius;
            float height = (expeditionLayout ? expeditionLayout.apertureHalfHeight : .49f) * Mathf.Abs(scale.y) + radius;
            float depth = expeditionLayout ? expeditionLayout.apertureDepth : .85f;
            Vector3 localStart = inverse * (start - entrance), localTravel = inverse * travel;
            localStart.z /= Mathf.Max(.001f, Mathf.Abs(scale.z));
            localTravel.z /= Mathf.Max(.001f, Mathf.Abs(scale.z));
            if (!SweptMouthEntry(localStart, localTravel, width, height, depth, out fraction)) return false;
            return !obstacle.collider || obstacle.distance + .008f >= travel.magnitude * fraction ||
                obstacle.collider.transform.IsChildOf(mouth) && obstacle.distance + radius * 2 >= travel.magnitude * fraction;
        }

        internal static bool SweptMouthEntry(Vector3 start,Vector3 travel,float halfWidth,float halfHeight,float depth,out float entry)
        {
            entry=0;
            if(travel.z<=.00001f)return false;
            // A finite capture space starts just behind the lips and continues into the throat.
            float first=Mathf.Max(0,(-.16f-start.z)/travel.z);
            float last=Mathf.Min(1,(depth-.16f-start.z)/travel.z);
            if(first>last)return false;
            var point=start+travel*first;
            var radial=new Vector2(point.x/halfWidth,point.y/halfHeight);
            float c=radial.sqrMagnitude-1;
            if(c<=0){entry=first;return true;}
            var step=new Vector2(travel.x/halfWidth,travel.y/halfHeight);
            float a=step.sqrMagnitude, b=Vector2.Dot(radial,step);
            float determinant=b*b-a*c;
            if(a<.0000001f || b>=0 || determinant<0)return false;
            entry=first+c/(-b+Mathf.Sqrt(determinant));
            return entry<=last;
        }

        float BreathExposure(KrakenBreathState state,float age,Vector3 target)
        {
            float exposed=state.Exposure(target,age);
            return exposed>0 && ClearGearPath(state.origin,target)?exposed:0;
        }

        void TickKrakenBreath(float dt)
        {
            var state=BowBreath;
            if(state.sequence!=0)
            {
                float age=(float)(BreathClock-state.startedAt);
                if(age>=KrakenBreathState.Ignite && age<KrakenBreathState.Extinguish)
                {
                    foreach(var diver in DiverMotor.ServerDivers)
                    {
                        if(!diver || diver.IsDead)continue;
                        var center=diver.transform.position;
                        float exposure=Mathf.Max(BreathExposure(state,age,center+Vector3.up*.62f),
                            BreathExposure(state,age,center+Vector3.up*1.10f));
                        if(exposure<=0)continue;
                        float damage=singedDivers.Add(diver)?(expeditionLayout?expeditionLayout.flameFirstDamage:86):(expeditionLayout?expeditionLayout.flameDamagePerSecond:24)*dt;
                        diver.TakeRigImpact(damage*exposure);
                    }
                }
                if(age>=KrakenBreathState.End)
                {
                    krakenBreath.Value=default;
                    singedDivers.Clear();
                }
            }
        }
    }
}
