using System;
using Raid.Vfx;
using UnityEditor;
using UnityEngine;

namespace Raid.Editor
{
    // A private render scene with the actual game models, shared pose evaluator and shared world-space emitter.
    internal sealed class CreatureStage : IDisposable
    {
        internal static readonly string[] Species={"Needlefish","Lanternfish","Bristlefish","Sailray","Stalker","Rammer","Remora","Thief","Abductor"};
        readonly PreviewRenderUtility preview=new PreviewRenderUtility();
        readonly GameObject root;
        readonly GameObject floor;
        readonly Material bottomMaterial;
        GameObject model;
        readonly Transform[] joints=new Transform[6];
        readonly Quaternion[] bind=new Quaternion[6];
        Vector3 bodyScale;
        internal CreatureVfxRig Rig { get; private set; }
        internal bool IsFish => species<4;
        internal float Clock { get; private set; }
        internal float yaw=68,pitch=12, zoom=1.0f, strength=1, scale=1;
        internal bool lightBackground, ground, wet=true, effects=true, sharpTurn, dead;
        internal int focus=-1;
        internal FishBehaviour phase=FishBehaviour.Cruise;
        internal AttackerPose attack=AttackerPose.Approach;
        int species,beat;
        Bounds bounds;
        float fitDistance;
        internal Camera Camera=>preview.camera;
        internal CreatureStage(int selection)
        {
            root=new GameObject("Creature showcase");
            preview.AddSingleGO(root);
            floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(root.transform,false);
            floor.name="Sediment plane";
            UnityEngine.Object.DestroyImmediate(floor.GetComponent<Collider>());
            bottomMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit")){hideFlags=HideFlags.HideAndDontSave};
            bottomMaterial.SetColor("_BaseColor",new Color(.28f,.31f,.25f));
            bottomMaterial.SetFloat("_Smoothness",.12f);
            floor.GetComponent<Renderer>().sharedMaterial=bottomMaterial;
            preview.camera.clearFlags=CameraClearFlags.SolidColor;
            preview.camera.fieldOfView=31;
            preview.camera.nearClipPlane=.025f;
            preview.camera.farClipPlane=80;
            Select(selection);
        }

        internal void Select(int index)
        {
            if(model)UnityEngine.Object.DestroyImmediate(model);
            root.transform.rotation=Quaternion.identity;
            species=index;
            var id=Species[species];
            model=IsFish?CatchFishModel.Create(root.transform,id,0,true):DefenseCreatureAssets.Model((DefenseSpecies)Enum.Parse(typeof(DefenseSpecies),id),root.transform);
            if(!model)throw new InvalidOperationException("Missing game model for "+id);
            Rig=CreatureVfxRig.GetOrBind(model.transform,id);
            if (!Rig.Profile)throw new InvalidOperationException("Missing presentation profile for "+id);
            if (!IsFish)
            {
                string[] names={"Body","Tail","Tail/TailTip","FinLeft","FinRight","Jaw"};
                for(int i=0;i<names.Length;i++)
                {
                    joints[i]=model.transform.Find(names[i]);
                    bind[i]=joints[i]?joints[i].localRotation:Quaternion.identity;
                }
                bodyScale=joints[0]?joints[0].localScale:Vector3.one;
            }
            yaw=species==3?139:species==8?118:69;
            pitch=species==3?41:species==8?21:IsFish?11:15;
            // Imported creature bounds include generous attack envelopes. Frame the actual surface.
            var vertices=new System.Collections.Generic.List<Vector3>();
            foreach(var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                var mesh=filter.sharedMesh;
                if(!mesh || !mesh.isReadable)continue;
                foreach(var v in mesh.vertices)vertices.Add(filter.transform.TransformPoint(v));
            }
            if(vertices.Count==0)
            {
                foreach(var renderer in model.GetComponentsInChildren<Renderer>())
                {
                    var b=renderer.bounds;
                    for(int i=0;i<8;i++)vertices.Add(b.center+Vector3.Scale(b.extents,new Vector3(
                        (i&1)==0?1:-1,(i&2)==0?1:-1,(i&4)==0?1:-1)));
                }
            }
            bounds=new Bounds(vertices[0],Vector3.zero);
            foreach(var vertex in vertices)bounds.Encapsulate(vertex);
            var view=Quaternion.Inverse(Quaternion.Euler(pitch,yaw,0));
            float aperture=Mathf.Tan(preview.camera.fieldOfView*Mathf.Deg2Rad*.5f);
            fitDistance=.3f;
            foreach(var vertex in vertices)
            {
                var q=view*(vertex-bounds.center);
                float fit=Mathf.Max(Mathf.Abs(q.x)/1.72f,Mathf.Abs(q.y))/(aperture*.76f);
                fitDistance=Mathf.Max(fitDistance,fit-q.z+.06f);
            }
            float span=Mathf.Max(.5f,bounds.extents.magnitude);
            floor.transform.localScale=new Vector3(span*13,.045f,span*13);
            floor.transform.localPosition=new Vector3(0,bounds.min.y-span*.14f-.025f,0);
            focus=-1;
            Reset();
        }

        internal void Reset()
        {
            WaterFx.ClearPreview(root.scene);
            Clock=0;
            beat=-1;
            Pose();
        }

        internal void Step(float dt)
        {
            Clock+=dt;
            Pose();
            if(effects)
            {
                int pulse=Mathf.FloorToInt(Clock*4);
                if(pulse!=beat)
                {
                    beat=pulse;
                    var anchors=Rig.Profile.anchors;
                    for(int i=0;i<anchors.Length;i++)
                    {
                        if(focus>=0 && focus!=i) continue;
                        var binding=anchors[i];
                        if(binding.enabled && !dead && Active(binding.trigger,pulse) && Rig.TrySampleIndex(i,out var sample))
                            Emit(binding,sample);
                    }
                }
            }
            WaterFx.StepPreview(root.scene,dt);
        }

        bool Active(CreatureTrigger trigger,int pulse)
        {
            bool burst=IsFish?phase is FishBehaviour.Flee or FishBehaviour.Surge or FishBehaviour.LastEscape : attack is AttackerPose.Strike or AttackerPose.Retreat;
            bool resist=IsFish?phase is FishBehaviour.Lateral or FishBehaviour.HookShock or FishBehaviour.SurgeWindup : attack==AttackerPose.Fight;
            return trigger switch
            {
                CreatureTrigger.Swimming => wet && pulse%6==0,
                CreatureTrigger.HardStroke => wet && (burst || pulse%5==1),
                CreatureTrigger.Braking => wet && (sharpTurn || phase==FishBehaviour.Hover) && pulse%3==0,
                CreatureTrigger.Struggle => wet && resist && pulse%2==0,
                CreatureTrigger.Contact => pulse%6==1 && (phase==FishBehaviour.HookShock || attack==AttackerPose.Strike),
                CreatureTrigger.Bite => !IsFish && (attack==AttackerPose.Snatch || attack==AttackerPose.Tongue) && pulse%5==1,
                CreatureTrigger.Attach => !IsFish && attack==AttackerPose.Latch && pulse%4==0,
                CreatureTrigger.Detach => !IsFish && attack==AttackerPose.Stagger && pulse%6==0,
                CreatureTrigger.Jet => !IsFish && wet && burst && pulse%3==0,
                CreatureTrigger.DisturbedGround => ground && wet && (burst || resist) && pulse%4==0,
                _ => false
            };
        }

        void Emit(CreatureBinding binding,CreatureAnchorSample sample)
        {
            if(!Enum.TryParse(binding.effect.ToString(),out WaterFxKind kind))return;
            if(kind==WaterFxKind.Silt)
            {
                float gap=sample.position.y-(floor.transform.position.y+.0225f);
                if(!ground || gap<0 || gap>binding.groundReach)return;
                sample.position.y-=gap;
                sample.direction=Vector3.Slerp(sample.direction,Vector3.up,.65f);
            }
            EmitEffect(kind,sample.position,sample.direction,sample.velocity*binding.inheritedVelocity,
                strength*binding.intensity,scale*Mathf.Clamp(sample.area/.065f,.4f,2));
        }

        internal void Fire(WaterFxKind kind)
        {
            int source=focus;
            if(source<0)source=Array.FindIndex(Rig.Profile.anchors,a=>a.effect.ToString()==kind.ToString());
            if(source<0)source=Array.FindIndex(Rig.Profile.anchors,a=>a.part==CreaturePart.Body);
            if(source>=0 && Rig.TrySampleIndex(source,out var s))EmitEffect(kind,s.position,s.direction,s.velocity,strength,scale);
        }

        void EmitEffect(WaterFxKind kind,Vector3 pos,Vector3 dir,Vector3 velocity,float gain,float radius)
        {
            if(!effects || (!wet && kind is not (WaterFxKind.Mechanical or WaterFxKind.Energy or WaterFxKind.Impact or WaterFxKind.Feedback)))return;
            WaterFx.EmitPreview(root.scene,kind,pos,dir,gain,velocity,radius);
        }

        void Pose()
        {
            Rig.SetPresentationClock(Clock);
            root.transform.rotation=Quaternion.Euler(0,sharpTurn?Mathf.SmoothStep(-32,67,Mathf.InverseLerp(.65f,1.07f,Mathf.Repeat(Clock,2.7f))):0,0);
            if(IsFish){Rig.PreviewPose(phase,Clock,dead);return;}
            float age=Mathf.Repeat(Clock,2.8f);
            float effort=attack switch {AttackerPose.Strike=>1,AttackerPose.Carry=>.88f,AttackerPose.Latch=>.12f,_=>.50f};
            float travel=Clock*(3.6f+effort*7.2f);
            float amplitude=dead ? .14f*Mathf.Exp(-Clock*2.8f) : effort;
            float compression=attack==AttackerPose.Windup?Mathf.SmoothStep(0,.15f,age/.95f):attack==AttackerPose.Strike?-.17f*Mathf.Exp(-age*2.9f):0;
            float t=CatchFishModel.SwimWave(travel,.79f,amplitude);
            var motion=CreatureAttackPose.Evaluate((DefenseSpecies)Enum.Parse(typeof(DefenseSpecies),Species[species]),attack,age,travel,
                0,compression,t,CatchFishModel.SwimWave(travel,1,amplitude),CatchFishModel.SwimWave(travel,.39f,amplitude),
                attack==AttackerPose.Latch,attack==AttackerPose.Carry,Mathf.Clamp01(age/1.2f),age);
            if(joints[0])joints[0].localScale=Vector3.Scale(bodyScale,motion.scale);
            if(joints[1])joints[1].localRotation=bind[1]*motion.tail;
            if(joints[2])joints[2].localRotation=bind[2]*motion.tip;
            if(joints[3])joints[3].localRotation=bind[3]*motion.left;
            if(joints[4])joints[4].localRotation=bind[4]*motion.right;
            if(joints[5])joints[5].localRotation=bind[5]*motion.jaw;
            Rig.PreviewTongue(!dead && attack==AttackerPose.Tongue,Clock);
        }

        void Lighting()
        {
            floor.SetActive(ground);
            var c=preview.camera;
            c.backgroundColor=wet?(lightBackground?new Color(.24f,.38f,.41f):new Color(.027f,.085f,.106f)):
                lightBackground?new Color(.42f,.39f,.33f):new Color(.09f,.08f,.068f);
            preview.ambientColor=wet?new Color(.37f,.48f,.49f):new Color(.47f,.41f,.34f);
            preview.lights[0].intensity=1.7f;
            preview.lights[0].color=wet?new Color(.79f,.94f,1):new Color(1,.84f,.67f);
            preview.lights[0].transform.rotation=Quaternion.Euler(32,-40,0);
            preview.lights[1].intensity=1.12f;
            preview.lights[1].color=wet?new Color(.49f,.85f,.89f):new Color(.87f,.82f,.73f);
            preview.lights[1].transform.rotation=Quaternion.Euler(42,124,0);
            var centre=bounds.center;
            float length=fitDistance*zoom;
            var rotation=Quaternion.Euler(pitch,yaw,0);
            c.transform.SetPositionAndRotation(centre-rotation*Vector3.forward*length,rotation);
        }

        internal void PoseAt(FishBehaviour state,float age)
        {
            phase=state;Clock=age;
            effects=false;ground=false;sharpTurn=false;dead=false;
            Pose();
        }

        internal void MeasurePose(ref Bounds extent,ref bool started)
        {
            var inverse=Quaternion.Inverse(Quaternion.Euler(pitch,yaw,0));
            foreach(var part in model.GetComponentsInChildren<MeshFilter>())
            {
                if(!part.sharedMesh || !part.sharedMesh.isReadable)continue;
                var matrix=part.transform.localToWorldMatrix;
                foreach(var v in part.sharedMesh.vertices)
                {
                    var q=inverse*matrix.MultiplyPoint3x4(v);
                    if(started)extent.Encapsulate(q);
                    else{extent=new Bounds(q,Vector3.zero);started=true;}
                }
            }
        }

        internal void FramePoses(Bounds cameraSpace,float aspect)
        {
            var look=Quaternion.Euler(pitch,yaw,0);
            bounds.center=look*cameraSpace.center;
            fitDistance=cameraSpace.extents.z+.09f+
                Mathf.Max(cameraSpace.extents.x/aspect,cameraSpace.extents.y)/(Mathf.Tan(Camera.fieldOfView*Mathf.Deg2Rad*.5f)*.79f);
            zoom=1;
        }

        internal Texture Draw(Rect viewport)
        {
            Lighting();
            preview.BeginPreview(viewport,GUIStyle.none);preview.Render(true);
            return preview.EndPreview();
        }
        internal Texture2D Still(int width,int height)
        {
            Lighting();preview.BeginStaticPreview(new Rect(0,0,width,height));preview.Render(true);return preview.EndStaticPreview();
        }
        public void Dispose()
        {
            WaterFx.ClearPreview(root.scene);
            UnityEngine.Object.DestroyImmediate(bottomMaterial);
            preview.Cleanup();
        }
    }
}