using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    public sealed partial class DefenseAtmosphereView
    {
        const int CloudCapacity=110;
        static readonly int CloudBatchId=Shader.PropertyToID("_CloudBatch");
        static readonly int CloudPointsId=Shader.PropertyToID("_CloudPoints");
        static readonly int CloudHeadingsId=Shader.PropertyToID("_CloudHeadings");
        static readonly int CloudMotionId=Shader.PropertyToID("_CloudMotion");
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
        Material eyeGlow, glowHaze;
        int cloudSeed;
        bool cloudSeedReady;
        public int CloudCount {get;private set;}

        void BindCloud(DefenseAtmosphereSettings profile)
        {
            if(!material)return;
            eyeGlow=new Material(material){name="Swarm · distant eyes"};
            eyeGlow.SetFloat(EyePass,1);
            glowHaze=new Material(material){name="Swarm · luminous eye haze",renderQueue=(int)RenderQueue.Transparent-20};
            glowHaze.SetFloat(EyePass,2);
            glowHaze.SetInt("_SrcBlend",(int)BlendMode.One);
            glowHaze.SetInt("_DstBlend",(int)BlendMode.One);
            glowHaze.SetInt("_ZWrite",0);
            int total=Mathf.Clamp(profile.cloudCount,0,CloudCapacity*SpeciesCount);
            var coats=new[]{material,eyeGlow,glowHaze};
            for(int species=0;species<SpeciesCount;species++)
            {
                int count=(total+SpeciesCount-1-species)/SpeciesCount;
                var model=meshes[species];
                if(!model || model.subMeshCount<2 || count<=0)continue;
                var combined=BuildCloudMesh(model,count);
                var node=new GameObject("Distant raid bank · "+ModelNames[species],typeof(MeshFilter),typeof(MeshRenderer));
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
                CloudCount+=count;
            }
        }

        static Mesh BuildCloudMesh(Mesh source,int count)
        {
            var body=source.GetIndices(0);
            var eyes=source.GetIndices(1);
            var positions=source.vertices;
            var normals=source.normals;
            var paint=source.colors;
            var origin=new Vector3[2];
            var iris=new Color[2];
            var samples=new int[2];
            foreach(int index in eyes)
            {
                int side=positions[index].x<0?0:1;
                origin[side]+=positions[index];
                iris[side]+=paint[index];
                samples[side]++;
            }
            var points=new List<Vector3>(count*(positions.Length+8));
            var facing=new List<Vector3>(points.Capacity);
            var tint=new List<Color>(points.Capacity);
            var instance=new List<Vector4>(points.Capacity);
            var hides=new List<int>(count*body.Length);
            var pupils=new List<int>(count*eyes.Length);
            var halos=new List<int>(count*12);
            for(int swimmer=0;swimmer<count;swimmer++)
            {
                int offset=points.Count;
                points.AddRange(positions);
                facing.AddRange(normals);
                tint.AddRange(paint);
                for(int i=0;i<positions.Length;i++)instance.Add(new Vector4(swimmer,0,0,0));
                foreach(int id in body)hides.Add(offset+id);
                foreach(int id in eyes)pupils.Add(offset+id);
                for(int side=0;side<2;side++)
                {
                    if(samples[side]==0)continue;
                    int first=points.Count;
                    for(int i=0;i<4;i++)
                    {
                        points.Add(origin[side]/samples[side]);
                        facing.Add(side==0?Vector3.left:Vector3.right);
                        tint.Add(iris[side]/samples[side]);
                        instance.Add(new Vector4(swimmer,i%2==0?-1:1,i<2?-1:1,1));
                    }
                    halos.Add(first);halos.Add(first+1);halos.Add(first+2);
                    halos.Add(first+1);halos.Add(first+3);halos.Add(first+2);
                }
            }
            var result=new Mesh{name=source.name+" · shoal bank",indexFormat=IndexFormat.UInt32,subMeshCount=3};
            result.SetVertices(points);
            result.SetNormals(facing);
            result.SetColors(tint);
            result.SetUVs(1,instance);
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
            float range=profile.cloudDrawingDistance*profile.cloudDistanceScale;
            bool reseed=!cloudSeedReady || cloudSeed!=raidSeed;
            var path=new CloudPath(anchor,approachEnd,approachSeconds,retreat,profile);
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
                    float emerge=phase==1?SwimmerEmergence(raidSeed,slot,(slot/SpeciesCount)%PodCount,warningReveal):1;
                    // Pack a fractional emergence value alongside the integral species index.
                    swimming.z+=emerge*.80f;
                    batch.motion[i]=swimming;
                }
                var block=batch.properties;
                block.SetFloat(Fade,fade);
                block.SetFloat(Range,range);
                block.SetFloat(Glow,profile.eyeGlow);
                block.SetVectorArray(CloudPointsId,batch.points);
                block.SetVectorArray(CloudHeadingsId,batch.headings);
                block.SetVectorArray(CloudMotionId,batch.motion);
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
            internal readonly float closing, radius, level, height, speed, sizeVariation, bodyScale;
            internal readonly float retreat, nextRetreat;

            internal CloudPath(Vector3 center,Vector3 end,float closing,float withdrawal,DefenseAtmosphereSettings profile)
            {
                this.center=center;
                this.closing=closing;
                axis=Vector3.ProjectOnPlane(end-center,Vector3.up).normalized;
                if(axis.sqrMagnitude<.5f)axis=Vector3.forward;
                cross=Vector3.Cross(Vector3.up,axis);
                radius=profile.cloudRadius*profile.cloudDistanceScale;
                level=end.y-center.y;
                height=profile.cloudHeight;
                speed=profile.swimSpeed;
                sizeVariation=profile.sizeVariation;
                bodyScale=profile.bodyScale;
                retreat=WithdrawalSpread(withdrawal);
                nextRetreat=withdrawal>0?WithdrawalSpread(withdrawal+Step):0;
            }
        }

        // A bank's deterministic offsets are constant across both velocity samples and every rendered frame.
        readonly struct CloudSwimmer
        {
            readonly int kind;
            readonly float tier, angle, speed, phase, offset, radius, sway, scatter, depth, size, braid;

            internal CloudSwimmer(int seed,int slot)
            {
                int pod=(slot/SpeciesCount)%PodCount;
                uint key=SlotKey(seed,slot), podKey=SlotKey(seed,pod+607);
                kind=slot%SpeciesCount;
                tier=PodTiers[pod];
                angle=(PodBearings[pod]+(Unit(podKey+7)-.5f)*24)*Mathf.Deg2Rad;
                speed=(pod==2 || pod==5 || pod==7?-1:1)*Mathf.Lerp(.72f,1.22f,Unit(podKey+37));
                phase=Unit(podKey+31)*Tau;
                // Break the bank into small schools. Members of one school track
                // the same bend in succession, leaving stretches of clear water between schools.
                int local=slot-SlotCapacity;
                int school=local/(SpeciesCount*PodCount);
                uint schoolKey=SlotKey(seed,607+PodCount+pod+school*PodCount);
                braid=Unit(schoolKey+13)*Tau;
                offset=(Unit(schoolKey+17)-.5f)*4.8f-kind*.34f;
                radius=(Unit(schoolKey+19)-.5f)*14+(Unit(key+19)-.5f)*4;
                sway=Unit(key+59)*Tau;
                scatter=(Unit(schoolKey+23)-.5f)*34+(kind-2)*2.9f;
                depth=(Unit(schoolKey+29)-.5f)*12+(Unit(key+29)-.5f)*3.5f;
                size=Unit(key+17);
            }

            internal OrbitPose Sample(in CloudPath path,float age,float orbitSpeed)
            {
                float clock=age+offset;
                float turn=speed*path.speed*(orbitSpeed*.55f);
                var position=Position(in path,clock,path.retreat,turn);
                var next=Position(in path,clock+CloudPath.Step,path.nextRetreat,turn);
                var velocity=(next-position)/CloudPath.Step;
                var outward=Vector3.ProjectOnPlane(position,Vector3.up).normalized;
                float bank=Mathf.Clamp(Vector3.Cross(outward,velocity).y*1.9f,-18,18);
                float scale=path.bodyScale*Mathf.Lerp(1-path.sizeVariation,1+path.sizeVariation,size);
                return new OrbitPose(path.center+position,velocity,scale,bank,kind);
            }

            Vector3 Position(in CloudPath path,float age,float spread,float turn)
            {
                // Several deep bands leave water between the groups for the searchlights.
                float clock=Mathf.Max(0,age+path.closing+WarningDrift);
                float radial=path.radius*(1.02f+tier*.33f)+11+6*Mathf.Sin(clock*.19f+phase)+
                    2.3f*Mathf.Sin(clock*.43f+phase)+Mathf.SmoothStep(20,0,Mathf.InverseLerp(-path.closing-WarningDrift,3,age));
                float bend=clock*.235f+braid;
                radial+=radius+4.6f*Mathf.Sin(bend)+.73f*Mathf.Sin(clock*.61f+sway)+spread*5.4f;
                // Integrating the changing pace keeps the bank moving forwards even
                // between surges. The cohort climbs as its neighbours roll beneath it.
                float travel=turn*(clock+1.45f*Mathf.Sin(clock*.30f+phase)+.71f*Mathf.Sin(bend));
                float bearing=angle+travel+scatter/Mathf.Max(radial,12);
                float elevation=path.level-7+path.height*tier+3.9f*Mathf.Sin(clock*.13f+phase)+
                    3.4f*Mathf.Cos(bend)+.54f*Mathf.Sin(clock*.45f+sway)+Mathf.Min(10,spread*.8f);
                return (path.axis*Mathf.Cos(bearing)+path.cross*Mathf.Sin(bearing))*radial+Vector3.up*(elevation+depth);
            }
        }

        void HideCloud()
        {
            foreach(var batch in cloud)if(batch!=null && batch.renderer)batch.renderer.enabled=false;
        }

        void DisposeCloud()
        {
            foreach(var batch in cloud)if(batch?.mesh)Destroy(batch.mesh);
            if(eyeGlow)Destroy(eyeGlow);
            if(glowHaze)Destroy(glowHaze);
        }

        void OnDestroy()
        {
            DisposeCloud();
        }
    }
}
