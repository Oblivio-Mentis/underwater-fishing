using System.Collections.Generic;
using Raid.World;
using UnityEngine;

namespace Raid.Nereid
{
    internal sealed partial class NereidDecorativeShoals
    {
        const int Samples=16;
        const float RouteClearance=4f;
        readonly List<School> coastalRoutes=new(64);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal int CoastalSchoolCount => coastalRoutes.Count;
        internal int VisibleSchoolCount {get; private set;}
        internal bool TrySchoolPortrait(out Vector3 feet, out Vector3 target, out int members)
        {
            feet = target = default;
            members = 0;
            foreach (var school in coastalRoutes)
            {
                if (school.members.Length <= members) continue;
                var centre = school.OnPath(Mathf.PI * .5f);
                var along = Vector3.ProjectOnPlane(school.OnPath(Mathf.PI * .53f) - centre, Vector3.up).normalized;
                var side = Vector3.Cross(Vector3.up, along);
                foreach (float sign in new[] {1f,-1f})
                {
                    var eye = centre + side * (sign * 10f) + Vector3.up * 1.4f;
                    var aim = centre - eye;
                    if (Physics.SphereCast(eye, .3f, aim.normalized, out _, aim.magnitude,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    target = centre;
                    feet = eye - Vector3.up * .6f;
                    members = school.members.Length;
                    break;
                }
            }
            return members > 0;
        }
#endif
        readonly School[] visibleRoutes=new School[16];
        readonly float[] distances=new float[16];
        readonly Plane[] frustum=new Plane[6];
        readonly Collider[] overlaps=new Collider[12];
        readonly RaycastHit[] obstacles=new RaycastHit[12];
        readonly Vector3[] samples=new Vector3[Samples];
        Mesh coastalSilverMesh, coastalSlateMesh;
        ReefLayout routeLayout;
        System.Random routeRandom;
        int routeAttempt,routeGoal;

        void PrepareCoastalShoals(ProceduralReef coast)
        {
            int target=Mathf.Clamp(coast.Tuning.backgroundShoals,0,64);
            if(routeLayout!=coast.Layout || routeGoal!=target)
            {
                routeGoal=target;
                routeLayout=coast.Layout;
                routeRandom=new System.Random(unchecked(routeLayout.Seed^0x43555354));
                routeAttempt=0;
                coastalRoutes.Clear();
            }
            // Amortize sweeps against the generated static geometry. No per-fish physics.
            if(coastalRoutes.Count>=target || routeAttempt>=target*8)return;
            int id=routeAttempt++;
            var bank = id == 0 ? routeLayout.BerthFishCircuit : null;
            if(!RouteSite(routeLayout,id,out var site,out var axis))return;
            float radius=Mathf.Lerp(7,18,Next(routeRandom));
            if (bank == null && (ReefLayout.HullDistance(site)<radius+6 || site.magnitude>routeLayout.Settings.radius-radius)) return;
            foreach(var other in coastalRoutes)
            {
                var delta=new Vector2(other.center.x-site.x,other.center.z-site.y);
                if(delta.sqrMagnitude<15f*15f)return;
            }

            var side=new Vector2(-axis.y,axis.x);
            float width=Mathf.Lerp(.30f,.68f,Next(routeRandom))*radius;
            float lift=Mathf.Lerp(5.5f,11,Next(routeRandom));
            float phase=Next(routeRandom)*Mathf.PI*2;
            var bounds=coast.Bed.bounds;
            for(int i=0;i<Samples;i++)
            {
                float t=i*(2*Mathf.PI/Samples);
                var p=site+axis*(Mathf.Cos(t)*radius)+side*((Mathf.Sin(t)+.24f*Mathf.Sin(2*t+phase))*width);
                // A small group feeds in the upper water along the same bank, above
                // the catchable fish. All other schools follow their usual benthic routes.
                Vector3 bankPoint = default;
                if (bank != null)
                {
                    float cursor = i * bank.anchors.Length / (float)Samples;
                    int current = (int)cursor;
                    bankPoint = Vector3.Lerp(bank.anchors[current], bank.anchors[(current + 1) % bank.anchors.Length], cursor - current);
                    p = new Vector2(bankPoint.x, bankPoint.z);
                }
                var origin=new Vector3(p.x,bounds.max.y+2,p.y);
                if(!coast.Bed.Raycast(new Ray(origin,Vector3.down),out var floor,bounds.size.y+4))return;
                float waterline = bank != null
                    ? Mathf.Max(floor.point.y + RouteClearance + 1f, bankPoint.y + 5.4f)
                    : floor.point.y + lift;
                samples[i] = new Vector3(p.x, waterline + Mathf.Sin(t + phase) * 1.25f, p.y);
            }

            // Round each terrain-following bend before testing the full school envelope.
            var route=new Vector3[Samples*2];
            Vector3 center=Vector3.zero;
            for(int i=0;i<Samples;i++)
            {
                var a=samples[i];
                var b=samples[(i+1)%Samples];
                route[2*i]=Vector3.Lerp(a,b,.25f);
                route[2*i+1]=Vector3.Lerp(a,b,.75f);
                center+=a;
            }
            center/=Samples;
            // Rocky crests and entrances get a higher passing lane if the lower one is blocked.
            var geometry=coast.Bed.transform.parent;
            if(!ClearRoute(route,geometry))
            {
                for(int i=0;i<route.Length;i++)route[i]+=Vector3.up*4.5f;
                center+=Vector3.up*4.5f;
                if(!ClearRoute(route,geometry))return;
            }
            float length=0;
            for(int i=0;i<route.Length;i++)length+=Vector3.Distance(route[i],route[(i+1)%route.Length]);
            float speed=Mathf.Lerp(1.7f,3.8f,Next(routeRandom))*2*Mathf.PI/length;
            bool silverSchool=bank != null || id%3!=0;
            var mesh=silverSchool?coastalSilverMesh:coastalSlateMesh;
            if(!mesh || mesh.subMeshCount!=1)return;
            float turn = Next(routeRandom) > .5f ? speed : -speed;
            int members = routeRandom.Next(20,MaxSchoolSize+1);
            float size = Next(routeRandom);
            var school=new School(1,mesh,silverSchool?silver:slate,center,new Vector3(radius,3,width),
                turn,phase,108,bank != null ? Mathf.Clamp(members / 3, 7, 13) : members,
                bank != null ? Mathf.Lerp(.46f,.66f,size) : Mathf.Lerp(.16f,.31f,size))
            {
                route=route,length=length,
                width=id%3==0?.57f:id%3==1?1.13f:.88f,
                height=id%3==1?.59f:1.04f,
                spacing=id%3==0?2.16f:id%3==1?.94f:1.45f
            };
            coastalRoutes.Add(school);
        }

        bool ClearRoute(Vector3[] route,Transform geometry)
        {
            // Moving network actors must not decide which habitats exist on this client.
            int near=Physics.OverlapSphereNonAlloc(route[0],RouteClearance,overlaps,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(near==overlaps.Length)return false;
            for(int i=0;i<near;i++)if(overlaps[i].transform.IsChildOf(geometry))return false;
            for(int i=0;i<route.Length;i++)
            {
                var a=route[i];var delta=route[(i+1)%route.Length]-a;
                float distance=delta.magnitude;
                if(distance<.001f)continue;
                int hits=Physics.SphereCastNonAlloc(a,RouteClearance,delta/distance,obstacles,distance,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(hits==obstacles.Length)return false;
                for(int h=0;h<hits;h++)if(obstacles[h].collider.transform.IsChildOf(geometry))return false;
            }
            return true;
        }

        bool RouteSite(ReefLayout layout,int id,out Vector2 site,out Vector2 axis)
        {
            site=default;axis=Vector2.right;
            if (id == 0 && layout.BerthFishCircuit != null)
            {
                var anchors = layout.BerthFishCircuit.anchors;
                var middle = (anchors[0] + anchors[anchors.Length / 2]) * .5f;
                site = new Vector2(middle.x, middle.z);
                axis = layout.Current(site).normalized;
                return true;
            }
            // Seed traffic along the way out of the airlock.
            if(id<4 && layout.Zones.Count>0)
            {
                var zone=layout.Zones[id%Mathf.Min(2,layout.Zones.Count)];
                var anchor=zone.anchors[id%zone.anchors.Length];
                site=new Vector2(anchor.x,anchor.z);
                axis=layout.Current(site).normalized;
                site+=axis*(5+id*4);
                return true;
            }
            if(id%4==2 && layout.Rifts.Count>0)
            {
                var rift=layout.Rifts[routeRandom.Next(layout.Rifts.Count)];
                if(rift.points.Length<2)return false;
                int j=routeRandom.Next(rift.points.Length-1);
                site=Vector2.Lerp(rift.points[j],rift.points[j+1],Next(routeRandom));
                axis=(rift.points[j+1]-rift.points[j]).normalized;
                return true;
            }
            var sites=id%4==0?layout.KelpForests:id%4==1?layout.CoralReefs:layout.Arches;
            if(sites.Count==0)return false;
            var feature=sites[routeRandom.Next(sites.Count)];
            site=new Vector2(feature.position.x,feature.position.z);
            axis=layout.Current(site).normalized;
            var flank=new Vector2(-axis.y,axis.x);
            site+=flank*(Mathf.Max(5,feature.radius*.73f)*(Next(routeRandom)>.5f?1:-1));
            return true;
        }

        int SelectVisibleRoutes(Camera camera,float time,bool still,int limit)
        {
            limit=Mathf.Clamp(limit,1,visibleRoutes.Length);
            GeometryUtility.CalculateFrustumPlanes(camera,frustum);
            int count=0;
            Vector3 eye=camera.transform.position;
            foreach(var school in coastalRoutes)
            {
                float travel=time*school.speed+school.phase;
                var position=school.OnPath(still?Mathf.PI*.5f:travel+.14f*Mathf.Sin(travel*1.6f+school.phase));
                float distance=(position-eye).sqrMagnitude;
                if(distance>school.visibleRange*school.visibleRange || count==limit && distance>=distances[count-1] ||
                    !GeometryUtility.TestPlanesAABB(frustum,new Bounds(position,Vector3.one*24)))continue;
                int at=Mathf.Min(count,limit-1);
                while(at>0 && distance<distances[at-1])
                {
                    visibleRoutes[at]=visibleRoutes[at-1];distances[at]=distances[at-1];at--;
                }
                visibleRoutes[at]=school;distances[at]=distance;
                count=Mathf.Min(limit,count+1);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            VisibleSchoolCount=count;
#endif
            return count;
        }
    }
}
