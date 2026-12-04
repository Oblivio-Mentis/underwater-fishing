using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        static readonly Vector3 SquidBeak = new(0,-.12f,.54f);

        static Vector3 SquidMouth(AttackerSnapshot squid)
        {
            var rig=DefenseCreatureAssets.Rig(DefenseSpecies.Abductor);
            return squid.position+Quaternion.LookRotation(squid.forward)*(rig?rig.beak:SquidBeak)*squid.scale;
        }

        static Vector3 CaptiveChest(DiverMotor victim) => victim.transform.position+Vector3.up*.62f;
        float SquidDetectionRange => defenseTuning.squidTongueRange+3f;

        bool SquidSpawnClear(Vector3 position,Vector3 heading,float scale)
        {
            float above=position.y+32;
            if(MarineSpawn.TryBounds(depthTier,out var bed))above=Mathf.Max(above,bed.max.y+8);
            return SquidScenery.Fits(position,Quaternion.LookRotation(heading),scale) && SquidScenery.HasEntrance(position,above);
        }

        bool TonguePathClear(Vector3 from,Vector3 to,DiverMotor victim)
        {
            if(!SquidScenery.ClearTube(from,to,SquidScenery.TongueRadius) || !ClearDefenseLine(from,to,victim))return false;
            return TongueOutsideShield(from,to);
        }

        bool TongueOutsideShield(Vector3 from,Vector3 to)
        {
            if(Defense.breached)return true;
            int samples=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(from,to)/.72f));
            for(int i=0;i<=samples;i++)
                if(ShieldContains(Vector3.Lerp(from,to,(float)i/samples)))return false;
            return true;
        }

        void BeginTongueWindup(DefenseAttacker a,Vector3 chest,float dt)
        {
            var aiming=a.data;
            Vector3 toward=chest-aiming.position;
            if(toward.sqrMagnitude>.015f)aiming.forward=toward.normalized;
            Vector3 mouth=SquidMouth(aiming);
            float distance=Vector3.Distance(mouth,chest);
            if(!a.target.CanBeRaidCaptive)
            {
                a.target=null;
                return;
            }
            if(distance>defenseTuning.squidTongueRange*.96f || !TonguePathClear(mouth,chest,a.target) ||
                !SquidScenery.Fits(aiming.position,Quaternion.LookRotation(aiming.forward),aiming.scale))
            {
                Vector3 away=(mouth-chest).normalized;
                Vector3 standoff=chest+away*(defenseTuning.squidTongueRange*.85f);
                Vector3 goal=distance>defenseTuning.squidTongueRange*.96f && DefensePathClear(a.data.position,standoff,a.target)
                    ?standoff:chest;
                Steer(a,goal,a.card.speed,dt,Defense.breached,a.target);
                return;
            }
            a.data.tongueAim=chest;
            a.data.tongueReleasedAt=0;
            SetPose(a,AttackerPose.Windup,a.card.DiverWindup);
        }

        void TickTongue(DefenseAttacker a,float dt)
        {
            double now=DefenseClock;
            var prey=a.target;
            if(a.data.pose==AttackerPose.Windup)
            {
                if(!EligibleVictim(prey,a.data.ocean) || !prey.CanBeRaidCaptive){EndTonguePass(a,retract:false);return;}
                var aim=CaptiveChest(prey);
                if(now<a.until-.12)
                {
                    if(prey.TryGetComponent<CharacterController>(out var body))
                    {
                        float lead=Vector3.Distance(SquidMouth(a.data),aim)/defenseTuning.squidTongueRange;
                        aim+=Vector3.ClampMagnitude(body.velocity*(.16f+.26f*lead),2.1f);
                    }
                    a.data.tongueAim=Vector3.Lerp(a.data.tongueAim,aim,1-Mathf.Exp(-dt*14));
                }
                Vector3 facing=Vector3.RotateTowards(a.data.forward,(a.data.tongueAim-a.data.position).normalized,dt*7,0);
                if(!SetAttackerPosition(a,a.data.position,facing))
                {EndTonguePass(a,retract:false);return;}
                a.data.velocity=Vector3.MoveTowards(a.data.velocity,Vector3.zero,dt*14);
                if(now<a.until)return;
                Vector3 origin=SquidMouth(a.data);
                a.data.tongueAim=origin+Vector3.ClampMagnitude(a.data.tongueAim-origin,defenseTuning.squidTongueRange);
                if(!TonguePathClear(origin,a.data.tongueAim,prey))
                {EndTonguePass(a,retract:false);return;}
                SetPose(a,AttackerPose.Tongue,defenseTuning.squidTongueSeconds);
            }

            Vector3 mouth=SquidMouth(a.data);
            float age=(float)(now-a.data.poseAt);
            float t0=TongueTravel((age-dt)/defenseTuning.squidTongueSeconds);
            float t1=TongueTravel(age/defenseTuning.squidTongueSeconds);
            Vector3 from=Vector3.Lerp(mouth,a.data.tongueAim,t0);
            Vector3 tip=Vector3.Lerp(mouth,a.data.tongueAim,t1);
            Vector3 clearTip=SquidScenery.LimitTongue(mouth,tip);
            if(clearTip!=tip || !TongueOutsideShield(mouth,tip) || !ClearDefenseLine(mouth,tip,prey))
            {
                a.data.tongueAim=clearTip!=tip?clearTip:from;
                EndTonguePass(a);
                return;
            }
            if(EligibleVictim(prey,a.data.ocean) && prey.CanBeRaidCaptive)
            {
                var chest=CaptiveChest(prey);
                var sweep=tip-from;
                float fraction=Mathf.Clamp01(Vector3.Dot(chest-from,sweep)/Mathf.Max(.0001f,sweep.sqrMagnitude));
                if((chest-from-sweep*fraction).sqrMagnitude<.68f*.68f &&
                    TonguePathClear(mouth,chest,prey) && TryCapture(a,prey))return;
            }
            if(now>=a.until)EndTonguePass(a);
        }

        static float TongueTravel(float t)
        {
            t=Mathf.Clamp01(t);
            return t*(1.85f-.85f*t);
        }

        void EndTonguePass(DefenseAttacker a,bool retract=true)
        {
            a.data.tongueReleasedAt=retract?DefenseClock:0;
            if(!retract)a.data.tongueAim=default;
            a.counter=false;
            a.target=null;
            a.goal=a.data.position-a.data.forward*4.2f+Vector3.up*.65f;
            SetPose(a,AttackerPose.Retreat,a.card.cooldown);
        }
    }
}
