using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    // The exhibit has no solid colliders. Aim in each mounted gun's own frame so the
    // walking volume stays clear and a rotated bench on a moving vessel still works.
    public sealed class HarpoonDisplay : MonoBehaviour
    {
        static readonly List<HarpoonDisplay> displays = new();
        HarpoonVisualRig[] guns;

        void OnEnable()
        {
            guns = GetComponentsInChildren<HarpoonVisualRig>();
            displays.Add(this);
        }

        void OnDisable() => displays.Remove(this);

        internal static Transform InSight(Ray ray, float reach)
        {
            Transform target = null;
            float nearest = reach;
            foreach (var display in displays)
            foreach (var gun in display.guns)
            {
                if (!gun || !gun.isActiveAndEnabled) continue;
                var frame = gun.transform;
                // Include the grip, muzzle and a small margin around the half-size displays.
                var bounds = new Bounds(new Vector3(0, 0, .13f), new Vector3(.26f, .34f, .82f));
                var local = new Ray(frame.InverseTransformPoint(ray.origin), frame.InverseTransformVector(ray.direction));
                if (!bounds.IntersectRay(local, out float distance)) continue;
                float metres = Vector3.Distance(ray.origin, frame.TransformPoint(local.GetPoint(distance)));
                if (metres > nearest) continue;
                nearest = metres;
                target = frame;
            }
            return target && !Physics.Raycast(ray, nearest, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? target : null;
        }
    }
}
