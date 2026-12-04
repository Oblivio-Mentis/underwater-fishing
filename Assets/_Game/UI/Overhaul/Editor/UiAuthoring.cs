using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace Raid.UI.Editor
{
    public static class UiAuthoring
    {
        public const string ScenePath="Assets/_Game/Scenes/InterfaceVerticalSlice.unity";
        [MenuItem("RAID/011/Install UI in separate NEREID scene")]
        public static void Install()
        {
            if(EditorApplication.isPlaying)throw new System.InvalidOperationException("Stop Play before authoring");
            if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)throw new System.InvalidOperationException("Save current scene before switching");
            var scene=EditorSceneManager.OpenScene(System.IO.File.Exists(ScenePath)?ScenePath:"Assets/_Game/Scenes/VisualVerticalSlice.unity");
            if(scene.path!=ScenePath)EditorSceneManager.SaveScene(scene,ScenePath);
            JuraFontAuthoring.Install();
            var session=Object.FindAnyObjectByType<RaidSession>();
            if(session!=null && session.menuCamera!=null)
            {
                session.menuCamera.cullingMask = 0;
                session.menuCamera.clearFlags = CameraClearFlags.SolidColor;
            }
            EditorSceneManager.SaveScene(scene,ScenePath);AssetDatabase.SaveAssets();
            UiPrefabAuthoring.BuildAll();
            Debug.Log("[RAID011] Separate interface scene saved; NEREID assets, SceneIds and colliders retained.");
        }
    }
}
