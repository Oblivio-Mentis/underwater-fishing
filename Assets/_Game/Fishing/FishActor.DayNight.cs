using UnityEngine;

namespace Raid
{
    public sealed partial class FishActor
    {
        bool nightSuppressed;

        internal void SetNightSuppressed(bool night)
        {
            if (!IsServerInitialized || nightSuppressed == night) return;
            nightSuppressed = night;
            // Catches keep their CargoId and owner across the night.
            if (Mode is FishMode.Captured or FishMode.Transported || goshaCarried) return;
            if (night)
            {
                ClearFishing();
                _depthActive = false;
                var state = _snapshot.Value;
                state.Active = false;
                state.HookCount = 0;
                _snapshot.Value = state;
                foreach (var shape in _colliders) shape.enabled = false;
            }
            else EnterHabitat(depthTier == RaidWorld.Instance.CurrentDepth);
        }
    }
}
