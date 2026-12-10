using System.Collections.Generic;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        readonly List<Vector3> kelpCover=new();
        int coverTier;
        readonly List<(Vector3 foot, float crestY)> reefLedges=new();
        int ledgeTier;
        MeshCollider ledgeBed;

        void FindReefLedges()
        {
            if(ledgeBed && ledgeTier==depthTier)return;
            var terrain=FindAnyObjectByType<NereidReef>();
            var bed=terrain?terrain.BedFor(depthTier):null;
            if(bed==ledgeBed)return;
            ledgeBed=bed;
            ledgeTier=depthTier;
            reefLedges.Clear();
            if(!bed)return;
            // One survey per seabed, limited to the playable expedition. The foot of a measured
            // escarpment provides cover even where the art is baked into the seabed collider.
            // About nine metres between survey points, whatever the size of the map.
            int rings=Mathf.Max(11,Mathf.CeilToInt(MarineSpawn.ExpeditionRadius/9f));
            int side=rings*2+1;
            float step=MarineSpawn.ExpeditionRadius/rings;
            var vessel=NereidVessel.Active;
            var centre=vessel.transform.position;
            float clearanceSquared=vessel.predatorArrivalClearance*vessel.predatorArrivalClearance;
            var heights=new float[side,side];
            for(int x=0;x<side;x++)
            for(int z=0;z<side;z++)
            {
                var site=centre+new Vector3((x-rings)*step,0,(z-rings)*step);
                heights[x,z]=MarineSpawn.WithinExpedition(site) && MarineSpawn.Floor(depthTier,site,out var bedHit)
                    ?bedHit.point.y:float.NegativeInfinity;
            }
            for(int x=1;x<side-1;x++)
            for(int z=1;z<side-1;z++)
            {
                float foot=heights[x,z];
                if(float.IsNegativeInfinity(foot))continue;
                float crest=Mathf.Max(Mathf.Max(heights[x-1,z],heights[x+1,z]),Mathf.Max(heights[x,z-1],heights[x,z+1]));
                if(crest-foot<1.8f)continue;
                var site=new Vector3(centre.x+(x-rings)*step,foot,centre.z+(z-rings)*step);
                if(vessel.HullDistanceSquared(site)<clearanceSquared)continue;
                reefLedges.Add((site,crest));
            }
            for(int i=reefLedges.Count-1;i>0;i--)
            {
                int j=oceanRandom.Next(i+1);
                (reefLedges[i],reefLedges[j])=(reefLedges[j],reefLedges[i]);
            }
        }

        static bool RovesOcean(DefenseSpecies kind)=>kind is DefenseSpecies.Rammer or DefenseSpecies.Stalker or DefenseSpecies.Thief;
        static float OceanScale(DefenseTuning.Species card)=>card.silhouetteScale*
            (card.kind==DefenseSpecies.Remora?.78f:DefenseAtmosphereView.PredatorGrowth(card.kind));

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

        bool TryOceanWater(DefenseSpecies kind,Vector3 sample,float elevation,float scale,out Vector3 position)
        {
            position=default;
            // The clearance of the complete swimmer from the map boundary must match the
            // movement check. The narrower physics probe below measures only its body width.
            if(!MarineSpawn.WithinExpedition(sample,scale) || !MarineSpawn.Floor(depthTier,sample,out var floor))return false;
            sample.y=floor.point.y+elevation;
            if(!MarineSpawn.InOpenWater(depthTier,sample,scale*(kind==DefenseSpecies.Abductor?1f:.55f)) ||
                !OutsideAttackEntry(kind,sample,Vector3.forward,scale))return false;
            position=sample;
            return true;
        }

        float RockCover(Vector3 point)
        {
            float cover=SquidScenery.CoverAlong(point,Vector3.up,5)?2:0;
            for(int side=0;side<6;side++)
            {
                var direction=Quaternion.AngleAxis(side*60,Vector3.up)*Vector3.forward;
                if(SquidScenery.CoverAlong(point,direction,6))cover+=.62f;
            }
            return cover;
        }

        bool NearVegetation(Vector3 position)
        {
            foreach(var cover in kelpCover)
                if((cover-position).sqrMagnitude<4.4f*4.4f)return true;
            return false;
        }

        bool OpenRoamingSite(DefenseSpecies kind,Vector3 point,float scale)
        {
            int exits=0;
            for(int i=0;i<6;i++)
            {
                var step=Quaternion.AngleAxis(i*60,Vector3.up)*Vector3.forward*11;
                if(!TryOceanWater(kind,point+step,5.6f,scale,out var channel) ||
                    !ClearPatrolLeg(kind,point,channel,(channel-point).normalized,scale))continue;
                if(++exits>=2)return true;
            }
            return false;
        }

        bool ClearPatrolLeg(DefenseSpecies kind,Vector3 from,Vector3 to,Vector3 facing,float scale)
        {
            var leg=to-from;
            var pose=Quaternion.LookRotation(facing);
            if(!SquidScenery.PredatorFits(kind,to,pose,scale,leg) ||
                !SquidScenery.PredatorFits(kind,Vector3.MoveTowards(from,to,.25f),pose,scale))return false;
            int samples=Mathf.Max(1,Mathf.CeilToInt(leg.magnitude/1.35f));
            for(int i=0;i<=samples;i++)
            {
                var check=from+leg*(i/(float)samples);
                if(!OutsideAttackEntry(kind,check,facing,scale) || i<samples && !SquidScenery.PredatorFits(kind,check,pose,scale))return false;
            }
            return true;
        }

        bool TryPatrolRecovery(DefenseSpecies kind,Vector3 start,Vector3 facing,Vector3 home,float scale,out Vector3 goal)
        {
            var horizontal=Vector3.ProjectOnPlane(facing,Vector3.up).normalized;
            if(horizontal.sqrMagnitude<.1f)horizontal=Vector3.forward;
            float best=float.NegativeInfinity;
            goal=start;
            for(int i=0;i<27;i++)
            {
                float turn=((i%9+1)/2)*(i%2==0?-43:43);
                var direction=Quaternion.AngleAxis(turn,Vector3.up)*horizontal;
                var leg=direction*(i<9?2.1f:i<18?4.6f:.70f)+Vector3.up*(i<9?2f:i<18?1.1f:3.1f);
                var candidate=start+leg;
                if(!MarineSpawn.WithinExpedition(candidate,scale) || !ClearPatrolLeg(kind,start,candidate,facing,scale))continue;
                if(kind==DefenseSpecies.Remora && NearVegetation(home) && !NearVegetation(candidate))continue;
                float score=Vector3.Dot(horizontal,direction)*.45f-
                    Mathf.Max(0,Vector3.Distance(candidate,home)-6)*.55f+leg.y*.19f;
                if(score<=best)continue;
                best=score;
                goal=candidate;
            }
            return best>float.NegativeInfinity;
        }

        bool HiddenOceanArrival(Vector3 point,float extent)
        {
            if(!ReefHabitats.CanEnterWildHabitat(point,extent,true,14,46))return false;
            foreach(var diver in DiverMotor.ServerDivers)
            {
                if(!diver || diver.IsDead)continue;
                Vector3 eye=CaptiveChest(diver), ray=point-eye;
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
            float scale=OceanScale(defenseTuning.For(kind));
            if(remora)FindKelpCover();
            if(remora || squid)FindReefLedges();
            int firstLedge=reefLedges.Count>0?oceanRandom.Next(reefLedges.Count):0;
            int firstPlant=kelpCover.Count>0?oceanRandom.Next(kelpCover.Count):0;
            var coast = depthTier == 1 && ProceduralReef.Active ? ProceduralReef.Active.Layout : null;
            Vector3 origin=DefenseCenter;
            float bestCoverage=-1;
            foreach(var diver in DiverMotor.ServerDivers)
            {
                if(!EligibleVictim(diver,ocean:true))continue;
                if(coast==null){origin=Vector3.Lerp(origin,diver.transform.position,.75f);break;}
                float clearance=150f*150f;
                foreach(var predator in attackers)
                    if(predator.data.ocean && predator.labRoom==null)
                        clearance=Mathf.Min(clearance,(diver.transform.position-predator.data.position).sqrMagnitude);
                if(clearance<=bestCoverage)continue;
                bestCoverage=clearance;
                origin=diver.transform.position;
            }
            var territories = kind == DefenseSpecies.Stalker ? SpawnLayout?.anglerTerritories : null;
            bool hasTerritories = territories is {Length: > 0};
            // On the generated coast leeches keep to dark pockets, squids to the kelp,
            // and the roaming hunters start anywhere along the map-wide patrol ring.
            var darkSpots = coast?.DarkSpots;
            var anchors = coast?.PatrolAnchors;
            if(squid)FindKelpCover();
            int firstDark = darkSpots is {Count: > 0} ? oceanRandom.Next(darkSpots.Count) : 0;
            int firstAnchor = anchors is {Count: > 0} ? oceanRandom.Next(anchors.Count) : 0;
            int firstTerritory = hasTerritories ? oceanRandom.Next(territories.Length) : 0;
            float best=float.NegativeInfinity;
            for(int i=0;i<58;i++)
            {
                float rise=.88f+(float)oceanRandom.NextDouble()*1.45f;
                var territory = hasTerritories && i < 37 ? territories[(firstTerritory + i) % territories.Length] : null;
                bool dark=remora && darkSpots is {Count: > 0} && i<22;
                bool plant=!dark && (remora || squid && coast!=null) && kelpCover.Count>0 && i<(squid?30:40);
                bool ledge=!plant && !dark && reefLedges.Count>0 && (squid || remora) && i<50;
                bool patrol=roaming && !hasTerritories && anchors is {Count: > 0} && i<30;
                float crest=float.NegativeInfinity;
                Vector3 sample;
                if(dark)
                    sample=darkSpots[(firstDark+i)%darkSpots.Count]+MarineSpawn.Scatter(oceanRandom,1.2f);
                else if(plant)
                    sample=kelpCover[(firstPlant+i)%kelpCover.Count]+MarineSpawn.Scatter(oceanRandom,2.2f);
                else if(patrol)
                    sample=anchors[(firstAnchor+i)%anchors.Count]+MarineSpawn.Scatter(oceanRandom,10f);
                else if(ledge)
                {
                    var bank=reefLedges[(firstLedge+i)%reefLedges.Count];
                    sample=bank.foot+MarineSpawn.Scatter(oceanRandom,3.4f);
                    crest=bank.crestY;
                }
                else if(territory)
                    sample=territory.position+MarineSpawn.Scatter(oceanRandom, P.territoryRadius);
                else if(i<37)
                {
                    float bearing=(float)oceanRandom.NextDouble()*360;
                    float reach=Mathf.Lerp(20,69,(float)oceanRandom.NextDouble());
                    sample=origin+Quaternion.AngleAxis(bearing,Vector3.up)*Vector3.forward*reach;
                }
                else sample=new Vector3(Mathf.Lerp(reef.min.x,reef.max.x,(float)oceanRandom.NextDouble()),0,
                    Mathf.Lerp(reef.min.z,reef.max.z,(float)oceanRandom.NextDouble()));

                float altitude=remora?rise:squid?1.4f+rise:4+rise*1.8f;
                if(!TryOceanWater(kind,sample,altitude,scale,out var point) || !HiddenOceanArrival(point, (squid ? 2.3f : 1.85f) * scale))continue;
                float cover=plant||dark?2f:0f;
                if(!plant && !dark && (squid || remora))
                {
                    float riseAboveFoot=crest-(point.y-altitude);
                    float ridgeCover=2*Mathf.Clamp01(riseAboveFoot/altitude);
                    cover=Mathf.Max(ridgeCover,RockCover(point));
                    if(cover<(squid?1.2f:.62f))continue;
                }
                float distance=Vector3.Distance(origin,point);
                float score=cover*3-Mathf.Abs(distance-(squid?39:30))*.13f+(float)oceanRandom.NextDouble()*2;
                if(territory || plant || dark)score+=12;
                if(coast!=null && roaming)
                {
                    float territorySpacing=62;
                    foreach(var existing in attackers)
                        if(existing.data.ocean && existing.labRoom==null && existing.data.kind==kind)
                            territorySpacing=Mathf.Min(territorySpacing,Vector3.Distance(existing.data.position,point));
                    if(territorySpacing<28)continue;
                    score+=territorySpacing*.12f;
                }
                if(score<=best || roaming && !OpenRoamingSite(kind,point,scale))continue;
                var heading=OceanSpawnHeading(point);
                bool clear=squid?SquidSpawnClear(point,heading,scale) && TryPatrolRecovery(kind,point,heading,point,scale,out _):
                    SquidScenery.PredatorFits(kind,point,Quaternion.LookRotation(heading),scale) &&
                    SquidScenery.HasEntrance(point,reef.max.y+1f);
                if(!clear)continue;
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
            var explored=Vector3.ProjectOnPlane(a.patrolHeading,Vector3.up).normalized;
            bool boundToKelp=kind==DefenseSpecies.Remora && NearVegetation(a.exit);
            bool blocked=a.patrolStall>.65f;
            a.patrolRecovering=false;
            if(blocked && TryPatrolRecovery(kind,start,a.data.forward,roaming?start:a.exit,a.data.scale,out point))
            {
                a.patrolRecovering=true;
                return true;
            }
            float best=float.NegativeInfinity;
            point=start;
            float offset=(float)oceanRandom.NextDouble()*30;
            for(int i=0;i<30;i++)
            {
                float yaw=i%10*36+offset;
                var direction=Quaternion.AngleAxis(yaw,Vector3.up)*heading;
                float fraction=(float)oceanRandom.NextDouble();
                float reach=roaming?Mathf.Lerp(i<10?17:i<20?9:4,i<10?29:i<20?17:8,fraction):Mathf.Lerp(1.5f,squid?5.5f:3.7f,fraction);
                Vector3 near=roaming?start:a.exit;
                float altitude=roaming?Mathf.Lerp(i<20?4.2f:7f,i<20?9f:13f,fraction):squid?2.3f+fraction*1.6f:1+fraction*1.15f;
                bool findOpenWater=blocked && squid && i>=10;
                if(findOpenWater)
                {
                    near=start;
                    altitude=Mathf.Lerp(4.2f,8.4f,fraction);
                    reach=Mathf.Lerp(2.6f,6.6f,fraction);
                }
                if(!TryOceanWater(kind,near+direction*reach,altitude,a.data.scale,out var candidate) ||
                    (candidate-start).sqrMagnitude<(roaming?12:1.3f) ||
                    !ClearPatrolLeg(kind,start,candidate,(candidate-start).normalized,a.data.scale))continue;
                if(boundToKelp && !NearVegetation(candidate))continue;
                if(a.populationRole==PopulationRole.Base && (candidate-a.exit).sqrMagnitude>18f*18f)continue;
                float score=Vector3.Dot(direction,heading)*1.8f+
                    Mathf.Min(1.8f,Vector3.Distance(a.previousPatrol,candidate)*.12f)+fraction*.55f;
                if(roaming)score+=Mathf.Min(2,RockCover(candidate))*.48f+reach*.12f+
                    Vector3.Dot(direction,explored)*.85f-
                    Mathf.Max(0,Vector3.Distance(a.exit,candidate)-defenseTuning.oceanTerritoryRadius*1.65f)*.20f;
                else if(squid)score+=findOpenWater?4.6f+fraction:RockCover(candidate)*1.3f;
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
            a.patrolStall=a.data.velocity.sqrMagnitude<.20f?a.patrolStall+dt:0;
            if(a.patrolStall>.65f && !a.patrolRecovering)a.patrolUntil=DefenseClock;
            if(DefenseClock>=a.nextPatrolPick && (arrived || DefenseClock>=a.patrolUntil))
            {
                // Hunters and rammers drift on to another stretch of the generated coast now and then.
                var coast=depthTier==1 && ProceduralReef.Active ? ProceduralReef.Active.Layout : null;
                if(a.populationRole==PopulationRole.Habitat && roaming && arrived && coast!=null && coast.PatrolAnchors.Count>0 && oceanRandom.NextDouble()<.22)
                    a.exit=coast.PatrolAnchors[oceanRandom.Next(coast.PatrolAnchors.Count)];
                if(PickOceanPatrol(a,out var next))
                {
                    a.previousPatrol=a.patrolPoint;
                    a.patrolLegStart=a.data.position;
                    a.patrolPoint=next;
                    a.patrolHeading=(next-a.data.position).normalized;
                    a.patrolUntil=DefenseClock+(a.patrolRecovering?3.5f:roaming?12:6);
                    a.nextPatrolPick=DefenseClock+.26;
                }
                else a.nextPatrolPick=DefenseClock+.36;
            }
            float fraction=kind switch {DefenseSpecies.Rammer=>.88f,DefenseSpecies.Stalker=>.72f,
                DefenseSpecies.Abductor=>.43f,DefenseSpecies.Remora=>.47f,_=>.58f};
            if(kind is DefenseSpecies.Abductor or DefenseSpecies.Remora)
                fraction*=Mathf.Lerp(.55f,1.64f,PredatorPump(a.data,DefenseClock));
            SwimOceanLeg(a,a.card.speed*fraction,dt);
        }

        void SwimOceanLeg(DefenseAttacker a,float speed,float dt)
        {
            var from=a.data.position;
            var target=a.patrolPoint-from;
            if(target.sqrMagnitude<.0225f){a.data.velocity=Vector3.zero;return;}
            Vector3 course=target.normalized;
            float moving=a.data.velocity.magnitude;
            if(a.patrolRecovering)
            {
                // Finish the climb or sidestep in the same body orientation used to check the corridor.
                float recoverySpeed=Mathf.MoveTowards(moving,Mathf.Min(3.2f,speed),dt*9f);
                var offset=course*Mathf.Min(target.magnitude,recoverySpeed*dt);
                if(OutsideAttackEntry(a.data.kind,from+offset,a.data.forward,a.data.scale) &&
                    SetAttackerPosition(a,from+offset,a.data.forward))
                {
                    a.data.velocity=offset/dt;
                    return;
                }
                a.patrolRecovering=false;
                a.patrolUntil=DefenseClock;
                a.data.velocity=Vector3.zero;
                return;
            }
            Vector3 old=moving>.3f?a.data.velocity/moving:a.data.forward;
            var arc=Vector3.RotateTowards(old,course,dt*3.45f,0).normalized;
            float alignment=Mathf.SmoothStep(.24f,1,Mathf.InverseLerp(-.5f,.8f,Vector3.Dot(arc,course)));
            float step=Mathf.Min(target.magnitude,Mathf.MoveTowards(moving,speed*alignment,dt*10.4f)*dt);
            var next=from+arc*step;
            Vector3 facing=Vector3.RotateTowards(a.data.forward,arc,dt*5f,0).normalized;
            if(!OutsideAttackEntry(a.data.kind,next,facing,a.data.scale) || !SetAttackerPosition(a,next,facing))
            {
                var recovered=from+course*(step*.82f);
                facing=Vector3.RotateTowards(a.data.forward,course,dt*7f,0).normalized;
                bool escape=OutsideAttackEntry(a.data.kind,recovered,facing,a.data.scale) && SetAttackerPosition(a,recovered,facing);
                if(!escape)
                    escape=OutsideAttackEntry(a.data.kind,recovered,a.data.forward,a.data.scale) &&
                        SetAttackerPosition(a,recovered,a.data.forward);
                if(!escape)
                {
                    a.data.velocity=Vector3.zero;
                    a.patrolUntil=DefenseClock;
                    return;
                }
            }
            a.data.velocity=(a.data.position-from)/dt;
        }

        bool OceanQuarryInReach(DefenseAttacker a,DiverMotor prey)
        {
            if(!EligibleVictim(prey,ocean:true))return false;
            if (RaidWorld.Instance && RaidWorld.Instance.OnProtectedFirstDive(prey)) return false;
            if(a.labRoom!=null)return InAmbushRoom(a,prey);
            var position=prey.transform.position;
            if(ReefHabitats.InShelter(BodyPoint(prey)) || ShieldContains(CaptiveChest(prey)) ||
                !MarineSpawn.WithinExpedition(position))return false;
            var nearest=a.exit;
            if(RovesOcean(a.data.kind))
            {
                // A roamer owns the leg it is actually swimming, including the water
                // astern. Freeze that corridor during the chase so it has a real boundary.
                var leg=a.patrolPoint-a.patrolLegStart;
                float t=Mathf.Clamp01(Vector3.Dot(position-a.patrolLegStart,leg)/Mathf.Max(.0001f,leg.sqrMagnitude));
                nearest=a.patrolLegStart+t*leg;
            }
            float radius=a.data.kind==DefenseSpecies.Remora ? Mathf.Max(defenseTuning.oceanTerritoryRadius,defenseTuning.remoraSightRange+7) : defenseTuning.oceanTerritoryRadius;
            return (position-nearest).sqrMagnitude<radius*radius;
        }
    }
}
