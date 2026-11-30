using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static partial class NereidIndustrialInterior02
    {
        static void Hall(Transform room)
        {
            var mouth = new Vector3(0, 1.56f, 7.41f);
            foreach (int side in new[] { -1, 1 })
            {
                string hand = side < 0 ? "Port" : "Starboard";
                // Face quarters bridge onto the reaction shoes. The lower opening remains usable for feeding.
                foreach (float angle in new[] { -24f, 47f })
                {
                    float turn = side > 0 ? angle : 180f - angle;
                    var ring = Place(room, "ContainmentQuadrant", hand + " collar / " + (angle < 0 ? "lower key" : "upper key"),
                        mouth, new(0, 0, turn));
                    // The face is a horizontal oval, not a diametrically enlarged circle. Apply stretch
                    // outside the rotational joint so all four arcs reach the same machined collar.
                    var sleeve = Group(room, ring.name + " | casting datum");
                    sleeve.localPosition = mouth;
                    sleeve.localScale = new(1.23f, .95f, 1);
                    ring.SetParent(sleeve, false);
                    ring.localPosition = Vector3.zero;
                    UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(ring);
                }
                Place(room, "GraftTrunnion", hand + " containment thrust bearing", new(side * 3.19f, 1.88f, 7.20f),
                    new(0, 0, side > 0 ? 0 : 180), new(1.17f, 1.17f, 1));
                foreach (float z in new[] { 3.39f, 6.67f })
                {
                    float yaw = side > 0 ? 0 : 180;
                    Place(room, "VaultHaunch", hand + " coaming knee " + z, new(side * 4.82f, 3.82f, z),
                        new(0, yaw, 0), new(1.08f, 1.18f, 1.06f));
                }
                foreach (float z in new[] { -4.85f, -2.97f, -1.09f, .79f, 2.48f })
                    Place(room, "DeckSill", hand + " glass retaining shoe " + z, new(side * 2.48f, .012f, z),
                        default, new(.86f, .69f, 1.77f));
                foreach (float z in new[] { -3.91f, .72f })
                {
                    var prism = new Vector3(side * 2.46f, -.13f, z);
                    Place(room, "TankPrism", hand + " aquarium light " + z, prism, new(-17, side * 90, 0));
                }
                float litZ = side < 0 ? -3.91f : .72f;
                WorkingLight(room, hand + " tank grazer", new(side * 2.32f, -.17f, litZ),
                    new(-side * .56f, -1.69f, litZ + .79f), new(.60f, .88f, .91f), 4.15f, 8.1f, 75f);
                Place(room, "PressureBay", hand + " collar maintenance cover", new(side * 4.73f, 1.64f, 7.68f),
                    default, new(1.18f, 1.15f, 1));
                Place(room, "DoggedHatch", hand + " grease manifold access", new(side * 4.73f, 1.57f, 7.50f),
                    default, Vector3.one * .76f);
            }
            Place(room, "CableRace", "Feed instrumentation harness", new(-3.72f, 2.73f, 7.42f));
            Place(room, "PressureDial", "Preload manometer", new(-3.94f, 2.12f, 7.44f), default, Vector3.one * 1.13f);
            Place(room, "GuardLamp", "Mouth maintenance lamp", new(-4.64f, 2.59f, 7.46f), default, Vector3.one * 1.05f);
        }

        static void FittingShop(Transform room)
        {
            var top = new Vector3(3.69f, 0, -8.57f);
            Place(room, "CalibrationBench", "Machinist's bench", top);
            Place(room, "PressureVise", "Pressure jaw assembly", top + new Vector3(.84f, .905f, -.052f));
            Place(room, "HarpoonFieldstrip", "Stripped harpoon / spareline and tips", top + new Vector3(-.49f, .923f, -.05f));
            var locker = Place(room, "PartsLocker", "Drawer cabinet / consumables", new(5.46f, 0, -8.82f), new(0, 24, 0));
            Obstacle(locker, new(0, .71f, 0), new(.65f, 1.42f, .53f));
            Place(room, "CableRace", "Power race below toolboard", new(3.68f, 1.19f, -8.255f),
                default, new(1.26f, .71f, .71f));
            Place(room, "PressureDial", "Calibration reference pressure", new(4.73f, 1.76f, -8.34f),
                default, Vector3.one * .87f);
            Place(room, "GuardLamp", "Bench shielded worklight", new(3.64f, 2.04f, -8.34f),
                default, new(1.13f, .92f, 1));
            Place(room, "PressureBay", "Skills console side access", new(4.99f, .73f, -10.99f),
                new(0, 90, 0), new(.90f, .94f, 1));
            Place(room, "CableRace", "Console service bus", new(4.94f, .34f, -11.17f),
                new(0, 90, 0), new(1.29f, .77f, .83f));
            Place(room, "SplitSaddle", "Pressure take-off", new(4.91f, .91f, -11.30f),
                new(0, 90, 0), Vector3.one * .55f);
            Place(room, "ServiceDeck", "Service technician standing plate", new(3.50f, .008f, -10.63f),
                new(0, 90, 0), new(.89f, .61f, 1.08f));
        }

        static void Bridge(Transform room)
        {
            foreach (int sign in new[] { -1, 1 })
            {
                string hand = sign < 0 ? "Port" : "Starboard";
                float x = -.23f + sign * 1.70f;
                var wing = Place(room, "HelmWing", hand + " sounding table", new(x, 4.85f, -29.35f), new(0, 180 + sign * 8, 0));
                Obstacle(wing, new(0, .475f, .035f), new(1.52f, .94f, .65f));
                Place(room, "SoundingRepeater", hand + " hooded gauge bank", new(x, 6.043f, -29.58f),
                    new(0, 180 + sign * 8, 0), new(.94f, .86f, 1));
                for (int i = -1; i <= 1; ++i)
                {
                    Vector3 mark = new Vector3(x, 6.033f, -29.58f) +
                        Quaternion.Euler(0, 180 + sign * 8, 0) * new Vector3(i * .275f, 0, -.059f);
                    Place(room, "PressureDial", hand + " sounding dial " + (i + 2), mark,
                        new(0, 180 + sign * 8, i * 24), Vector3.one * .67f);
                }
                var chair = Place(room, "PilotSeat", hand + " suspension watch seat",
                    new(x, 4.85f, -28.06f), new(0, sign * 8, 0), Vector3.one * 1.09f);
                Obstacle(chair, new(0, .424f, 0), new(.46f, .82f, .45f));
                Place(room, "GuardLamp", hand + " recessed chart lamp", new(x, 6.72f, -30.01f),
                    new(-45, 180, 0), new(.85f, .81f, .76f));
            }
            Place(room, "DoggedHatch", "Sounding log locker door", new(3.595f, 5.47f, -26.74f),
                new(0, 90, 0), Vector3.one * .69f);
        }
    }
}
