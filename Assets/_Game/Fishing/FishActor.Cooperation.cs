using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    public sealed partial class FishActor
    {
        private sealed class HookLine
        {
            public readonly HarpoonTool Tool;
            public float Obstructed;
            public bool Clear = true;
            public HookLine(HarpoonTool tool) => Tool = tool;
        }

        private readonly List<HookLine> _hooks = new();
        private readonly RaycastHit[] _lineHits = new RaycastHit[32];

        private static Vector3 Anchor(HarpoonTool tool) => tool.transform.position + Vector3.up * .6f;
        private static bool ValidAngler(HarpoonTool tool) => tool != null && tool.IsServerInitialized
            && tool.Owner.IsActive && tool.Motor != null && !tool.Motor.IsHelpless;

        private void RemoveHook(int index)
        {
            var tool = _hooks[index].Tool;
            _hooks.RemoveAt(index);
            if (tool != null) tool.NotifyFishLost(this);
            _hooker = _hooks.Count > 0 ? _hooks[0].Tool : null;
        }

        private void ClearHooks(HarpoonTool keep = null)
        {
            for (int i = _hooks.Count - 1; i >= 0; i--)
                if (keep == null || _hooks[i].Tool != keep) RemoveHook(i);
            if (_hooks.Count == 0) _hooker = null;
        }

        private void ValidateHooks(float dt)
        {
            for (int i = _hooks.Count - 1; i >= 0; i--)
            {
                var line = _hooks[i];
                if (!ValidAngler(line.Tool) || line.Tool.HookedFish != this
                    || Vector3.Distance(Anchor(line.Tool), transform.position) > tuning.maxRange)
                {
                    RemoveHook(i);
                    continue;
                }
                line.Clear = LineClear(line.Tool);
                line.Obstructed = line.Clear ? 0f : line.Obstructed + dt;
                if (line.Obstructed > tuning.obstructionGrace) RemoveHook(i);
            }
        }

        private bool LineClear(HarpoonTool tool)
        {
            Vector3 origin = Anchor(tool), path = transform.position - origin;
            if (path.sqrMagnitude < .0001f) return true;
            int count = Physics.RaycastNonAlloc(origin, path.normalized, _lineHits, path.magnitude,
                tuning.hitMask, QueryTriggerInteraction.Ignore);
            // A full query buffer cannot prove a clear line.
            if (count == _lineHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = _lineHits[i].collider;
                if (hit.GetComponentInParent<FishActor>() != null || hit.GetComponentInParent<DiverMotor>() != null) continue;
                return false;
            }
            return true;
        }

        private int AlignedPullers()
        {
            if (!ValidAngler(_hooker) || !_hooker.Reeling || !LineClear(_hooker)) return 0;
            Vector3 direction = (Anchor(_hooker) - transform.position).normalized;
            int count = 1;
            foreach (var line in _hooks)
            {
                var tool = line.Tool;
                if (tool == _hooker || !ValidAngler(tool) || !tool.Reeling || !LineClear(tool)) continue;
                if (Vector3.Distance(Anchor(tool), transform.position) > tuning.maxRange) continue;
                Vector3 pull = (Anchor(tool) - transform.position).normalized;
                if (Vector3.Dot(direction, pull) >= tuning.cooperationAlignment) count++;
            }
            return count;
        }

        private bool CanCapture() => ValidAngler(_hooker) && (RequiresPartner || !_hooker.HasFullCreel)
            && Vector3.Distance(Anchor(_hooker), transform.position) <= tuning.captureRange
            && AlignedPullers() >= (RequiresPartner ? 2 : 1);
    }
}
