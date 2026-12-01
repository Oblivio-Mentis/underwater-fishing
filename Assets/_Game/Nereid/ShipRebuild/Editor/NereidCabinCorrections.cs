using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    static class NereidCabinCorrections
    {
        const string Root = "Assets/_Game/Nereid/ShipRebuild/";
        const string StandName = "Dispatch stand";
        const string GuardName = "Deck safety grille";

        [MenuItem("RAID/NEREID/Refit cabin fixtures")]
        public static void Apply()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Run the refit in Edit Mode.");
            var scene = SceneManager.GetActiveScene();
            var vessel = Object.FindObjectsByType<NereidVessel>().Single(ship => ship.gameObject.scene == scene);
            var layout = Object.FindObjectsByType<ExpeditionLayout>().Single(item => item.gameObject.scene == scene);
            var rooms = vessel.GetComponentInChildren<NereidShipLayout>(true).transform;
            var inlet = vessel.authoredRail.inlet;
            var receiver = vessel.GetComponentInChildren<GoshaReceiver>(true);
            if (!layout.dispenser || !inlet || !receiver || !receiver.ServicePipe)
                throw new InvalidOperationException("The playable equipment layout is required.");

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Refit NEREID cabin fixtures");

            RemoveTables();
            TrimBridgeBinnacles();
            BridgeTrunkAuthoring.RebakeCladding();
            NereidPressureDoorAuthoring.RebakeBulkheadCoamings();
            NereidRoomAuthoring.SeparateBakedWallFinishes(rooms);
            FitSills(rooms.Find("EquipmentRoom"));
            FitGuard(vessel.transform, inlet);
            FitGuard(vessel.transform, receiver.ServicePipe);
            FitVendor(layout.dispenser);
            FitRestStand();

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Physics.SyncTransforms();
            Verify(vessel, layout);
        }

        static void RemoveTables()
        {
            string path = Root + "Prefabs/Rooms/NavigationBridge.prefab";
            var prefab = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                foreach (string label in new[] { "Port chart table", "Starboard chart table" })
                {
                    var table = prefab.transform.Find(label);
                    if (!table) continue;
                    Object.DestroyImmediate(table.gameObject);
                    changed = true;
                }
                if (changed) PrefabUtility.SaveAsPrefabAsset(prefab, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(prefab); }
        }

        static void TrimBridgeBinnacles()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Prefabs/Rooms/Cabin systems/NavigationBridge fittings.prefab");
            foreach (string label in new[] { "Port navigation binnacle", "Starboard navigation binnacle" })
            {
                var fitting = prefab.transform.Find(label);
                if (!fitting || !fitting.TryGetComponent(out MeshFilter filter)) continue;
                var mesh = filter.sharedMesh;
                const float endOfLowConsole = -.50f;
                var vertices = mesh.vertices;
                bool changed = false;
                for (int material = 0; material < mesh.subMeshCount; material++)
                {
                    var faces = mesh.GetTriangles(material);
                    var keep = new System.Collections.Generic.List<int>(faces.Length);
                    for (int i = 0; i < faces.Length; i += 3)
                    {
                        if (vertices[faces[i]].y < endOfLowConsole &&
                            vertices[faces[i+1]].y < endOfLowConsole &&
                            vertices[faces[i+2]].y < endOfLowConsole) continue;
                        keep.Add(faces[i]);
                        keep.Add(faces[i+1]);
                        keep.Add(faces[i+2]);
                    }
                    if (faces.Length == keep.Count) continue;
                    if (!changed) Undo.RecordObject(mesh, "Remove the low bridge gauges");
                    mesh.SetTriangles(keep, material, false);
                    changed = true;
                }
                if (changed)
                {
                    EditorUtility.SetDirty(mesh);
                    AssetDatabase.SaveAssetIfDirty(mesh);
                }
            }
        }

        static void FitRestStand()
        {
            string path = Root + "Prefabs/PlayableLayout/Research and separation bulkheads.prefab";
            var prefab = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var station = prefab.GetComponentsInChildren<ShipConsole>(true).Single(s => s.kind == ShipConsoleKind.Sleep);
                var post = station.transform;
                bool newIcon = NereidDispatchAuthoring.FitRestIcon(station);
                if (post.Find(StandName))
                {
                    if (newIcon) PrefabUtility.SaveAsPrefabAsset(prefab, path);
                    return;
                }
                var button = station.dispatchButton;
                var control = button.cap.parent;
                var template = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Prefabs/Stations/Aquarium dispatch post.prefab");
                var stand = ((GameObject)PrefabUtility.InstantiatePrefab(template, post)).transform;
                stand.name = StandName;
                stand.localPosition = Vector3.zero;
                stand.localRotation = Quaternion.identity;
                stand.localScale = Vector3.one * .5f;

                foreach (string old in new[] { "Plinth", "Service pedestal", "Protected switch case", "Rest key", "Switch engraving" })
                    if (post.Find(old) is Transform piece && piece) piece.gameObject.SetActive(false);

                var head = stand.Find("Paired valve head");
                var feed = head.Find("Food pipe control");
                var process = head.Find("Processor pipe control");
                feed.gameObject.SetActive(false);
                process.gameObject.SetActive(false);
                control.SetParent(head, false);
                var key = feed.localPosition;
                control.localPosition = new Vector3(0, key.y + .025f, key.z - .008f);
                control.localRotation = feed.localRotation;
                control.localScale = feed.localScale;
                PrefabUtility.SaveAsPrefabAsset(prefab, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(prefab); }
        }

        static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material material, bool solid)
        {
            var node = GameObject.CreatePrimitive(PrimitiveType.Cube);
            node.name = name;
            node.transform.SetParent(parent, false);
            node.transform.localPosition = center;
            node.transform.localScale = size;
            node.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!solid) Object.DestroyImmediate(node.GetComponent<BoxCollider>());
            Undo.RegisterCreatedObjectUndo(node, name);
            return node;
        }

        static void FitSills(Transform room)
        {
            var floor = room.Find("Service deck");
            var deck = floor.GetComponent<MeshFilter>().sharedMesh.bounds;
            var steel = NereidDispatchAuthoring.GetMaterial("Graphite forged frames");
            var plate = room.Find("Engine division");
            if (plate && plate.gameObject.activeInHierarchy && !plate.Find("Deck junction cover"))
            {
                float front = plate.localPosition.z + .017f;
                float floorEdge = floor.localPosition.z + deck.min.z;
                float inner = Mathf.Max(front, floorEdge) + .054f;
                float outer = Mathf.Min(front, floorEdge) - .105f;
                Box(plate, "Deck junction cover",
                    new Vector3(-plate.localPosition.x, .024f - plate.localPosition.y, (inner + outer) * .5f - plate.localPosition.z),
                    new Vector3(8.42f, .102f, inner - outer), steel, true);
            }
            foreach (var wall in room.Cast<Transform>().Where(t => t.name.Contains("machinery lining") && t.gameObject.activeInHierarchy))
            {
                if (wall.Find("Deck junction cover")) continue;
                float side = Mathf.Sign(wall.localPosition.x);
                float y = .018f - wall.localPosition.y;
                float length = wall.GetComponent<MeshFilter>().sharedMesh.bounds.size.z - .018f;
                Box(wall, "Deck junction cover", new Vector3(-side * .178f, y, 0), new Vector3(.135f, .089f, length), steel, true);
            }
        }

        static readonly Vector3 VendorDimensions = new(2.50f, 3.20f, .95f);

        internal static void FitVendor(Transform vendor)
        {
            var cabinet = vendor.GetComponent<BoxCollider>();
            var current = new Vector3(
                vendor.TransformVector(Vector3.right * cabinet.size.x).magnitude,
                vendor.TransformVector(Vector3.up * cabinet.size.y).magnitude,
                vendor.TransformVector(Vector3.forward * cabinet.size.z).magnitude);
            if (current.x >= VendorDimensions.x - .002f) return;

            // Scale the assembly about the back edge of its base. The display, purchase
            // targets and outlet share this transform and stay aligned with the shell.
            var anchor = cabinet.center - new Vector3(0, cabinet.size.y, cabinet.size.z) * .5f;
            Vector3 foot = vendor.TransformPoint(anchor);
            Undo.RecordObject(vendor, "Enlarge vending cabinet");
            vendor.localScale = Vector3.Scale(vendor.localScale, new Vector3(
                VendorDimensions.x / current.x, VendorDimensions.y / current.y, VendorDimensions.z / current.z));
            vendor.position += foot - vendor.TransformPoint(anchor);
            PrefabUtility.RecordPrefabInstancePropertyModifications(vendor);
        }

        static void FitGuard(Transform ship, NereidPipeRoute route)
        {
            if (route.transform.Find(GuardName)) return;
            route.Rebuild();
            var last = ship.InverseTransformPoint(route.WorldPoint(0));
            Vector3 point = Vector3.zero;
            bool crossed = false;
            for (int i = 1; i <= 256; i++)
            {
                var next = ship.InverseTransformPoint(route.WorldPoint(i / 256f));
                if (last.y * next.y <= 0 && Mathf.Abs(last.y - next.y) > .0001f)
                {
                    point = Vector3.Lerp(last, next, Mathf.InverseLerp(last.y, next.y, 0));
                    crossed = true;
                    break;
                }
                last = next;
            }
            if (!crossed) throw new InvalidOperationException("No deck crossing on " + route.name);
            var grate = new GameObject(GuardName).transform;
            grate.SetParent(route.transform, false);
            grate.SetPositionAndRotation(ship.TransformPoint(point), ship.rotation);
            float radius = route.transform.TransformVector(Vector3.right * route.radius).magnitude;
            float x = grate.TransformVector(Vector3.right).magnitude;
            float y = grate.TransformVector(Vector3.up).magnitude;
            float z = grate.TransformVector(Vector3.forward).magnitude;
            var cover = grate.gameObject.AddComponent<BoxCollider>();
            cover.center = Vector3.up * (.003f / y);
            cover.size = new Vector3(1.86f * radius / x, .028f / y, 1.86f * radius / z);
            var metal = NereidDispatchAuthoring.GetMaterial("Machined titanium");
            for (int i = -2; i <= 2; i++)
            {
                float offset = i * .325f * radius;
                float span = Mathf.Sqrt(radius * radius - offset * offset) * 1.92f;
                Box(grate, "Flush safety rib " + (i + 3), new Vector3(offset / x, .009f / y, 0),
                    new Vector3(.054f / x, .026f / y, span / z), metal, false);
            }
            Undo.RegisterCreatedObjectUndo(grate.gameObject, "Deck safety grille");
        }

        internal static void Verify(NereidVessel vessel, ExpeditionLayout layout)
        {
            var report = new System.Collections.Generic.List<string>();
            var vendor = layout.dispenser.GetComponent<BoxCollider>();
            var width = layout.dispenser.TransformVector(Vector3.right * vendor.size.x).magnitude;
            if (width < VendorDimensions.x - .01f) throw new InvalidOperationException("Vending width");
            report.Add($"Cabinet width {width:F3} m");
            var sleeper = Object.FindObjectsByType<ShipConsole>().Single(s => s.kind == ShipConsoleKind.Sleep);
            if (!sleeper.transform.Find(StandName) || !sleeper.dispatchButton.hitFace ||
                !sleeper.dispatchButton.hitFace.Raycast(new Ray(sleeper.screenAnchor.position - sleeper.screenAnchor.forward, sleeper.screenAnchor.forward), out _, 1.1f))
                throw new InvalidOperationException("Rest plunger stroke check");
            if (!sleeper.screenAnchor.Find("Crescent and star")?.GetComponent<MeshFilter>())
                throw new InvalidOperationException("No rest pictogram on the physical cap");
            report.Add("Rest plunger: collision ray, matching stand and baked moon");
            var receiver = vessel.GetComponentInChildren<GoshaReceiver>(true);
            foreach (var route in new[] { vessel.authoredRail.inlet, receiver.ServicePipe })
            {
                var box = route.transform.Find(GuardName).GetComponent<BoxCollider>();
                var toDeck = new Ray(box.bounds.center + Vector3.up * 1.1f, Vector3.down);
                if (!box.Raycast(toDeck, out _, 1.2f)) throw new InvalidOperationException(route.name + ": grate has no support");
                report.Add(route.name + ": downward collision ray hits the deck grille");
            }
            Debug.Log("[NEREID cabin] " + string.Join(" | ", report));
        }
    }
}
