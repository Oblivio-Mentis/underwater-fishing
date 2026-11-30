using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Raid.Nereid.Editor
{
    // Export the resolved scene, including nested room prefabs and their overrides.
    public static class NereidReviewInspection
    {
        public const string SceneFile="Assets/_Game/Scenes/InterfaceVerticalSlice.unity";
        static string Arg(string name)
        {
            var args=Environment.GetCommandLineArgs();
            var i=Array.IndexOf(args,name);
            if(i<0 || i+1>=args.Length)throw new ArgumentException(name);
            return args[i+1];
        }

        internal static string Hierarchy(Transform t) => t.parent?Hierarchy(t.parent)+"/"+t.name:t.name;
        static string Quoted(string s) => "\""+(s??"").Replace("\"","\"\"")+"\"";
        static string Pos(Vector3 v) => string.Format(CultureInfo.InvariantCulture,"{0:F2} {1:F2} {2:F2}",v.x,v.y,v.z);

        public static void ExportAudit()
        {
            var scene=EditorSceneManager.OpenScene(SceneFile);
            var hull=UnityEngine.Object.FindAnyObjectByType<NereidVessel>();
            if(!hull)throw new InvalidOperationException("Missing expedition hull");
            string path=Arg("-nereid-table");
            using var file=new StreamWriter(path,false,new UTF8Encoding(true));
            file.WriteLine("hierarchy,prefab,vesselLocalXYZ,components,colliders,effects,audio,lights,serializedReferences");
            foreach(var root in scene.GetRootGameObjects())
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
            {
                var components=t.GetComponents<Component>().Where(c=>c && !(c is Transform)).ToArray();
                var scripts=components.OfType<MonoBehaviour>().Where(c=>c.GetType().Namespace?.StartsWith("Raid",StringComparison.Ordinal)==true).ToArray();
                if(!t.IsChildOf(hull.transform) && scripts.Length==0)continue;
                var physical=components.OfType<Collider>().Select(c=>c.GetType().Name+(c.isTrigger?" trigger":" solid"));
                var effects=components.Where(c=>c is ParticleSystem || c is TrailRenderer || c.GetType().Name.Contains("Vfx")).Select(c=>c.GetType().Name);
                var audio=components.OfType<AudioSource>().Select(a=>a.clip?a.clip.name:"spatial socket");
                var lights=components.OfType<Light>().Select(a=>a.type.ToString());
                var refs=new System.Collections.Generic.List<string>();
                foreach(var script in scripts)
                {
                    var it=new SerializedObject(script).GetIterator();
                    if (!it.NextVisible(true))continue;
                    do
                    {
                        if(it.propertyType!=SerializedPropertyType.ObjectReference || it.propertyPath=="m_Script")continue;
                        var obj=it.objectReferenceValue;
                        if(!obj)continue;
                        var target=obj is Component c ? Hierarchy(c.transform) : obj is GameObject go?Hierarchy(go.transform):AssetDatabase.GetAssetPath(obj);
                        refs.Add(script.GetType().Name+"."+it.propertyPath+"="+target);
                    }while(it.NextVisible(true));
                }
                var fields=new[]{Hierarchy(t),PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t),Pos(hull.transform.InverseTransformPoint(t.position)),
                    string.Join("|",components.Select(c=>c.GetType().Name)),string.Join("|",physical),string.Join("|",effects),
                    string.Join("|",audio),string.Join("|",lights),string.Join("|",refs)};
                file.WriteLine(string.Join(",",fields.Select(Quoted)));
            }
        }
    }
}
