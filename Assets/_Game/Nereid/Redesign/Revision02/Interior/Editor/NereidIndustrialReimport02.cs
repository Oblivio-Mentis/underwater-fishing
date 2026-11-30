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
                bool images = Array.IndexOf(cmd, "-industrial-proof-images") >= 0;
                if (images) Photograph(dst, Path.Combine(proof, "UnityJawBefore.png"));
                File.Copy(altered, dst, true);
                Refresh(dst);
                var changed = Measure(dst);
                if (images) Photograph(dst, Path.Combine(proof, "UnityJawAfter.png"));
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


        static void Photograph(string asset, string file)
        {
            var preview = new PreviewRenderUtility();
            Texture2D image = null;
            bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                var vise = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(asset));
                preview.AddSingleGO(vise);
                var bounds = vise.GetComponentsInChildren<MeshRenderer>().Select(r => r.bounds)
                    .Aggregate((a, b) => { a.Encapsulate(b); return a; });
                var camera = preview.camera;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.13f, .17f, .18f);
                camera.orthographic = true;
                camera.orthographicSize = .27f;
                camera.transform.position = bounds.center + new Vector3(.61f, .45f, -.92f);
                camera.transform.LookAt(bounds.center);
                camera.nearClipPlane = .02f;
                camera.farClipPlane = 4;
                preview.ambientColor = new Color(.45f, .49f, .51f);
                preview.lights[0].transform.rotation = Quaternion.Euler(33, -27, 0);
                preview.lights[0].intensity = .93f;
                preview.lights[0].color = new Color(1, .9f, .77f);
                preview.lights[1].transform.rotation = Quaternion.Euler(43, 138, 0);
                preview.lights[1].intensity = .64f;
                preview.lights[1].color = new Color(.72f, .89f, 1);
                // Warm the preview camera and its actual URP material variants on the first asset too.
                for (int frame = 0; frame < 2; ++frame)
                {
                    if (image) UnityEngine.Object.DestroyImmediate(image);
                    preview.BeginStaticPreview(new Rect(0, 0, 1000, 670));
                    preview.Render(true);
                    image = preview.EndStaticPreview();
                }
                File.WriteAllBytes(file, image.EncodeToPNG());
            }
            finally
            {
                if (image) UnityEngine.Object.DestroyImmediate(image);
                ShaderUtil.allowAsyncCompilation = asyncCompilation;
                preview.Cleanup();
            }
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
