using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static partial class ServiceDeckPassages
    {
        const float StairHalfWidth = .73f;

        static void BuildStairs(Transform assemblies)
        {
            var centre = (Foot + Landing) * .5f;
            var steps = new ShipSectionMesh(assemblies, Vector3.zero, "Bridge stair treads and rails", centre);
            var carriage = new ShipSectionMesh(assemblies, Vector3.zero, "Bridge stair carriage", centre);
            var lining = new ShipSectionMesh(assemblies, Vector3.zero, "Upper companionway inner cheeks", centre);
            var deck = Finish("Matte graphite deck");
            var frame = Finish("Graphite forged frames");
            var steel = Finish("Machined titanium");
            var ochre = Finish("Rescue ochre");
            var enamel = Finish("Petrol marine enamel");

            const int treadCount = 48;
            float rise = (Landing.y - Foot.y) / treadCount;
            float going = (Foot.z - Landing.z) / treadCount;
            for (int i = 0; i < treadCount; i++)
            {
                var nose = Foot + new Vector3(0, rise * (i + 1), -going * i);
                steps.Box(deck, nose + new Vector3(0, -rise * .5f, -going * .5f),
                    new(2 * StairHalfWidth, rise, going + .003f), default, .008f);
                steps.Box(frame, nose + new Vector3(0, -.009f, -.015f),
                    new(2 * StairHalfWidth - .05f, .022f, .034f), default, .005f);
                if (i == 0 || i == treadCount - 1)
                    foreach (int side in new[] { -1, 1 })
                        steps.Box(ochre, nose + new Vector3(side * .52f, .003f, -.019f),
                            new(.19f, .006f, .019f), default, .002f);
            }

            // A single walking plane under the tread noses keeps the camera steady on the climb.
            var half = Vector3.right * StairHalfWidth;
            var down = Vector3.down * .15f;
            var a = Foot - half;
            var b = Foot + half;
            var c = Landing + half;
            var d = Landing - half;
            carriage.Face(frame, a, b, c, d);
            carriage.Face(frame, d + down, c + down, b + down, a + down);
            carriage.Face(frame, a, d, d + down, a + down);
            carriage.Face(frame, c, b, b + down, c + down);
            carriage.Face(frame, b, a, a + down, b + down);
            carriage.Face(frame, d, c, c + down, d + down);
            foreach (int side in new[] { -1, 1 })
            {
                var inset = Vector3.right * (side * (StairHalfWidth - .075f));
                var start = Foot + inset;
                var end = Landing + inset;
                steps.Beam(frame, start + down * .6f, end + down * .6f, .085f, .14f);
                steps.Guard(frame, steel, start, end, .55f);
                steps.Collision((start + end) * .5f + Vector3.up * .28f,
                    new(.07f, .52f, (end - start).magnitude), Quaternion.LookRotation(end - start));
            }

            // The deck above the machinery is wider on the port side. Take up that
            // difference behind the inner cheek so the steps and rails stay parallel.
            foreach (int side in new[] { -1, 1 })
            {
                float inner = centre.x + side * StairHalfWidth;
                float outer = side < 0 ? BridgeTrunkAuthoring.Port - .02f : BridgeTrunkAuthoring.Starboard + .02f;
                void Section(float t, out Vector3 bottom, out Vector3 top)
                {
                    var p = Vector3.LerpUnclamped(Foot, Landing, t);
                    bottom = new(inner, p.y - .15f, p.z);
                    float roof = BridgeTrunkAuthoring.Ceiling(p.z) + .05f;
                    float blend = Mathf.InverseLerp(.46f, .58f, t);
                    top = new(inner, Mathf.Lerp(p.y + .16f, roof, blend), p.z);
                }
                var cross = Vector3.right * (outer - inner);
                var panels = new[] { .46f, .58f, .79f, 1.015f };
                for (int i = 1; i < panels.Length; i++)
                {
                    Section(panels[i - 1], out var b0, out var t0);
                    Section(panels[i], out var b1, out var t1);
                    void Panel(Vector3 first, Vector3 second, Vector3 third, Vector3 fourth)
                    {
                        if (side > 0) lining.Face(enamel, first, second, third, fourth);
                        else lining.Face(enamel, fourth, third, second, first);
                    }
                    Panel(b0, t0, t1, b1);
                    Panel(b0 + cross, b1 + cross, t1 + cross, t0 + cross);
                    Panel(t0, t0 + cross, t1 + cross, t1);
                    Panel(b0, b1, b1 + cross, b0 + cross);
                    if (i == 1) Panel(b0, b0 + cross, t0 + cross, t0);
                    if (i == panels.Length - 1) Panel(b1, t1, t1 + cross, b1 + cross);
                    var facing = Vector3.right * (-side * .011f);
                    steps.Beam(frame, b0 + facing + Vector3.up * .22f, b1 + facing + Vector3.up * .22f, .035f, .10f);
                    if (i >= 2)
                        steps.Beam(frame, b0 + facing, t0 + facing, .045f, .06f);
                }
            }

            var overhead = new ShipSectionMesh(assemblies, Vector3.zero, "Bridge stair overhead lining", centre + Vector3.up * 2);
            BuildStairCeiling(overhead, enamel, frame);
            // The bridge floor ends just short of the transverse bulkhead. Return its
            // sill on each flank, leaving the full stair width flush with the deck.
            foreach (int side in new[] { -1, 1 })
            {
                float inner = Landing.x + side * StairHalfWidth;
                float outer = side * 4.35f;
                overhead.Box(frame, new((inner + outer) * .5f, Landing.y + .012f, -24.81f),
                    new(Mathf.Abs(outer - inner), .14f, .43f), default, .012f);
            }
            // The horizontal bridge crown is higher than the inclined trunk at this joint.
            float crownBottom = BridgeTrunkAuthoring.Ceiling(-24.93f) - .095f;
            const float crownTop = 7.49f;
            overhead.Box(enamel, new(0, (crownBottom + crownTop) * .5f, -24.94f),
                new(8.70f, crownTop - crownBottom, .22f), default, .018f);
            Save(overhead);
            Save(steps);
            Save(carriage);
            Save(lining);
            foreach (var solid in new[] { carriage.node, lining.node, overhead.node })
                solid.gameObject.AddComponent<MeshCollider>().sharedMesh = solid.GetComponent<MeshFilter>().sharedMesh;
        }

        static void BuildStairCeiling(ShipSectionMesh roof, Material panel, Material trim)
        {
            // One folded sheet crosses the flat deckhead, its change of pitch and the sloped trunk.
            float left = Foot.x - StairHalfWidth, right = Foot.x + StairHalfWidth;
            float[] x = { BridgeTrunkAuthoring.Port - .07f, left, left + .13f, right - .13f, right, BridgeTrunkAuthoring.Starboard + .07f };
            float[] depth = { .025f, .17f, .11f, .11f, .17f, .025f };
            var sections = new[] { -16.18f, BridgeTrunkAuthoring.Knee, -24.97f };
            Vector3 Skin(int edge, float z) => new(x[edge], BridgeTrunkAuthoring.Ceiling(z) - depth[edge], z);
            Vector3 Back(int edge, float z) => new(x[edge], BridgeTrunkAuthoring.Ceiling(z) + .09f, z);
            for (int i = 1; i < sections.Length; i++)
            {
                float front = sections[i - 1], aft = sections[i];
                int last = x.Length - 1;
                for (int edge = 0; edge < last; edge++)
                {
                    int next = edge + 1;
                    roof.Face(panel, Skin(edge, front), Skin(edge, aft), Skin(next, aft), Skin(next, front));
                    if (i == 1) roof.Face(trim, Skin(edge, front), Skin(next, front), Back(next, front), Back(edge, front));
                    if (i == sections.Length - 1) roof.Face(trim, Skin(next, aft), Skin(edge, aft), Back(edge, aft), Back(next, aft));
                }
                roof.Face(panel, Back(0, front), Back(last, front), Back(last, aft), Back(0, aft));
                roof.Face(trim, Skin(0, front), Back(0, front), Back(0, aft), Skin(0, aft));
                roof.Face(trim, Skin(last, aft), Back(last, aft), Back(last, front), Skin(last, front));
            }
        }
    }
}
