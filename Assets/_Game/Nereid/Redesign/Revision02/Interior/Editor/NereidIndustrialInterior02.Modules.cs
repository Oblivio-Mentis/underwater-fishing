using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    /// <summary>Editor-only installation. Each imported casting, its prefab, and scene placement stay independently editable.</summary>
    public static partial class NereidIndustrialInterior02
    {
        public const string Art = "Assets/_Game/Nereid/Redesign/Revision02/Interior";
        const string Modules = Art + "/Prefabs/";
        static readonly string[] Names = {
            "BenchLoadRecorder", "CableRace", "CalibrationBench", "ContainmentQuadrant", "CourseRepeater", "DeckSill", "DoggedHatch", "GraftTrunnion",
            "GuardLamp", "HarpoonFieldstrip", "HelmWing", "MonitorCoaming", "PartsLocker", "PilotSeat",
            "PressureBay", "PressureDial", "PressureVise", "ServiceDeck", "SoundingRepeater", "SplitSaddle", "TankPrism", "VaultHaunch"
        };

        [MenuItem("NEREID/Redesign/Bake missing industrial module prefabs")]
        public static void BakeModules()
        {
            foreach (string name in Names)
            {
                string dst = Modules + name + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(dst)) continue;
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(Art + "/Models/" + name + ".fbx");
                if (!model) throw new FileNotFoundException("Missing imported NEREID module", name);
                var wrapper = new GameObject(name);
                try
                {
                    var nested = ((GameObject)PrefabUtility.InstantiatePrefab(model, wrapper.transform)).transform;
                    Transform Datum(string key) => nested.GetComponentsInChildren<Transform>(true)
                        .Single(t => t.name == name + "_" + key);
                    Vector3 origin = Datum("Origin").position;
                    Vector3 front = Datum("FaceDatum").position - origin;
                    Vector3 up = Datum("UpDatum").position - origin;
                    if (front.sqrMagnitude < .000001f || up.sqrMagnitude < .000001f)
                        throw new InvalidDataException("Degenerate FBX datums for " + name);
                    nested.localRotation = Quaternion.LookRotation(Vector3.back, Vector3.up) *
                        Quaternion.Inverse(Quaternion.LookRotation(front, up)) * nested.localRotation;
                    nested.localScale *= .25f / up.magnitude;
                    nested.localPosition -= wrapper.transform.InverseTransformPoint(Datum("Origin").position);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(nested);
                    if (!PrefabUtility.SaveAsPrefabAsset(wrapper, dst))
                        throw new IOException("Could not save " + dst);
                }
                finally { Object.DestroyImmediate(wrapper); }
            }
        }

    }
}
