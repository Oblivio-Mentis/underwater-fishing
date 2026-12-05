using UnityEngine;

namespace Raid.Nereid
{
    internal static class NereidReservoirGlass
    {
        internal static Collider Surface => NereidDeckNavigation.Active ? NereidDeckNavigation.Active.reservoirGlass : null;

        internal static bool CanInspect(DiverMotor diver)
        {
            var glass = Surface;
            if (!glass || !diver || !diver.IsInside || diver.IsHelpless || diver.gameObject.scene != glass.gameObject.scene) return false;
            var ray = new Ray(diver.transform.position + Vector3.up * .6f, diver.AimDirection);
            return Physics.Raycast(ray, out var hit, 9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider == glass;
        }
    }
}
