using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Raid.Editor
{
    // Run in an editor with a visible desktop. The captured pixels include the actual Inspector controls.
    public static class CreatureShowcaseDesktopCapture
    {
        static EditorWindow window;
        static UnityEngine.Object selection;
        static int pass;
        static double ready;
        static bool raised;
        static string folder;
        [MenuItem("RAID/VFX/Capture authoring windows")]
        public static void Record()
        {
            if(Application.isBatchMode)throw new InvalidOperationException("Desktop capture needs an Editor with a visible window.");
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-raidVfxCapture");
            folder=Path.GetFullPath(at>=0 && at+1<args.Length?args[at+1]:"Temp/CreatureVFX");
            Directory.CreateDirectory(folder);
            selection=Selection.activeObject;
            pass=0;
            Advance();
            EditorApplication.update-=Tick;
            EditorApplication.update+=Tick;
        }

        static void Advance()
        {
            var main=EditorGUIUtility.GetMainWindowPosition();
            float width=Mathf.Min(pass==0?650:940,main.width-35),height=Mathf.Min(790,main.height-75);
            var rect=new Rect(main.x+25,main.y+39,width,height);
            if(pass==0)
            {
                Selection.activeObject=CreaturePresentationProfile.Load("Bristlefish");
                var type=typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.InspectorWindow");
                window=(EditorWindow)ScriptableObject.CreateInstance(type);
                window.titleContent=new GUIContent("Creature Profile Inspector");
                window.ShowUtility();window.position=rect;
                var serialized=new SerializedObject(Selection.activeObject);
                var array=serialized.FindProperty("anchors");
                array.isExpanded=true;
                array.GetArrayElementAtIndex(0).isExpanded=true;
            }
            else
            {
                window=ScriptableObject.CreateInstance<CreatureShowcase>();
                window.titleContent=new GUIContent("Creature VFX Showcase");
                window.ShowUtility();window.position=rect;
            }
            window.Focus();window.Repaint();
            raised=false;
            ready=EditorApplication.timeSinceStartup+1.8;
        }

        static void Tick()
        {
            if(!window || EditorApplication.timeSinceStartup<ready)return;
            try
            {
#if UNITY_EDITOR_WIN
                var title=pass==0?"Creature Profile Inspector":"Creature VFX Showcase";
                if(!raised)
                {
                    CreatureEditorWindowPixels.Raise(title);
                    window.Repaint();raised=true;ready=EditorApplication.timeSinceStartup+.70;
                    return;
                }
                var texture=CreatureEditorWindowPixels.Capture(title);
                try
                {
                    File.WriteAllBytes(Path.Combine(folder,pass==0?"Unity-Inspector.png":"Unity-Showcase.png"),texture.EncodeToPNG());
                }
                finally{UnityEngine.Object.DestroyImmediate(texture);}
#else
                throw new PlatformNotSupportedException("Verified native window capture requires Windows.");
#endif
                window.Close();window=null;
                if(++pass<2){Advance();return;}
                Selection.activeObject=selection;
                EditorApplication.update-=Tick;
                Debug.Log("CREATURE_DESKTOP_CAPTURE_OK "+folder);
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"-raidVfxUiExit")>=0)EditorApplication.Exit(0);
            }
            catch(Exception error)
            {
                EditorApplication.update-=Tick;
                Debug.LogException(error);
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"-raidVfxUiExit")>=0)EditorApplication.Exit(1);
            }
        }
    }
}