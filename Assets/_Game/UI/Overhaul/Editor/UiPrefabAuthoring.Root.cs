using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Raid.UI.Editor
{
    public static partial class UiPrefabAuthoring
    {
        static void BuildRoot(GameObject hudPrefab, GameObject menuPrefab, GameObject terminalPrefab, GameObject skillPrefab,
            GameObject cargoPrefab, GameObject confirmationPrefab, GameObject receiptPrefab, UiAudioController audio)
        {
            var root = new GameObject("RAID UI Root");
            var view = root.AddComponent<UiRoot>();
            view.font = font;
            view.overlayCanvas = MakeCanvas(root.transform, "Overlay Canvas", 100);
            view.overlayCanvas.gameObject.AddComponent<GraphicRaycaster>();
            view.hudCanvas = MakeCanvas(root.transform, "HUD Canvas", 95);
            view.receiptCanvas = MakeCanvas(root.transform, "Receipt Canvas", 120);
            view.hud = Nested<HudView>(hudPrefab, view.hudCanvas.transform, "HUD");
            view.menu = Nested<MenuView>(menuPrefab, view.overlayCanvas.transform, "Menu");
            view.terminal = Nested<TerminalView>(terminalPrefab, view.overlayCanvas.transform, "Terminal");
            view.skills = Nested<SkillTreeView>(skillPrefab, view.overlayCanvas.transform, "Skill Tree");
            view.cargo = Nested<CargoView>(cargoPrefab, view.overlayCanvas.transform, "Cargo");
            view.confirmationView = Nested<UiConfirmationView>(confirmationPrefab, view.overlayCanvas.transform, "Confirmation");
            view.processingReceipt = Nested<ProcessingReceiptHud>(receiptPrefab, view.receiptCanvas.transform, "Processing Receipt");
            var shade = Panel(view.overlayCanvas.transform, "Menu shade", new Color(.012f, .027f, .031f, .72f), Vector2.zero, Board);
            shade.rectTransform.SetAsFirstSibling();
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;
            shade.rectTransform.offsetMin = shade.rectTransform.offsetMax = Vector2.zero;
            view.shadeImage = shade;
            var toast = Panel(view.overlayCanvas.transform, "System notification", PanelTint, Vector2.zero, new Vector2(1080, 42));
            Anchor(toast.rectTransform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -4), new Vector2(1080, 42));
            view.toastPanel = toast;
            view.toastText = Text(toast.transform, "Message", "", 20, TextColor, Vector2.zero, new Vector2(1040, 36), TextAlignmentOptions.Center);
            toast.gameObject.AddComponent<UiSoundFeedback>();
            view.pendingText = Text(view.overlayCanvas.transform, "Server acknowledgement", "", 20, Cyan, Vector2.zero, new Vector2(750, 34), TextAlignmentOptions.Center);
            Anchor(view.pendingText.rectTransform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 22), new Vector2(750, 34));
            audio.transform.SetParent(root.transform, false);
            view.audio = audio;
            var prefab = Save(root, "UiRoot");
            InstallInScene(prefab);
        }

        static void InstallInScene(GameObject prefab)
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != UiAuthoring.ScenePath)
            {
                if (scene.isDirty) throw new System.InvalidOperationException("Save the unrelated active scene before installing UI");
                scene = EditorSceneManager.OpenScene(UiAuthoring.ScenePath, OpenSceneMode.Single);
            }
            foreach (var sceneRoot in scene.GetRootGameObjects())
            {
                var existing = sceneRoot.GetComponent<UiRoot>();
                if (existing && PrefabUtility.GetCorrespondingObjectFromSource(sceneRoot) == prefab) return;
            }
            UiRoot previous = null;
            foreach (var sceneRoot in scene.GetRootGameObjects())
                if (sceneRoot.TryGetComponent(out previous)) break;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.name = "RAID UI Root";
            if (previous)
            {
                instance.transform.SetSiblingIndex(previous.transform.GetSiblingIndex());
                Object.DestroyImmediate(previous.gameObject);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
