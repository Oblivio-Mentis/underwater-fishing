using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    internal static class ServiceDeckRefit
    {
        public static void VerifySavedScene()
        {
            EditorSceneManager.OpenScene("Assets/_Game/Scenes/InterfaceVerticalSlice.unity");
            var ship = UnityEngine.Object.FindFirstObjectByType<NereidVessel>().transform;
            ServiceDeckPassages.Validate(ship);
            NereidFunctionalRedesign.ValidateInstalled(ship);
        }

        public static void Bake()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Game/Scenes/InterfaceVerticalSlice.unity");
            var ship = UnityEngine.Object.FindFirstObjectByType<NereidVessel>().transform;
            ServiceDeckPassages.Apply(ship);
            ServiceDeckGlazing.Apply(ship);
            ServiceDeckOutfit.Apply(ship);
            ServiceDeckMill.Apply(ship);
            ServiceDeckPassages.Validate(ship);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save service deck.");
            AssetDatabase.SaveAssets();
        }
    }
}
