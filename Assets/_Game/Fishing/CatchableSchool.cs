using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    // One trajectory, with individual network actors and cargo identities at its stations.
    internal sealed class CatchableSchool
    {
        internal readonly Vector3 origin, heading;
        internal readonly float speed, born;
        internal readonly int size;
        readonly float spacing;
        internal readonly List<FishActor> members=new();
        internal CatchableSchool(Vector3 at,Vector3 course,int count,float pace,bool intro)
        {
            origin=at; heading=course.normalized; size=count; speed=pace; born=Time.fixedTime;
            spacing=intro ? .68f : .92f;
        }
        internal Vector3 Position(int i,float elapsed)
        {
            var side=Vector3.Cross(Vector3.up,heading);
            float phase=elapsed*speed/9f;
            // Rotate the formation with the school so every fish turns into the same heading.
            var forward=heading*Mathf.Cos(phase)+side*Mathf.Sin(phase);
            var across=Vector3.Cross(Vector3.up,forward);
            float lateral=(i%3-1)*spacing+.15f*Mathf.Sin(phase*2+i);
            float back=(i/3)*spacing*.9f+Mathf.Abs(i%3-1)*.35f;
            float height=((i/3)%2-.5f)*spacing+.18f*Mathf.Sin(phase*3+i);
            var centre=origin+heading*(9*Mathf.Sin(phase))+side*(9*(1-Mathf.Cos(phase)));
            return centre-forward*back+across*lateral+Vector3.up*height;
        }
        internal static bool OutOfView(Vector3 center,float radius)
        {
            // Include the group's apparent radius and a margin for unreplicated camera motion.
            foreach (var observer in DiverMotor.ServerDivers)
            {
                if (!observer || observer.IsDead) continue;
                var offset=center-observer.transform.position-Vector3.up*.6f;
                float distance=offset.magnitude;
                if (distance<65+radius && Vector3.Dot(offset,observer.AimDirection)+radius>=.2f*distance) return false;
            }
            return true;
        }

        internal bool HasWildFish()
        {
            foreach(var fish in members) if(fish && fish.InFormation(this)) return true;
            return false;
        }
    }

    public sealed partial class FishActor
    {
        public bool schoolReserve;
        CatchableSchool formation;
        int formationIndex;
        internal bool ReadyForSchool => schoolReserve && _runtime!=null && !_depthActive && !nightSuppressed &&
            Time.time>=arrivalAt && !goshaCarried;
        internal bool InFormation(CatchableSchool school) => formation==school && IsFreeSwimming && lines.Count==0 && !onSuctionPath;
        internal CatchableSchool CurrentSchool => formation;
        internal void JoinSchool(CatchableSchool school,int index)
        {
            var at=school.Position(index,0);
            SetDepthActive(true,at,Quaternion.LookRotation(school.heading));
            _origin=at;
            staggered=true;
            formation=school; formationIndex=index;
            school.members.Add(this);
        }
        internal bool FollowSchool(float dt,ref FishSnapshot state)
        {
            if (formation==null || !InFormation(formation)) { formation=null; return false; }
            Vector3 next=formation.Position(formationIndex,Time.fixedTime-formation.born);
            var position=transform.position;
            next=Vector3.MoveTowards(position,next,dt*(formation.speed+.8f));
            if (SwimClear(position,next))
            {
                velocity=(next-position)/Mathf.Max(.001f,dt);
                transform.position=next;
                FaceSwim(velocity,dt,6,velocity.normalized);
            }
            state.Behaviour=FishBehaviour.Cruise;
            return true;
        }

        internal void RecycleSchoolMember()
        {
            if (!schoolReserve || !_depthActive || !AvailableToSeine) return;
            if (formation!=null && Time.fixedTime-formation.born<ActiveFisheryTuning.Get.schoolLifetime) return;
            if (CatchableSchool.OutOfView(transform.position,BodyRadius) && ReefHabitats.CanArrive(transform.position,20,65,true))
                ScheduleAt(Time.time+tuning.respawnSeconds);
        }
    }
}
