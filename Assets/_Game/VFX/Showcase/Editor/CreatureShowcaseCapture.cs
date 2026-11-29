using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Raid.Editor
{
    public static class CreatureShowcaseCapture
    {
        [Serializable] class Slot
        {
            public string species,part,bone;
            public bool resolved;
            public Vector3 position,direction;
            public float radius;
        }
        [Serializable] class Audit
        {
            public string harpoon;
            public Slot[] anchors;
            public int rendered;
        }
        static string Output()
        {
            var args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-raidVfxCapture");
            return Path.GetFullPath(i>=0 && i+1<args.Length?args[i+1]:"Temp/CreatureVFX");
        }

        [MenuItem("RAID/VFX/Capture Creature Showcase")]
        public static void Record()
        {
            string output=Output();
            Directory.CreateDirectory(output);
            var audit=new Audit {harpoon=HarpoonSurfaceTrial.Geometry()};
            var anchors=new List<Slot>();
            bool movies=Array.IndexOf(Environment.GetCommandLineArgs(),"-raidVfxFrames")>=0;
            using(var stage=new CreatureStage(0))
            {
                for(int sp=0;sp<CreatureStage.Species.Length;sp++)
                {
                    stage.Select(sp);
                    var species=CreatureStage.Species[sp];
                    stage.phase=sp==3?FishBehaviour.Surge:FishBehaviour.Lateral;
                    stage.attack=species switch {"Rammer"=>AttackerPose.Strike,"Thief"=>AttackerPose.Snatch,
                        "Remora"=>AttackerPose.Latch,"Abductor"=>AttackerPose.Retreat,_=>AttackerPose.Snatch};
                    stage.ground=false;stage.wet=true;stage.sharpTurn=false;stage.dead=false;
                    stage.effects=false;stage.Reset();
                    for(int f=0;f<16;f++)stage.Step(1/24f);
                    var texture=stage.Still(900,520);
                    try
                    {
                        Write(output,species+"-clean",texture);
                        for(int i=0;i<stage.Rig.Profile.anchors.Length;i++)
                        {
                            var setting=stage.Rig.Profile.anchors[i];
                            bool found=stage.Rig.TrySampleIndex(i,out var s);
                            anchors.Add(new Slot{species=species,part=setting.part.ToString(),bone=setting.bone,resolved=found,
                                position=s.position,direction=s.direction,radius=s.area});
                            if(!found)throw new InvalidOperationException("Missing binding "+species+" / "+setting.part+" / "+setting.bone);
                            Mark(texture,stage.Camera,s,i==0?new Color32(255,189,98,255):new Color32(80,238,211,255));
                        }
                        texture.Apply();
                        Write(output,species+"-anchors",texture);
                        audit.rendered+=2;
                    }
                    finally {UnityEngine.Object.DestroyImmediate(texture);}
                    stage.effects=true;stage.Reset();
                    for(int f=0;f<16;f++)stage.Step(1/24f);
                    Save(stage,output,species+"-effects",900,520);audit.rendered++;
                    if(!movies)continue;
                    for(int pass=0;pass<(stage.IsFish?2:1);pass++)
                    {
                        stage.effects=pass==1 || !stage.IsFish;
                        stage.phase=FishBehaviour.Lateral;stage.sharpTurn=true;stage.ground=true;stage.Reset();
                        string folder=Path.Combine(output,"frames",species+(stage.effects?"-effects":"-clean"));
                        Directory.CreateDirectory(folder);
                        for(int f=0;f<48;f++)
                        {
                            stage.Step(1/24f);
                            Save(stage,folder,f.ToString("000"),720,416);audit.rendered++;
                        }
                    }
                }
                stage.Select(0);stage.effects=false;stage.dead=false;
                foreach(FishBehaviour phase in Enum.GetValues(typeof(FishBehaviour)))
                {
                    if(phase==FishBehaviour.None)continue;
                    stage.phase=phase;stage.Reset();stage.Step(.28f);
                    Save(stage,output,"Phase-"+phase,720,416);audit.rendered++;
                }
                stage.phase=FishBehaviour.Carried;stage.dead=true;stage.Reset();stage.Step(1.5f);
                Save(stage,output,"Phase-Dead",720,416);audit.rendered++;
            }
            audit.anchors=anchors.ToArray();
            File.WriteAllText(Path.Combine(output,"CreatureAudit.json"),JsonUtility.ToJson(audit,true));
            Debug.Log("CREATURE_SHOWCASE_OK "+audit.anchors.Length+" resolved anchors; "+audit.rendered+" frames; "+audit.harpoon);
        }

        static void Mark(Texture2D tex,Camera cam,CreatureAnchorSample sample,Color32 tint)
        {
            Vector2 Pixel(Vector3 world)
            {
                var p=cam.WorldToViewportPoint(world);
                return new Vector2(p.x*tex.width,p.y*tex.height);
            }
            void Dot(Vector2 where)
            {
                int x=Mathf.RoundToInt(where.x),y=Mathf.RoundToInt(where.y);
                if(x<1||y<1||x>=tex.width-1||y>=tex.height-1)return;
                tex.SetPixel(x,y,tint);
                tex.SetPixel(x+1,y,tint);
            }
            var centre=Pixel(sample.position);
            float radius=Mathf.Clamp(Vector2.Distance(centre,Pixel(sample.position+cam.transform.right*sample.area)),3,35);
            var tip=Pixel(sample.position+sample.direction*sample.area*2.2f);
            int count=Mathf.CeilToInt(radius*8);
            for(int i=0;i<count;i++)
            {
                float a=i*Mathf.PI*2/count;
                Dot(centre+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius);
            }
            int length=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(centre,tip)));
            for(int i=0;i<=length;i++)Dot(Vector2.Lerp(centre,tip,i/(float)length));
        }
        static void Save(CreatureStage stage,string path,string name,int width,int height)
        {
            var tex=stage.Still(width,height);
            try{Write(path,name,tex);}
            finally{UnityEngine.Object.DestroyImmediate(tex);}
        }
        static void Write(string path,string name,Texture2D tex) =>
            File.WriteAllBytes(Path.Combine(path,name+".png"),tex.EncodeToPNG());
    }
}