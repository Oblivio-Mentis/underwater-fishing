using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    internal static class ServiceDeckOutfit
    {
        const string Base = "Assets/_Game/Nereid/ShipRebuild";
        const string Kit = "Aft access gallery - outfitting";
        static Material Finish(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>(Base + "/Materials/" + name + ".mat");

        internal static void Apply(Transform ship)
        {
            if (ship.Find(Kit)) return;
            var room = ship.Find("NEREID_Rebuilt/EquipmentRoom");
            if (!room) throw new InvalidOperationException("The equipment deck is missing.");
            Transform Part(string name) => room.GetComponentsInChildren<Transform>(true).Single(t => t.name == name);
            void Dock(string name, Vector3 position, float turn = 0)
            {
                var fitting = Part(name);
                fitting.position = ship.TransformPoint(position);
                fitting.Rotate(ship.up, turn, Space.World);
                PrefabUtility.RecordPrefabInstancePropertyModifications(fitting);
            }

            // Place mobile equipment in their working bays, keeping both the stairs and the shop counter approachable.
            Dock("Hydraulic proof pump", new(3.66f, 0, -16.98f));
            Dock("Docked battery trolley", new(3.67f, 0, -18.04f));
            Dock("Mechanics tool trolley", new(3.24f, 0, -20.43f), 90);
            Dock("Stairwell auxiliary power skid", new(-2.10f, 0, -21.76f));
            var vendor = room.GetComponentInChildren<InventionVendorDisplay>(true).transform;
            vendor.position = ship.TransformPoint(new(-2.42f, .91f, -24.35f));
            vendor.Rotate(ship.up, -90f, Space.World);
            PrefabUtility.RecordPrefabInstancePropertyModifications(vendor);
            Dock("Engine room upper cooling bank", new(-.06f, 2.71f, -24.70f));

            var oldHeader = Part("Equipment service header and returns").gameObject;
            oldHeader.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(oldHeader);
            var lockers = room.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name.EndsWith("suit locker", StringComparison.Ordinal)).ToArray();
            if (lockers.Length != 4) throw new InvalidOperationException("Four suit air connections are required.");
            NereidCrewOutfitRepair.FitAirLines(ship, room, lockers, true);

            var kit = new GameObject(Kit).transform;
            kit.SetParent(ship, false);
            var deck = Finish("Matte graphite deck");
            var enamel = Finish("Petrol marine enamel");
            var shell = Finish("Atlantic blue pressure steel");
            var frame = Finish("Graphite forged frames");
            var edge = Finish("Machined titanium");
            var lamp = Finish("Amber work light");

            // A continuous return between the tunnel soffit and the machinery ceiling seals the gap above the grille.
            var collar = new ShipSectionMesh(kit, Vector3.zero, "Machinery bulkhead - ventilation plenum", new(0, 2.66f, -24.88f));
            collar.Slab(shell, new(0, 2.75f, -24.96f), new(3.17f, 1.33f, .22f));
            collar.Box(frame, new(0, 2.09f, -24.84f), new(3.20f, .105f, .28f));
            foreach (int side in new[] {-1,1})
            {
                collar.Box(enamel, new(side * 1.54f, 1.05f, -24.81f), new(.15f, 2.08f, .26f));
                collar.Beam(edge, new(side * 1.48f,1.79f,-24.68f),new(side * 1.21f,2.06f,-24.68f),.084f,.12f);
            }
            collar.Store(Base + "/Meshes/Gallery ventilation plenum.asset");

            for (int bay = 0; bay < 3; bay++)
            {
                float z = -25.80f - bay * 1.66f;
                var bayPanel = new ShipSectionMesh(kit, Vector3.zero, "Gallery frame " + (bay+1), new(0,1.05f,z));
                // Frames return into the existing walls, leaving the full centre of the passage clear.
                foreach (int sign in new[] {-1,1})
                {
                    Vector3 P(float x,float y,float dz=0) => new(sign*x,y,z+dz);
                    bayPanel.Box(frame,P(1.575f,.84f),new(.115f,1.70f,.105f));
                    bayPanel.Beam(shell,P(1.575f,1.67f),P(1.24f,2.045f),.14f,.13f);
                    bayPanel.Box(enamel,P(1.565f,.55f,-.68f),new(.097f,.57f,1.15f),default,.09f);
                    bayPanel.Box(deck,P(1.510f,.555f,-.68f),new(.019f,.42f,1.01f));
                    bayPanel.Box(edge,P(1.493f,.58f,-.29f),new(.039f,.095f,.075f));
                    bayPanel.Tube(frame,P(1.548f,1.10f,.78f),P(1.548f,1.10f,-.88f),.034f,-1,8);
                    bayPanel.Box(shell,P(1.558f,1.10f),new(.103f,.11f,.058f));
                    bayPanel.Box(frame,P(1.375f,1.885f,.022f),new(.14f,.10f,.16f),Quaternion.Euler(0,0,-sign*39));
                    bayPanel.Box(lamp,P(1.369f,1.868f,.112f),new(.094f,.043f,.014f),Quaternion.Euler(0,0,-sign*39));
                }
                bayPanel.Box(frame,new(0,2.055f,z),new(2.56f,.103f,.118f));
                bayPanel.Box(enamel,new(0,2.003f,z),new(.98f,.045f,.141f));
                if (bay != 1)
                    bayPanel.Lamp("Reflected passage light", new Color(.83f,.90f,1f),new(0,1.83f,z),2.6f,4.5f);
                bayPanel.Store(Base + "/Meshes/Transfer gallery frame " + (bay+1) + ".asset");
            }
        }
    }
}
