using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid.Editor
{
    public static class NereidExteriorInstall
    {
        const string ArtDirectory = "Assets/_Game/Nereid/Redesign/Exterior";
        const string Art = ArtDirectory + "/Nereid pressure works.prefab";
        const string FarMesh = ArtDirectory + "/Nereid outer works distance mesh.asset";
        const string Hull = "Assets/_Game/Nereid/ShipRebuild/Prefabs/Hull/PressureHull.prefab";
        const string OldEnvelope = "Assets/_Game/Nereid/ShipRebuild/OceanEnvelope/NereidOceanEnvelope.prefab";
        const string Font = "Assets/_Game/UI/Overhaul/Fonts/PTSans-SDF.asset";
        const string MantleProxies = ArtDirectory + "/Editor/Mantle distance proxies.asset";
        const string MantlePrefix = "Outer mantle lobe ";
        const string FarObject = "Distant silhouette";

        [MenuItem("RAID/NEREID/Exterior/Install twin-keel pressure works")]
        public static void Install()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode before installing the hull.");
            var artAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Art);
            if (!artAsset) throw new FileNotFoundException("NEREID exterior prefab missing.", Art);
            var hullAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Hull);
            if (!hullAsset) throw new FileNotFoundException("Pressure hull prefab missing.", Hull);
            bool attached = FindMount(hullAsset.transform, Art) != null;
            if (!artAsset.GetComponent<LODGroup>())
            {
                using var source = new PrefabUtility.EditPrefabContentsScope(Art);
                var root = source.prefabContentsRoot;
                AddMarking(root, "Port", -1);
                AddMarking(root, "Starboard", 1);
                BakeDistanceMesh(root);
            }
            if (attached) return;
            artAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Art);
            using (var module = new PrefabUtility.EditPrefabContentsScope(Hull))
            {
                var hull = module.prefabContentsRoot;
                var skin = FindMount(hull.transform, OldEnvelope);
                if (!skin) throw new InvalidOperationException("NereidOceanEnvelope is missing from PressureHull.");
                var art = (GameObject)PrefabUtility.InstantiatePrefab(artAsset, hull.transform);
                art.transform.SetLocalPositionAndRotation(skin.localPosition, skin.localRotation);
                art.transform.localScale = skin.localScale;
                // Retire three visual overlays. Old pressure surfaces, lights, drive rotors and colliders stay in service.
                foreach (var name in new[] {"Port enamel designation", "Starboard enamel designation", "Folded command sensor blade"})
                {
                    var ornament = skin.Find(name);
                    if (!ornament) continue;
                    var renderer = ornament.GetComponent<Renderer>();
                    if (!renderer) continue;
                    renderer.enabled = false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
            }
        }

        static Transform FindMount(Transform hull, string prefab)
        {
            foreach (Transform child in hull)
                if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(child.gameObject) == prefab) return child;
            return null;
        }

        static void AddMarking(GameObject root, string side, int direction)
        {
            var socket = root.transform.Find("Hull markings/" + side + " registration");
            if (!socket || socket.GetComponentInChildren<TMP_Text>(true)) return;
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Font);
            if (!font) throw new FileNotFoundException("Dock registration typeface missing.", Font);
            var plate = new GameObject("Painted registration", typeof(TextMeshPro));
            plate.transform.SetParent(socket, false);
            plate.transform.localRotation = Quaternion.LookRotation(Vector3.left * direction, Vector3.up);
            var label = plate.GetComponent<TextMeshPro>();
            label.font = font;
            label.fontSharedMaterial = font.material;
            label.text = "NEREID";
            label.fontStyle = FontStyles.Bold;
            label.fontSize = 10.5f;
            label.characterSpacing = 7;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.color = new Color32(231, 212, 158, 255);
            label.rectTransform.sizeDelta = new Vector2(7, 2.02f);
        }

        [MenuItem("RAID/NEREID/Exterior/Rebake distant silhouette after art edits")]
        static void UpdateDistanceMesh()
        {
            if (Application.isPlaying) return;
            if (!EditorUtility.DisplayDialog("NEREID exterior", "Replace the distant silhouette with the current pressure works meshes and materials?", "Rebake", "Cancel")) return;
            RebakeDistanceMesh();
        }

        public static void RebakeDistanceMesh()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode before rebaking the exterior.");
            using var edited = new PrefabUtility.EditPrefabContentsScope(Art);
            BakeDistanceMesh(edited.prefabContentsRoot);
        }

        internal static void BakeDistanceMesh(GameObject root)
        {
            var previous = root.transform.Find(FarObject);
            var proxies = AssetDatabase.LoadAssetAtPath<Mesh>(MantleProxies);
            if (!proxies || proxies.subMeshCount != 6) throw new InvalidDataException("Missing six authored exterior mantle distance proxies.");
            var close = new List<Renderer>();
            var ordered = new List<Material>();
            var buckets = new Dictionary<Material, List<CombineInstance>>();
            var toRoot = root.transform.worldToLocalMatrix;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.transform == previous || filter.GetComponent<TMP_Text>()) continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                var mesh = filter.sharedMesh;
                if (!mesh || !renderer || !renderer.enabled) continue;
                GameObjectUtility.SetStaticEditorFlags(filter.gameObject,
                    GameObjectUtility.GetStaticEditorFlags(filter.gameObject) | StaticEditorFlags.BatchingStatic);
                close.Add(renderer);
                var mats = renderer.sharedMaterials;
                for (int i = 0; i < mesh.subMeshCount && i < mats.Length; i++)
                {
                    var mat = mats[i];
                    if (!mat) continue;
                    if (!buckets.TryGetValue(mat, out var elements))
                    {
                        buckets.Add(mat, elements = new List<CombineInstance>());
                        ordered.Add(mat);
                    }
                    bool mantle = mesh.name.StartsWith(MantlePrefix, StringComparison.Ordinal);
                    int section = i;
                    if (mantle)
                    {
                        if (mesh.subMeshCount != 1 || !int.TryParse(mesh.name.Substring(MantlePrefix.Length), out int lobe) || lobe < 1 || lobe > 6)
                            throw new InvalidDataException("Invalid mantle mesh for the distance bake: " + mesh.name);
                        section = lobe - 1;
                    }
                    elements.Add(new CombineInstance {mesh = mantle ? proxies : mesh, subMeshIndex = section, transform = toRoot * filter.transform.localToWorldMatrix});
                }
            }
            var submeshes = new List<CombineInstance>();
            var temporary = new List<Mesh>();
            try
            {
                foreach (var mat in ordered)
                {
                    var mesh = new Mesh {indexFormat = IndexFormat.UInt32};
                    temporary.Add(mesh);
                    mesh.CombineMeshes(buckets[mat].ToArray(), true, true);
                    submeshes.Add(new CombineInstance {mesh = mesh, transform = Matrix4x4.identity});
                }
                var combined = AssetDatabase.LoadAssetAtPath<Mesh>(FarMesh);
                bool create = !combined;
                if (create) combined = new Mesh {name = "Nereid distant pressure works"};
                combined.indexFormat = IndexFormat.UInt32;
                combined.CombineMeshes(submeshes.ToArray(), false, false);
                if (create) AssetDatabase.CreateAsset(combined, FarMesh);
                else EditorUtility.SetDirty(combined);
                var go = previous ? previous.gameObject : new GameObject(FarObject, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root.transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = combined;
                var far = go.GetComponent<MeshRenderer>();
                far.sharedMaterials = ordered.ToArray();
                var group = root.GetComponent<LODGroup>();
                if (!group) group = root.AddComponent<LODGroup>();
                group.SetLODs(new[] {new LOD(.70f, close.ToArray()), new LOD(.003f, new Renderer[] {far})});
                group.RecalculateBounds();
                AssetDatabase.SaveAssets();
            }
            finally
            {
                foreach (var mesh in temporary) UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }
}
