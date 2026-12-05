using System;
using System.IO;
using System.Linq;
using Raid.Factory;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    public static class ProcessorCalibration
    {
        const string ProductionScene="Assets/_Game/Scenes/InterfaceVerticalSlice.unity";
        const int W=640,H=360,TW=320,TH=180,Label=18;
        // Compact three-by-five numerals for the contact sheets only.
        static readonly string[] Digits={"111101101101111","010110010010111","111001111100111","111001111001111",
            "101101111001001","111100111001111","111100111101111","111001001001001","111101111101111","111101111001111"};

        [MenuItem("RAID/QA/Render workshop camera contact sheets")]
        public static void Run()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Run workshop camera calibration in Edit Mode.");
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-raid-workshop-calibration");
            string folder=Path.GetFullPath(at>=0 && at+1<args.Length ? args[at+1] : "Builds/ProcessorCameraCalibration");
            Directory.CreateDirectory(folder);
            var active=SceneManager.GetSceneByPath(ProductionScene);
            bool preview=!active.IsValid() || !active.isLoaded;
            var scene=preview?EditorSceneManager.OpenPreviewScene(ProductionScene):active;
            try { Render(scene,folder,preview); }
            finally { if(preview)EditorSceneManager.ClosePreviewScene(scene); }
            Debug.Log("[PROCESS-01-R1] 48 workshop poses and four labelled sheets in "+folder);
        }

        static void Render(Scene scene,string folder,bool preview)
        {
            var roots=scene.GetRootGameObjects();
            var mill=roots.SelectMany(r=>r.GetComponentsInChildren<FactoryVisuals>(true)).Single();
            var hull=roots.SelectMany(r=>r.GetComponentsInChildren<NereidVessel>(true)).Single().transform;
            var shot=EditorUtility.CreateGameObjectWithHideFlags("Workshop calibration eye",HideFlags.HideAndDontSave,typeof(Camera));
            var eye=shot.GetComponent<Camera>();
            eye.enabled=false;
            if(shot.scene!=scene) SceneManager.MoveGameObjectToScene(shot,scene);
            eye.scene=scene;
            if(preview) eye.overrideSceneCullingMask=EditorSceneManager.GetSceneCullingMask(scene);
            eye.cullingMask &= ~LayerMask.GetMask("UI","ViewModel");
            var target=RenderTexture.GetTemporary(W,H,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var thumb=RenderTexture.GetTemporary(TW,TH,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var image=new Texture2D(W,H,TextureFormat.RGB24,false);
            var sheet=new Texture2D(TW*4,(TH+Label)*3,TextureFormat.RGB24,false);
            var old=RenderTexture.active;
            try
            {
                var request=new RenderPipeline.StandardRequest {destination=target};
                if(!RenderPipeline.SupportsRenderRequest(eye,request))
                    throw new InvalidOperationException("Use the configured graphics device and URP (omit -nographics).");
                using(var csv=new StreamWriter(Path.Combine(folder,"poses.csv")))
                {
                    csv.WriteLine("pose,worldX,worldY,worldZ,rotationX,rotationY,rotationZ,rotationW,verticalFOV");
                    for(int i=0;i<WorkshopEvidenceViews.Count;i++)
                    {
                        WorkshopEvidenceViews.SetPose(eye,mill,hull,i);
                        var p=eye.transform.position; var q=eye.transform.rotation;
                        csv.WriteLine(FormattableString.Invariant($"{i},{p.x:R},{p.y:R},{p.z:R},{q.x:R},{q.y:R},{q.z:R},{q.w:R},{eye.fieldOfView:R}"));
                        RenderPipeline.SubmitRenderRequest(eye,request);
                        RenderTexture.active=target;
                        image.ReadPixels(new Rect(0,0,W,H),0,0,false);
                        image.Apply(false);
                        File.WriteAllBytes(Path.Combine(folder,$"pose-{i:D2}.png"),image.EncodeToPNG());
                        Graphics.Blit(target,thumb);
                        RenderTexture.active=thumb;
                        int x=i%4*TW,y=(2-(i%12)/4)*(TH+Label);
                        sheet.ReadPixels(new Rect(0,0,TW,TH),x,y+Label,false);
                        Number(sheet,x,y,i);
                        if(i%12==11)
                        {
                            sheet.Apply(false);
                            File.WriteAllBytes(Path.Combine(folder,$"sheet-{i/12+1}.png"),sheet.EncodeToPNG());
                        }
                    }
                }
            }
            finally
            {
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(thumb);
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(sheet);
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(shot);
            }
        }

        static void Number(Texture2D sheet,int x,int y,int n)
        {
            for(int j=0;j<Label;j++)
                for(int i=0;i<TW;i++)sheet.SetPixel(x+i,y+j,Color.black);
            for(int digit=0;digit<2;digit++)
            {
                string pattern=Digits[digit==0?n/10:n%10];
                for(int j=0;j<5;j++)
                    for(int i=0;i<3;i++)
                        if(pattern[j*3+i]=='1')
                            for(int dy=0;dy<2;dy++)
                                for(int dx=0;dx<2;dx++)
                                    sheet.SetPixel(x+5+digit*9+i*2+dx,y+4+(4-j)*2+dy,Color.white);
            }
        }
    }
}
