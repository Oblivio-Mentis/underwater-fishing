using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    // One-time migration of the December watch-deck scene. Leaves normal Unity objects and prefab overrides.
    public static class NereidCrewOutfitRepair
    {
        const string Base = "Assets/_Game/Nereid/ShipRebuild";
        const string Output = Base + "/Meshes/Crew outfit refit";
        const string Refit = "Equipment service header and returns";

        static Transform Part(Transform root, string name) =>
            root.GetComponentsInChildren<Transform>(true).Single(t => t.name == name);
        static Material Finish(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>(Base + "/Materials/" + name + ".mat");

        static void SetPosition(Transform ship, Transform t, Vector3 p)
        {
            t.position = ship.TransformPoint(p);
            Mark(t);
        }

        static void Mark(Object target)
        {
            EditorUtility.SetDirty(target);
            if (PrefabUtility.IsPartOfPrefabInstance(target)) PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }

        public static void Apply(Transform ship)
        {
            if (!ship || Application.isPlaying) throw new InvalidOperationException("Open a stopped NEREID scene.");
            var room = Part(ship, "EquipmentRoom");
            var exhibits = Part(room, "Expedition equipment displays");
            var lockers = exhibits.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name.EndsWith("suit locker", StringComparison.Ordinal)).ToArray();
            if (lockers.Length != 4) throw new InvalidOperationException("Expected four independent dressing stations.");
            // Cabinet placards count from left to right as seen by a diver facing the service wall.
            Vector3 right = Vector3.Cross(ship.up, -lockers[0].forward).normalized;
            lockers = lockers.OrderBy(t => Vector3.Dot(t.position, right)).ToArray();
            for (int i = 0; i < lockers.Length; i++)
            {
                foreach (string plate in new[] { "Watch number", "Crew berth identifier" })
                {
                    var sign = Part(lockers[i], plate).GetComponent<TMP_Text>();
                    string value = (i + 1).ToString("00");
                    if (sign.text == value) continue;
                    sign.text = value;
                    Mark(sign);
                    EditorSceneManager.MarkSceneDirty(ship.gameObject.scene);
                }
            }
            if (room.Find(Refit)) return;
            if (!AssetDatabase.IsValidFolder(Output)) AssetDatabase.CreateFolder(Base + "/Meshes", "Crew outfit refit");
            var gunRack = Part(exhibits, "Harpoon charging cabinet").gameObject;
            gunRack.SetActive(false);
            Mark(gunRack);
            var oldServices = Part(exhibits, "Power feed and air lines").gameObject;
            oldServices.SetActive(false);
            Mark(oldServices);

            FitBench(Part(exhibits, "Barrel inspection bench"));
            FitSupplyCabinet(ship, room);
            foreach (var hand in new[] { "Port", "Starboard" })
            {
                FitHelmSeat(Part(ship, hand + " suspension watch seat"), ship);
                FitImpeller(Part(ship, hand + " annular impeller"), hand);
            }
            FitAirLines(ship, room, lockers);
            Physics.SyncTransforms();
            var activeGuns = exhibits.GetComponentsInChildren<HarpoonVisualRig>();
            if (activeGuns.Length != 2 || activeGuns.Any(g => !g.Ready))
                throw new InvalidOperationException("Both service bench guns must remain functional pickup sources.");
            EditorSceneManager.MarkSceneDirty(ship.gameObject.scene);
            AssetDatabase.SaveAssets();
        }

        public static void Bake()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Game/Scenes/InterfaceVerticalSlice.unity");
            Apply(Object.FindAnyObjectByType<NereidVessel>().transform);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save outfitting.");
        }

        static void FitBench(Transform bench)
        {
            var second = Part(bench, "Additional harpoon cradle");
            second.localPosition = new Vector3(-.31f, 1.27f, .403f);
            Mark(second);
            // The forward rail widens the worktop under the second gun. The two barrels now lie on separate rests.
            var ledge = new ShipSectionMesh(bench, Vector3.zero, "Forward inspection runner", Vector3.zero);
            var frame = Finish("Graphite forged frames");
            var steel = Finish("Machined titanium");
            ledge.Box(frame, new(0, 1.008f, .419f), new(2.40f, .112f, .23f));
            ledge.Box(steel, new(0, 1.057f, .518f), new(2.23f, .027f, .048f));
            foreach (float x in new[] { -.89f, .89f })
                ledge.Beam(steel, new(x, .78f, .13f), new(x, .97f, .48f), .047f, .054f);
            ledge.Store(Output + "/Inspection runner.asset");
        }

        static void FitSupplyCabinet(Transform ship, Transform room)
        {
            var vendor = room.GetComponentsInChildren<InventionVendorDisplay>(true).Single().transform;
            var skid = Part(room, "Stairwell auxiliary power skid");
            Vector3 p = ship.InverseTransformPoint(vendor.position);
            float oldVendorZ = p.z;
            p.z = ship.InverseTransformPoint(skid.position).z;
            SetPosition(ship, vendor, p);
            SetPosition(ship, skid, new Vector3(-3.13f, 0, oldVendorZ));
        }

        static void FitHelmSeat(Transform chair, Transform ship)
        {
            var pad = Part(chair, "Upholstered rolled cushions and side bolsters");
            var mf = pad.GetComponent<MeshFilter>();
            // Measure across the chair's own axes; its yaw should not inflate the width as a world AABB would.
            var vx = mf.sharedMesh.vertices.Select(v => Vector3.Dot(mf.transform.TransformPoint(v) - chair.position, chair.right)).ToArray();
            float width = vx.Max() - vx.Min();
            float widthScale = Mathf.Clamp(.695f / width, 1.04f, 1.55f);
            chair.localScale = Vector3.Scale(chair.localScale, new Vector3(widthScale, 1, 1.12f));
            Vector3 p = ship.InverseTransformPoint(chair.position);
            p.z += .13f;
            SetPosition(ship, chair, p);

            // The cushion keeps its measured working height; the head bolster and arm supports are dimensioned in metres.
            var frame = new GameObject("Diver seat bolsters").transform;
            frame.SetParent(chair, false);
            var scale = chair.lossyScale;
            frame.localScale = new Vector3(1 / scale.x, 1 / scale.y, 1 / scale.z);
            var s = new ShipSectionMesh(frame, Vector3.zero, "Head restraint and padded armrests", Vector3.zero);
            var paint = Finish("Petrol marine enamel");
            var metal = Finish("Machined titanium");
            var rubber = Finish("Reinforced hose rubber");
            var neutral = Finish("Graphite forged frames");
            var band = Finish("Rescue ochre");
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * .34f;
                s.Beam(metal, new(x * .74f, .34f, .13f), new(x, .66f, .106f), .041f, .055f);
                s.Box(paint, new(x, .655f, -.031f), new(.094f, .059f, .354f));
                s.Box(rubber, new(x, .702f, -.031f), new(.103f, .053f, .35f));
                s.Beam(metal, new(side * .132f, .96f, .237f), new(side * .132f, 1.193f, .278f), .036f, .039f);
                s.Box(band, new(side * .191f, 1.206f, .291f), new(.028f, .069f, .074f));
            }
            var rake = Quaternion.Euler(9, 0, 0);
            s.Box(neutral, new(0, 1.207f, .289f), new(.414f, .191f, .088f), rake, .055f);
            s.Box(rubber, new(0, 1.21f, .243f), new(.37f, .144f, .105f), rake, .045f);
            s.Store(Output + "/Watch chair supports.asset");
            var bump = chair.GetComponentInChildren<BoxCollider>(true);
            if (bump)
            {
                var mid = chair.position + chair.up * .39f;
                bump.center = bump.transform.InverseTransformPoint(mid);
                var contactScale = bump.transform.lossyScale;
                bump.size = new(.76f / contactScale.x, .78f / contactScale.y, .62f / contactScale.z);
                Mark(bump);
            }
        }

        static void FitImpeller(Transform nozzle, string hand)
        {
            // In nozzle mesh coordinates the blades end at z=.15 and the original inner liner ends at z=1.06.
            var s = new ShipSectionMesh(nozzle, Vector3.zero, "Recessed stator and motor end bell", Vector3.zero);
            var paint = Finish("Atlantic blue pressure steel");
            var metal = Finish("Machined titanium");
            var rubber = Finish("Reinforced hose rubber");
            var frame = Finish("Graphite forged frames");
            float xo = hand == "Port" ? -.033f : .033f;
            var end = new Vector3(xo, .052f, .95f);
            s.Tube(paint, end, end + Vector3.forward * .15f, 1.352f, 1.405f, 24);
            s.Tube(rubber, end - Vector3.forward * .047f, end + Vector3.forward * .014f, 1.18f, 1.19f, 24);
            for (int row = -5; row <= 5; row++)
            {
                float y = row * .194f;
                float dx = Mathf.Sqrt(1.09f * 1.09f - y * y);
                s.Box(frame, end + new Vector3(0, y, -.107f), new(2 * dx, .085f, .098f), Quaternion.Euler(-22, 0, 0), .024f);
            }
            for (int rib = 0; rib < 6; rib++)
            {
                float a = Mathf.PI * rib / 3;
                var dir = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0);
                s.Beam(paint, end + dir * .27f + Vector3.back * .32f,
                    end + dir * 1.24f + Vector3.back * .15f, .105f, .108f);
            }
            s.Tube(metal, end + Vector3.back * .48f, end + Vector3.back * .27f, .195f, .326f, 16);
            s.Tube(frame, end + Vector3.back * .289f, end + Vector3.back * .165f, .35f, .395f, 16);
            s.Store(Output + "/" + hand + " impeller stator.asset");
            s.node.gameObject.AddComponent<MeshCollider>().sharedMesh = s.node.GetComponent<MeshFilter>().sharedMesh;
        }

        internal static void FitAirLines(Transform ship, Transform room, Transform[] lockers, bool aftSupply = false)
        {
            var paint = Finish("Petrol marine enamel");
            var steel = Finish("Machined titanium");
            var rubber = Finish("Reinforced hose rubber");
            var frame = Finish("Graphite forged frames");
            var ochre = Finish("Rescue ochre");
            var lines = new ShipSectionMesh(ship, Vector3.zero, aftSupply ? "Perimeter air distribution" : Refit, new(3.84f, 1.4f, -23.2f));
            void Pipe(Material mat, float radius, params Vector3[] points)
            {
                for (int i = 1; i < points.Length; i++)
                {
                    lines.Tube(mat, points[i - 1], points[i], radius);
                    if (i < points.Length - 1)
                    {
                        Vector3 d = (points[i] - points[i - 1]).normalized;
                        lines.Tube(steel, points[i] - d * .062f, points[i] + d * .008f, radius * 1.22f);
                    }
                }
            }

            // Keep the walk-through at the stern clear. Main feeds cross over the solid vestibule crown.
            if (aftSupply)
                Pipe(steel, .043f, new(-2.81f, .025f, -24.71f), new(-2.78f, .125f, -24.68f),
                    new(-2.78f, 2.57f, -24.68f), new(-2.53f, 2.82f, -24.70f), new(-1.44f, 2.82f, -24.70f));
            else
                Pipe(steel, .043f, new(-1.48f, .37f, -21.60f), new(-1.48f, .19f, -21.88f),
                    new(-1.48f, .19f, -24.34f), new(-1.59f, .35f, -24.70f), new(-1.59f, 2.64f, -24.70f),
                    new(-1.44f, 2.82f, -24.70f));
            Pipe(steel, .043f, new(-1.44f, 2.82f, -24.70f), new(3.69f, 2.82f, -24.70f), new(3.89f, 2.62f, -24.70f),
                new(3.89f, 1.74f, -24.70f), new(3.99f, 1.66f, -24.61f), new(3.99f, 1.66f, -21.72f));
            Pipe(ochre, .043f, new(3.67f, 1.73f, -24.65f), new(3.91f, 1.73f, -24.65f),
                new(3.99f, 1.81f, -24.56f), new(3.99f, 1.81f, -21.72f));
            // Battery isolation valve returns directly along its solid side of the aft bulkhead.
            Pipe(paint, .051f, new(2.79f, .95f, -24.62f), new(2.79f, 2.67f, -24.70f), new(2.94f, 2.82f, -24.70f));
            lines.Box(ochre, new(2.79f, 1.24f, -24.62f), new(.22f, .18f, .16f));
            foreach (var locker in lockers)
            {
                var p = ship.InverseTransformPoint(locker.position);
                float z = p.z;
                lines.Box(frame, new(4.015f, 1.735f, z), new(.115f, .326f, .074f));
                lines.Box(paint, new(3.961f, 1.52f, z), new(.147f,.19f,.20f));
                Pipe(rubber, .035f, new(3.973f, 1.66f, z), new(3.922f, 1.56f, z), new(3.91f, 1.43f, z),
                    new(3.895f, 1.41f, z + .032f), new(p.x + .03f, p.y + 1.354f, z + .032f));
                lines.Tube(steel, new(p.x + .03f, p.y + 1.345f, z + .032f),
                    new(p.x + .03f, p.y + 1.403f, z + .032f), .071f);
            }
            for (int i = 0; i <= 3; i++)
                lines.Box(frame, new(-1.2f + i * 1.39f, 2.82f, -24.768f), new(.09f,.19f,.17f));
            lines.Store(Output + (aftSupply ? "/Perimeter feed and return lines.asset" : "/Outfitting feed and return lines.asset"), aftSupply);
            lines.node.SetParent(room, true);
            // Remember the link as a scene override even though the geometry is baked in the vessel coordinate system.
            Mark(lines.node);
        }
    }
}
