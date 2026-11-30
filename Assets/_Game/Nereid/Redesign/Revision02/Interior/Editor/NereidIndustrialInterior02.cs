using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    /// <summary>Editor-only installation. Each imported casting, its prefab, and scene placement stay independently editable.</summary>
    public static partial class NereidIndustrialInterior02
    {
        const string RootName = "NEREID | Industrial outfitting 02";

        public static Transform Install(Transform vessel)
        {
            if (!vessel || !vessel.GetComponent<NereidVessel>() || !vessel.gameObject.scene.IsValid() || Application.isPlaying)
                throw new InvalidOperationException("Industrial outfitting requires the stopped Nereid vessel scene.");
            BakeModules();
            var existing = vessel.Find(RootName);
            if (existing)
            {
                MountFrames(vessel, existing);
                InstallWatchStations(vessel, existing);
                return existing;
            }
            var root = Group(vessel, RootName);
            var hall = Group(root, "01 Containment and specimen gallery");
            var shop = Group(root, "02 Harpoon fitting shop");
            var bridge = Group(root, "03 Navigation bridge");
            Hall(hall);
            FittingShop(shop);
            Bridge(bridge);
            foreach (var station in vessel.GetComponentsInChildren<ShipConsole>(false))
            {
                if (station.isActiveAndEnabled && station.IsMonitor && station.screenAnchor)
                    FrameScreen(station, station.kind == ShipConsoleKind.Depths ? bridge :
                        station.kind == ShipConsoleKind.SkillTree ? shop : hall);
                else if (station.isActiveAndEnabled && station.kind == ShipConsoleKind.Sleep && station.screenAnchor &&
                    station.screenAnchor.TryGetComponent<BoxCollider>(out var face))
                    FrameSwitch(station, face, shop);
            }
            RetireLegacySurfaces(vessel);
            MountFrames(vessel, root);
            InstallWatchStations(vessel, root);
            EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
            return root;
        }

        static void MountFrames(Transform vessel, Transform root)
        {
            // The display carrier can be raised or tilted by an artist. The guard follows
            // the same physical face and keeps its world-space dimensions during installation.
            foreach (var station in vessel.GetComponentsInChildren<ShipConsole>(false))
            {
                if (!station.screenAnchor || (!station.IsMonitor && station.kind != ShipConsoleKind.Sleep)) continue;
                string label = station.IsMonitor ? station.kind + " | display seal" : "Sleep request | guarded operating face";
                if (station.screenAnchor.Find(label)) continue;
                foreach (Transform room in root)
                {
                    var bezel = room.Find(label);
                    if (!bezel) continue;
                    Undo.SetTransformParent(bezel, station.screenAnchor, "Seat instrument coaming");
                    PrefabUtility.RecordPrefabInstancePropertyModifications(bezel);
                    EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
                    break;
                }
            }
        }

        static Transform Group(Transform parent, string name)
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static Transform Place(Transform parent, string model, string name, Vector3 point, Vector3 euler = default, Vector3 size = default)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Modules + model + ".prefab");
            if (!prefab) throw new FileNotFoundException("Missing NEREID cast prefab", model);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            var t = go.transform;
            t.localPosition = point;
            t.localRotation = Quaternion.Euler(euler);
            t.localScale = size == default ? Vector3.one : size;
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go);
            return t;
        }

        static Light WorkingLight(Transform room, string name, Vector3 origin, Vector3 target, Color tint, float intensity, float range, float spread)
        {
            var lamp = Group(room, name);
            lamp.localPosition = origin;
            lamp.localRotation = Quaternion.LookRotation(target - origin);
            var light = lamp.gameObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = tint;
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = spread;
            light.innerSpotAngle = spread * .56f;
            light.shadows = LightShadows.None;
            return light;
        }

        static void FrameScreen(ShipConsole station, Transform room)
        {
            var face = station.screenAnchor;
            var bezel = Place(room, "MonitorCoaming", station.kind + " | display seal", Vector3.zero);
            Fit(bezel, face.position, face.rotation, station.DisplaySize, room);
            bezel.position += face.forward * .012f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(bezel);
            if (station.kind == ShipConsoleKind.Depths) return;

            // Keep reference drawers within arm’s reach of the screen. Their depth and height
            // follow the standing console; the working face and the centre approach stay clear.
            var back = Vector3.ProjectOnPlane(face.forward, room.up).normalized;
            var right = Vector3.Cross(room.up, back);
            float hand = station.kind == ShipConsoleKind.SkillTree ? 1 : -1;
            var origin = station.transform.position + right * (hand * (station.DisplaySize.x * .50f + .41f)) + back * .13f;
            var cabinet = Place(room, "PartsLocker", station.kind + " | instrument-side reference drawers",
                room.InverseTransformPoint(origin), default, new(.79f, .63f, .86f));
            cabinet.rotation = Quaternion.LookRotation(back, room.up);
            PrefabUtility.RecordPrefabInstancePropertyModifications(cabinet);
            Obstacle(cabinet, new(0, .68f, 0), new(.62f, 1.36f, .52f));
        }

        static void Fit(Transform bezel, Vector3 point, Quaternion rotation, Vector2 size, Transform room)
        {
            bezel.SetPositionAndRotation(point, rotation);
            var s = room.lossyScale;
            bezel.localScale = new Vector3(size.x / Mathf.Abs(s.x), size.y / Mathf.Abs(s.y), .35f / Mathf.Abs(s.z));
        }

        static void FrameSwitch(ShipConsole station, BoxCollider face, Transform room)
        {
            var anchor = station.screenAnchor;
            var bezel = Place(room, "MonitorCoaming", "Sleep request | guarded operating face", Vector3.zero);
            var s = face.transform.lossyScale;
            var dimensions = new Vector2(Mathf.Abs(face.size.x * s.x), Mathf.Abs(face.size.y * s.y));
            Fit(bezel, face.transform.TransformPoint(face.center) + anchor.forward * .025f, anchor.rotation, dimensions * 1.08f, room);
            PrefabUtility.RecordPrefabInstancePropertyModifications(bezel);
        }

        static void Obstacle(Transform station, Vector3 centre, Vector3 size)
        {
            var collision = Group(station, "Fixed furniture clearance");
            var box = collision.gameObject.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
        }

        static void RetireLegacySurfaces(Transform vessel)
        {
            // The first bench already has the correct physical envelope. Keep its original collider.
            string[] surfaces = { "Split-bed harpoon fitter", "Harpoon calibration slide",
                "Clamped replaceable spear barrel", "Vise handwheel", "Port graft reaction clevis",
                "Starboard graft reaction clevis", "Port bell-mouth dog plate", "Starboard bell-mouth dog plate",
                "Port tank sill", "Starboard tank sill" };
            string[] movedFurniture = { "Port helmsman's chair", "Starboard helmsman's chair",
                "Port engine telegraph", "Starboard engine telegraph" };
            foreach (var node in vessel.GetComponentsInChildren<Transform>(true))
            {
                bool moved = Array.IndexOf(movedFurniture, node.name) >= 0;
                if (!moved && Array.IndexOf(surfaces, node.name) < 0) continue;
                foreach (var renderer in node.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Undo.RecordObject(renderer, "Replace old industrial skin");
                    renderer.enabled = false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
                if (!moved) continue;
                foreach (var collider in node.GetComponentsInChildren<Collider>(true))
                {
                    Undo.RecordObject(collider, "Relocate bridge furniture");
                    collider.enabled = false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
                }
            }
        }
    }
}
