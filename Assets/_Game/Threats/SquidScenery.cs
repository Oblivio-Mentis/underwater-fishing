using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    internal static class SquidScenery
    {
        internal const float TongueRadius=.21f;
        static readonly Collider[] overlaps=new Collider[32];
        static readonly RaycastHit[] hits=new RaycastHit[32];
        static readonly int Mask=(Physics.DefaultRaycastLayers & ~(1<<ThreatDirector.RaiderLayer)) | (1<<SquidCover.QueryLayer);

        static bool Blocks(Collider shape) => shape.gameObject.layer==SquidCover.QueryLayer
            ? shape.TryGetComponent<SquidCover>(out _)
            : !shape.GetComponentInParent<DiverMotor>() && !shape.GetComponentInParent<FishActor>();

        internal static bool ClearTube(Vector3 from,Vector3 to,float radius)
        {
            int count=Physics.OverlapCapsuleNonAlloc(from,to,radius,overlaps,Mask,QueryTriggerInteraction.Ignore);
            if(count==overlaps.Length)return false;
            for(int i=0;i<count;i++)if(Blocks(overlaps[i]))return false;
            return true;
        }

        internal static Vector3 LimitTongue(Vector3 from,Vector3 to,float radius=TongueRadius)
        {
            if(ClearTube(from,to,radius))return to;
            if(!ClearTube(from,from,radius))return from;
            // Prefix overlap checks see triangle faces from either side, including near the tip.
            float low=0, high=1;
            for(int i=0;i<10;i++)
            {
                float middle=(low+high)*.5f;
                if(ClearTube(from,Vector3.Lerp(from,to,middle),radius))low=middle;
                else high=middle;
            }
            return Vector3.MoveTowards(Vector3.Lerp(from,to,low),from,.04f);
        }

        internal static bool Fits(Vector3 position,Quaternion rotation,float scale,Vector3 motion=default)
        {
            Vector3 body=position+rotation*(Vector3.down*.14f*scale);
            Vector3 front=rotation*(Vector3.forward*scale);
            Vector3 side=rotation*(Vector3.right*.60f*scale);
            return ClearBody(body-front*1.25f,body+front*1.10f,scale,motion) &&
                ClearBody(body+front*.58f-side,body+front*.58f+side,scale,motion);
        }

        internal static bool PredatorFits(DefenseSpecies kind,Vector3 position,Quaternion rotation,float scale,Vector3 motion=default)
        {
            if(kind==DefenseSpecies.Abductor)return Fits(position,rotation,scale,motion);
            // The central body and paired fins have different profiles. Sweeping both keeps the
            // face, tail and side fins outside scenery during fast attacks and tight turns.
            var (radius,front,tail,beam,keel)=kind switch {
                DefenseSpecies.Rammer=>(.51f,.80f,1.16f,.73f,-.04f),
                DefenseSpecies.Stalker=>(.54f,.94f,1.30f,.58f,.05f),
                DefenseSpecies.Thief=>(.46f,.80f,1.05f,.58f,-.05f),
                _=>(.40f,.69f,1.11f,.46f,.03f)
            };
            Vector3 center=position+rotation*(Vector3.up*(keel*scale));
            Vector3 axis=rotation*(Vector3.forward*scale);
            Vector3 side=rotation*(Vector3.right*(beam*scale));
            return ClearBody(center-axis*tail,center+axis*front,radius*scale,motion) &&
                ClearBody(center-side,center+side,.24f*scale,motion);
        }

        internal static bool CoverAlong(Vector3 origin,Vector3 direction,float distance)
        {
            int count=Physics.RaycastNonAlloc(origin,direction,hits,distance,Mask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)if(Blocks(hits[i].collider))return true;
            return false;
        }

        static bool ClearBody(Vector3 from,Vector3 to,float radius,Vector3 motion)
        {
            if(!ClearTube(from,to,radius))return false;
            float distance=motion.magnitude;
            if(distance<.001f)return true;
            int count=Physics.CapsuleCastNonAlloc(from-motion,to-motion,radius,motion/distance,hits,distance,Mask,QueryTriggerInteraction.Ignore);
            if(count==hits.Length)return false;
            for(int i=0;i<count;i++)if(Blocks(hits[i].collider))return false;
            return true;
        }

        internal static bool HasEntrance(Vector3 site,float above)
        {
            if(ClearTube(new Vector3(site.x,above,site.z),site,.45f))return true;
            // A sheltered spawn still needs a corridor connected to water outside the rock.
            for(int i=0;i<12;i++)
            {
                var entrance=site+Quaternion.AngleAxis(i*30,Vector3.up)*(Vector3.forward*8f)+Vector3.up*(i%2==0?.8f:3.2f);
                if(ClearTube(new Vector3(entrance.x,above,entrance.z),entrance,.45f) && ClearTube(entrance,site,.52f))return true;
            }
            return false;
        }
    }
}
