using Raid.Nereid;
using Raid.World;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        bool TryHunterLabCarry(DefenseAttacker a,DiverMotor victim)
        {
            var reef=depthTier==1 && ProceduralReef.Active ? ProceduralReef.Active.Layout : null;
            if(reef==null || !victim.CanBeRaidCaptive)return false;
            Vector3[] route=null;
            float best=defenseTuning.captiveCarrySpeed*32f;
            foreach(var station in reef.Dungeons)
            {
                if(station.kind!=DungeonKind.FloodedStation || station.rooms.Count==0)continue;
                var hall=station.rooms[0];
                float door=hall.centre.y+hall.size.y*.5f;
                ConsiderHunterEntrance(a,victim,station,hall,hall.centre.x,door,door+DungeonPlan.EntryVestibule,0,1,ref best,ref route);
                if(station.escapeRoom!=null)
                    ConsiderHunterEntrance(a,victim,station,station.escapeRoom,station.EscapeDoor.x,station.EscapeDoor.y,
                        station.EscapeOutlet,station.EscapeSill,-1,ref best,ref route);
            }
            if(route==null || !TryCapture(a,victim))return false;
            a.carryRoute=route;
            a.carryLeg=0;
            a.carryBestDistance=float.PositiveInfinity;
            a.carryStall=0;
            float duration=6+best/Mathf.Max(1f,defenseTuning.captiveCarrySpeed*.47f);
            a.captureUntil=DefenseClock+duration;
            SetPose(a,AttackerPose.Carry,duration);
            return true;
        }

        void ConsiderHunterEntrance(DefenseAttacker a,DiverMotor victim,DungeonPlan station,RoomPlan room,
            float x,float door,float outer,float sill,int outward,ref float best,ref Vector3[] route)
        {
            float y=sill+1.85f;
            var start=a.data.position;
            var gate=station.World(x,y,outer+outward*3.1f);
            var drop=station.World(x,y,door-outward*Mathf.Min(4.2f,room.size.y*.32f));
            if(Vector3.Distance(start,drop)>=best)return;
            var local=Quaternion.Euler(0,-station.yaw,0)*(start-station.origin);
            bool inside=Mathf.Abs(local.x-room.centre.x)<room.size.x*.5f && Mathf.Abs(local.z-room.centre.y)<room.size.y*.5f &&
                local.y>0 && local.y<room.height;
            bool inLock=Mathf.Abs(local.x-x)<1.25f && Mathf.Abs(local.y-y)<.75f &&
                (local.z-door)*outward>=0 && (local.z-outer)*outward<=3.1f;
            if((inside || inLock) && HunterLane(a,victim,start,drop))
            {
                best=Vector3.Distance(start,drop);
                route=new[]{drop};
                return;
            }
            float corridor=Vector3.Distance(gate,drop);
            if(Vector3.Distance(start,gate)+corridor>=best || !HunterLane(a,victim,gate,drop))return;
            if(HunterLane(a,victim,start,gate))
            {
                best=Vector3.Distance(start,gate)+corridor;
                route=new[]{gate,drop};
                return;
            }
            // Approach a buried hall from above or around either shoulder of the rock face.
            for(int i=0;i<3;i++)
            {
                var approach=station.World(x+(i==0?0:i==1?9:-9),y+(i==0?10:4),outer+outward*12f);
                float length=Vector3.Distance(start,approach)+Vector3.Distance(approach,gate)+corridor;
                if(length>=best || !HunterLane(a,victim,start,approach) || !HunterLane(a,victim,approach,gate))continue;
                best=length;
                route=new[]{approach,gate,drop};
            }
        }

        bool HunterLane(DefenseAttacker a,DiverMotor victim,Vector3 from,Vector3 to)
        {
            var leg=to-from;
            return leg.sqrMagnitude<.01f || DefenseSwimLegClear(from,to,victim,a) &&
                ClearPatrolLeg(a.data.kind,from,to,leg.normalized,a.data.scale);
        }

        void TickHunterLabCarry(DefenseAttacker a,DiverMotor victim,float dt)
        {
            var route=a.carryRoute;
            if(route==null){ReleaseVictim(a);RetreatIntoOcean(a);return;}
            var goal=route[a.carryLeg];
            float speed=defenseTuning.captiveCarrySpeed*(a.hooks.Count>0?.55f:1f);
            if((a.data.position-goal).sqrMagnitude>.12f)Steer(a,goal,speed,dt,prey:victim,arrival:.34f);
            else a.data.velocity=Vector3.zero;
            var hold=a.collider.transform.TransformPoint(ShieldSnout(a.data.kind))-Vector3.up*.12f;
            var chest=CaptiveChest(victim);
            if(DefensePathClear(chest,hold,victim))
                victim.ApplyTetherMotion(Vector3.ClampMagnitude(hold-chest,(speed+3f)*dt));

            float distance=Vector3.Distance(a.data.position,goal);
            bool closeToJaw=(CaptiveChest(victim)-hold).sqrMagnitude<1.2f*1.2f;
            if(distance<.65f && closeToJaw)
            {
                if(++a.carryLeg==route.Length)
                {
                    victim.PresentRaidReleasePose();
                    ReleaseVictim(a);
                    RetreatIntoOcean(a);
                    return;
                }
                a.carryBestDistance=float.PositiveInfinity;
                a.carryStall=0;
            }
            else
            {
                if(distance+.15f<a.carryBestDistance){a.carryBestDistance=distance;a.carryStall=0;}
                else a.carryStall+=dt;
                a.gripObstruction=(chest-hold).sqrMagnitude>16f?a.gripObstruction+dt:0;
                if(a.carryStall>2.5f || a.gripObstruction>1f){ReleaseVictim(a);RetreatIntoOcean(a);}
            }
        }
    }
}
