using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static class NereidPressureRefit
    {
        const string Source = "Assets/_Game/Nereid/Redesign/Revision02/Pressure/";
        const string Palette = "Assets/_Game/Nereid/Generated/Equipment/Materials/";
        const string Rubber = "Assets/_Game/Nereid/Generated/Nereid_Rubber.mat";

        static GameObject Casting(string name)
        {
            var path = Source + name + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab) return prefab;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Source + name + ".fbx");
            if (!model) throw new InvalidOperationException("Missing ballast model " + name);
            var root = new GameObject(name);
            try
            {
                var imported = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                imported.name = "Cast body and service fittings";
                foreach (var renderer in imported.GetComponentsInChildren<MeshRenderer>())
                {
                    var finishes = renderer.sharedMaterials.Select(material =>
                    {
                        string asset = material.name switch {
                            "Blue enamel" => Palette + "Pressure enamel.mat",
                            "Graphite casting" => Palette + "Gunmetal frames.mat",
                            "Bronze" => Palette + "Muted equipment ochre.mat",
                            "Machined edge" => Palette + "Worn machined steel.mat",
                            "Seal" => Rubber,
                            _ => throw new InvalidOperationException("Unknown ballast finish " + material.name)
                        };
                        return AssetDatabase.LoadAssetAtPath<Material>(asset) ?? throw new InvalidOperationException(asset);
                    }).ToArray();
                    renderer.sharedMaterials = finishes;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static Transform Mount(Transform parent,string label,Vector3 position)
        {
            var found = parent.Find(label);
            if (found) return found;
            var asset = Casting(label);
            var mount = ((GameObject)PrefabUtility.InstantiatePrefab(asset,parent)).transform;
            mount.name = label;
            mount.SetLocalPositionAndRotation(position, Quaternion.FromToRotation(Vector3.up,Vector3.back));
            return mount;
        }

        public static void Install(NereidVessel vessel)
        {
            var doors = vessel.GetComponentInChildren<NereidPressureDoors>(true);
            if (!doors) throw new InvalidOperationException("Missing authored pressure chamber");
            if (!doors.floodOutlet) doors.floodOutlet = Mount(doors.transform,"Fill diffuser",PressureTransferFlow.DefaultOutlet);
            if (!doors.drainIntake) doors.drainIntake = Mount(doors.transform,"Drain strainer",PressureTransferFlow.DefaultIntake);
            PrefabUtility.RecordPrefabInstancePropertyModifications(doors);
            EditorUtility.SetDirty(doors);
            if (!vessel.jaws)
            {
                var anchor = new GameObject("Kraken mouth / swallow volume");
                anchor.transform.SetParent(vessel.transform,false);
                anchor.transform.localPosition = NereidJawVolume.LegacyCenter;
                vessel.jaws = anchor.AddComponent<NereidJawVolume>();
                EditorUtility.SetDirty(vessel);
                PrefabUtility.RecordPrefabInstancePropertyModifications(vessel);
            }
            EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
        }

        public static void Validate(NereidVessel vessel)
        {
            var doors = vessel.GetComponentInChildren<NereidPressureDoors>();
            foreach (var mount in new[] { doors.floodOutlet, doors.drainIntake })
            {
                if (!mount || mount.GetComponentsInChildren<MeshRenderer>().Length < 12)
                    throw new InvalidOperationException("Incomplete ballast casting");
                var renderers=mount.GetComponentsInChildren<MeshRenderer>();
                var bounds=renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                if (bounds.size.magnitude < .5f || bounds.size.magnitude > 2.4f)
                    throw new InvalidOperationException("Imported ballast size " + bounds.size);
            }
            if (!vessel.jaws) throw new InvalidOperationException("Missing designer mouth anchor");
            // Check the centre, both open ends and lateral limits in the anchor's own space.
            var jaw=vessel.jaws;
            if (!jaw.Contains(jaw.transform.position) ||
                jaw.Contains(jaw.transform.TransformPoint(Vector3.forward*jaw.radii.z*1.02f)) ||
                jaw.Contains(jaw.transform.TransformPoint(Vector3.right*jaw.radii.x*1.02f)))
                throw new InvalidOperationException("Mouth volume has invalid extent");
        }
    }
}
