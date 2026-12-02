using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class KrakenComposition : MonoBehaviour
    {
        public enum PaintMotion { None, Mantle, Water }

        [Serializable] public sealed class Plate
        {
            public RawImage graphic;
            [Range(0, 1)] public float depth;
            public Vector2 wavePixels;
            [Min(.5f)] public float period = 12f;
            public float phase, spatialFrequency = 5f;
            public bool eyelid;
            public Vector2 seamHeights;
            public PaintMotion paintMotion;
            [NonSerialized] internal Material ink;
            [NonSerialized] internal KrakenArmGraphic arm;
        }

        [Serializable] public sealed class Veil
        {
            public RawImage graphic;
            public Vector2 drift;
            [Range(0, 1)] public float height, opacity;
            [NonSerialized] internal Material ink;
        }

        public RectTransform painting;
        public Plate[] plates;
        public Veil[] mist;
        public RawImage rays;
        [Header("Motion in original painting pixels")]
        public Vector2 pointerTravel = new(3.2f, 1.8f);
        [FormerlySerializedAs("breathing")] public Vector2 idleSway = new(1.25f, 1.6f);
        [Min(1)] public float swayPeriod = 13f;
        [Header("Mantle expansion from exhale to inhale, in painting pixels")]
        public Vector2 mantleExcursion = new(17, 24);
        [Min(1)] public float breathingPeriod = 7.6f;
        [Range(.2f,.8f)] public float inhaleFraction = .40f;
        [Header("Current in the painted water")]
        public Vector2 waterTravel = new(64, 13);
        [Min(1)] public float waterPeriod = 8.5f;
        [Header("Blink")]
        public Vector2 blinkInterval = new(4.8f, 8.6f);
        [Min(.05f)] public float closeTime = .52f, openTime = .76f;
        [Min(0)] public float closedHold = .085f;
        [Range(0, .3f)] public float rayStrength = .06f;
        [Min(1)] public float rayPeriod = 18f;

        static readonly int Wave = Shader.PropertyToID("_Wave"), Offset = Shader.PropertyToID("_Offset"),
            Lid = Shader.PropertyToID("_Lid"), Drift = Shader.PropertyToID("_Drift"), Light = Shader.PropertyToID("_Light"),
            PlateRect = Shader.PropertyToID("_PlateRect"), Breath = Shader.PropertyToID("_Breath"), WaterFlow = Shader.PropertyToID("_WaterFlow"),
            TipAngle = Shader.PropertyToID("_TipAngle"), View = Shader.PropertyToID("_View");
        readonly System.Random blinkRandom = new(317);
        Material rayInk;
        float clock, nextBlink, motion = 1;
        Vector2 pointer;

        void Awake()
        {
            foreach (var p in plates)
            {
                p.ink = InstanceInk(p.graphic);
                p.arm = p.graphic as KrakenArmGraphic;
                if (p.paintMotion != PaintMotion.Mantle) continue;
                var rect = p.graphic.rectTransform;
                Vector2 min = rect.anchoredPosition + rect.rect.min - painting.rect.min;
                Vector2 art = painting.rect.size;
                p.ink.SetVector(PlateRect, new Vector4(min.x/art.x, min.y/art.y, rect.rect.width/art.x, rect.rect.height/art.y));
            }
            foreach (var h in mist) h.ink = InstanceInk(h.graphic);
            rayInk = InstanceInk(rays);
            rayInk.SetVector(Drift, Vector4.zero);
            if (UiRoot.Instance && UiRoot.Instance.Settings.reduceInterfaceMotion) motion = 0;
            ScheduleBlink();
            Fit();
        }

        static Material InstanceInk(RawImage graphic)
        {
            var instance = new Material(graphic.material);
            graphic.material = instance;
            return instance;
        }

        void OnRectTransformDimensionsChange() => Fit();

        void Fit()
        {
            if (!painting) return;
            Vector2 size = ((RectTransform)transform).rect.size;
            Vector2 art = painting.sizeDelta;
            float scale = Mathf.Max(size.x / art.x, size.y / art.y) * 1.012f;
            painting.localScale = new Vector3(scale, scale, 1);
            // Retain the crown on ultrawide and favour the eyes when cropping the sides.
            painting.anchoredPosition = new Vector2(-(art.x * scale - size.x) * .22f, -(art.y * scale - size.y) * .35f);
        }

        void ScheduleBlink() => nextBlink = clock + Mathf.Lerp(blinkInterval.x, blinkInterval.y, (float)blinkRandom.NextDouble());

        void Update()
        {
            // Resume on the next pose after a stall or window switch.
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            clock += dt;
            bool reduced = UiRoot.Instance && UiRoot.Instance.Settings.reduceInterfaceMotion;
            motion = Mathf.MoveTowards(motion, reduced ? 0f : 1f, dt * 3);
            var mouse = Mouse.current;
            Vector2 aim = Vector2.zero;
            if (Application.isFocused && mouse != null)
            {
                var pos = mouse.position.ReadValue();
                aim = new Vector2(Mathf.Clamp(2 * pos.x / Mathf.Max(1, Screen.width) - 1, -1, 1),
                                  Mathf.Clamp(2 * pos.y / Mathf.Max(1, Screen.height) - 1, -1, 1));
            }
            pointer = Vector2.Lerp(pointer, aim, 1f - Mathf.Exp(-dt * 3f));
            float sway = clock * (2 * Mathf.PI / Mathf.Max(1, swayPeriod));
            Vector2 idle = Vector2.Scale(idleSway, new Vector2(Mathf.Sin(sway), Mathf.Cos(sway))) + Vector2.Scale(pointer, pointerTravel);
            mistTime += dt * motion;
            float phase = Mathf.Repeat(mistTime / Mathf.Max(1, breathingPeriod), 1);
            float breath = phase < inhaleFraction ? phase / inhaleFraction : (1 - phase) / (1 - inhaleFraction);
            Vector2 artSize = painting.rect.size;
            float expansion = (Mathf.SmoothStep(0, 1, breath) - .5f) * motion;
            var excursion = new Vector4(mantleExcursion.x / artSize.x * expansion, mantleExcursion.y / artSize.y * expansion, 0, 0);
            float blink = 0, t = clock - nextBlink;
            if (t >= 0)
            {
                if (t < closeTime) blink = Mathf.SmoothStep(0, 1, t / closeTime);
                else if (t < closeTime + closedHold) blink = 1;
                else if (t < closeTime + closedHold + openTime) blink = Mathf.SmoothStep(1, 0, (t-closeTime-closedHold)/openTime);
                else ScheduleBlink();
            }
            foreach (var p in plates)
            {
                p.ink.SetVector(Offset, idle * (p.depth * motion));
                p.ink.SetVector(Wave, new Vector4(p.wavePixels.x * motion, p.wavePixels.y * motion,
                    p.phase + clock * (2 * Mathf.PI / Mathf.Max(.5f, p.period)), p.spatialFrequency));
                if (p.arm)
                {
                    float curl = mistTime * (2 * Mathf.PI / Mathf.Max(1, p.arm.curlPeriod)) + p.arm.curlPhase;
                    p.ink.SetFloat(TipAngle, Mathf.Sin(curl) * p.arm.curlDegrees * Mathf.Deg2Rad * motion);
                }
                if (p.eyelid) p.ink.SetVector(Lid, new Vector4(1, blink * motion, p.seamHeights.x, p.seamHeights.y));
                if (p.paintMotion == PaintMotion.Mantle) p.ink.SetVector(Breath, excursion);
                if (p.paintMotion == PaintMotion.Water)
                    p.ink.SetVector(WaterFlow, new Vector4(waterTravel.x/artSize.x * motion, waterTravel.y/artSize.y * motion,
                        Mathf.Repeat(mistTime / Mathf.Max(1, waterPeriod), 1), 0));
            }
            foreach (var h in mist)
            {
                h.ink.SetVector(Drift, new Vector4(h.drift.x * mistTime, h.drift.y * mistTime, h.opacity, h.height));
                float depth = 1 - h.height;
                h.ink.SetVector(View, new Vector4(-pointer.x * .012f * depth * motion, -pointer.y * .009f * depth * motion,
                    mistTime * (.003f + .007f * depth), 0));
            }
            rayInk.SetFloat(Light, rayStrength * (1 + .18f * Mathf.Sin(mistTime * 2 * Mathf.PI / Mathf.Max(1, rayPeriod))));
        }

        float mistTime;
        void OnDestroy()
        {
            if (plates != null) foreach (var p in plates) if (p.ink) Destroy(p.ink);
            if (mist != null) foreach (var h in mist) if (h.ink) Destroy(h.ink);
            if (rayInk) Destroy(rayInk);
        }
    }
}
