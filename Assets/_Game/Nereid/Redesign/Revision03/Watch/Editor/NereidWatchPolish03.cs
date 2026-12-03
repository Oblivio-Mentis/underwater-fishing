using System;
using System.Collections.Generic;
using System.Linq;
using Raid.Factory;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static partial class NereidWatchPolish03
    {
        const string Root="Compartment indirect light and pressure deck";
        const string Folder="Assets/_Game/Nereid/Redesign/Revision03/Watch/Finishes";

        [MenuItem("RAID/NEREID/Revision 03/Install watch lighting and operating mill")]
        static void Selected()
        {
            var ship=Selection.activeTransform?Selection.activeTransform.GetComponentInParent<NereidVessel>():null;
            if(!ship)ship=UnityEngine.Object.FindFirstObjectByType<NereidVessel>();
            if(!ship)throw new InvalidOperationException("Open the playable ship scene first.");
            Install(ship.transform);
        }

        public static void Install(Transform vessel)
        {
            var previous=vessel.Find(Root);
            if(previous && previous.GetComponent<NereidWatchLighting03>())return;
            var shader=Shader.Find("RAID/NEREID/Pressure-deck finish");
            if(!shader)throw new InvalidOperationException("Missing pressure deck shader.");
            var motion=vessel.GetComponentInChildren<CatchMillMotion>(true);
            if(!motion || !motion.factory)throw new InvalidOperationException("Install the native four-lane mill first.");
            if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder(Folder[..Folder.LastIndexOf('/')],"Finishes");
            var plan=BakeContactPlan(vessel);
            var instance=new GameObject(Root);
            Undo.RegisterCreatedObjectUndo(instance,"Install compartment light returns");
            instance.transform.SetParent(vessel,false);
            var rig=Undo.AddComponent<NereidWatchLighting03>(instance);
            rig.vessel=vessel.GetComponent<NereidVessel>();
            var lamps=new List<NereidWatchLighting03.Bounce>();
            void Return(string name,Vector3 source,Vector3 target,Color color,float intensity,float distance)
            {
                var go=new GameObject(name);go.transform.SetParent(rig.transform,false);
                go.transform.SetLocalPositionAndRotation(source,Quaternion.LookRotation(target-source));
                var light=go.AddComponent<Light>();
                light.type=LightType.Spot;light.shadows=LightShadows.None;light.color=color;
                light.spotAngle=111;light.innerSpotAngle=59;light.range=distance;light.intensity=intensity;
                lamps.Add(new NereidWatchLighting03.Bounce{light=light,intensity=intensity});
            }
            Return("Containment arch sidelight",new(3.62f,2.45f,5.14f),new(.8f,.38f,6.8f),NereidPracticalBeam.WorkLightColour,13,8.8f);
            Return("Bow crossover return",new(-4.48f,1.94f,3.88f),new(-1.25f,.25f,3.2f),NereidPracticalBeam.WorkLightColour,12,8.2f);
            Return("Port tank sill reflection",new(-5.21f,1.87f,-3.35f),new(-3.35f,.12f,-.85f),NereidPracticalBeam.WorkLightColour,12,8);
            Return("Starboard tank sill reflection",new(5.27f,1.94f,.36f),new(3.33f,.12f,-2.80f),NereidPracticalBeam.WorkLightColour,12.5f,8.7f);
            Return("Aft crossover return",new(3.62f,2.00f,-7.42f),new(.20f,.3f,-7.44f),NereidPracticalBeam.WorkLightColour,13,8.3f);
            Return("Bench backplate reflection",new(4.93f,1.94f,-11.65f),new(2.17f,.34f,-9.82f),NereidPracticalBeam.WorkLightColour,13,7.8f);
            Return("Mill port cheek crosslight",new(-4.93f,2.06f,-11.78f),new(-3.21f,.83f,-14.03f),NereidPracticalBeam.WorkLightColour,17,8.25f);
            Return("Mill service sill return",new(-1.74f,1.6f,-13.9f),new(-3.88f,.17f,-11.04f),NereidPracticalBeam.WorkLightColour,11,8);
            Return("Gear room bulkhead return",new(3.54f,2.11f,-20.72f),new(.8f,.37f,-18.75f),NereidPracticalBeam.WorkLightColour,11,8.4f);
            Return("Companionway wall return",new(-3.62f,3.75f,-22.18f),new(-2.3f,3.27f,-24.1f),NereidPracticalBeam.WorkLightColour,11,7.2f);
            Return("Bridge port coaming return",new(-3.35f,6.46f,-27.61f),new(-.29f,5.08f,-26.45f),NereidPracticalBeam.WorkLightColour,13,8.4f);
            Return("Lock valve return",new(8.41f,1.75f,-12.99f),new(6.48f,.24f,-14.25f),NereidPracticalBeam.WorkLightColour,9,6);
            rig.bulkheadReturns=lamps.ToArray();
            int slots=FinishArchitecture(vessel,shader,plan);
            rig.lockDeck=Finish("Flood chamber deck",new(.19f,.245f,.249f),true,.24f,.34f,shader,plan);
            rig.lockWall=Finish("Enamel pressure chamber",new(.16f,.23f,.24f),false,.31f,.34f,shader,plan);
            Undo.RecordObject(motion.factory,"Connect physical belts, rolls and bank lamps");
            motion.factory.workingDrive=motion;
            PrefabUtility.RecordPrefabInstancePropertyModifications(motion.factory);
            EditorUtility.SetDirty(motion.factory);EditorUtility.SetDirty(rig);
            // Both sources in each gear locker and gear-room ceiling overlap in the same eye-height band.
            foreach(var lamp in vessel.GetComponentsInChildren<Light>(true))
            {
                float cap=lamp.name switch {
                    "Service deck downlight"=>8.35f,"Dressing inspection beam"=>3.2f,
                    "Swarf bench working pool"=>9.6f,"Warm main passage key"=>16f,
                    "Warm reflected working-plane fill"=>32f,"Caged luminaire downlight"=>170f,
                    "Warm overhead"=>33f,"Workshop task light"=>48f,"Aft loading room"=>46f,
                    "Inspection wash"=>8f,_=>float.PositiveInfinity};
                if(lamp.intensity<=cap)continue;
                Undo.RecordObject(lamp,"Balance overlapping station pools");
                lamp.intensity=cap;EditorUtility.SetDirty(lamp);PrefabUtility.RecordPrefabInstancePropertyModifications(lamp);
            }
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
            Debug.Log($"[WATCH 03] {slots} architectural finish slots, {lamps.Count} independent returns, at most {rig.visibleLights} visible.");
        }

        static bool IsFloor(string n) => n is "Cargo and process deck" or "Containment work floor" or "Service deck"
            or "Command deck" or "Aft crossover" or "Bow crossover" or "Port inspection aisle" or "Starboard inspection aisle"
            or "Raised sampling gallery" || n.EndsWith("observation stair",StringComparison.OrdinalIgnoreCase)
            || n.Contains("companionway tread",StringComparison.OrdinalIgnoreCase);
        static bool IsStructure(string n) => n is "Engine division" or "Chart room crown" or "Pressure sill" or "Coffer and lift well"
            or "Panoramic bridge windscreen" or "Gasketed jamb" or "Overhead chain and pump services"
            || n.Contains("pressure rib",StringComparison.OrdinalIgnoreCase) || n.Contains("pressure arch",StringComparison.OrdinalIgnoreCase)
            || n.Contains("pressure trunk",StringComparison.OrdinalIgnoreCase) || n.Contains("overhead systems")
            || n.Contains("machinery lining") || n.Contains("observation window") || n.Contains("companionway overhead")
            || n.Contains("ceiling coaming") || n.Contains("pressure fillet") || n.Contains("pressure jacket")
            || n.Contains("separation bulkhead") || n.Contains("pressure sleeve") || n.Contains("companionway frame");

        static int FinishArchitecture(Transform vessel,Shader shader,Texture2D plan)
        {
            int slots=0;
            foreach(var renderer in vessel.GetComponentsInChildren<MeshRenderer>(true))
            {
                if(!renderer.enabled || !renderer.gameObject.activeInHierarchy)continue;
                bool deck=IsFloor(renderer.name);
                if(!deck && !IsStructure(renderer.name))continue;
                var mats=renderer.sharedMaterials;
                bool changed=false;
                for(int i=0;i<mats.Length;i++)
                {
                    var mat=mats[i];
                    if(!mat || !mat.HasProperty("_BaseColor") || mat.renderQueue>=2500 || mat.IsKeywordEnabled("_EMISSION"))continue;
                    if(mat.name is not ("Matte graphite deck" or "Graphite forged frames" or "Atlantic blue pressure steel" or
                        "Petrol marine enamel" or "Ivory ceramic panels" or "Machined titanium" or "Worn machined steel"))continue;
                    bool floor=deck && (mat.name is "Matte graphite deck" or "Graphite forged frames");
                    var color=mat.GetColor("_BaseColor");
                    float metal=mat.HasProperty("_Metallic")?mat.GetFloat("_Metallic"):.24f;
                    float smooth=mat.HasProperty("_Smoothness")?mat.GetFloat("_Smoothness"):.31f;
                    mats[i]=Finish(mat.name,color,floor,floor?.25f:Mathf.Min(.62f,metal),Mathf.Clamp(smooth,.24f,.47f),shader,plan);
                    changed=true;slots++;
                }
                if(!changed)continue;
                Undo.RecordObject(renderer,"Apply compartment finish");
                renderer.sharedMaterials=mats;
                EditorUtility.SetDirty(renderer);PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            return slots;
        }

        static Material Finish(string source,Color color,bool floor,float metallic,float smooth,Shader shader,Texture2D contact)
        {
            string name=(floor?"Walking plate - ":"Pressure structure - ")+source;
            string path=Folder+"/"+name+".mat";
            var result=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(result)return result;
            result=new Material(shader){name=name};
            if(floor)color=Color.Lerp(color,new Color(.27f,.31f,.335f),.29f);
            result.SetColor("_BaseColor",color);result.SetFloat("_Metallic",metallic);result.SetFloat("_Smoothness",smooth);
            result.SetFloat("_DeckResponse",floor?1:0);result.SetFloat("_Indirect",floor?.39f:.32f);
            result.SetTexture("_ContactPlan",contact);AssetDatabase.CreateAsset(result,path);
            return result;
        }
    }
}
