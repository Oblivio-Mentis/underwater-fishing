using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public static class WorldAcoustics
    {
        // The hull, pressure leaves and generated reef collision meshes use the Default layer.
        // End offsets exclude the listener and source contact surfaces. Dynamic crew and catch
        // colliders can share the layer; only the vessel or reef may obstruct the path.
        public static bool Obstructed(Vector3 listener, Vector3 emitter, RaycastHit[] scratch, int layers = 1)
        {
            Vector3 delta = emitter - listener;
            float distance = delta.magnitude;
            if (distance < .5f) return false;
            Vector3 direction = delta / distance;
            int count = Physics.RaycastNonAlloc(listener + direction * .16f, direction, scratch,
                distance - .32f, layers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = scratch[i].collider;
                if (collider.GetComponentInParent<DiverMotor>() || collider.GetComponentInParent<FishActor>()) continue;
                if (collider.GetComponentInParent<NereidPressureDoors>() || collider.GetComponentInParent<NereidAirlock>() ||
                    collider.GetComponentInParent<NereidVessel>() || collider.GetComponentInParent<ProceduralReef>()) return true;
            }
            return false;
        }

        public static float Wetness(Vector3 point)
        {
            var chamber = NereidAirlock.Active;
            if (chamber && chamber.Contains(point))
                return Mathf.InverseLerp(-.2f, .2f, chamber.WaterHeight - point.y);
            return DiverMotor.IsSealedInterior(point) ? 0f : 1f;
        }

        internal static float Cutoff(float listenerWet, float sourceWet, float distanceFraction, bool blocked)
        {
            float waterCutoff = Mathf.Lerp(8100f, 3400f, distanceFraction);
            float cutoff = Mathf.Lerp(18500f, waterCutoff, Mathf.Max(listenerWet, sourceWet));
            cutoff = Mathf.Lerp(cutoff, 3150f, Mathf.Abs(listenerWet - sourceWet));
            return blocked ? Mathf.Min(cutoff, 2300f) : cutoff;
        }
    }
}
