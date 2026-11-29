using System;
using System.Collections.Generic;
using System.IO;
using Raid.Vfx;
using UnityEditor;
using UnityEngine;

namespace Raid.Editor
{
    public static class WaterEffectAlbum
    {
        [Serializable] class Entry
        {
            public string kind,family,material;
            public int count,capacity,reservedCapacity,visiblePixels,orthographicPixels,liveParticles,firstImpulseSurvivors;
            public float intensity,scale,age,metresHigh;
            public Vector2 speed,lifetime,size;
        }
        [Serializable] class Index { public Entry[] effects; }

        static int Coverage(Texture2D shot)
        {
            var rgb=shot.GetPixels32();
            Color32 paper=rgb[0];
            int visible=0;
            foreach(var px in rgb)
                if(Mathf.Max(Mathf.Abs(px.r-paper.r),Mathf.Max(Mathf.Abs(px.g-paper.g),Mathf.Abs(px.b-paper.b)))>=6)visible++;
            return visible;
        }

        [MenuItem("RAID/VFX/Capture twelve water effects")]
        public static void Record()
        {
            var args=Environment.GetCommandLineArgs();
            int arg=Array.IndexOf(args,"-raidVfxCapture");
            var path=Path.GetFullPath(arg>=0 && arg+1<args.Length?args[arg+1]:"Temp/CreatureVFX");
            path=Path.Combine(path,"library");
            Directory.CreateDirectory(path);
            var ids=AssetDatabase.FindAssets("t:WaterFxLibrary");
            if(ids.Length!=1)throw new InvalidOperationException("Expected one shared water effects library.");
            var lib=AssetDatabase.LoadAssetAtPath<WaterFxLibrary>(AssetDatabase.GUIDToAssetPath(ids[0]));
            var entries=new List<Entry>();
            var view=new PreviewRenderUtility();
            var sceneRoot=new GameObject("Impulse sample");view.AddSingleGO(sceneRoot);
            try
            {
                view.camera.orthographic=false;
                view.camera.fieldOfView=30;
                view.camera.nearClipPlane=.01f;
                view.camera.farClipPlane=20;
                view.camera.clearFlags=CameraClearFlags.SolidColor;
                view.ambientColor=new Color(.56f,.65f,.68f);
                view.lights[0].transform.rotation=Quaternion.Euler(28,-43,0);view.lights[0].intensity=1.65f;
                view.lights[1].transform.rotation=Quaternion.Euler(61,145,0);view.lights[1].intensity=1.1f;
                var clip=new Rect(0,0,720,410);
                foreach(var style in lib.styles)
                {
                    WaterFx.ClearPreview(sceneRoot.scene);
                    bool dark=style.kind==WaterFxKind.Ink || style.kind==WaterFxKind.Silt;
                    view.camera.backgroundColor=dark?new Color(.29f,.44f,.46f):new Color(.043f,.116f,.145f);
                    Vector3 heading=style.kind switch {
                        WaterFxKind.LargeBubbles or WaterFxKind.BubbleBurst or WaterFxKind.MicroBubbles=>new Vector3(.36f,.85f,.1f),
                        WaterFxKind.Impact or WaterFxKind.Feedback or WaterFxKind.Energy=>new Vector3(.17f,.33f,1),
                        _=>new Vector3(.91f,.38f,.13f)
                    };
                    heading.Normalize();
                    float age=Mathf.Clamp(style.lifetime.x*.42f,.14f,.42f);
                    float gain=style.kind==WaterFxKind.MicroBubbles?1.8f:1.25f;
                    int steps=Mathf.RoundToInt(age*60);
                    WaterFx.EmitPreview(sceneRoot.scene,style.kind,Vector3.zero,heading,gain,Vector3.zero,1);
                    ParticleSystem pool=null;
                    foreach(var gameObject in sceneRoot.scene.GetRootGameObjects())
                        foreach(var candidate in gameObject.GetComponentsInChildren<ParticleSystem>(true))
                            if(candidate.name==style.name)pool=candidate;
                    if(!pool)throw new InvalidOperationException("No native particle system for "+style.kind);
                    int probe=pool.particleCount;
                    if(probe==0)throw new InvalidOperationException("First preview emission produced no particles for "+style.kind);
                    for(int i=0;i<steps;i++)WaterFx.StepPreview(sceneRoot.scene,1f/60);
                    var particles=new ParticleSystem.Particle[style.capacity];
                    int live=pool.GetParticles(particles);
                    if(live==0)throw new InvalidOperationException("No live particles after simulation for "+style.kind);
                    var bounds=new Bounds(particles[0].position,Vector3.zero);
                    for(int i=0;i<live;i++)
                    {
                        var radius=particles[i].GetCurrentSize3D(pool).magnitude*.55f;
                        bounds.Encapsulate(particles[i].position+Vector3.one*radius);
                        bounds.Encapsulate(particles[i].position-Vector3.one*radius);
                    }
                    float height=Mathf.Max(.055f,Mathf.Max(bounds.extents.x*.67f,bounds.extents.y)*1.3f);
                    var looking=style.family==WaterFxLibrary.Family.Turbulence?Quaternion.Euler(30,-20,0):Quaternion.Euler(9,8,0);
                    var target=bounds.center;
                    float distance=bounds.extents.z+height/Mathf.Tan(view.camera.fieldOfView*Mathf.Deg2Rad*.5f);
                    view.camera.transform.SetPositionAndRotation(target-looking*Vector3.forward*distance,looking);
                    view.BeginStaticPreview(clip);view.Render(true);
                    var shot=view.EndStaticPreview();
                    int coverage;
                    try
                    {
                        coverage=Coverage(shot);
                        if(coverage<40)throw new InvalidOperationException("Blank capture for "+style.kind+
                            " (live="+live+", pixels="+coverage+", centre="+bounds.center+", height="+height+")");
                        File.WriteAllBytes(Path.Combine(path,style.kind+".png"),shot.EncodeToPNG());
                    }
                    finally {UnityEngine.Object.DestroyImmediate(shot);}
                    // Render the same frozen systems from both projections to distinguish a preview
                    // start-up loss from a depth/fade shader error under orthographic cameras.
                    view.camera.orthographic=true;
                    view.camera.orthographicSize=height;
                    view.BeginStaticPreview(clip);view.Render(true);
                    var ortho=view.EndStaticPreview();
                    int orthoCoverage;
                    try{orthoCoverage=Coverage(ortho);}
                    finally{UnityEngine.Object.DestroyImmediate(ortho);view.camera.orthographic=false;}
                    entries.Add(new Entry{kind=style.kind.ToString(),family=style.family.ToString(),
                        material=style.material?style.material.name:"",count=style.count,capacity=style.capacity,reservedCapacity=style.fishingCapacityReserve,visiblePixels=coverage,liveParticles=live,orthographicPixels=orthoCoverage,firstImpulseSurvivors=probe,
                        intensity=gain,scale=1,age=steps/60f,metresHigh=height*2,speed=style.speed,lifetime=style.lifetime,size=style.size});
                }
                // One authored unit in each sequence. Camera framing and elapsed times are fixed across all three forms.
                string sequence=Path.Combine(path,"water-shapes");
                Directory.CreateDirectory(sequence);
                view.camera.backgroundColor=new Color(.043f,.116f,.145f);
                Vector3 stroke=new Vector3(.90f,.14f,.41f).normalized;
                Quaternion angle=Quaternion.Euler(31,-23,0);
                Vector3 aim=stroke*.33f;
                view.camera.transform.SetPositionAndRotation(aim-angle*Vector3.forward*2.25f,angle);
                foreach(FishingWaterForm form in new[]{FishingWaterForm.Crescent,FishingWaterForm.Ribbon,FishingWaterForm.Fan,FishingWaterForm.Profile})
                {
                    WaterFx.ClearPreview(sceneRoot.scene);
                    var kind=form==FishingWaterForm.Profile?WaterFxKind.Jet:WaterFxKind.TailWash;
                    WaterFx.EmitPreview(sceneRoot.scene,kind,Vector3.zero,stroke,1,Vector3.zero,1.2f,
                        new FishingWaterStyle{form=form,lifetime=1.4f,count=1});
                    for(int step=1;step<=29;step++)
                    {
                        WaterFx.StepPreview(sceneRoot.scene,1f/60f);
                        if(step!=5 && step!=13 && step!=29)continue;
                        view.BeginStaticPreview(clip);view.Render(true);
                        var stage=view.EndStaticPreview();
                        try
                        {
                            if(Coverage(stage)<12 && step==13)throw new InvalidOperationException("Empty water-shape sample "+form);
                            string name=kind==WaterFxKind.Jet?"Jet":form.ToString();
                            File.WriteAllBytes(Path.Combine(sequence,name+"-"+step.ToString("00")+".png"),stage.EncodeToPNG());
                        }
                        finally {UnityEngine.Object.DestroyImmediate(stage);}
                    }
                }
                if(entries.Count!=12)throw new InvalidOperationException("Expected twelve library variants, found "+entries.Count);
                File.WriteAllText(Path.Combine(path,"WaterEffects.json"),JsonUtility.ToJson(new Index{effects=entries.ToArray()},true));
                Debug.Log("WATER_ALBUM_OK "+entries.Count+" game emitters in "+path);
            }
            finally{WaterFx.ClearPreview(sceneRoot.scene);view.Cleanup();}
        }
    }
}