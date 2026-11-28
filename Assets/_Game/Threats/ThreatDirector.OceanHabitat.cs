using System.Collections.Generic;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        readonly List<Vector3> kelpCover=new();
        int coverTier;

        static bool RovesOcean(DefenseSpecies kind)=>kind is DefenseSpecies.Rammer or DefenseSpecies.Stalker;

        void FindKelpCover()
        {
            if(coverTier==depthTier)return;
            coverTier=depthTier;
            kelpCover.Clear();
            foreach(var patch in FindObjectsByType<OceanVegetation>(FindObjectsSortMode.None))
                if(patch.depth==0 || patch.depth==depthTier)kelpCover.Add(patch.transform.position);
            if(kelpCover.Count>0)return;
            var terrain=FindAnyObjectByType<NereidReef>();
            var region=terrain?(depthTier==1?terrain.Shoal:terrain.Rift):null;
            if(!region)return;
            var cells=new HashSet<Vector2Int>();
            var points=new List<Vector3>();
            var colors=new List<Color>();
            foreach(var filter in region.GetComponentsInChildren<MeshFilter>())
            {
                var mesh=filter.sharedMesh;
                if(!mesh || !mesh.isReadable || !filter.TryGetComponent<MeshRenderer>(out _))continue;
                mesh.GetColors(colors);
                if(colors.Count!=mesh.vertexCount)continue;
                mesh.GetVertices(points);
                for(int i=0;i<points.Count;i++)
                {
                    // On the current map, fronds are baked into larger vertex-coloured reef meshes.
                    var pigment=colors[i];
                    if(pigment.r<.036f || pigment.g<.095f || pigment.g>.28f ||
                        pigment.g<pigment.r*1.95f || pigment.g<pigment.b*1.58f)continue;
                    var at=filter.transform.TransformPoint(points[i]);
                    var cell=new Vector2Int(Mathf.FloorToInt(at.x/3),Mathf.FloorToInt(at.z/3));
                    if(cells.Contains(cell) || !MarineSpawn.Floor(depthTier,at,out var floor) ||
                        at.y<floor.point.y+.62f || at.y>floor.point.y+4.6f)continue;
                    cells.Add(cell);
                    kelpCover.Add(at);
                }
            }
        }

        bool TryOceanWater(DefenseSpecies kind,Vector3 sample,float elevation,out Vector3 position)
        {
            position=default;
            if(!MarineSpawn.Floor(depthTier,sample,out var floor))return false;
            sample.y=floor.point.y+elevation;
            if(!MarineSpawn.InOpenWater(depthTier,sample,kind==DefenseSpecies.Abductor?1f:.66f) ||
                !OutsideAttackEntry(kind,sample,Vector3.forward,1))return false;
            position=sample;
            return true;
        }

        float RockCover(Vector3 point)
        {
            float cover=DefenseObstacle(point,Vector3.up,5,null,out _,passCrew:true)?2:0;
            for(int side=0;side<6;side++)
            {
                var direction=Quaternion.AngleAxis(side*60,Vector3.up)*Vector3.forward;
                if(DefenseObstacle(point,direction,5,null,out _,passCrew:true))cover+=.62f;
            }
            return cover;
        }

        bool NearVegetation(Vector3 position)
        {
            foreach(var cover in kelpCover)
                if((cover-position).sqrMagnitude<4.4f*4.4f)return true;
            return false;
        }

        bool OpenRoamingSite(DefenseSpecies kind,Vector3 point)
        {
            int exits=0;
            for(int i=0;i<6;i++)
            {
                var step=Quaternion.AngleAxis(i*60,Vector3.up)*Vector3.forward*11;
                if(!TryOceanWater(kind,point+step,5.6f,out var channel) ||
                    !DefensePathClear(point,channel,ignoreSwimmers:true))continue;
                if(++exits>=2)return true;
            }
            return false;
        }

        bool HiddenOceanArrival(Vector3 point)
        {
            foreach(var diver in DiverMotor.ServerDivers)
            {
                if(!diver || diver.IsDead)continue;
                Vector3 eye=CaptiveChest(diver), ray=point-eye;
                if(ray.sqrMagnitude<14*14)return false;
                if(Vector3.Dot(ray.normalized,diver.AimDirection)>.30f &&
                    (ClearDefenseLine(eye,point,diver) || ClearDefenseLine(eye,point+Vector3.up*.78f,diver) ||
                    ClearDefenseLine(eye,point-Vector3.up*.52f,diver)))return false;
            }
            foreach(var actor in attackers)if((actor.data.position-point).sqrMagnitude<81)return false;
            return true;
        }

        bool TryOceanArrival(DefenseSpecies kind,out Vector3 position)
        {
            position=default;
            if(!MarineSpawn.TryBounds(depthTier,out var reef))return false;
            bool remora=kind==DefenseSpecies.Remora, squid=kind==DefenseSpecies.Abductor, roaming=RovesOcean(kind);
            if(remora)FindKelpCover();
            Vector3 origin=DefenseCenter;
            foreach(var diver in DiverMotor.ServerDivers)
                if(EligibleVictim(diver)){origin=Vector3.Lerp(origin,diver.transform.position,.75f);break;}
            float best=float.NegativeInfinity;
            for(int i=0;i<58;i++)
            {
                float rise=.88f+(float)oceanRandom.NextDouble()*1.45f;
                Vector3 sample;
                if(remora && kelpCover.Count>0)
                    sample=kelpCover[oceanRandom.Next(kelpCover.Count)]+MarineSpawn.Scatter(oceanRandom,2.2f);
                else if(i<37)
                {
                    float heading=(float)oceanRandom.NextDouble()*360;
                    float reach=Mathf.Lerp(20,69,(float)oceanRandom.NextDouble());
                    sample=origin+Quaternion.AngleAxis(heading,Vector3.up)*Vector3.forward*reach;
                }
                else sample=new Vector3(Mathf.Lerp(reef.min.x,reef.max.x,(float)oceanRandom.NextDouble()),0,
                    Mathf.Lerp(reef.min.z,reef.max.z,(float)oceanRandom.NextDouble()));

                float altitude=remora?rise:squid?1.4f+rise:4+rise*1.8f;
                if(!TryOceanWater(kind,sample,altitude,out var point) || !HiddenOceanArrival(point))continue;
                float cover=squid || remora && kelpCover.Count==0?RockCover(point):0;
                if(squid && cover<1.2f || remora && kelpCover.Count==0 && cover<.62f)continue;
                float distance=Vector3.Distance(origin,point);
                float score=cover*3-Mathf.Abs(distance-(squid?39:30))*.13f+(float)oceanRandom.NextDouble()*2;
                if(score<=best || roaming && !OpenRoamingSite(kind,point))continue;
                if(squid && !SquidSpawnClear(point,OceanSpawnHeading(point),defenseTuning.For(kind).silhouetteScale))continue;
                best=score;position=point;
            }
            return best>float.NegativeInfinity;
        }

        bool PickOceanPatrol(DefenseAttacker a,out Vector3 point)
        {
            var kind=a.data.kind;
            bool roaming=RovesOcean(kind), squid=kind==DefenseSpecies.Abductor;
            var start=a.data.position;
            var heading=Vector3.ProjectOnPlane(a.data.forward,Vector3.up).normalized;
            if(heading.sqrMagnitude<.1f)heading=Vector3.forward;
            float best=float.NegativeInfinity;
            point=start;
            for(int i=0;i<20;i++)
            {
                float yaw=(float)oceanRandom.NextDouble()*2-1;
                var direction=Quaternion.AngleAxis(yaw*(i<12?108:180),Vector3.up)*heading;
                float fraction=(float)oceanRandom.NextDouble();
                float reach=roaming?Mathf.Lerp(i<12?8:4,i<12?23:13,fraction):Mathf.Lerp(1.5f,squid?5.5f:3.7f,fraction);
                Vector3 near=roaming?start:a.exit;
                float altitude=roaming?Mathf.Lerp(3.4f,9,fraction):squid?2.3f+fraction*1.6f:1+fraction*1.15f;
                if(!TryOceanWater(kind,near+direction*reach,altitude,out var candidate) ||
                    !DefensePathClear(start,candidate,ignoreSwimmers:roaming) || (candidate-start).sqrMagnitude<(roaming?12:1.3f))continue;
                if(squid && !SquidScenery.Fits(candidate,Quaternion.LookRotation(candidate-start),a.data.scale,candidate-start))continue;
                if(kind==DefenseSpecies.Remora && kelpCover.Count>0 && !NearVegetation(candidate))continue;
                float score=Vector3.Dot((candidate-start).normalized,a.data.forward)*2+
                    Mathf.Min(1,Vector3.Distance(a.previousPatrol,candidate)*.10f)+fraction*(roaming?1.2f:.5f);
                if(roaming)score+=Mathf.Min(2,RockCover(candidate))*.62f-
                    Mathf.Max(0,Vector3.Distance(a.exit,candidate)-defenseTuning.oceanTerritoryRadius*1.45f)*.24f;
                else if(squid)score+=RockCover(candidate)*1.3f;
                if(score<=best)continue;
                point=candidate;best=score;
            }
            return best>float.NegativeInfinity;
        }

        void TickOceanPatrol(DefenseAttacker a,float dt)
        {
            var kind=a.data.kind;
            bool roaming=RovesOcean(kind);
            float arrival=roaming?2.2f:kind==DefenseSpecies.Abductor?1.1f:.66f;
            bool arrived=(a.patrolPoint-a.data.position).sqrMagnitude<arrival*arrival;
            if(DefenseClock>=a.patrolUntil || arrived && DefenseClock>=a.nextPatrolPick)
            {
                if(PickOceanPatrol(a,out var next))
                {
                    a.previousPatrol=a.patrolPoint;
                    a.patrolPoint=next;
                    a.patrolUntil=DefenseClock+(roaming?7:5);
                }
                else a.patrolUntil=DefenseClock+.8f;
                a.nextPatrolPick=DefenseClock+.65f;
            }
            float fraction=kind switch {DefenseSpecies.Rammer=>.88f,DefenseSpecies.Stalker=>.72f,
                DefenseSpecies.Abductor=>.39f,DefenseSpecies.Remora=>.47f,_=>.58f};
            if(roaming)SwimOceanLeg(a,a.card.speed*fraction,dt);
            else Steer(a,a.patrolPoint,a.card.speed*fraction,dt,arrival:arrival);
            a.patrolStall=!arrived && a.data.velocity.sqrMagnitude<.20f?a.patrolStall+dt:0;
            if(a.patrolStall>.9f)
            {
                a.patrolStall=0;
                a.patrolUntil=DefenseClock;
            }
        }

        void SwimOceanLeg(DefenseAttacker a,float speed,float dt)
        {
            var from=a.data.position;
            var target=a.patrolPoint-from;
            if(target.sqrMagnitude<.0225f){a.data.velocity=Vector3.zero;return;}
            Vector3 course=target.normalized;
            float moving=a.data.velocity.magnitude;
            Vector3 old=moving>.3f?a.data.velocity/moving:course;
            var arc=Vector3.RotateTowards(old,course,dt*2.65f,0).normalized;
            float step=Mathf.Min(target.magnitude,Mathf.MoveTowards(moving,speed,dt*7.5f)*dt);
            var next=from+arc*step;
            if(!OceanStepFree(a,from,next,arc,step))
            {
                arc=course;
                step*=.70f;
                next=from+course*step;
                if(!OceanStepFree(a,from,next,course,step))
                {
                    a.data.velocity=Vector3.zero;
                    a.patrolUntil=DefenseClock+.18f;
                    return;
                }
            }
            Vector3 facing=Vector3.RotateTowards(a.data.forward,arc,dt*4,0).normalized;
            a.data.velocity=arc*(step/dt);
            SetAttackerPosition(a,next,facing);
        }

        bool OceanStepFree(DefenseAttacker a,Vector3 from,Vector3 next,Vector3 course,float step) =>
            !DefenseObstacle(from,course,step+.045f,null,out _,passCrew:true) &&
            !DefenseOccupied(next,null,ignoreSwimmers:true) && OutsideAttackEntry(a.data.kind,next,course,a.data.scale);

        bool InOceanTerritory(DefenseAttacker a,DiverMotor prey)
        {
            float radius=defenseTuning.oceanTerritoryRadius;
            var origin=RovesOcean(a.data.kind)?a.patrolPoint:a.exit;
            return (prey.transform.position-origin).sqrMagnitude<radius*radius;
        }
    }
}
