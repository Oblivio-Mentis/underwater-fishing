using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SkillWires : MaskableGraphic
    {
        public struct Link
        {
            public SkillId? From, To;
            public Vector2[] Points;
            public Color Tint;
            public bool Owned;
            public Link(SkillId? from, SkillId? to, params object[] path) { From = from; To = to; Points = null; Tint = default; Owned = false; }
            public Link(SkillId? from, SkillId? to, Vector2 start, Vector2 end, Color tint, bool owned)
            { From = from; To = to; Points = new[] { start, end }; Tint = tint; Owned = owned; }
        }

        readonly List<Link> links = new();
        [Min(1)] public float width = 2f;
        [Range(0, .6f)] public float halo = .22f;
        public Color unavailable = new(.18f, .24f, .27f, .8f);

        internal void SetLinks(IEnumerable<Link> paths)
        {
            links.Clear();
            if (paths != null) links.AddRange(paths);
            if (links.Count == 0) impulseEnds = 0;
            SetVerticesDirty();
        }

        [Min(.1f)] public float impulseSeconds = .58f;
        float impulseEnds;
        Vector2 impulseAt;
        internal void Illuminate(Vector2 source){ impulseAt=source; impulseEnds=Time.unscaledTime+impulseSeconds; SetVerticesDirty(); }
        void Update()
        {
            if(impulseEnds==0)return;
            if(Time.unscaledTime>=impulseEnds)impulseEnds=0;
            SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            foreach (var link in links)
            {
                if (link.Points == null) continue;
                Color tint = link.Owned ? Color.Lerp(link.Tint, UiTheme.Text, .32f) : Color.Lerp(unavailable, link.Tint, .68f);
                for (int i = 1; i < link.Points.Length; i++) Curve(mesh, link.Points[i - 1], link.Points[i], tint);
            }
        }

        void Curve(VertexHelper mesh, Vector2 start, Vector2 end, Color tint)
        {
            var glow = new Color(tint.r, tint.g, tint.b, tint.a * halo);
            float midway = (start.y + end.y) * .5f;
            var first = new Vector2(start.x, midway);
            var second = new Vector2(end.x, midway);
            const int segments = 16;
            var previous = start;
            for (int i = 1; i <= segments; i++)
            {
                float t = (float)i / segments;
                float s = 1 - t;
                Vector2 next = s * s * s * start + 3 * s * s * t * first + 3 * s * t * t * second + t * t * t * end;
                Stroke(mesh, previous, next, width + 3, glow);
                float pulse=0;
                if (impulseEnds > 0)
                {
                    bool from = Mathf.Abs(start.x - impulseAt.x) < 1 && Mathf.Abs(start.y - impulseAt.y) < 125;
                    bool to = Mathf.Abs(end.x - impulseAt.x) < 1 && Mathf.Abs(end.y - impulseAt.y) < 125;
                    float elapsed = 1 - (impulseEnds - Time.unscaledTime) / impulseSeconds;
                    if (from || to) pulse = Mathf.Clamp01(1 - 4.5f * Mathf.Abs((from ? t : 1 - t) - elapsed));
                }
                if (pulse > 0) Stroke(mesh, previous, next, width + 5 * pulse, new Color(tint.r,tint.g,tint.b,pulse*.26f));
                Stroke(mesh, previous, next, width + 2*pulse, Color.Lerp(tint,UiTheme.Text,pulse));
                previous = next;
            }
        }

        static void Stroke(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color tint)
        {
            Vector2 side = Vector2.Perpendicular((b - a).normalized) * width * .5f;
            int first = mesh.currentVertCount;
            mesh.AddVert(a - side, tint, Vector2.zero);
            mesh.AddVert(a + side, tint, Vector2.zero);
            mesh.AddVert(b + side, tint, Vector2.zero);
            mesh.AddVert(b - side, tint, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }
    }
}
