using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    public sealed partial class DefenseAtmosphereView
    {
        const int CloudCapacity=110;
        const int SchoolCount=21;
        // Suckers travel in schools; large ambush predators hunt in loose pairs.
        static readonly int[] SchoolSizes={4,6,3,1,1};
        static bool Principal(int kind,int swimmer)
        {
            int slot=swimmer*SpeciesCount+kind;
            // Select by rank within a school. Selecting by slot modulo seven
            // would reserve all the adults for only six of the 21 schools.
            return (slot/SchoolCount+3*(slot%SchoolCount))%7<2;
        }
        static bool ReflectiveEyes(int kind,int swimmer)
        {
            int slot=swimmer*SpeciesCount+kind, school=slot%SchoolCount, tier=school%3;
            int rank=slot/SchoolCount+school;
            return tier==0?Principal(kind,swimmer) || rank%5==0:tier==1?rank%5==1:rank%9==3;
        }
        static readonly int CloudBatchId=Shader.PropertyToID("_CloudBatch");
        static readonly int CloudPointsId=Shader.PropertyToID("_CloudPoints");
        static readonly int CloudHeadingsId=Shader.PropertyToID("_CloudHeadings");
        static readonly int CloudMotionId=Shader.PropertyToID("_CloudMotion");
        static readonly int TripoPaint=Shader.PropertyToID("_PaintMap");
        static readonly int TripoEye=Shader.PropertyToID("_LuminousTint");
        static readonly int BankPaint=Shader.PropertyToID("_SchoolAlbedo");
        static readonly int BankEye=Shader.PropertyToID("_SchoolIris");
        sealed class CloudBatch
        {
            public int count;
            public Mesh mesh;
            public MeshRenderer renderer;
            public Vector4[] points, headings, motion;
            public MaterialPropertyBlock properties;
            public CloudSwimmer[] swimmers;
        }

        readonly CloudBatch[] cloud=new CloudBatch[SpeciesCount];
        Material cloudBody, eyeGlow, glowHaze;
        int cloudSeed;
        bool cloudSeedReady;
        public int CloudCount {get;private set;}

        void BindCloud(DefenseAtmosphereSettings profile)
        {
            if(!material)return;
            // The water, rock and hull have already drawn. Each emerging body can
            // therefore transmit its actual background instead of stippling a few pixels.
            cloudBody=new Material(material){name="Swarm · water-veiled bodies",renderQueue=(int)RenderQueue.Transparent-32};
            cloudBody.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            cloudBody.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            eyeGlow=new Material(cloudBody){name="Swarm · distant eyes",renderQueue=(int)RenderQueue.Transparent-24};
            eyeGlow.SetFloat(EyePass,1);
            glowHaze=new Material(material){name="Swarm · luminous eye haze",renderQueue=(int)RenderQueue.Transparent-20};
            glowHaze.SetFloat(EyePass,2);
            glowHaze.SetInt("_SrcBlend",(int)BlendMode.One);
            glowHaze.SetInt("_DstBlend",(int)BlendMode.One);
            glowHaze.SetInt("_ZWrite",0);
            int total=Mathf.Clamp(profile.cloudCount,0,CloudCapacity*SpeciesCount);
            var coats=new[]{cloudBody,eyeGlow,glowHaze};
            for(int species=0;species<SpeciesCount;species++)
            {
                int count=(total+SpeciesCount-1-species)/SpeciesCount;
                var model=meshes[species];
                if(!model || model.subMeshCount<2 || count<=0)continue;
                var follower=profile.cloudFollowerMeshes!=null && species<profile.cloudFollowerMeshes.Length?
                    profile.cloudFollowerMeshes[species]:null;
                int followers=follower?Mathf.Clamp(Mathf.RoundToInt(profile.cloudFollowers*SchoolSizes[species]/6f),0,8):0;
                var adult=profile.cloudPrincipalMeshes!=null && species<profile.cloudPrincipalMeshes.Length?
                    profile.cloudPrincipalMeshes[species]:null;
                var combined=BuildCloudMesh(model,count,follower,followers,adult,species,out var sockets);
                var node=new GameObject("Distant raid bank · "+ModelNames[species],typeof(MeshFilter),typeof(MeshRenderer));
                node.layer=gameObject.layer;
                node.transform.SetParent(transform,false);
                node.GetComponent<MeshFilter>().sharedMesh=combined;
                var renderer=node.GetComponent<MeshRenderer>();
                renderer.sharedMaterials=coats;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                renderer.lightProbeUsage=LightProbeUsage.Off;
                renderer.enabled=false;
                cloud[species]=new CloudBatch{
                    count=count,mesh=combined,renderer=renderer,points=new Vector4[CloudCapacity],
                    headings=new Vector4[CloudCapacity],motion=new Vector4[CloudCapacity],
                    swimmers=new CloudSwimmer[count],properties=new MaterialPropertyBlock()};
                cloud[species].properties.SetFloat(CloudBatchId,1);
                cloud[species].properties.SetVector(Billow,new Vector4(SwimBeat[species],FinFlex[species],0,0));
                cloud[species].properties.SetVector("_LeftEyeSocket",sockets[0]);
                cloud[species].properties.SetVector("_RightEyeSocket",sockets[1]);
                var skin=approachRigs[species] && approachRigs[species].skin?approachRigs[species].skin.sharedMaterial:null;
                if(skin && skin.HasProperty(TripoPaint) && skin.GetTexture(TripoPaint) is Texture paint)
                    cloud[species].properties.SetTexture(BankPaint,paint);
                if(skin && skin.HasProperty(TripoEye))cloud[species].properties.SetColor(BankEye,skin.GetColor(TripoEye));
                CloudCount+=count*(1+followers);
            }
        }

        static Mesh BuildCloudMesh(Mesh source,int count,Mesh follower,int followers,Mesh adult,int kind,out Vector4[] sockets)
        {
            var body=source.GetIndices(0);
            var eyes=source.GetIndices(1);
            var positions=source.vertices;
            var normals=source.normals;
            var paint=source.colors;
            var surfaceUV=source.uv;
            var schoolPoints=followers>0?follower.vertices:null;
            var schoolNormals=followers>0?follower.normals:null;
            var schoolPaint=followers>0?follower.colors:null;
            var schoolUV=followers>0?follower.uv:null;
            var schoolIndices=followers>0?follower.GetIndices(0):null;
            var adultPoints=adult?adult.vertices:null;
            var adultNormal=adult?adult.normals:null;
            var adultPaint=adult?adult.colors:null;
            var adultUV=adult?adult.uv:null;
            var adultFaces=adult?adult.GetIndices(0):null;
            var origin=new Vector3[2];
            var outerSocket=new float[2];
            var iris=new Color[2];
            var samples=new int[2];
            sockets=new Vector4[2];
            foreach(int index in eyes)
            {
                int side=positions[index].x<0?0:1;
                origin[side]+=positions[index];
                outerSocket[side]=Mathf.Max(outerSocket[side],Mathf.Abs(positions[index].x));
                iris[side]+=paint[index];
                samples[side]++;
            }
            for(int side=0;side<2;side++)
                if(samples[side]>0)sockets[side]=origin[side]/samples[side];
            var points=new List<Vector3>(count*(positions.Length+8+(schoolPoints?.Length??0)*followers));
            var facing=new List<Vector3>(points.Capacity);
            var tint=new List<Color>(points.Capacity);
            var texcoords=new List<Vector2>(points.Capacity);
            var instance=new List<Vector4>(points.Capacity);
            var formation=new List<Vector4>(points.Capacity);
            var hides=new List<int>(count*(body.Length+(schoolIndices?.Length??0)*followers));
            var pupils=new List<int>(count*eyes.Length);
            var halos=new List<int>(count*12);
            void Body(int swimmer,Vector3[] verts,Vector3[] normals,Color[] paint,Vector2[] uv,int[] triangles,Vector4 offset,int skin)
            {
                int first=points.Count;
                points.AddRange(verts);
                facing.AddRange(normals);
                if(paint.Length==verts.Length)tint.AddRange(paint);
                else for(int i=0;i<verts.Length;i++)tint.Add(new Color(.14f,.21f,.23f));
                if(uv.Length==verts.Length)texcoords.AddRange(uv);
                else for(int i=0;i<verts.Length;i++)texcoords.Add(Vector2.zero);
                var slot=new Vector4(swimmer,0,0,skin);
                for(int i=0;i<verts.Length;i++)
                {
                    instance.Add(slot);
                    formation.Add(offset);
                }
                foreach(int index in triangles)hides.Add(first+index);
            }
            for(int swimmer=0;swimmer<count;swimmer++)
            {
                bool principal=Principal(kind,swimmer);
                bool adultSkin=adult && principal;
                bool glint=ReflectiveEyes(kind,swimmer);
                if(adultSkin)Body(swimmer,adultPoints,adultNormal,adultPaint,adultUV,adultFaces,Vector4.zero,glint?-2:-1);
                else Body(swimmer,positions,normals,paint,surfaceUV,body,Vector4.zero,glint?-2:0);
                if(glint)foreach(int id in eyes)
                {
                    pupils.Add(points.Count);
                    var pupil=positions[id];
                    pupil.x+=Mathf.Sign(pupil.x)*.027f;
                    points.Add(pupil);facing.Add(normals[id]);tint.Add(paint[id]);texcoords.Add(Vector2.zero);
                    instance.Add(new Vector4(swimmer,0,0,0));formation.Add(Vector4.zero);
                }
                for(int side=0;side<2;side++)
                {
                    if(!glint || samples[side]==0)continue;
                    int first=points.Count;
                    var lens=origin[side]/samples[side];
                    lens.x=(side==0?-1:1)*(outerSocket[side]+.018f);
                    for(int i=0;i<4;i++)
                    {
                        points.Add(lens);
                        facing.Add(side==0?Vector3.left:Vector3.right);
                        tint.Add(iris[side]/samples[side]);
                        texcoords.Add(Vector2.zero);
                        instance.Add(new Vector4(swimmer,i%2==0?-1:1,i<2?-1:1,1));
                        formation.Add(Vector4.zero);
                    }
                    halos.Add(first);halos.Add(first+1);halos.Add(first+2);
                    halos.Add(first+1);halos.Add(first+3);halos.Add(first+2);
                }
                for(int member=0;member<followers;member++)
                {
                    uint key=SlotKey(kind+31,swimmer*11+member+1);
                    float size=Unit(key+23);
                    float stagger=(Unit(key+43)-.5f)*5.7f;
                    var offsetInBank=new Vector4((Unit(key+11)-.5f)*4.5f,(Unit(key+17)-.5f)*3.3f,
                        stagger,.36f+.73f*size*size);
                    Body(swimmer,schoolPoints,schoolNormals,schoolPaint,schoolUV,schoolIndices,offsetInBank,0);
                }
            }
            var result=new Mesh{name=source.name+" · shoal bank",indexFormat=IndexFormat.UInt32,subMeshCount=3};
            result.SetVertices(points);
            result.SetNormals(facing);
            result.SetColors(tint);
            result.SetUVs(0,texcoords);
            result.SetUVs(1,instance);
            result.SetUVs(2,formation);
            result.SetTriangles(hides,0,false);
            result.SetTriangles(pupils,1,false);
            result.SetTriangles(halos,2,false);
            // Individual points are placed in world space in the vertex stage.
            result.bounds=new Bounds(Vector3.zero,Vector3.one*960);
            result.UploadMeshData(true);
            return result;
        }

        void PresentCloud(DefenseAtmosphereSettings profile,float age,float approach,float retreat)
        {
            if(CloudCount==0)return;
            float arrival=phase==1?Mathf.SmoothStep(0,1,Mathf.InverseLerp(.015f,.28f,warningReveal)):1;
            float fade=arrival*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.6f,8f,retreat)));
            if(fade<.015f){HideCloud();return;}
            float range=profile.BankViewDistance;
            bool reseed=!cloudSeedReady || cloudSeed!=raidSeed;
            var path=new CloudPath(anchor,approachEnd,approachSeconds,retreat,profile);
            // Vertices carry absolute ocean positions on the GPU, outside their source mesh.
            var waterBounds=new Bounds(anchor,Vector3.one*(profile.BankRadius*3.8f+160+path.retreat*11));
            for(int kind=0;kind<cloud.Length;kind++)
            {
                var batch=cloud[kind];
                if(batch==null)continue;
                for(int i=0;i<batch.count;i++)
                {
                    int slot=i*SpeciesCount+kind+SlotCapacity;
                    if(reseed)batch.swimmers[i]=new CloudSwimmer(raidSeed,slot);
                    var pose=batch.swimmers[i].Sample(in path,approach,profile.cloudOrbitSpeed);
                    var position=pose.Position;
                    var heading=pose.Forward;
                    batch.points[i]=new Vector4(position.x,position.y,position.z,pose.Scale);
                    batch.headings[i]=new Vector4(heading.x,heading.y,heading.z,pose.Bank*Mathf.Deg2Rad);
                    var swimming=SampleStroke(raidSeed,slot,pose,age,approach);
                    float emerge=phase==1?batch.swimmers[i].Emergence(warningReveal):1;
                    // Pack a fractional emergence value alongside the integral species index.
                    swimming.z+=SpeciesCount*batch.swimmers[i].Layer+emerge*.80f;
                    batch.motion[i]=swimming;
                }
                var block=batch.properties;
                block.SetFloat(Fade,fade*profile.cloudVisibility);
                block.SetFloat(Range,range);
                block.SetFloat(Glow,profile.eyeGlow);
                block.SetVectorArray(CloudPointsId,batch.points);
                block.SetVectorArray(CloudHeadingsId,batch.headings);
                block.SetVectorArray(CloudMotionId,batch.motion);
                batch.renderer.bounds=waterBounds;
                batch.renderer.SetPropertyBlock(block);
                batch.renderer.enabled=true;
            }
            cloudSeed=raidSeed;
            cloudSeedReady=true;
        }

        readonly struct CloudPath
        {
            internal const float Step=.10f;
            internal readonly Vector3 center, axis, cross;
            internal readonly float closing, radius, level, height, speed, sizeVariation, bodyScale, compression;
            internal readonly float retreat, nextRetreat;

            internal CloudPath(Vector3 center,Vector3 end,float closing,float withdrawal,DefenseAtmosphereSettings profile)
            {
                this.center=center;
                this.closing=closing;
                axis=Vector3.ProjectOnPlane(end-center,Vector3.up).normalized;
                if(axis.sqrMagnitude<.5f)axis=Vector3.forward;
                cross=Vector3.Cross(Vector3.up,axis);
                radius=profile.BankRadius;
                level=end.y-center.y;
                height=profile.cloudHeight;
                speed=profile.swimSpeed;
                sizeVariation=profile.sizeVariation;
                bodyScale=profile.bodyScale*profile.cloudBodyScale;
                compression=profile.cloudFrontContrast;
                retreat=WithdrawalSpread(withdrawal);
                nextRetreat=withdrawal>0?WithdrawalSpread(withdrawal+Step):0;
            }
        }

        // A bank's deterministic offsets are constant across both velocity samples and every rendered frame.
        readonly struct CloudSwimmer
        {
            readonly int kind;
            readonly float azimuth, tide, fold, height, depth, size, lag, revealAt, bend, along, climb;
            readonly bool principal;
            internal readonly int Layer;

            internal CloudSwimmer(int seed,int slot)
            {
                kind=slot%SpeciesCount;
                uint k=SlotKey(seed,slot);
                int school=(slot-SlotCapacity)%SchoolCount;
                uint leader=SlotKey(seed,school+371);
                Layer=school%3;
                principal=Principal(kind,(slot-SlotCapacity)/SpeciesCount);
                bend=Unit(leader+23)*Tau;
                climb=school%4<2 ? .83f+.30f*Unit(leader+37) : -.19f;
                along=(Unit(k+5)+Unit(k+13)-1)*.74f;
                azimuth=Mathf.Repeat(school*.618033989f+.065f*(Unit(leader+5)-.5f),1)*Tau+along;
                tide=Unit(SlotKey(seed,73))*Tau;
                fold=Unit(SlotKey(seed,91))*Tau;
                height=(Unit(k+17)+Unit(k+31)-1)*.76f;
                depth=(Unit(k+11)+Unit(k+29)-1)*.115f;
                size=Unit(k+43);
                lag=Unit(k+47)*Tau;
                revealAt=.015f+.16f*(.5f+.5f*Mathf.Cos(azimuth-tide))+.065f*size;
            }

            internal float Emergence(float warning)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(revealAt,revealAt+.39f,warning));

            internal OrbitPose Sample(in CloudPath path,float age,float orbitSpeed)
            {
                float clock=age;
                float turn=path.speed*orbitSpeed*(Layer==0?.59f:Layer==1?.47f:.395f);
                var position=Position(in path,clock,path.retreat,turn);
                var next=Position(in path,clock+CloudPath.Step,path.nextRetreat,turn);
                var velocity=(next-position)/CloudPath.Step;
                var outward=Vector3.ProjectOnPlane(position,Vector3.up).normalized;
                float bank=Mathf.Clamp(Vector3.Cross(outward,velocity).y*.76f+10f*Mathf.Sin(clock*.52f+azimuth*3f+tide),-23,23);
                float tierSize=Layer==0?1.18f:Layer==1?.90f:.68f;
                float anatomy=kind==3?1.47f:kind==4?1.25f:kind==0?1.12f:.90f;
                float scale=path.bodyScale*tierSize*anatomy*(principal?1.40f:.90f)*
                    Mathf.Lerp(1-path.sizeVariation,1+path.sizeVariation,size);
                return new OrbitPose(path.center+position,velocity,scale,bank,kind);
            }

            Vector3 Position(in CloudPath path,float age,float spread,float turn)
            {
                float time=age+path.closing+WarningDrift;
                float drift=turn*time;
                // Material moves through two compressed fronts. Their crests drift
                // more slowly, so fish stream into the lip, fold over and peel away.
                float u=azimuth+drift;
                float lip=2*u-drift*.78f+tide+Layer*.58f;
                float curl=3*u-drift*.51f+fold+Layer*.37f;
                float turnBeat=time*.34f+bend-along*2;
                // Groups overtake, shear outward and turn across the observer.
                // Followers bank into the same turn a little later than their leaders.
                float bearing=u+path.compression*(.37f*Mathf.Sin(lip)+.107f*Mathf.Sin(curl))+
                    .135f*Mathf.Sin(turnBeat);
                float crest=.5f-.5f*Mathf.Cos(lip);
                float fork=Mathf.SmoothStep(0,1,.5f+.55f*Mathf.Cos(2*bearing+tide-drift*.86f));
                // These branches meet at the shoulder of the school, then diverge
                // in depth and height. The water between them remains transparent.
                float shelf=Layer==0?.94f:Layer==1?1.12f:1.40f;
                float radial=path.radius*(shelf+depth+.065f*Mathf.Sin(curl)+.057f*Mathf.Cos(lip)+
                    (.075f+.080f*fork)*height)+spread*5.4f;
                radial+=9.4f*Mathf.Cos(turnBeat)+4f*Mathf.Cos(curl+.42f*turnBeat);
                radial+=Mathf.SmoothStep(15,0,Mathf.InverseLerp(-path.closing-WarningDrift,3,age));
                float silhouette=.49f+.32f*Mathf.Sin(bearing+tide)+.33f*Mathf.Sin(curl+.45f);
                float branch=Layer==0?-.91f*fork:Layer==1?.26f*fork+.32f*Mathf.Sin(curl-1f):
                    1.21f*fork+.26f*Mathf.Cos(bearing+fold);
                // Some packs climb over the next with an arched leading edge. The
                // neighbouring lanes stay low and leave a wedge of open water below.
                float crown=1f-Mathf.Min(1f,Mathf.Abs(1.28f*along+.23f*Mathf.Sin(turnBeat*.60f)));
                float upwelling=climb*(.51f+.84f*crown*crown)*(.83f+.17f*Mathf.Sin(turnBeat*.41f+bend));
                float thickness=.57f+.98f*crest+.32f*Mathf.Max(0,upwelling);
                float rise=path.level+path.height*(silhouette+branch+upwelling+height*thickness)+5.8f*Mathf.Sin(turnBeat+.84f)+.88f*Mathf.Sin(time*.48f+lag);
                return (path.axis*Mathf.Cos(bearing)+path.cross*Mathf.Sin(bearing))*radial+
                    Vector3.up*(rise+Mathf.Min(12,spread*.86f));
            }
        }

        void HideCloud()
        {
            foreach(var batch in cloud)if(batch!=null && batch.renderer)batch.renderer.enabled=false;
        }

        void DisposeCloud()
        {
            foreach(var batch in cloud)if(batch?.mesh)Destroy(batch.mesh);
            if(cloudBody)Destroy(cloudBody);
            if(eyeGlow)Destroy(eyeGlow);
            if(glowHaze)Destroy(glowHaze);
        }

        void OnDestroy()
        {
            DisposeCloud();
        }
    }
}
