using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    [DisallowMultipleComponent, RequireComponent(typeof(CanvasRenderer))]
    public sealed class LineTensionArc : MaskableGraphic
    {
        internal const float Caution = .60f;
        internal const float Danger = .82f;
        public enum Mode { Tension, Stamina }
        public Mode mode;
        [Min(1)] public float radius = 88f;
        [Min(1)] public float thickness = 9f;
        [Range(.12f,1f)] public float thinEnd = .28f;
        [Range(0,4)] public float loadExpansion = 1.4f;
        public float startAngle = 180f, endAngle = 90f;
        public float caution = Caution, danger = Danger;
        public Color track = new(8f / 255f, 20f / 255f, 24f / 255f, .68f);
        public Color easy = new(194f / 255f, 223f / 255f, 202f / 255f);
        public Color loaded = new(240f / 255f, 226f / 255f, 170f / 255f);
        public Color critical = new(233f / 255f, 169f / 255f, 167f / 255f);
        public Color stamina = new(165f / 255f, 232f / 255f, 219f / 255f);
        public Color marker = new(247f / 255f, 251f / 255f, 245f / 255f);
        float value;
        internal float Load => value;
        internal bool Warning { get; private set; }

        public void ShowLoad(float load, bool warning = false)
        {
            Warning = warning;
            float next = Mathf.Clamp01(load);
            if (Mathf.Abs(value - next) < .0005f) return;
            value = next;
            SetVerticesDirty();
        }

        public void ShowStamina(float remaining) => ShowLoad(remaining);

        Vector2 Radial(float fraction)
        {
            float angle = Mathf.Lerp(startAngle, endAngle, fraction) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (mode == Mode.Tension)
            {
                Ribbon(mesh, 0, 1, 4, track, false);
                Ribbon(mesh, 0, 1, 0, Color.white, true);
                float needleLength = WidthAt(value) + 7;
                Tick(mesh, value, needleLength + 2, 4.5f, track);
                Tick(mesh, value, needleLength, 2.4f, marker);
            }
            else
            {
                Ribbon(mesh, 0, 1, 3, track, false);
                Ribbon(mesh, 0, 1, 0, new Color(.025f,.14f,.22f,.86f), false);
                if (value > .0001f) Ribbon(mesh, 0, value, 0, stamina, false);
            }
        }

        float WidthAt(float fraction) => mode == Mode.Stamina ? thickness :
            Mathf.Lerp(thickness*thinEnd,thickness+value*loadExpansion,Mathf.SmoothStep(0,1,fraction));

        Color LoadInk(float fraction)
        {
            const float blend = .035f;
            Color band = Color.Lerp(easy,loaded,Mathf.SmoothStep(0,1,Mathf.InverseLerp(caution-blend,caution+blend,fraction)));
            return Color.Lerp(band,critical,Mathf.SmoothStep(0,1,Mathf.InverseLerp(danger-blend,danger+blend,fraction)));
        }

        void Ribbon(VertexHelper mesh, float from, float to, float padding, Color ink, bool loadColors)
        {
            int steps = Mathf.Max(2,Mathf.CeilToInt((to-from)*64));
            int start = mesh.currentVertCount;
            for (int i=0;i<=steps;i++)
            {
                float t=Mathf.Lerp(from,to,(float)i/steps);
                Vector2 ray=Radial(t);
                float half=(WidthAt(t)+padding)*.5f;
                Color pigment=loadColors ? LoadInk(t) : ink;
                var clear=new Color(pigment.r,pigment.g,pigment.b,0);
                mesh.AddVert(ray*(radius-half-.7f),clear,Vector2.zero);
                mesh.AddVert(ray*(radius-half),pigment,Vector2.zero);
                mesh.AddVert(ray*(radius+half),pigment,Vector2.zero);
                mesh.AddVert(ray*(radius+half+.7f),clear,Vector2.zero);
                if (i==0) continue;
                for(int lane=0;lane<3;lane++)
                {
                    int a=start+(i-1)*4+lane;
                    mesh.AddTriangle(a,a+1,a+5);
                    mesh.AddTriangle(a,a+5,a+4);
                }
            }
            Cap(mesh, from, padding, loadColors ? LoadInk(from) : ink, false);
            Cap(mesh, to, padding, loadColors ? LoadInk(to) : ink, true);
        }

        void Cap(VertexHelper mesh, float t, float padding, Color ink, bool end)
        {
            Vector2 ray = Radial(t);
            Vector2 outward = Vector2.Perpendicular(ray) * Mathf.Sign(endAngle - startAngle) * (end ? 1 : -1);
            Vector2 center = ray * radius;
            float half = (WidthAt(t) + padding) * .5f;
            int first = mesh.currentVertCount;
            mesh.AddVert(center, ink, Vector2.zero);
            Color transparent = ink;
            transparent.a = 0;
            const int segments = 8;
            for (int i = 0; i <= segments; i++)
            {
                float angle = Mathf.PI * i / segments;
                Vector2 direction = ray * Mathf.Cos(angle) + outward * Mathf.Sin(angle);
                mesh.AddVert(center + direction * half, ink, Vector2.zero);
                mesh.AddVert(center + direction * (half + .7f), transparent, Vector2.zero);
                if (i == 0) continue;
                int a = first + i * 2 - 1;
                mesh.AddTriangle(first, a, a + 2);
                mesh.AddTriangle(a, a + 1, a + 3);
                mesh.AddTriangle(a, a + 3, a + 2);
            }
        }

        void Tick(VertexHelper mesh, float fraction, float length, float width, Color ink)
        {
            Vector2 ray = Radial(fraction);
            Vector2 side = new Vector2(-ray.y, ray.x) * (width * .5f);
            Vector2 a = ray * (radius - length * .5f), b = ray * (radius + length * .5f);
            int start = mesh.currentVertCount;
            mesh.AddVert(a - side, ink, Vector2.zero);
            mesh.AddVert(a + side, ink, Vector2.zero);
            mesh.AddVert(b + side, ink, Vector2.zero);
            mesh.AddVert(b - side, ink, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
