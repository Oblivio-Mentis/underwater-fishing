using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Raid.Editor
{
    public static class FoundationSceneCheck
    {
        [Serializable] sealed class Inventory
        {
            public string scene;
            public int objects, renderers, materialSlots;
            public List<string> missingScripts = new();
            public List<string> missingMaterials = new();
        }

        // Read-only inventory. Preserve the object path so a run can be compared to main.
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int arg = Array.IndexOf(args, "-raid-scene-inventory");
            if (arg < 0 || arg + 1 >= args.Length) throw new ArgumentException("Supply -raid-scene-inventory <output.json>.");
            var scene = EditorSceneManager.OpenScene("Assets/_Game/Scenes/InterfaceVerticalSlice.unity");
            var inventory = new Inventory { scene = scene.path };
            foreach (var root in scene.GetRootGameObjects())
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
            {
                inventory.objects++;
                string path = AnimationUtility.CalculateTransformPath(node, null);
                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(node.gameObject);
                if (missing > 0) inventory.missingScripts.Add(path + " (" + missing + ")");
                foreach (var renderer in node.GetComponents<Renderer>())
                {
                    inventory.renderers++;
                    var materials = renderer.sharedMaterials;
                    inventory.materialSlots += materials.Length;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        var material = materials[i];
                        if (!material || !material.shader || material.shader.name == "Hidden/InternalErrorShader")
                            inventory.missingMaterials.Add(path + " [" + i + "]");
                    }
                }
            }
            File.WriteAllText(Path.GetFullPath(args[arg + 1]), JsonUtility.ToJson(inventory, true));
        }
    }
}
