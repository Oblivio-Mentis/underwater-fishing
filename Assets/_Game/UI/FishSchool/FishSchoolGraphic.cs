using System;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // One static mesh. The four kinds of quad share a material, including the opaque water.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FishSchoolGraphic : Graphic
    {
        static readonly ProfilerMarker TickMarker = new("IGUI.FishSchool.Clock");
        static readonly int Clock = Shader.PropertyToID("_Clock");
        static readonly int Layout = Shader.PropertyToID("_Layout");
        // Clockwise degrees measured from twelve o'clock, then length, lane and silhouette.
        static readonly Vector4[] School = {
            new(2, .052f, .013f, 2), new(34, .130f, .008f, 1), new(46, .031f, -.050f, 2),
            new(74, .213f, .003f, 0), new(110, .066f, -.009f, 2), new(130, .109f, .025f, 1),
            new(155, .046f, .031f, 2), new(192, .193f, -.002f, 3), new(221, .046f, .008f, 2),
            new(249, .186f, -.014f, 1), new(284, .039f, .023f, 2), new(298, .080f, -.014f, 3),
            new(335, .140f, -.005f, 0)
        };
        FishSchoolStyle style;
        Material ink;
        double epoch;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || RAID_IGUI_REVIEW
        internal long LastClockAlloc { get; private set; }
#endif

        public void Prepare(FishSchoolStyle settings)
        {
            style = settings;
            ink = new Material(style.shader) { name = "Fish School (instance)" };
            ink.SetFloat("_Visibility", 1);
            ink.SetTexture("_Water", style.water);
            ink.SetVector("_Edge", style.edge);
            ink.SetVector("_WaterLight", style.waterLight);
            ink.SetVector("_CoreLight", style.coreLight);
            ink.SetVector("_Field", new Vector4(style.coreStrength, style.ringStrength, style.ringWidth, style.rayStrength));
            ink.SetVector("_Swim", new Vector4(2 * Mathf.PI / style.orbitSeconds, style.radius, style.wander, style.haloStrength));
            ink.SetVector("_Shaft", new Vector4(2 * Mathf.PI / style.rayPeriod, style.raySwayDegrees * Mathf.Deg2Rad, style.rayPhase, style.haloWidth));
            material = ink;
            raycastTarget = true;
        }

        internal void SetVisibility(float alpha) => ink.SetFloat("_Visibility", alpha);

        public override Texture mainTexture => style ? style.atlas : Texture2D.whiteTexture;
        protected override void OnEnable()
        {
            epoch = Time.realtimeSinceStartupAsDouble;
            if (ink) ink.SetFloat(Clock, 0);
            base.OnEnable();
        }

        void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || RAID_IGUI_REVIEW
            long before = GC.GetAllocatedBytesForCurrentThread();
#endif
            using (TickMarker.Auto()) ink.SetFloat(Clock, (float)(Time.realtimeSinceStartupAsDouble - epoch));
#if UNITY_EDITOR || DEVELOPMENT_BUILD || RAID_IGUI_REVIEW
            LastClockAlloc = GC.GetAllocatedBytesForCurrentThread() - before;
#endif
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!ink) return;
            Rect rect = rectTransform.rect;
            float side = Mathf.Min(rect.width, rect.height);
            if (side < 1) return;
            Vector2 span = rect.size / side;
            ink.SetVector(Layout, new Vector4(side, span.x, span.y, style.opacity));
            Tile(mesh, rect, side, span, 0, Vector4.zero, new Rect(0,0,1,1));

            for (int i = 0; i < style.rayCount; i++)
            {
                float angle = -.72f + 2 * Mathf.PI * i / style.rayCount + .21f * Mathf.Sin(i * 3.8f);
                Tile(mesh, rect, side, new Vector2(.47f, .27f * style.rayWidth), 1,
                    new Vector4(angle, i, style.rayCount, 0), UV(0,256,512,256));
            }
            for (int i = 0; i < style.particles; i++)
            {
                float angle = 2 * Mathf.PI * Mathf.Repeat(i * .618034f + .07f, 1);
                Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
                float reach = .53f * Mathf.Min(span.x / Mathf.Max(.001f, Mathf.Abs(dir.x)), span.y / Mathf.Max(.001f, Mathf.Abs(dir.y)));
                float diameter = Mathf.Lerp(style.size.x, style.size.y, Hash(i,13)) * 1.8f / 1080;
                float speed = Mathf.Lerp(style.speed.x, style.speed.y, Hash(i,29)) / 1080;
                Tile(mesh, rect, side, Vector2.one * diameter, 2, new Vector4(angle, reach, speed, Hash(i,47)), UV(544,256,96,96));
            }
            foreach (Vector4 fish in School)
            {
                // Texture includes the local halo margins. Length describes the solid silhouette.
                float width = fish.y * 1.43f * style.fishScale;
                Tile(mesh, rect, side, new Vector2(width, width * 200 / 256), 3,
                    new Vector4(fish.x * Mathf.Deg2Rad, fish.z, fish.w, fish.y), UV((int)fish.w*256,0,256,200), 8);
            }
        }

        static float Hash(int index, int salt)
        {
            uint x = (uint)(index + 1) * 2654435761u + (uint)salt * 2246822519u;
            x ^= x >> 15;
            x *= 3266489917u;
            return (x >> 8) * (1f / 16777216);
        }

        static Rect UV(int x, int y, int w, int h) =>
            new Rect((x + .5f) / 1024, 1 - (y + h - .5f) / 512, (w - 1f) / 1024, (h - 1f) / 512);

        static void Tile(VertexHelper mesh, Rect rect, float side, Vector2 size, int kind, Vector4 motion, Rect uv, int strips = 1)
        {
            int first = mesh.currentVertCount;
            for (int j = 0; j <= strips; j++)
            {
                float u = (float)j / strips;
                for (int k = 0; k < 2; k++)
                {
                    Vector2 offset = new((u - .5f) * size.x, (k - .5f) * size.y);
                    UIVertex v = UIVertex.simpleVert;
                    v.position = rect.center + side * offset;
                    v.uv0 = new Vector4(uv.x + u * uv.width, uv.y + k * uv.height);
                    v.uv1 = new Vector4(offset.x, offset.y, kind, u);
                    v.uv2 = motion;
                    mesh.AddVert(v);
                }
                if (j == 0) continue;
                int n = first + 2 * j;
                mesh.AddTriangle(n - 2, n - 1, n);
                mesh.AddTriangle(n, n - 1, n + 1);
            }
        }

        protected override void OnDestroy()
        {
            if (ink) Destroy(ink);
            base.OnDestroy();
        }
    }
}
