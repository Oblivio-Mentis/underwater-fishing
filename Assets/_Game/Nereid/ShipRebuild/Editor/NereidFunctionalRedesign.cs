using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    public static partial class NereidFunctionalRedesign
    {
        const string InstanceName = "Research and separation bulkheads";
        const string Prefabs = "Assets/_Game/Nereid/ShipRebuild/Prefabs";
        const string Folder = Prefabs + "/PlayableLayout";
        const string PartitionPrefab = Folder + "/Research and separation bulkheads.prefab";
        const string Materials = "Assets/_Game/Nereid/ShipRebuild/Materials/";

        [MenuItem("RAID/NEREID Redesign/Install playable layout")]
        public static void InstallInOpenScene()
        {
            var vessel = Object.FindAnyObjectByType<NereidVessel>();
            if (!vessel) throw new InvalidOperationException("Open the NEREID vessel scene to install the layout.");
            Install(vessel.transform);
        }

        public static void Install(Transform vessel)
        {
            if (Application.isPlaying || !vessel || !vessel.gameObject.scene.IsValid())
                throw new InvalidOperationException("Select a NEREID vessel in a stopped scene.");
            var layout = vessel.GetComponentInChildren<NereidShipLayout>();
            if (!layout) throw new InvalidOperationException("The expedition room layout is missing.");
            var station = layout.GetComponentsInChildren<ShipConsole>().Single(s => s.kind == ShipConsoleKind.SkillTree);
            if (!vessel.Find(InstanceName))
            {
                var asset = PartitionAsset();
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, vessel);
                instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                Undo.RegisterCreatedObjectUndo(instance, "Install research and separation bulkheads");
                Undo.RecordObject(station.transform, "Mount research console");
                var face = Vector3.ProjectOnPlane(station.screenAnchor.forward, vessel.up);
                station.transform.rotation = Quaternion.FromToRotation(face.normalized, vessel.right) * station.transform.rotation;
                station.transform.position = vessel.TransformPoint(new Vector3(4.55f, 0, -10.25f));
                Mark(station.transform);
            }
            InstallCorridorReturns(vessel);
            InstallConveyors(vessel);
            EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
        }

        static void InstallCorridorReturns(Transform vessel)
        {
            const string returns = "Service corridor returns";
            if (vessel.Find(returns)) return;
            var root = Node(vessel, returns, Vector3.zero);
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Install service corridor returns");
            var blue = Finish("Atlantic blue pressure steel");
            var glass = Finish("Laminated observation glass");
            foreach (int side in new[] { -1, 1 })
            {
                float rear = side < 0 ? -15.86f : -12.42f;
                float x = side * 3.67f;
                Box(root, "Return plinth", new(x,.39f,rear), new(4.53f,.78f,.11f), blue);
                Box(root, "Sealed return light", new(x,1.65f,rear), new(4.53f,1.74f,.06f), glass);
                Box(root, "Return lintel", new(x,3.00f,rear), new(4.53f,.96f,.11f), blue);
                Box(root, "Hall reveal", new(side*1.65f,1.74f,-8.15f), new(.5f,3.48f,.11f), blue);
            }
        }

        static partial void InstallConveyors(Transform vessel);

        static void Mark(Object item)
        {
            EditorUtility.SetDirty(item);
            PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        }

        static GameObject PartitionAsset()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PartitionPrefab);
            if (asset) return asset;
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Prefabs, "PlayableLayout");
            var root = new GameObject(InstanceName);
            try
            {
                Bulkhead(root.transform, PassageId.Research, 1.40f, -12.42f);
                Bulkhead(root.transform, PassageId.Separation, -1.40f, -15.86f);
                BuildSleepButton(root.transform);
                var saved = PrefabUtility.SaveAsPrefabAsset(root, PartitionPrefab);
                if (!saved) throw new InvalidOperationException("Could not save room partitions.");
                return saved;
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void Bulkhead(Transform parent, PassageId id, float x, float rear)
        {
            var wall = Node(parent, id + " room bulkhead", new Vector3(x, 0, -9.94f));
            wall.localRotation = Quaternion.Euler(0, 90, 0);
            var glass = Finish("Laminated observation glass");
            var graphite = Finish("Graphite forged frames");
            var blue = Finish("Atlantic blue pressure steel");
            var key = Finish(id == PassageId.Research ? "Feed key amber" : "Process key cyan");
            const float top = 3.48f, halfOpening = 1.02f;
            void Side(float left, float right)
            {
                float middle = (left + right) * .5f, width = right - left;
                Box(wall, "Pressure sill", new(middle, .36f, 0), new(width, .72f, .13f), blue);
                Box(wall, "Observation pane", new(middle, 1.66f, 0), new(width, 1.88f, .055f), glass);
                Box(wall, "Service header", new(middle, (top + 2.60f) * .5f, 0), new(width, top - 2.60f, .13f), blue);
                foreach (float jamb in new[] {left, right})
                    Box(wall, "Gasketed jamb", new(jamb, top * .5f, 0), new(.09f, top, .17f), graphite);
            }
            Side(-1.85f, -halfOpening);
            Side(halfOpening, -9.94f - rear);
            Box(wall, "Sliding door rail", new(0, 2.97f, 0), new(2.08f, 1.02f, .23f), graphite);
            var door = wall.gameObject.AddComponent<NereidPassageDoor>();
            door.passage = id;
            door.stroke = halfOpening + .02f;
            door.approachDistance = 1.36f;
            door.openingSeconds = .48f;
            door.closingSeconds = .92f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var leaf = Node(wall, sign < 0 ? "Forward sliding leaf" : "Aft sliding leaf",
                    new(sign * halfOpening * .5f, 0, .092f));
                var seal = leaf.gameObject.AddComponent<BoxCollider>();
                seal.center = new(0, 1.23f, 0);
                seal.size = new(halfOpening, 2.46f, .075f);
                Box(leaf, "Sliding laminated light", new(0, 1.44f, 0), new(halfOpening - .09f, 1.64f, .046f), glass, false);
                Box(leaf, "Armoured kickplate", new(0, .31f, 0), new(halfOpening, .62f, .08f), blue, false);
                Box(leaf, "Upper carriage", new(0, 2.36f, 0), new(halfOpening, .2f, .08f), graphite, false);
                Box(leaf, "Leading edge", new(-sign * (halfOpening - .055f) * .5f, 1.23f, 0), new(.055f, 2.46f, .09f), graphite, false);
                Box(leaf, "Interlock stripe", new(0, .69f, 0), new(halfOpening, .035f, .071f), key, false);
                if (sign < 0) { door.portLeaf = leaf; door.portSeal = seal; }
                else { door.starboardLeaf = leaf; door.starboardSeal = seal; }
            }
        }

        public static void InstallRestSwitch()
        {
            using var prefab = new PrefabUtility.EditPrefabContentsScope(PartitionPrefab);
            var station = prefab.prefabContentsRoot.GetComponentsInChildren<ShipConsole>(true)
                .Single(s => s.kind == ShipConsoleKind.Sleep);
            NereidDispatchAuthoring.FitRestKey(station);
        }

        static void BuildSleepButton(Transform root)
        {
            var button = Node(root, "Crew rest request", new(4.54f, 0, -11.77f));
            button.localRotation = Quaternion.Euler(0, 90, 0);
            var graphite = Finish("Graphite forged frames");
            var steel = Finish("Atlantic blue pressure steel");
            var amber = Finish("Feed key amber");
            Box(button, "Plinth", new(0, .054f, .12f), new(.55f, .108f, .47f), graphite);
            Box(button, "Service pedestal", new(0, .47f, .12f), new(.31f, .84f, .27f), steel);
            Box(button, "Protected switch case", new(0, .87f, .05f), new(.50f, .29f, .21f), graphite);
            var key = Box(button, "Rest key", new(0, .85f, -.09f), new(.22f, .115f, .08f), amber);
            var label = Node(button, "Switch engraving", new(0, 1.0f, -.059f));
            var lettering = label.gameObject.AddComponent<TextMeshPro>();
            lettering.text = "СОН";
            lettering.fontSize = 1;
            lettering.alignment = TextAlignmentOptions.Center;
            lettering.rectTransform.sizeDelta = new(.46f, .13f);
            lettering.color = new Color(.86f,.91f,.84f);
            var station = button.gameObject.AddComponent<ShipConsole>();
            station.kind = ShipConsoleKind.Sleep;
            station.screenAnchor = key;
            NereidDispatchAuthoring.FitRestKey(station);
        }

        static Material Finish(string name)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Materials + name + ".mat");
            if (!mat) throw new InvalidOperationException("Missing NEREID finish: " + name);
            return mat;
        }

        static Transform Node(Transform parent, string name, Vector3 position)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            node.localPosition = position;
            return node;
        }

        static Transform Box(Transform parent, string name, Vector3 position, Vector3 size, Material finish, bool solid = true)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.SetParent(parent, false);
            block.transform.localPosition = position;
            block.transform.localScale = size;
            block.GetComponent<Renderer>().sharedMaterial = finish;
            if (!solid) Object.DestroyImmediate(block.GetComponent<Collider>());
            return block.transform;
        }
    }
}
