using UnityEngine;

namespace Raid.Nereid
{
    [DisallowMultipleComponent]
    public sealed class NereidJawVolume : MonoBehaviour
    {
        [Tooltip("Half width, half height and half depth in local metres.")]
        public Vector3 radii = new(1.54f, 1.49f, .85f);
        public static readonly Vector3 LegacyCenter = new(0, 1.45f, 8.57f);

        public bool Contains(Vector3 worldPosition) => Inside(transform.InverseTransformPoint(worldPosition), radii);

        static bool Inside(Vector3 position, Vector3 size)
        {
            if (Mathf.Abs(position.z) > size.z || size.x <= 0 || size.y <= 0) return false;
            float x = position.x / size.x;
            float y = position.y / size.y;
            return x * x + y * y < 1f;
        }

        internal static bool LegacyContains(Vector3 point)
            => Inside(point - LegacyCenter, new Vector3(1.54f, 1.49f, .85f));

        void OnDrawGizmosSelected()
        {
            var old = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, .55f, .18f);
            for (int i = 0; i < 36; i++)
            {
                float a = i * Mathf.PI / 18f, b = (i + 1) * Mathf.PI / 18f;
                var front = new Vector3(Mathf.Cos(a) * radii.x, Mathf.Sin(a) * radii.y, radii.z);
                var next = new Vector3(Mathf.Cos(b) * radii.x, Mathf.Sin(b) * radii.y, radii.z);
                var depth = Vector3.forward * (2 * radii.z);
                Gizmos.DrawLine(front, next);
                Gizmos.DrawLine(front - depth, next - depth);
                if (i % 9 == 0) Gizmos.DrawLine(front, front - depth);
            }
            Gizmos.matrix = old;
        }
    }
}
