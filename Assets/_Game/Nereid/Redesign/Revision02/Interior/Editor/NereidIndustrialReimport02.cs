using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static class NereidIndustrialReimport02
    {
        [Serializable] class Revision
        {
            public string fileHash;
            public string modelGuid;
            public Vector3 jaw;
            public Vector3 slidingBody;
            public string[] materials;
            public int partCount;
        }

        [Serializable] class Evidence
        {
            public bool passed;
            public Revision original;
            public Revision widerJaw;
        }

        public static void Verify()
        {
            var cmd = Environment.GetCommandLineArgs();
            int arg = Array.IndexOf(cmd, "-industrial-proof-dir");
            if (arg < 0 || arg + 1 >= cmd.Length)
                throw new ArgumentException("Supply -industrial-proof-dir with the external Blender proof directory.");
            var proof = Path.GetFullPath(cmd[arg + 1]);
            var altered = Path.Combine(proof, "After", "PressureVise.fbx");
            if (!File.Exists(altered)) throw new FileNotFoundException("Publish the changed jaw from Blender first", altered);
            const string source = NereidIndustrialInterior02.Art + "/Models/PressureVise.fbx";
            string root = "Assets/__NereidReimport_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(root));
            string dst = root + "/PressureVise.fbx";
            try
            {
                if (!AssetDatabase.CopyAsset(source, dst)) throw new IOException("Could not duplicate reference FBX");
                Refresh(dst);
                var original = Measure(dst);
                File.Copy(altered, dst, true);
                Refresh(dst);
                var changed = Measure(dst);
                var before = original.jaw;
                var after = changed.jaw;
                float stretch = Mathf.Max(after.x / before.x, after.y / before.y, after.z / before.z);
                var report = new Evidence { original = original, widerJaw = changed };
                report.passed = original.modelGuid == changed.modelGuid && original.fileHash != changed.fileHash &&
                    stretch > 1.38f && stretch < 1.58f &&
                    (original.slidingBody - changed.slidingBody).sqrMagnitude < .000001f &&
                    original.partCount >= 4 && original.partCount == changed.partCount &&
                    original.materials.Length >= 3 && original.materials.SequenceEqual(changed.materials);
                File.WriteAllText(Path.Combine(proof, "UnityReimport.json"), JsonUtility.ToJson(report, true));
                if (!report.passed) throw new InvalidDataException("Fixed-jaw geometry reimport/unchanged neighbours did not match proof.");
                Debug.Log("NEREID INDUSTRIAL REIMPORT PASS. Widened authoring axis by " + stretch.ToString("F3"));
            }
            finally { AssetDatabase.DeleteAsset(root); }
        }

        static void Refresh(string asset)
        {
            AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }

        static Revision Measure(string path)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var parts = model.GetComponentsInChildren<MeshFilter>(true);
            Vector3 Bounds(string name) => parts.Single(f => f.name == name).sharedMesh.bounds.size;
            using var digest = SHA256.Create();
            return new Revision {
                fileHash = BitConverter.ToString(digest.ComputeHash(File.ReadAllBytes(path))).Replace("-", ""),
                modelGuid = AssetDatabase.AssetPathToGUID(path),
                jaw = Bounds("FixedJaw"), slidingBody = Bounds("Sliding jaw and polished dovetail"),
                partCount = parts.Length,
                materials = model.GetComponentsInChildren<MeshRenderer>(true)
                    .SelectMany(r => r.sharedMaterials).Where(m => m).Select(AssetDatabase.GetAssetPath).Distinct().OrderBy(s=>s).ToArray()
            };
        }
    }
}
