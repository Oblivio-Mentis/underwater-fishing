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
        [MenuItem("RAID/NEREID Redesign/Validate playable layout")]
        public static void ValidateInOpenScene()
        {
            var vessel = Object.FindAnyObjectByType<NereidVessel>();
            if (!vessel) throw new InvalidOperationException("Open the NEREID expedition scene.");
            ValidateInstalled(vessel.transform);
        }

        public static void ValidateInstalled(Transform vessel)
        {
            var rooms = vessel.GetComponentInChildren<NereidShipLayout>();
            var deck = Object.FindAnyObjectByType<NereidDeckNavigation>();
            var ship = vessel.GetComponent<NereidVessel>();
            var field = vessel.GetComponentInChildren<DefenseFieldView>();
            var rail = ship.authoredRail;
            var receiver = vessel.GetComponentInChildren<GoshaReceiver>();
            var layout = Object.FindAnyObjectByType<ExpeditionLayout>();
            var factory = Object.FindAnyObjectByType<FactoryVisuals>();
            Require(deck && deck.rooms == rooms && rooms && rail && rail.Ready && rail.aquarium,
                "Live deck, independent pressure compartments and the real receiving tank must be assigned.");
            Vector3 W(float x, float y, float z) => vessel.TransformPoint(new Vector3(x,y,z));
            Physics.SyncTransforms();

            var windowGlass=AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Game/Nereid/ShipRebuild/Materials/Laminated observation glass.mat");
            foreach(int side in new[]{-1,1})
            foreach(float z in new[]{-6f,-1.8f,2.4f})
            foreach(float y in new[]{.52f,1.65f,3.54f})
            {
                var hits=Physics.RaycastAll(W(side*5.45f,y,z),side*vessel.right,1.55f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                bool glazed=hits.Any(h=>h.collider.transform.IsChildOf(vessel) &&
                    h.collider.GetComponentInParent<MeshRenderer>() is MeshRenderer r && r.enabled &&
                    r.sharedMaterials.Contains(windowGlass));
                Require(windowGlass && glazed,$"Missing physical observation glazing at {W(side*5.94f,y,z)}.");
            }
            var glass = deck.reservoirGlass;
            Require(glass && glass.enabled && glass.Raycast(new Ray(glass.bounds.center + vessel.up * 1.2f, -vessel.up), out _, 2.5f),
                "The floor observation window has a solid player surface directly over the tank.");
            Require(field && field.GetComponentsInChildren<MeshFilter>().Any(m => m.sharedMesh),
                "The protective field and its render mesh must be authored in the scene.");
            Vector3 tank = rail.aquarium.TransformPoint(rail.aquariumVolume.center);
            Require(!rooms.ContainsSealed(tank) && rail.InsideAquarium(tank) && field.ContainsWorld(tank),
                "Fish stock must occupy wet water protected by the actual field.");
            foreach (Vector3 axis in new[] {Vector3.left, Vector3.right, Vector3.forward, Vector3.back, Vector3.up, Vector3.down})
            {
                var edge = rail.aquarium.TransformPoint(rail.aquariumVolume.center +
                    Vector3.Scale(rail.aquariumSwimRadii, axis) * .94f);
                Require(field.ContainsWorld(edge) && rail.InsideAquarium(edge) && !rooms.ContainsSealed(edge),
                    "Field must cover the stock's swimming envelope, including " + axis);
            }
            foreach (var dir in new[] {vessel.right, -vessel.right, -vessel.up, vessel.forward, -vessel.forward})
            {
                var contact = field.ContactWorld(tank + dir * 50f);
                var inner = Vector3.Lerp(tank, contact, .975f);
                var outer = contact + (contact - tank).normalized * .28f;
                Require(field.ContainsWorld(inner) && !field.ContainsWorld(outer),
                    "Predator contact must be on the physical stock field, direction " + dir);
            }
            Require(layout && layout.dispenser && layout.goshaDen && layout.goshaApproach &&
                layout.goshaDenSlots is { Length: > 0 } && layout.goshaDenSlots.All(s => s) &&
                deck.companionWaypoints is { Length: > 5 } && deck.companionWaypoints.All(p => p) &&
                rooms.ContainsSealed(layout.goshaApproach.position + vessel.up*.25f),
                "Gosha needs a dry berth approach, real clutter slots and his pressure-deck patrol.");
            Require(receiver && receiver.Ready && receiver.DryReady && receiver.PipeEnd && receiver.Pipe &&
                receiver.Pipe.IsConnected && receiver.ServicePipe && receiver.ServicePipe.IsConnected &&
                rail.InsideAquarium(receiver.PipeEnd.position) &&
                !rooms.ContainsSealed(receiver.TransferPosition) &&
                rooms.ContainsSealed(receiver.ServicePipe.destination.transform.position),
                "Gosha's cargo tube must physically reach the tank, and his own service passage must return to the deck.");

            var pressure=rooms.GetComponentInChildren<NereidPressureDoors>().transform;
            var footMark=vessel.TransformPoint(deck.bridgeStairFoot);
            var landingMark=vessel.TransformPoint(deck.bridgeStairLanding);
            var eyeOffset=vessel.up*1.25f;
            foreach (var v in new[] {W(0,.55f,-8.02f), W(0,.55f,-8.08f), W(0,.55f,-16.08f), W(0,.55f,-16.17f),
                Vector3.Lerp(footMark,landingMark,.64f)+eyeOffset, landingMark+eyeOffset,
                W(1,.6f,4.47f), W(1,.6f,4.53f), pressure.TransformPoint(new Vector3(-.25f,1,0))})
                Require(rooms.ContainsSealed(v), "Dry hand-off missing at " + vessel.InverseTransformPoint(v));
            Require(!rooms.ContainsSealed(pressure.TransformPoint(new Vector3(4.32f,1,0))) && !rooms.ContainsSealed(W(6.8f,.6f,-9.9f)),
                "The movable lock chamber and open ocean must remain independent of always-dry bounds.");

            var doors = vessel.GetComponentsInChildren<NereidPassageDoor>();
            Require(doors.Length == 4 && doors.Select(d => d.passage).Distinct().Count() == 4 &&
                doors.All(d => d.portSeal && d.starboardSeal && d.portLeaf && d.starboardLeaf),
                "All four independently replicated passage pairs need both sealing leaves.");
            var diver = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Diver.prefab")
                .GetComponent<CharacterController>();
            void ClearWalk(Vector3 a, Vector3 b)
            {
                int steps = Mathf.CeilToInt(Vector3.Distance(a,b) / .15f);
                for (int i = 0; i <= steps; i++)
                {
                    var foot = Vector3.Lerp(a,b,i/(float)steps) + vessel.up * (diver.skinWidth+.04f);
                    var low = foot + vessel.up * diver.radius;
                    var high = foot + vessel.up * (diver.height-diver.radius);
                    foreach (var obstacle in Physics.OverlapCapsule(low,high,diver.radius,~0,QueryTriggerInteraction.Ignore))
                    {
                        // A closed sliding leaf is expected in Edit Mode. All fixed jambs,
                        // heads, accessories and the complete capsule width still count.
                        if (doors.Any(d => obstacle == d.portSeal || obstacle == d.starboardSeal)) continue;
                        throw new InvalidOperationException($"Diver blocked at {vessel.InverseTransformPoint(foot)} by {obstacle.name} in {obstacle.transform.parent?.name}.");
                    }
                }
            }
            ClearWalk(W(0,0,-8.42f),W(0,0,-15.77f));
            ClearWalk(W(-5.10f,0,-12),W(2.17f,0,-12));
            ClearWalk(W(0,0,-14.55f),W(0,0,-16.98f));
            ClearWalk(W(0,0,-20f),pressure.TransformPoint(new Vector3(-.75f,0,0)));
            ClearWalk(W(0,0,-16.98f), W(-3.55f,0,-16.98f));
            foreach(float x in new[]{-3.72f,-3.55f,-3.38f})
                ClearWalk(W(x,0,-16.98f),W(x,0,-24.28f));
            ClearWalk(W(-2.35f,0,-16.98f),footMark);
            ClearWalk(footMark,landingMark);
            ServiceDeckPassages.Validate(vessel);

            Require(factory && factory.processingLanes is { Length: 4 } && factory.belts.Length == 4 &&
                factory.rollers.Length == 28 && factory.processingLanes.All(l => l.spout && l.landing && l.intake && l.cutter) &&
                factory.processingLanes.Select(l => l.spout).Distinct().Count() == 2 &&
                factory.processingLanes.Select(l => l.landing.parent).Distinct().Count() == 4,
                "Two distribution spouts must feed four distinct working conveyor and cutter contact paths.");
            var skids=vessel.Find("Separation manifold and support skids");
            if (skids && skids.Find(LowPressFittings))
            {
                foreach (var lane in factory.processingLanes)
                {
                    var tread=factory.belts.Single(r=>r && r.transform.IsChildOf(lane.landing.parent));
                    var collider=lane.landing.parent.Find("Belt underframe").GetComponent<BoxCollider>();
                    var sample=tread.bounds.center;
                    Require(collider && collider.enabled && collider.Raycast(new Ray(sample+vessel.up*.2f,-vessel.up),
                        out var top,.3f) && Mathf.Abs(Vector3.Dot(top.point-sample,vessel.up))<.055f,
                        "Solid contact must meet the exposed tread on " + lane.landing.parent.name);
                    var shaft=lane.spout.GetComponentInParent<ProcessorDriveVisual>().firstShaft;
                    Require(Mathf.Abs(Vector3.Dot(lane.cutter.position-shaft.position,vessel.up))<.04f,
                        "The fish and debris contact must meet the moving shaft of " + lane.landing.parent.name);
                }
            }
            var mills = factory.GetComponentsInChildren<ProcessorDriveVisual>();
            Require(mills.Length == 2 && (mills[0].dischargedFractions & mills[1].dischargedFractions) == 0 &&
                (mills[0].dischargedFractions | mills[1].dischargedFractions) == 15,
                "Both presses must handle every material exactly once.");
            Debug.Log("[NEREID REDESIGN] Checked dry hand-offs, crew clearance with the production capsule, six windows, protected tank water, Gosha and four real material lanes.");
        }

        static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("[NEREID REDESIGN] " + description);
        }
    }
}
