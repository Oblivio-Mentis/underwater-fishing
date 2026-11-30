using System;
using System.Linq;
using Raid.Factory;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    public static partial class NereidFunctionalRedesign
    {
        const string Mill = Prefabs + "/Processor/Nereid separation press.prefab";
        static readonly float[] BeltAxis = { -5.25f, -4.55f, -2.60f, -1.90f };
        static readonly Vector3 Divider = new(-3.575f, 2.79f, -10.75f);

        static partial void InstallConveyors(Transform vessel)
        {
            var factory = Object.FindObjectsByType<FactoryVisuals>().Single(f => f.gameObject.scene == vessel.gameObject.scene);
            if (factory.processingLanes is { Length: 4 } && factory.processingLanes.All(l => l.spout && l.landing && l.intake && l.cutter)) return;
            var workshop = factory.transform.Find("Aft processing workshop");
            var oldPress = workshop ? workshop.GetComponentInChildren<ProcessorDriveVisual>() : null;
            if (!oldPress || !factory.processorDrop || !factory.processorIntake || !factory.processorGrinder ||
                !factory.processRoute || !factory.processRoute.IsConnected)
                throw new InvalidOperationException("Install the expedition processor and the reservoir route first.");
            var belts = new Transform[4];
            for (int i = 0; i < belts.Length; ++i)
                belts[i] = workshop.Find("Conveyor belt " + (i + 1)) ?? throw new InvalidOperationException("Missing working conveyor.");
            var pressPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Mill);
            if (!pressPrefab) throw new InvalidOperationException("Missing separation press prefab.");
            Undo.RegisterFullObjectHierarchyUndo(workshop.gameObject, "Fit four working separation lanes");
            Undo.RecordObject(factory, "Bind four working separation lanes");

            var kit = Node(vessel, "Separation manifold and support skids", Vector3.zero);
            Undo.RegisterCreatedObjectUndo(kit.gameObject, "Install conveyor manifold");
            var lanes = new FactoryVisuals.ProcessorLane[4];
            for (int bank = 0; bank < 2; bank++)
            {
                // Each bank has its own genuine moving cutter pair and discharge path.
                var press = oldPress;
                if (bank == 1)
                {
                    var copy = (GameObject)PrefabUtility.InstantiatePrefab(pressPrefab, workshop);
                    Undo.RegisterCreatedObjectUndo(copy, "Install second separation press");
                    press = copy.GetComponent<ProcessorDriveVisual>();
                }
                float center = (BeltAxis[bank * 2] + BeltAxis[bank * 2 + 1]) * .5f;
                var spout = new Vector3(center, 2.44f, -11.18f);
                press.name = bank == 0 ? "Port separation press" : "Inboard separation press";
                Mark(press.gameObject);
                SetMachinePose(press.transform, vessel, new(center,.24f,-14.38f), new(.46f,1,1.43f));
                press.dischargedFractions = bank == 0 ? 3 : 12;
                Mark(press);
                var collar = press.intakeCollar;
                Move(collar, vessel.TransformPoint(spout));
                collar.rotation = Quaternion.LookRotation(vessel.TransformDirection((spout - Divider).normalized), vessel.up);
                SetRelativeScale(collar, vessel, Vector3.one * .73f);
                Mark(collar);
                AddDistributionChute(kit, Divider, spout);
                // The common legacy press collider used to bridge the whole aisle. The two
                // plinths now coincide with their own impact and discharge machinery.
                Box(kit, "Isolated press plinth", new(center,.12f,-14.6f), new(1.69f,.24f,1.87f),
                    Finish("Graphite forged frames"));
                var casing = Node(kit, "Press physical envelope", new(center,.48f,-14.52f));
                casing.gameObject.AddComponent<BoxCollider>().size = new(1.66f,.71f,.93f);
                if (bank == 1) factory.secondProcessorLamp = press.batchLamp;
                for (int slot = 0; slot < 2; slot++)
                {
                    int index = bank * 2 + slot;
                    float x = BeltAxis[index];
                    var belt = belts[index];
                    var target = new Vector3(x,.92f,-11.2f);
                    // The tread/roller mesh pivots were authored relative to the original
                    // machine bay. Mount the actual working belt using its face as the datum.
                    SetRelativeScale(belt, vessel, new(.90f, .64f, 1.83f));
                    belt.position += vessel.TransformPoint(target) - belt.TransformPoint(new Vector3(0,.91f,-4.95f));
                    Mark(belt);
                    Transform Anchor(string name, Vector3 position)
                    {
                        var t = Node(belt, name, Vector3.zero);
                        t.position = vessel.TransformPoint(position);
                        t.rotation = vessel.rotation;
                        return t;
                    }
                    lanes[index] = new FactoryVisuals.ProcessorLane
                    {
                        spout = collar,
                        landing = Anchor("Fish landing", target),
                        intake = Anchor("Roller contact", new(x,.89f,-13.97f)),
                        cutter = Anchor("Cutter contact", new(x,.68f,-14.35f))
                    };
                }
            }
            // Legacy proxies belonged to the old machine. Retain their objects for old
            // prefab references; the two authored press colliders now provide contact.
            foreach (var proxy in workshop.GetComponentsInChildren<BoxCollider>(true))
                if (proxy.name is "Machine pressure casing" or "Material output cradle")
                {
                    proxy.enabled = false;
                    Mark(proxy);
                }
            // This loose dolly used to stand in the new research operator's footprint.
            // Relocate it to the service wall beside the hall entrance.
            var dolly = vessel.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Parked capstan dolly");
            if (dolly)
            {
                Undo.RecordObject(dolly, "Park the capstan clear of the console");
                Move(dolly, vessel.TransformPoint(new(4.78f, 0, -8.68f)));
            }
            var transitCase = vessel.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Latched transit case");
            if (transitCase)
            {
                Undo.RecordObject(transitCase.gameObject, "Remove transit case from active conveyor");
                transitCase.gameObject.SetActive(false);
                Mark(transitCase.gameObject);
            }
            var route = factory.processRoute;
            Move(route.destination.transform, vessel.TransformPoint(Divider));
            // The socket position is the editable endpoint. Preserve the preceding bends,
            // bulkhead penetrations and the existing valve/pipe wall.
            route.Rebuild();
            Move(factory.processorDrop, vessel.TransformPoint(Divider - Vector3.up * .19f));
            Move(factory.processorIntake, lanes[1].intake.position);
            Move(factory.processorGrinder, lanes[1].cutter.position);
            factory.processingLanes = lanes;
            Mark(factory);
            LowerProcessingBenches(vessel, factory);
        }

        static void AddDistributionChute(Transform kit, Vector3 start, Vector3 end)
        {
            var run = end - start;
            var axis = Node(kit, "Distribution chute", (start + end) * .5f);
            axis.localRotation = Quaternion.LookRotation(run, Vector3.up);
            float length = run.magnitude;
            var blue = Finish("Atlantic blue pressure steel");
            var graphite = Finish("Graphite forged frames");
            Box(axis, "Open wear shoe", new(0,-.17f,0), new(.43f,.045f,length), blue);
            foreach (int side in new[] { -1, 1 })
                Box(axis, "Rolled side lip", new(side*.208f,-.095f,0), new(.026f,.15f,length), graphite);
        }

        static void Move(Transform target, Vector3 position)
        {
            Undo.RecordObject(target, "Mount machine fitting");
            target.position = position;
            Mark(target);
        }

        static void SetMachinePose(Transform target, Transform vessel, Vector3 point, Vector3 scale)
        {
            target.SetPositionAndRotation(vessel.TransformPoint(point), vessel.rotation);
            SetRelativeScale(target, vessel, scale);
            Mark(target);
        }

        static void SetRelativeScale(Transform target, Transform vessel, Vector3 wanted)
        {
            // Also works on rotated discharge unions beneath a non-uniformly scaled press.
            var world = Vector3.Scale(vessel.lossyScale, wanted);
            target.localScale = Vector3.one;
            var occupied = target.lossyScale;
            target.localScale = new(world.x / occupied.x, world.y / occupied.y, world.z / occupied.z);
        }
    }
}
