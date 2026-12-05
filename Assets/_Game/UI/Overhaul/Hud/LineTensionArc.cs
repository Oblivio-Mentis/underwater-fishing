using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    [DisallowMultipleComponent, RequireComponent(typeof(CanvasRenderer))]
    public sealed class LineTensionArc : MaskableGraphic
    {
        internal const float Caution = FishLesson.Caution;
        internal const float Danger = FishLesson.Danger;
        public enum Mode { Tension, Stamina }
        public Mode mode;
        [Min(1)] public float radius = 88f;
        [Min(1)] public float thickness = 9f;
        // Kept for compatibility with existing prefabs. V3-B.4 uses a constant-width instrument stroke.
        [Range(.12f, 1f)] public float thinEnd = .28f;
        [Range(0, 4)] public float loadExpansion = 1.4f;
        public float startAngle = 180f, endAngle = 90f;
        public float caution = Caution, danger = Danger;
        public Color track = new(8f / 255f, 20f / 255f, 24f / 255f, .68f);
        public Color easy = new(154f / 255f, 202f / 255f, 168f / 255f);
        public Color loaded = new(230f / 255f, 206f / 255f, 145f / 255f);
        public Color critical = new(216f / 255f, 135f / 255f, 137f / 255f);
        public Color stamina = new(215f / 255f, 229f / 255f, 223f / 255f);
        public Color marker = new(247f / 255f, 251f / 255f, 245f / 255f);
        float value, reveal = 1f, accent;
        bool crewResistance;
        FishLessonStage lessonStage;
        float phaseAge, lessonLight;

        internal void ShowLesson(FishLessonStage phase, bool held, float dt, bool reduce, float redDuration)
        {
            if (lessonStage != phase) phaseAge = 0;
            phaseAge += dt;
            bool pulse = phase switch
            {
                FishLessonStage.GreenIntro or FishLessonStage.EnterYellow or FishLessonStage.GreenResume => mode == Mode.Tension && held,
                FishLessonStage.YellowWarning or FishLessonStage.RedFailure => mode == Mode.Tension,
                FishLessonStage.StaminaFocus => mode == Mode.Stamina && held,
                _ => false
            };
            float period = phase == FishLessonStage.RedFailure ? Mathf.Max(.05f, redDuration) : 1.6f;
            float target = !pulse ? 0 : reduce ? .50f : .88f * (.5f - .5f * Mathf.Cos(phaseAge * Mathf.PI * 2 / period));
            float intensity = Mathf.MoveTowards(lessonLight, target, dt * 7f);
            if (lessonStage != phase || !Mathf.Approximately(lessonLight, intensity)) SetVerticesDirty();
            lessonStage = phase;
            lessonLight = intensity;
        }

        internal void SetCrewResistance(bool shared)
        {
            if (crewResistance == shared) return;
            crewResistance = shared;
            SetVerticesDirty();
        }

        internal float Load => value;
        internal bool Warning { get; private set; }

        public void ShowLoad(float load, bool warning = false)
        {
            float next = Mathf.Clamp01(load);
            if (value == next && Warning == warning) return;
            value = next;
            Warning = warning;
            SetVerticesDirty();
        }

        public void ShowStamina(float remaining) => ShowLoad(remaining);

        internal void ShowMotion(float lightPass, float dangerAccent)
        {
            float nextReveal = Mathf.Clamp01(lightPass);
            float nextAccent = Mathf.Clamp01(dangerAccent);
            if (Mathf.Abs(reveal - nextReveal) < .0001f && Mathf.Abs(accent - nextAccent) < .0001f) return;
            reveal = nextReveal;
            accent = nextAccent;
            SetVerticesDirty();
        }

        protected override void OnDisable()
        {
            reveal = 1f;
            accent = 0f;
            Warning = false;
            lessonStage = FishLessonStage.None;
            phaseAge = lessonLight = 0;
            base.OnDisable();
        }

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
                Ribbon(mesh, 0, 1, 4f, track, false);
                if (crewResistance)
                {
                    if (value > 0f)
                    {
                        Ribbon(mesh, 0, value, 7f, loaded, false, .10f * reveal);
                        Ribbon(mesh, 0, value, 0f, loaded, false);
                    }
                }
                else
                {
                    Ribbon(mesh, 0, 1, 7f + 3f * lessonLight, Color.white, true, .10f * reveal);
                    Ribbon(mesh, 0, 1, 0f, Color.white, true);
                }

                float needleLength = thickness + 8f;
                Color glow = marker;
                glow.a = (.10f + accent * .09f) * reveal;
                Tick(mesh, value, needleLength + 4f, 6.5f, glow);
                Tick(mesh, value, needleLength + 2.2f, 5.2f, track);
                Color needle = Color.Lerp(marker, Color.white, Warning ? .16f + accent * .18f : accent * .10f);
                Tick(mesh, value, needleLength, 3.1f, needle);
            }
            else
            {
                Ribbon(mesh, 0, 1, 3f, track, false);
                Color empty = stamina;
                empty.a = .20f;
                Ribbon(mesh, 0, 1, 0f, empty, false, 1f, .48f);
                // A real zero has no fill or rounded end cap; a real one fills the complete arc.
                if (value > 0f)
                {
                    Ribbon(mesh, 0, value, 5f + 3f * lessonLight, stamina, false, .11f * reveal);
                    Ribbon(mesh, 0, value, 0f, stamina, false);
                }
            }
        }

        float WidthAt(float fraction) => thickness;

        Color LoadInk(float fraction)
        {
            // Narrow transitions preserve the real gameplay risk boundaries at 0.60 and 0.82.
            const float blend = .022f;
            float first = Mathf.Clamp01(caution);
            float second = Mathf.Clamp(first, 1f, danger);
            Color band = Color.Lerp(easy, loaded, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(first - blend, first + blend, fraction)));
            band = Color.Lerp(band, critical, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(second - blend, second + blend, fraction)));
            float dangerLight = Mathf.SmoothStep(second - .008f, second + .008f, fraction) * (Warning ? .08f + accent * .16f : 0f);
            return Color.Lerp(band, marker, dangerLight);
        }

        Color InkAt(float fraction, Color ink, bool loadColors, float opacity)
        {
            Color pigment = loadColors ? LoadInk(fraction) : ink;
            bool lit = mode == Mode.Stamina ? lessonStage == FishLessonStage.StaminaFocus && ink == stamina : loadColors && (lessonStage switch
            {
                FishLessonStage.GreenIntro or FishLessonStage.EnterYellow or FishLessonStage.GreenResume => fraction < caution,
                FishLessonStage.YellowWarning => fraction >= caution && fraction < danger,
                FishLessonStage.RedFailure => fraction >= danger,
                _ => false
            });
            if (lit) pigment = Color.Lerp(pigment, Color.white, lessonLight);
            if (reveal < 1f)
            {
                float crest = Mathf.Clamp01(1f - Mathf.Abs(fraction - reveal) * 7f) * Mathf.Sin(reveal * Mathf.PI);
                pigment = Color.Lerp(pigment, marker, crest * .58f);
                pigment.a = Mathf.Max(pigment.a, crest * .72f);
            }
            // The broad ribbon under the active segment carries the halo.
            if (lit && opacity < 1f)
                opacity = Mathf.Lerp(opacity, .74f * reveal, lessonLight);
            pigment.a *= opacity;
            return pigment;
        }

        void Ribbon(VertexHelper mesh, float from, float to, float padding, Color ink, bool loadColors,
            float opacity = 1f, float widthScale = 1f)
        {
            int steps = Mathf.Max(2, Mathf.CeilToInt((to - from) * 72));
            int start = mesh.currentVertCount;
            for (int i = 0; i <= steps; i++)
            {
                float t = Mathf.Lerp(from, to, (float)i / steps);
                Vector2 ray = Radial(t);
                float half = (WidthAt(t) * widthScale + padding) * .5f;
                Color pigment = InkAt(t, ink, loadColors, opacity);
                var clear = new Color(pigment.r, pigment.g, pigment.b, 0f);
                mesh.AddVert(ray * (radius - half - .65f), clear, Vector2.zero);
                mesh.AddVert(ray * (radius - half), pigment, Vector2.zero);
                mesh.AddVert(ray * (radius + half), pigment, Vector2.zero);
                mesh.AddVert(ray * (radius + half + .65f), clear, Vector2.zero);
                if (i == 0) continue;
                for (int lane = 0; lane < 3; lane++)
                {
                    int a = start + (i - 1) * 4 + lane;
                    mesh.AddTriangle(a, a + 1, a + 5);
                    mesh.AddTriangle(a, a + 5, a + 4);
                }
            }
            Cap(mesh, from, padding, InkAt(from, ink, loadColors, opacity), false, widthScale);
            Cap(mesh, to, padding, InkAt(to, ink, loadColors, opacity), true, widthScale);
        }

        void Cap(VertexHelper mesh, float t, float padding, Color ink, bool end, float widthScale)
        {
            Vector2 ray = Radial(t);
            Vector2 outward = Vector2.Perpendicular(ray) * Mathf.Sign(endAngle - startAngle) * (end ? 1 : -1);
            Vector2 center = ray * radius;
            float half = (WidthAt(t) * widthScale + padding) * .5f;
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
                mesh.AddVert(center + direction * (half + .65f), transparent, Vector2.zero);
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
            Vector2 tangent = new(-ray.y, ray.x);
            Vector2 side = tangent * (width * .5f);
            Vector2 feather = tangent * .55f;
            Vector2 a = ray * (radius - length * .5f);
            Vector2 b = ray * (radius + length * .5f);
            Color clear = ink;
            clear.a = 0f;
            int start = mesh.currentVertCount;
            mesh.AddVert(a - side - feather, clear, Vector2.zero);
            mesh.AddVert(a - side, ink, Vector2.zero);
            mesh.AddVert(a + side, ink, Vector2.zero);
            mesh.AddVert(a + side + feather, clear, Vector2.zero);
            mesh.AddVert(b - side - feather, clear, Vector2.zero);
            mesh.AddVert(b - side, ink, Vector2.zero);
            mesh.AddVert(b + side, ink, Vector2.zero);
            mesh.AddVert(b + side + feather, clear, Vector2.zero);
            for (int lane = 0; lane < 3; lane++)
            {
                int index = start + lane;
                mesh.AddTriangle(index, index + 1, index + 5);
                mesh.AddTriangle(index, index + 5, index + 4);
            }
            TickCap(mesh, a, tangent, -ray, width * .5f, ink);
            TickCap(mesh, b, tangent, ray, width * .5f, ink);
        }

        static void TickCap(VertexHelper mesh, Vector2 center, Vector2 tangent, Vector2 outward, float half, Color ink)
        {
            int first = mesh.currentVertCount;
            mesh.AddVert(center, ink, Vector2.zero);
            Color clear = ink;
            clear.a = 0f;
            const int segments = 8;
            for (int i = 0; i <= segments; i++)
            {
                float angle = Mathf.PI * i / segments;
                Vector2 direction = tangent * Mathf.Cos(angle) + outward * Mathf.Sin(angle);
                mesh.AddVert(center + direction * half, ink, Vector2.zero);
                mesh.AddVert(center + direction * (half + .55f), clear, Vector2.zero);
                if (i == 0) continue;
                int index = first + i * 2 - 1;
                mesh.AddTriangle(first, index, index + 2);
                mesh.AddTriangle(index, index + 1, index + 3);
                mesh.AddTriangle(index, index + 3, index + 2);
            }
        }
    }
}
