using System;
using System.Reflection;
using Raid.Nereid;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Editor
{
    public static class FishCollisionChecks
    {
        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        // Run against the actual movement code, with disposable geometry far from the loaded scene.
        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run collision checks in a separate batch editor.");
            var previousVessel = NereidVessel.Active;
            var previousLock = NereidAirlock.Active;
            GameObject fishObject = null, wall = null, shipObject = null, lockObject = null;
            try
            {
                Active<NereidVessel>(null);
                Active<NereidAirlock>(null);
                var origin = new Vector3(500, 500, 500);
                fishObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                fishObject.name = "Fish collision regression fixture";
                var fish = fishObject.AddComponent<FishActor>();
                typeof(FishActor).GetField("_origin", PrivateInstance).SetValue(fish, origin);
                float radius = (float)typeof(FishActor).GetProperty("SwimRadius", PrivateInstance).GetValue(fish);
                wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = origin + Vector3.right * 4;
                wall.transform.localScale = new Vector3(.04f, 10, 10);

                Place(fish, origin);
                Move(fish, Vector3.right * 20);
                Require(fish.transform.position.x <= wall.transform.position.x - radius, "A long reel/tug step crossed a thin wall.");
                Require(Clear(fish, fish.transform.position), "Fish body overlaps the wall after sweep.");
                Require(!ReleasedClear(origin, origin + Vector3.right * 20, radius), "A released pocket fish crossed the wall.");

                Place(fish, origin + Vector3.up * (5 + radius * .5f));
                Move(fish, Vector3.right * 20);
                Require(fish.transform.position.x < wall.transform.position.x, "Fin/body grazing above a wall was missed by the sweep.");

                Place(fish, wall.transform.position);
                Require((bool)Call(fish, "ResolveSwimOverlap"), "Could not recover an initial wall penetration.");
                Require(Clear(fish, fish.transform.position), "Initial wall penetration was retained.");
                Object.DestroyImmediate(wall);
                wall = null;

                shipObject = new GameObject("Fish exclusion fixture");
                shipObject.transform.SetPositionAndRotation(origin + Vector3.forward * 40, Quaternion.Euler(0, 33, 0));
                shipObject.transform.localScale = new Vector3(2, 1.5f, 2);
                var vessel = shipObject.AddComponent<NereidVessel>();
                vessel.sealedRooms = new[] { new Bounds(Vector3.zero, new Vector3(12, 8, 16)) };
                Active(vessel);
                Place(fish, shipObject.transform.TransformPoint(Vector3.left * 10));
                Move(fish, shipObject.transform.right * 40);
                Require(shipObject.transform.InverseTransformPoint(fish.transform.position).x < -6,
                    "Fish entered a translated/scaled/rotated submarine interior.");
                Place(fish, shipObject.transform.position);
                Require(!Clear(fish, fish.transform.position), "Interior spawn was accepted.");
                Require((bool)Call(fish, "ResolveSwimOverlap") && Clear(fish, fish.transform.position),
                    "An existing fish inside the submarine was not recovered outside.");

                lockObject = new GameObject("Open airlock fish exclusion fixture");
                lockObject.transform.position = origin + Vector3.forward * 80;
                var airlock = lockObject.AddComponent<NereidAirlock>();
                Active(airlock);
                Place(fish, lockObject.transform.position + new Vector3(14, 2, 0));
                Move(fish, Vector3.left * 20);
                Require(fish.transform.position.x > lockObject.transform.position.x + airlock.ChamberBounds.max.x,
                    "Fish entered the open ocean-side hatch.");
                Require(!Clear(fish, lockObject.transform.position + airlock.ChamberBounds.center),
                    "An airlock spawn was accepted without a closed door collider.");
                Require(!ReleasedClear(lockObject.transform.position + new Vector3(14, 2, 0),
                    lockObject.transform.position + new Vector3(4, 2, 0), radius), "A released pocket fish entered the open hatch.");
                Debug.Log("RAID_FISH_COLLISION_PASS: thin wall, whole-body grazing, initial overlap, transformed submarine, interior recovery, open hatch, cosmetic releases.");
            }
            finally
            {
                Active(previousVessel);
                Active(previousLock);
                foreach (var go in new[] { fishObject, wall, shipObject, lockObject })
                    if (go != null) Object.DestroyImmediate(go);
                Physics.SyncTransforms();
            }
        }

        static void Active<T>(T value) => typeof(T).GetProperty("Active", BindingFlags.Public | BindingFlags.Static).SetValue(null, value);
        static object Call(FishActor fish, string method, params object[] args) => typeof(FishActor).GetMethod(method, PrivateInstance).Invoke(fish, args);
        static void Move(FishActor fish, Vector3 movement) => Call(fish, "MoveSafely", movement);
        static bool Clear(FishActor fish, Vector3 point) => (bool)Call(fish, "IsSwimPositionClear", point);
        static bool ReleasedClear(Vector3 start, Vector3 end, float radius) => (bool)typeof(FishActor)
            .GetMethod("ReleasedFishPathClear", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { start, end, radius });
        static void Place(FishActor fish, Vector3 point) { fish.transform.position = point; Physics.SyncTransforms(); }
        static void Require(bool passed, string message) { if (!passed) throw new InvalidOperationException(message); }
    }
}
