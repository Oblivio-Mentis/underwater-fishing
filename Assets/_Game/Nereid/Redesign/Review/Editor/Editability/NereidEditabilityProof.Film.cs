using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid.Editor
{
    public static partial class NereidEditabilityProof
    {
        static Task EditorFrames(int updates)
        {
            var done=new TaskCompletionSource<bool>();
            double ready=EditorApplication.timeSinceStartup+.07;
            void Tick()
            {
                if(--updates>0 || EditorApplication.timeSinceStartup<ready)return;
                EditorApplication.update-=Tick;
                done.SetResult(true);
            }
            EditorApplication.update+=Tick;
            return done.Task;
        }

        static async Task<Vector3> Move(Transform target,Vector3 delta,string shot,float framing,Transform focus=null)
        {
            Vector3 from=target.localPosition;
            Undo.RecordObject(target,"Reposition "+target.name);
            Vector3 pivot=(focus?focus:target).position;
            for(int i=0;i<=7;i++)
            {
                target.localPosition=from+delta*Mathf.SmoothStep(0,1,i/7f);
                await Film(target,framing,shot,1,pivot,focus);
            }
            Changed(target);
            return target.localPosition;
        }

        static async Task Film(Transform selected,float framing,string shot,int frames=1,Vector3? at=null,Transform screen=null)
        {
            var view=SceneView.lastActiveSceneView??EditorWindow.GetWindow<SceneView>();
            if(!Application.isBatchMode)view.Show();
            Selection.activeGameObject=selected.gameObject;
            view.in2DMode=false;view.orthographic=false;view.sceneLighting=false;
            view.drawGizmos=true;
            bool room=UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage()!=null;
            string stage=room?"Prefab Mode":EditorApplication.isPlaying?"Play Mode / SceneView":"Scene";
            Vector3 forward=screen?screen.forward:room?new Vector3(-.16f,-.1f,1f):
                selected.TransformDirection(new Vector3(.26f,-.17f,1f));
            var rotation=Quaternion.LookRotation(forward,Mathf.Abs(Vector3.Dot(forward.normalized,Vector3.up))>.92f?Vector3.forward:Vector3.up);
            view.LookAtDirect(at??selected.position,rotation,framing);
            for(int i=0;i<frames;i++)
            {
                view.Repaint();EditorApplication.QueuePlayerLoopUpdate();
                await EditorFrames(3);
                Directory.CreateDirectory(FileAt("frames"));
                string file="editor-"+(++proof.frame).ToString("0000")+".jpg";
                CaptureSceneView(view,Path.Combine(FileAt("frames"),file));
                File.AppendAllText(FileAt("shots.tsv"),file+"\t"+shot+"\t"+stage+"\t"+selected.name+"\n");
                if(!Application.isBatchMode && i==0 && Environment.GetCommandLineArgs().Contains("-nereid-edit-desktop"))
                    CaptureWindow(shot);
            }
        }

        [InitializeOnLoadMethod]
        static void RegisterOutletGizmo()
        {
            // Only in this disposable QA session: show the edited emitter's real forward direction in SceneView.
            if(!Environment.GetCommandLineArgs().Contains("-nereid-edit-proof"))return;
            SceneView.duringSceneGui-=DrawOutlet;SceneView.duringSceneGui+=DrawOutlet;
        }
        static void DrawOutlet(SceneView view)
        {
            var socket=Selection.activeTransform;
            if(Event.current.type!=EventType.Repaint || !socket || proof==null || socket.gameObject.scene.path!=proof.scene)return;
            var layout=Components<ExpeditionLayout>(socket.gameObject.scene).FirstOrDefault();
            if(!layout || layout.flameOutlet!=socket)return;
            using(new Handles.DrawingScope(new Color(1f,.61f,.18f,1f)))
            {
                float length=.8f;
                Handles.DrawWireDisc(socket.position,socket.forward,.14f);
                Handles.ArrowHandleCap(0,socket.position,socket.rotation,length,EventType.Repaint);
            }
        }

        // Take the SceneView's actual repainted colour buffer where available. Some Editor layouts have
        // a backbuffer instead; submit that same SceneView camera (with its current PrefabStage mask) to URP.
        static void CaptureSceneView(SceneView view,string path)
        {
            var camera=view.camera;
            Expect(camera && camera.cameraType==CameraType.SceneView && SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,
                "Unity needs a graphics device and SceneView camera for the art proof.");
            RenderTexture native=camera.targetTexture;
            RenderTexture previous=RenderTexture.active,temporary=null;
            var frame=RenderTexture.GetTemporary(960,540,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            Texture2D photo=null;
            try
            {
                if(native && native.IsCreated() && native.width>8 && native.height>8)
                {
                    // Preserve aspect by cropping the native view to the editorial frame, without stretching it.
                    float aspect=native.width/(float)native.height,goal=960f/540f;
                    Vector2 scale=aspect>=goal?new Vector2(goal/aspect,1):new Vector2(1,aspect/goal);
                    Graphics.Blit(native,frame,scale,(Vector2.one-scale)*.5f);
                }
                else
                {
                    temporary=RenderTexture.GetTemporary(960,540,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                    var request=new RenderPipeline.StandardRequest{destination=temporary};
                    Expect(RenderPipeline.SupportsRenderRequest(camera,request),"SceneView camera has no readable buffer or render request.");
                    RenderPipeline.SubmitRenderRequest(camera,request);Graphics.Blit(temporary,frame);
                }
                RenderTexture.active=frame;
                photo=new Texture2D(960,540,TextureFormat.RGB24,false);
                photo.ReadPixels(new Rect(0,0,960,540),0,0,false);photo.Apply(false,false);
                var pixels=photo.GetPixels32();int low=255,high=0;
                for(int i=0;i<pixels.Length;i+=79)
                {
                    var c=pixels[i];int light=(c.r*2+c.g*3+c.b)/6;low=Mathf.Min(low,light);high=Mathf.Max(high,light);
                }
                Expect(high-low>=8,"The captured SceneView is blank. Use a visible graphics-enabled Editor.");
                File.WriteAllBytes(path,photo.EncodeToJPG(89));
            }
            finally
            {
                RenderTexture.active=previous;
                if(photo)UnityEngine.Object.DestroyImmediate(photo);
                if(temporary)RenderTexture.ReleaseTemporary(temporary);
                RenderTexture.ReleaseTemporary(frame);
            }
        }

        // Optional evidence of the visible native editor UI. Keep the Editor foreground and unobscured.
        static void CaptureWindow(string name)
        {
            Rect window=EditorGUIUtility.GetMainWindowPosition();
            float dpi=EditorGUIUtility.pixelsPerPoint;
            int w=Mathf.RoundToInt(window.width*dpi),h=Mathf.RoundToInt(window.height*dpi);
            var pixels=UnityEditorInternal.InternalEditorUtility.ReadScreenPixel(window.position*dpi,w,h);
            Expect(pixels!=null && pixels.Length==w*h,"Unable to capture visible Unity Editor window.");
            var image=new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                image.SetPixels(pixels);image.Apply(false,false);Directory.CreateDirectory(FileAt("desktop"));
                File.WriteAllBytes(Path.Combine(FileAt("desktop"),name+".jpg"),image.EncodeToJPG(87));
            }
            finally{UnityEngine.Object.DestroyImmediate(image);}
        }
    }
}
