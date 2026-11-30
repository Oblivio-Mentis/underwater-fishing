using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static class NereidRefitInspection
    {
        const string Art = "Assets/_Game/Nereid/Redesign/";
        static readonly string[] Roots = { Art + "Revision02", Art + "Exterior" };

        public static void Verify()
        {
            EditorSceneManager.OpenScene(NereidReviewInspection.SceneFile);
            var ship = UnityEngine.Object.FindAnyObjectByType<NereidVessel>();
            if (!ship) throw new InvalidDataException("NEREID vessel is missing");
            NereidFunctionalRedesign.ValidateInstalled(ship.transform);
            NereidPressureRefit.Validate(ship);

            var paths = AssetDatabase.FindAssets("t:GameObject", Roots)
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)).Distinct().ToArray();
            var errors = new List<string>();
            int meshes = 0, materials = 0, scripts = 0;
            foreach (var path in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab) { errors.Add(path); continue; }
                foreach (var node in prefab.GetComponentsInChildren<Transform>(true))
                {
                    string context = path + " / " + node.name;
                    foreach (var component in node.GetComponents<Component>())
                    {
                        if (!component) { errors.Add(context + " has a missing script"); continue; }
                        if (component is MeshFilter filter)
                        {
                            if (!filter.sharedMesh) errors.Add(context + " has a missing mesh");
                            meshes++;
                        }
                        if (component is Renderer renderer)
                            foreach (var mat in renderer.sharedMaterials)
                            {
                                if (!mat || !mat.shader || mat.shader.name == "Hidden/InternalErrorShader" ||
                                    ShaderUtil.ShaderHasError(mat.shader)) errors.Add(context + " has a broken material or shader");
                                materials++;
                            }
                        if (component is MonoBehaviour script)
                        {
                            scripts++;
                            var property = new SerializedObject(script).GetIterator();
                            while (property.NextVisible(true))
                                if (property.propertyType == SerializedPropertyType.ObjectReference &&
                                    !property.objectReferenceValue && property.objectReferenceEntityIdValue != default)
                                    errors.Add(context + " / " + property.propertyPath);
                        }
                    }
                }
            }
            foreach (var source in new[] { "ExpeditionDiver", "ExpeditionSleeves" })
            {
                string model = "Assets/_Game/Factory/Diver/" + source + ".fbx";
                int shaded = 0, vertices = 0, peak = 0;
                foreach (var mesh in AssetDatabase.LoadAllAssetsAtPath(model).OfType<Mesh>())
                {
                    var colors = mesh.colors32;
                    foreach (var c in colors)
                    {
                        if (c.g > 24) shaded++;
                        vertices++;
                        peak = Mathf.Max(peak, c.g);
                    }
                }
                if (shaded < 30 || peak < 64) errors.Add("Missing baked glove shading in " + model);
                Debug.Log($"NEREID_SUIT_CAVITY source={source} vertices={vertices} recessed={shaded} peak={peak}");
            }
            foreach (var node in ship.GetComponentsInChildren<Transform>(true))
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(node.gameObject) > 0)
                    errors.Add("Missing scene script on " + node.name);
            if (paths.Length == 0 || errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
            Debug.Log($"NEREID_REFIT_INSPECTION passed prefabs={paths.Length} meshFilters={meshes} materialSlots={materials} scripts={scripts}");
        }
    }
}
