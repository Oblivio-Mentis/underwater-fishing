using System;
using System.Linq;
using Raid.Factory;
using UnityEditor;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    internal static class NereidAudioMounts
    {
        // Silent transform sockets. Each follows its editable physical fitting.
        internal static void Install(Transform vessel)
        {
            var doors = vessel.GetComponentInChildren<NereidPressureDoors>();
            var factory = UnityEngine.Object.FindFirstObjectByType<FactoryVisuals>();
            var expedition = UnityEngine.Object.FindFirstObjectByType<ExpeditionLayout>();
            var davit = UnityEngine.Object.FindFirstObjectByType<NereidCargoDavit>();
            Add(doors.cabinFrame, "Cabin seal");
            Add(doors.seaFrame, "Sea seal");
            Add(doors.waterSurface.parent, "Lock chamber");
            Add(davit.drum, "Recovery winch");
            Add(factory.feedThroat, "Living throat");
            Add(expedition.dispenser, "Parcel mechanism");
            foreach (var lane in factory.processingLanes) Add(lane.cutter, "Separator");
            foreach (var screen in UnityEngine.Object.FindObjectsByType<ShipConsole>())
                if (screen.IsMonitor) Add(screen.screenAnchor, "Monitor");
            var equipment = vessel.GetComponentsInChildren<Transform>(true);
            foreach (var id in new[] {"Port annular impeller", "Starboard annular impeller", "Hydraulic proof pump",
                "Inboard mill extraction truss", "Outboard mill extraction truss"})
                Add(equipment.First(t => t.name == id), id);
        }

        static void Add(Transform fitting, string name)
        {
            if (!fitting) throw new InvalidOperationException("Missing acoustic fitting " + name);
            name = "Audio socket - " + name;
            if (fitting.Find(name)) return;
            var socket = new GameObject(name);
            socket.transform.SetParent(fitting, false);
            Undo.RegisterCreatedObjectUndo(socket, "Mount spatial audio socket");
        }
    }
}
