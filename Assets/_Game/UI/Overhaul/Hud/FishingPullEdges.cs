using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    [RequireComponent(typeof(CanvasRenderer)), DefaultExecutionOrder(940)]
    public sealed class FishingPullEdges : MaskableGraphic
    {
        // Left, right and bottom can fade independently during a change of side.
        Vector3 target, shown;
        DiverMotor viewer;
        RaidWorld world;
        int expeditionDepth, inputFrame;

        internal void Show(Vector2 direction, float strength)
        {
            inputFrame = Time.frameCount;
            var pull = direction * Mathf.Clamp01(strength);
            target = new Vector3(Mathf.Max(0, -pull.x), Mathf.Max(0, pull.x), Mathf.Max(0, -pull.y));
        }

        static float Follow(float current, float goal, float dt)
        {
            float rate = goal > current ? 11f : 6f;
            float next = goal + (current - goal) * Mathf.Exp(-rate * dt);
            return Mathf.Abs(next - goal) < .001f ? goal : next;
        }

        void LateUpdate()
        {
            if (inputFrame != Time.frameCount) target = Vector3.zero;
            if (target == Vector3.zero && shown == Vector3.zero) return;
            var app = UiRoot.Instance;
            var context = app ? app.Context : null;
            if (context == null || !context.Connected || app.Page != UiPage.None || UiInputGate.Modal
                || UiInputGate.WorldLoading || context.Player.IsDead || !context.Player.IsOwner)
            {
                ClearPull();
                return;
            }
            int currentDepth = context.World ? context.World.CurrentDepth : 0;
            if (viewer != context.Player || world != context.World || expeditionDepth != currentDepth)
            {
                shown = Vector3.zero;
                viewer = context.Player;
                world = context.World;
                expeditionDepth = currentDepth;
                SetVerticesDirty();
            }
            if (shown.Equals(target)) return;
            float dt = Time.unscaledDeltaTime;
            shown = new Vector3(Follow(shown.x, target.x, dt), Follow(shown.y, target.y, dt), Follow(shown.z, target.z, dt));
            SetVerticesDirty();
        }

        void ClearPull()
        {
            target = Vector3.zero;
            if (shown == Vector3.zero) return;
            shown = Vector3.zero;
            SetVerticesDirty();
        }

        protected override void OnDisable()
        {
            target = shown = Vector3.zero;
            viewer = null;
            world = null;
            base.OnDisable();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = GetPixelAdjustedRect();
            var alongSide = Vector2.up * r.height * .85f;
            var inward = Vector2.right * r.width * .18f;
            Strip(mesh, r.min, alongSide, inward, shown.x);
            Strip(mesh, new Vector2(r.xMax, r.yMin), alongSide, -inward, shown.y);
            Strip(mesh, r.min, Vector2.right * r.width, Vector2.up * r.height * .18f, shown.z);
        }

        static void Strip(VertexHelper mesh, Vector2 start, Vector2 along, Vector2 inward, float strength)
        {
            if (strength < .002f) return;
            for (int i = 0; i <= 8; i++)
            {
                float t = i / 8f;
                float taper = Mathf.Sin(t * Mathf.PI);
                Vector2 edge = start + along * t;
                int index = mesh.currentVertCount;
                mesh.AddVert(edge, new Color(.72f, .96f, 1, strength * taper * .62f), Vector2.zero);
                mesh.AddVert(edge + inward * taper, Color.clear, Vector2.zero);
                if (i == 0) continue;
                mesh.AddTriangle(index - 2, index - 1, index);
                mesh.AddTriangle(index - 1, index + 1, index);
            }
        }
    }
}
