using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public static class WorldAcoustics
    {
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
