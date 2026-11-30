using System;
using System.Linq;
using Raid.Factory;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    public static partial class NereidFunctionalRedesign
    {
        const string LowPressFittings = "Open press inspection saddles";
        const float BenchHeight = .57f;

        [MenuItem("RAID/NEREID Redesign/Lower installed processing benches")]
        public static void LowerProcessingBenchesInOpenScene()
        {
            var vessel = Object.FindAnyObjectByType<NereidVessel>();
            if (!vessel || Application.isPlaying) throw new InvalidOperationException("Open the stopped NEREID scene.");
            var factory = Object.FindObjectsByType<FactoryVisuals>().Single(f => f.gameObject.scene == vessel.gameObject.scene);
            LowerProcessingBenches(vessel.transform, factory);
        }

        static void LowerProcessingBenches(Transform vessel, FactoryVisuals factory)
        {
            var kit = vessel.Find("Separation manifold and support skids");
            if (!kit || factory.processingLanes is not {Length: 4})
                throw new InvalidOperationException("Install the four working conveyors before fitting the inspection benches.");
            if (kit.Find(LowPressFittings)) return;

            var banks = factory.processingLanes.GroupBy(l => l.spout ? l.spout.GetComponentInParent<ProcessorDriveVisual>() : null).ToArray();
            if (banks.Length != 2 || banks.Any(b => !b.Key || b.Count() != 2 ||
                b.Any(l => !l.landing || !l.landing.parent || !l.intake || !l.cutter || !l.landing.parent.Find("Belt underframe"))))
                throw new InvalidOperationException("The four physical lane anchors must resolve to two cutter banks.");

            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Lower NEREID inspection benches");
            try
            {
                var fittings = Node(kit, LowPressFittings, Vector3.zero);
                Undo.RegisterCreatedObjectUndo(fittings.gameObject, "Fit inspection saddles");
                var frame = Finish("Graphite forged frames");
                var steel = Finish("Atlantic blue pressure steel");
                foreach (var bank in banks)
                {
                    var mill = bank.Key;
                    var lanes = bank.ToArray();
                    float oldHeight = lanes.Average(l => vessel.InverseTransformPoint(l.landing.position).y);
                    if (oldHeight < .01f) throw new InvalidOperationException("A working belt is below the deck.");
                    float squeeze = BenchHeight / oldHeight;
                    Vector3 delta = vessel.TransformVector(Vector3.up * (BenchHeight - oldHeight));

                    var collar = mill.intakeCollar;
                    Vector3 collarPosition = collar.position, collarScale = collar.lossyScale;
                    Quaternion collarRotation = collar.rotation;
                    Undo.RecordObject(collar, "Keep the overhead distributor aligned");
                    CompressAboveFloor(mill.transform, vessel, squeeze);
                    collar.SetPositionAndRotation(collarPosition, collarRotation);
                    var hullScale = vessel.lossyScale;
                    SetRelativeScale(collar, vessel, new Vector3(collarScale.x/hullScale.x,collarScale.y/hullScale.y,collarScale.z/hullScale.z));
                    Mark(collar);

                    // Reuse the pressure envelope and the floor plinth under this machine.
                    // Both stay centred on the working cutter when the operator adjusts a bank.
                    foreach (var name in new[] {"Isolated press plinth", "Press physical envelope"})
                    {
                        var support = kit.Cast<Transform>().Where(t => t.name == name)
                            .OrderBy(t => Vector3.ProjectOnPlane(t.position - mill.transform.position, vessel.up).sqrMagnitude).First();
                        CompressAboveFloor(support, vessel, squeeze);
                    }

                    // The large spreader hid the catch behind a solid cheek on either side of
                    // the inspection aisle. Keep the live pressure union, end the guide lips
                    // immediately below it, and leave the fall and both belts visible.
                    var spreader = mill.transform.Find("Flared inspection chute");
                    if (spreader)
                    {
                        Undo.RecordObject(spreader.gameObject, "Open the catch inspection bay");
                        spreader.gameObject.SetActive(false);
                        Mark(spreader.gameObject);
                    }
                    var discharge = vessel.InverseTransformPoint(collar.position);
                    foreach (var lane in lanes)
                    {
                        var belt = lane.landing.parent;
                        Move(belt, belt.position + delta);
                        var bladeAxis = vessel.InverseTransformPoint(mill.firstShaft.position);
                        var contact = vessel.InverseTransformPoint(lane.cutter.position);
                        contact.y = bladeAxis.y;
                        Move(lane.cutter, vessel.TransformPoint(contact));
                        var surface = factory.belts.Single(r => r && r.transform.IsChildOf(belt));
                        var shell = belt.Find("Belt underframe").GetComponent<BoxCollider>();
                        FitBeltContact(shell, surface, vessel);
                        var landing = vessel.InverseTransformPoint(lane.landing.position);
                        var lipEnd = Vector3.Lerp(discharge, landing, .38f);
                        foreach (int side in new[] {-1,1})
                        {
                            var offset = Vector3.forward * (side*.20f);
                            var start = discharge + offset - Vector3.up*.13f;
                            var end = lipEnd + offset;
                            var lip = Box(fittings, "Short splash guide", (start+end)*.5f,
                                new(.048f,.096f,Vector3.Distance(start,end)), steel, false);
                            lip.localRotation = Quaternion.LookRotation(end-start,Vector3.forward);
                        }
                    }
                    var startRow = vessel.InverseTransformPoint((lanes[0].landing.position+lanes[1].landing.position)*.5f);
                    var endRow = vessel.InverseTransformPoint((lanes[0].intake.position+lanes[1].intake.position)*.5f);
                    float span = Mathf.Abs(vessel.InverseTransformPoint(lanes[0].landing.position).x-
                        vessel.InverseTransformPoint(lanes[1].landing.position).x)+.55f;
                    foreach (float t in new[] {.09f,.54f,.90f})
                    {
                        var foot = Vector3.Lerp(startRow,endRow,t);
                        float supportHeight = foot.y-.12f;
                        Box(fittings, "Bolted carrying beam", new(foot.x,supportHeight,foot.z),
                            new(span,.085f,.12f), steel, false);
                        foreach (int sign in new[] {-1,1})
                        {
                            float x=foot.x+sign*(span*.5f-.095f);
                            Box(fittings, "Adjustable foot", new(x,.028f,foot.z), new(.19f,.056f,.21f), frame, false);
                            Box(fittings, "Belt stanchion", new(x,supportHeight*.5f,foot.z),
                                new(.069f,supportHeight,.089f), steel, false);
                        }
                    }
                }
                // The spray follows the native lane contacts. The common water receiver is
                // up at the divider and must continue to meet that fixed pressure outlet.
                Move(factory.processorIntake, factory.processingLanes[1].intake.position);
                Move(factory.processorGrinder, factory.processingLanes[1].cutter.position);
                Physics.SyncTransforms();
                EditorSceneManager.MarkSceneDirty(vessel.gameObject.scene);
                Undo.CollapseUndoOperations(undo);
            }
            catch
            {
                Undo.RevertAllDownToGroup(undo);
                throw;
            }
        }

        static void CompressAboveFloor(Transform piece, Transform vessel, float factor)
        {
            Undo.RecordObject(piece, "Set standing machine height");
            var at = vessel.InverseTransformPoint(piece.position);
            at.y *= factor;
            piece.position = vessel.TransformPoint(at);
            piece.localScale = Vector3.Scale(piece.localScale, new(1,factor,1));
            Mark(piece);
        }

        static void FitBeltContact(BoxCollider casing, Renderer tread, Transform vessel)
        {
            if (!casing) throw new InvalidOperationException("Missing contact under " + tread.name);
            var top = vessel.InverseTransformPoint(tread.bounds.center);
            var deck = top; deck.y = 0;
            var bottomLocal = casing.transform.InverseTransformPoint(vessel.TransformPoint(deck));
            var topLocal = casing.transform.InverseTransformPoint(vessel.TransformPoint(top));
            var middle = casing.center;
            middle.y = (bottomLocal.y+topLocal.y)*.5f;
            var size = casing.size;
            size.y = Mathf.Abs(topLocal.y-bottomLocal.y);
            Undo.RecordObject(casing, "Fit the conveyor contact from deck to tread");
            casing.center = middle;
            casing.size = size;
            Mark(casing);
        }
    }
}
