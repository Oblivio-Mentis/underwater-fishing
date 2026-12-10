using Raid.Vfx;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    // Each visible shoal is a single instanced draw, without scene objects or network state.
    [DefaultExecutionOrder(290)]
    internal sealed partial class NereidDecorativeShoals : MonoBehaviour
    {
        internal static readonly Vector3 DeepShoal = new(44,-7.9f,-44.7f);
        const int MaxSchoolSize=56;
        readonly Matrix4x4[] instances=new Matrix4x4[MaxSchoolSize];
        Material silver, slate, deep;
        School[] schools;

        readonly struct Member
        {
            public readonly Vector3 offset;
            public readonly float length, phase;

            public Member(System.Random random, float size)
            {
                float angle=Next(random)*Mathf.PI*2;
                float ring=Mathf.Sqrt(Next(random));
                offset=new Vector3(Mathf.Cos(angle)*ring*1.55f,(Next(random)-.5f)*1.27f,Mathf.Sin(angle)*ring*2.45f);
                length=size*Mathf.Lerp(.70f,1.24f,Next(random));
                phase=Next(random)*Mathf.PI*2;
            }
        }

        sealed class School
        {
            public readonly int tier;
            public readonly Mesh mesh;
            public readonly Material material;
            public readonly Vector3 center, radii;
            public readonly float speed, phase, visibleRange;
            public readonly Member[] members;
            public Vector3[] route;
            public float length, width=1, height=1, spacing=1;
            public float nextStroke;
            public int nextSwimmer;

            public School(int tier, Mesh mesh, Material material, Vector3 center, Vector3 radii,
                float speed, float phase, float visibleRange, int count, float size)
            {
                this.tier=tier;
                this.mesh=mesh;
                this.material=material;
                this.center=center;
                this.radii=radii;
                this.speed=speed;
                this.phase=phase;
                this.visibleRange=visibleRange;
                members=new Member[count];
                var random=new System.Random((int)(center.x*31-center.z*17));
                for(int i=0;i<count;i++)members[i]=new Member(random,size);
            }

            public Vector3 OnPath(float angle)
            {
                if(route==null)return center+new Vector3(Mathf.Cos(angle)*radii.x,
                    Mathf.Sin(angle*2+.7f)*radii.y,Mathf.Sin(angle)*radii.z);
                float index=Mathf.Repeat(angle/(Mathf.PI*2),1)*route.Length;
                int a=Mathf.Min((int)index,route.Length-1);
                return Vector3.LerpUnclamped(route[a],route[(a+1)%route.Length],index-a);
            }
        }

        static float Next(System.Random random) => (float)random.NextDouble();

        void Awake()
        {
            var source=Resources.Load<Material>("NereidShoal");
            if(source==null || !SystemInfo.supportsInstancing){enabled=false;return;}
            var silverMesh=LoadMesh("DecorativeFish/Silver shoal fish");
            var slateMesh=LoadMesh("DecorativeFish/Rift shoal fish");
            var lanternMesh=LoadMesh("ExpeditionAssets/NvjobShoalFish")??slateMesh;
            silver=new Material(source){name="Silver shoal scales"};
            silver.SetColor("_Back",new Color(.125f,.255f,.269f));
            silver.SetColor("_Belly",new Color(.49f,.63f,.57f));
            silver.SetColor("_Fin",new Color(.19f,.36f,.36f));
            slate=new Material(source){name="Rift shoal scales"};
            slate.SetColor("_Back",new Color(.157f,.218f,.286f));
            slate.SetColor("_Belly",new Color(.343f,.46f,.5f));
            slate.SetColor("_Fin",new Color(.174f,.28f,.32f));
            deep=new Material(slate);
            UsePaintedShoal("SilverShoal",silver,ref silverMesh);
            UsePaintedShoal("RiftShoal",slate,ref slateMesh);
            UsePaintedShoal("DeepShoal",deep,ref lanternMesh);
            coastalSilverMesh=silverMesh;
            coastalSlateMesh=slateMesh;
            var tuning=Resources.Load<NereidWaterTuning>("NereidWaterTuning");
            // The silver school passes beyond the arch. The other routes follow their local reefs.
            var routes=new System.Collections.Generic.List<School>
            {
                new School(1,slateMesh,slate,new Vector3(47,-2.7f,-55),new Vector3(4.1f,.52f,2.7f),-.31f,3.8f,39,19,.28f),
                new School(1,silverMesh,silver,new Vector3(48,-10,-64),new Vector3(4.2f,.94f,3.4f),.33f,2.3f,35,21,.29f),
                new School(2,slateMesh,slate,DeepShoal,new Vector3(2f,.65f,3.35f),.38f,2.9f,22,22,.35f),
                new School(2,silverMesh,silver,new Vector3(45.3f,-8.8f,-50.1f),new Vector3(1.5f,.52f,2.2f),-.35f,2.1f,21,13,.26f),
                new School(2,lanternMesh,deep,new Vector3(51,-24.2f,-79),new Vector3(2.9f,1.03f,4.9f),.33f,1.3f,24,19,.32f),
                new School(1,slateMesh,slate,new Vector3(-23,-9.35f,-28),new Vector3(3.7f,.91f,4.5f),.26f,3.8f,36,23,.29f),
                new School(1,silverMesh,silver,new Vector3(-9,-7.8f,29),new Vector3(3.65f,.82f,3.0f),-.32f,2.7f,29,26,.30f),
                new School(1,silverMesh,silver,new Vector3(25,-7.95f,11),new Vector3(4.2f,.84f,3.2f),.27f,4.4f,30,20,.28f),
                new School(2,slateMesh,slate,new Vector3(-25,-18.3f,-34),new Vector3(3.2f,.74f,3.4f),.32f,2.1f,23,20,.33f),
                new School(2,silverMesh,silver,new Vector3(16,-17.7f,30),new Vector3(2.8f,.92f,3.4f),-.24f,4.7f,23,22,.32f),
            };
            if(tuning)routes.Add(new School(1,silverMesh,silver,tuning.outerSilverSchool,
                new Vector3(9,.9f,6.5f),.18f,1.2f,140,30,.31f));
            if(tuning && tuning.passingSchools!=null)
            {
                foreach(var route in tuning.passingSchools)
                {
                    if(Mathf.Abs(route.angularSpeed)<.001f || route.pathRadii.sqrMagnitude<.01f) continue;
                    routes.Add(new School(1,slateMesh,slate,route.centre,route.pathRadii,
                        route.angularSpeed,Mathf.Repeat(route.centre.x,6.28f),64,
                        Mathf.Clamp(route.fish,2,MaxSchoolSize),Mathf.Max(.01f,route.length)));
                }
            }
            schools=routes.ToArray();
        }

        static void UsePaintedShoal(string species,Material material,ref Mesh mesh)
        {
            var prefab=TripoSwimRig.Prefab(species);
            if (!prefab || !prefab.TryGetComponent<TripoSwimRig>(out var rig)) return;
            mesh=rig.shoalMesh;
            material.SetTexture("_PaintMap",rig.skin.sharedMaterial.GetTexture("_PaintMap"));
            material.EnableKeyword("_TRIPO_SHOAL");
        }

        static Mesh LoadMesh(string name)
        {
            var prefab=Resources.Load<GameObject>(name);
            return prefab!=null?prefab.GetComponentInChildren<MeshFilter>()?.sharedMesh:null;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void OnEnable()=>ArtPassTrial.PrepareShoalStill+=ShoalStill;
        void OnDisable()=>ArtPassTrial.PrepareShoalStill-=ShoalStill;
        void ShoalStill(Camera camera)=>Draw(camera,Time.time,true);
#endif

        void LateUpdate()
        {
            var world=RaidWorld.Instance;
            var look=UnderwaterLook.Instance;
            if(world==null || world.NetworkObject==null || !world.IsClientInitialized || look==null ||
                look.DiverCamera==null)return;
            if(!look.EyeSubmerged && !(world.CurrentDepth==1 && ProceduralReef.Active && ProceduralReef.Active.Layout!=null))return;
            Draw(look.DiverCamera,Time.time,false);
        }

        void Draw(Camera camera,float time,bool still)
        {
            var world=RaidWorld.Instance;
            Vector3 eye=camera.transform.position;
            var threats=world.threats;
            bool hasHunter=threats && threats.AnglerPresent && !still;
            var coast=world.CurrentDepth==1 ? ProceduralReef.Active : null;
            bool procedural=coast && coast.Layout!=null && coast.Bed && coast.Bed.enabled;
            var candidates=schools;
            int total=schools.Length;
            if(procedural)
            {
                PrepareCoastalShoals(coast);
                total=SelectVisibleRoutes(camera,time,still,coast.Tuning.visibleShoals);
                candidates=visibleRoutes;
            }
            for(int s=0;s<total;s++)
            {
                var school=candidates[s];
                if(school.tier!=world.CurrentDepth || school.mesh==null || school.mesh.subMeshCount!=1 ||
                    !procedural && (eye-school.center).sqrMagnitude>school.visibleRange*school.visibleRange)continue;

                float travel=time*school.speed+school.phase;
                float angle=still?Mathf.PI*.5f:travel+.14f*Mathf.Sin(travel*1.6f+school.phase);
                Vector3 center=school.OnPath(angle);
                float lookahead=procedural ? Mathf.Sign(school.speed)*.09f : school.speed*.045f;
                Vector3 heading=(school.OnPath(angle+lookahead)-school.OnPath(angle-lookahead)).normalized;
                if(heading.sqrMagnitude<.01f)continue;
                var formation=Quaternion.LookRotation(heading);
                // The near edge turns before the trailing fish. This follows the animal's
                // replicated position and also happens on an uncommitted patrol.
                Vector3 anchor = hasHunter ? threats.ReefHunterDisplayPosition : center;
                Vector3 path = hasHunter ? threats.ReefHunterHeading : Vector3.forward;
                // Pressure reaches the near edge first and persists in the tail wake. Each fish sees
                // a different part of the trajectory and turns away from it using its own body axis.
                bool react=hasHunter;
                if(procedural && !still)
                {
                    float best=hasHunter?(center-anchor).sqrMagnitude:float.MaxValue;
                    float viewerDistance=(center-eye).sqrMagnitude;
                    if(viewerDistance<best){best=viewerDistance;anchor=eye;path=camera.transform.forward;react=true;}
                    var crew=DiverMotor.VisibleCrew;
                    for(int i=0;i<crew.Count;i++)
                    {
                        var diver=crew[i];
                        if(!diver || diver.IsInside || diver.IsDead)continue;
                        float distance=(diver.transform.position-center).sqrMagnitude;
                        if(distance>=best)continue;
                        best=distance;anchor=diver.transform.position;path=diver.transform.forward;react=true;
                    }
                    if(threats)
                        for(int i=0;i<threats.SonarActorCount;i++)
                        {
                            var other=threats.DefenseActorAt(i);
                            float distance=(other.position-center).sqrMagnitude;
                            if(distance>=best)continue;
                            best=distance;anchor=other.position;path=other.forward;react=true;
                        }
                }
                Vector3 wake = anchor + path*Mathf.Clamp(Vector3.Dot(center-anchor,path),-3f,3.6f);
                float pressure = react ? Mathf.Clamp01(1-(center-wake).magnitude/8.5f) : 0;
                int count=0;
                for(int index=0;index<school.members.Length;index++)
                {
                    var fish=school.members[index];
                    float beat=time*2.4f+fish.phase;
                    float pulse=Mathf.Sin(angle*2.7f-fish.offset.z*.67f);
                    var offset=fish.offset+new Vector3(.22f*pulse+.12f*Mathf.Sin(beat),.13f*Mathf.Cos(beat*.71f),.19f*Mathf.Cos(beat));
                    Vector3 basePoint=center;
                    if(procedural)
                    {
                        // Each row follows the bend taken by the lead fish a moment earlier.
                        float lag=offset.z*school.spacing*2*Mathf.PI/school.length;
                        basePoint=school.OnPath(angle+Mathf.Sign(school.speed)*lag);
                        offset=new Vector3(offset.x*school.width,offset.y*school.height,0);
                    }
                    Vector3 position = basePoint+formation*offset;
                    Vector3 nearest = anchor + path*Mathf.Clamp(Vector3.Dot(position-anchor,path),-3f,3.6f);
                    Vector3 fromWake = position - nearest;
                    float flee = pressure * (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1,7,fromWake.magnitude)));
                    Vector3 veer = fromWake.normalized;
                    position += veer * flee * ((procedural?1.55f:2.5f)+.35f*Mathf.Sin(fish.phase));
                    // Leave the entire playable water column to the server's catchable schools.
                    if (MarineSpawn.WithinExpedition(position,-fish.length)) continue;
                    // Keep the small background silhouettes out of the diver's workspace.
                    float eyeDistance=(position-eye).sqrMagnitude;
                    float silhouette=procedural ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(6f*6f,12f*12f,eyeDistance)) : 1;
                    if(silhouette<.01f || eyeDistance<2.05f*2.05f)continue;
                    var bank=Quaternion.Euler(Mathf.Cos(beat)*4,pulse*11+Mathf.Sin(beat)*5,Mathf.Sign(school.speed)*12-pulse*12+Mathf.Cos(beat*.76f)*5);
                    var orientation = flee > .01f ? Quaternion.Slerp(formation,Quaternion.LookRotation(veer.sqrMagnitude>.001f?veer:heading),flee*.86f) : formation;
                    var facing=orientation*bank;
                    instances[count++]=Matrix4x4.TRS(position,facing,Vector3.one*(fish.length*silhouette));
                    if (!still && time>=school.nextStroke && index==school.nextSwimmer)
                    {
                        school.nextSwimmer=(index+1)%school.members.Length;
                        school.nextStroke=time+(flee>.1f?.26f:.57f);
                        if ((position-eye).sqrMagnitude<14f*14f)
                        {
                            Vector3 flow=facing*new Vector3(.33f*Mathf.Sin(beat),.12f,-1);
                            FishingWake.SwimPulse(position-facing*Vector3.forward*(fish.length*.50f),
                                flow,facing*Vector3.right,heading*((procedural?school.length/(2*Mathf.PI):school.radii.x)*Mathf.Abs(school.speed)),
                                fish.length*(.48f+flee*.28f),.32f+flee*.51f);
                        }
                    }
                }
                if(count==0)continue;
                var parameters=new RenderParams(school.material)
                {
                    camera=camera,
                    worldBounds=new Bounds(center,procedural?Vector3.one*24:new Vector3(11,8,11)),
                    shadowCastingMode=ShadowCastingMode.Off,
                    receiveShadows=false,
                    lightProbeUsage=LightProbeUsage.Off
                };
                Graphics.RenderMeshInstanced(parameters,school.mesh,0,instances,count);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if(still)Debug.Log($"[RAID016 school] {school.tier} {school.mesh.name} x{count} at {center}");
#endif
            }
        }

        void OnDestroy()
        {
            if(silver!=null)Destroy(silver);
            if(slate!=null)Destroy(slate);
            if(deep!=null)Destroy(deep);
        }
    }
}
