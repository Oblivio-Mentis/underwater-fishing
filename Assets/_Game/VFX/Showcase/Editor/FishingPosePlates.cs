using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Raid.Editor
{
    public static class FishingPosePlates
    {
        [Serializable] class Pose { public string label,phase; public float seconds,amplitude,speed; }
        [Serializable] class Species { public string species;public float phraseSeconds,pairMaxError,fightCurvature,strokeBladeLift,tailLag,firstExtreme,firstAt,secondExtreme,secondAt,peakLimbSpeed,peakSpeedAt;public int pairSamples;public Pose[] poses; }
        [Serializable] class Audit { public string profile,sourceRevision,unity,singleBarbSurfaceTrial;public int fps; public Species[] species; }
        struct Motion { public float value,velocity; }
        static readonly (string name,float yaw,float pitch)[] Angles={("side",88,3),("front",180,2),("top",178,86),("quarter",133,23)};

        static Vector3 Local(CreatureVfxRig rig,CreaturePart part)
        {
            if(!rig.TrySample(part,out var s))throw new InvalidOperationException("Missing "+part+" in "+rig.Profile.name);
            return rig.transform.InverseTransformPoint(s.position);
        }

        static Vector3 Limb(CreatureVfxRig rig,int index)
        {
            if(index==3)return Local(rig,CreaturePart.LeftWing)-Local(rig,CreaturePart.RightWing);
            if(index==1)return Local(rig,CreaturePart.LeftPectoralFin)-Local(rig,CreaturePart.RightPectoralFin);
            return Local(rig,CreaturePart.TailTip)-Local(rig,CreaturePart.Head);
        }

        static Pose[] Poses(CreatureStage stage,int index,float period,Species report)
        {
            int count=Mathf.CeilToInt(period*120);
            var motion=new Motion[count];
            var previous=Vector3.zero;
            for(int i=0;i<count;i++)
            {
                float time=i/120f;
                stage.PoseAt(FishBehaviour.Lateral,time);
                var p=Limb(stage.Rig,index);
                motion[i]=new Motion{value=index==1 || index==3?p.y:p.x,velocity=i>0?(p-previous).magnitude*120:0};previous=p;
            }
            Pose Extreme(string name,float from,float to,Func<Motion,float> score)
            {
                int at=Mathf.Clamp(Mathf.RoundToInt(from*(count-1)),0,count-1);
                int stop=Mathf.Clamp(Mathf.CeilToInt(to*(count-1)),at,count-1);
                for(int i=at+1;i<=stop;i++)if(score(motion[i])>score(motion[at]))at=i;
                return new Pose{label=name,phase=FishBehaviour.Lateral.ToString(),seconds=at/120f,amplitude=motion[at].value,speed=motion[at].velocity};
            }
            var low=Extreme("min",0,1,a=>-a.value);
            var high=Extreme("max",0,1,a=>a.value);
            var fastest=Extreme("fastest",0,1,a=>a.velocity);
            report.firstExtreme=low.amplitude;report.firstAt=low.seconds;
            report.secondExtreme=high.amplitude;report.secondAt=high.seconds;
            report.peakLimbSpeed=fastest.speed;report.peakSpeedAt=fastest.seconds;
            float first=index==0?.22f:index==1?.30f:index==2?.52f:.42f;
            float second=index==0?.38f:index==1?.67f:index==2?.82f:.84f;
            var hold=Extreme("hold",first*.62f,first,a=>Mathf.Abs(a.value));
            // A nominal fastest loading frame can sit almost on top of the held extreme (notably on
            // the lanternfish). Mark the outbound 38% crossing so load and hold represent distinct poses.
            float loadTarget=Mathf.Lerp(motion[0].value,hold.amplitude,.38f);
            var rise=Extreme("load",.01f,hold.seconds/period,a=>-Mathf.Abs(a.value-loadTarget));
            var cross=Extreme("release",first+.025f,second,a=>-Mathf.Sign(hold.amplitude)*a.value);
            var quiet=Extreme("recover",.88f,.995f,a=>-a.velocity);
            Pose Event(string name,FishBehaviour phase,float time)
            {
                stage.PoseAt(phase,time);
                var p=Limb(stage.Rig,index);
                return new Pose{label=name,phase=phase.ToString(),seconds=time,amplitude=index==1||index==3?p.y:p.x};
            }
            return new[]{rise,hold,cross,quiet,Event("windup",FishBehaviour.SurgeWindup,.43f),
                Event("peak",FishBehaviour.Surge,.25f),Event("weakened",FishBehaviour.Weakened,.27f)};
        }

        static void Frame(CreatureStage stage,IReadOnlyList<Pose> poses,float period,float aspect)
        {
            var box=new Bounds();bool started=false;
            foreach(var p in poses){stage.PoseAt((FishBehaviour)Enum.Parse(typeof(FishBehaviour),p.phase),p.seconds);stage.MeasurePose(ref box,ref started);}
            for(int i=0;i<=22;i++){stage.PoseAt(FishBehaviour.Lateral,period*i/22);stage.MeasurePose(ref box,ref started);}
            stage.FramePoses(box,aspect);
        }

        [MenuItem("RAID/VFX/Capture fishing stroke key poses")]
        public static void Record()
        {
            var args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-raidPoseOutput");
            string output=Path.GetFullPath(index>=0 && index+1<args.Length?args[index+1]:"Temp/FishingPoses");
            int revisionArg=Array.IndexOf(args,"-raidPoseRevision");
            bool film=Array.IndexOf(args,"-raidPoseFilm")>=0;
            Directory.CreateDirectory(output);
            string surfaceTrial=HarpoonSurfaceTrial.Geometry();
            var rows=new List<Species>();
            using(var stage=new CreatureStage(0))
            {
                // Set up the project's URP camera before the first selected still, including initial variant compilation.
                stage.PoseAt(FishBehaviour.Cruise,.2f);
                var warm=stage.Still(96,64);UnityEngine.Object.DestroyImmediate(warm);
                for(int sp=0;sp<4;sp++)
                {
                    stage.Select(sp);
                    float period=stage.Rig.Profile.strokePhraseSeconds;
                    var species=CreatureStage.Species[sp];
                    var folder=Path.Combine(output,species);Directory.CreateDirectory(folder);
                    var profile=stage.Rig.Profile;
                    var row=new Species{species=species,phraseSeconds=period,fightCurvature=profile.fightCurvature,
                        strokeBladeLift=profile.strokeBladeLift,tailLag=profile.tailLag};
                    var poses=Poses(stage,sp,period,row);row.poses=poses;
                    row.pairMaxError=CatchFishModel.VerifyTwoBarbs(species,out row.pairSamples);
                    rows.Add(row);
                    foreach(var angle in Angles)
                    {
                        stage.yaw=angle.yaw;stage.pitch=angle.pitch;
                        Frame(stage,poses,period,540f/380);
                        foreach(var p in poses)
                        {
                            stage.PoseAt((FishBehaviour)Enum.Parse(typeof(FishBehaviour),p.phase),p.seconds);
                            Save(stage,Path.Combine(folder,angle.name+"-"+p.label+".png"),540,380);
                        }
                    }
                    if(film)
                    {
                        var target=Path.Combine(folder,"frames");Directory.CreateDirectory(target);
                        stage.yaw=sp==3?140:123;stage.pitch=sp==3?36:21;
                        Frame(stage,poses,period,640f/380);
                        for(int f=0;f<Mathf.CeilToInt(2*period*60);f++)
                        {stage.PoseAt(FishBehaviour.Lateral,f/60f);Save(stage,Path.Combine(target,f.ToString("0000")+".png"),640,380);}
                    }
                }
            }
            File.WriteAllText(Path.Combine(output,"PoseAudit.json"),JsonUtility.ToJson(new Audit{fps=60,
                profile="poseScale="+Raid.Vfx.FishingArt.Active.poseScale,unity=Application.unityVersion,singleBarbSurfaceTrial=surfaceTrial,
                sourceRevision=revisionArg>=0 && revisionArg+1<args.Length?args[revisionArg+1]:"working tree",species=rows.ToArray()},true));
            Debug.Log("FISH_POSE_PLATES_OK 4 species x 4 fixed views x 7 selected poses, "+(4*13*90*2)+" paired harpoon measurements.");
        }

        static void Save(CreatureStage stage,string path,int w,int h)
        {
            var image=stage.Still(w,h);
            try{File.WriteAllBytes(path,image.EncodeToPNG());}
            finally{UnityEngine.Object.DestroyImmediate(image);}
        }
    }
}