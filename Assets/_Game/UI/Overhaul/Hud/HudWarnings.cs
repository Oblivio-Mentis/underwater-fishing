using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class HudWarnings : UiView
    {
        internal enum Signal { None, Oxygen, CriticalAir, Hypoxia, Reserve, Pressure, CriticalPressure, Attack, Impact, Wave, Trap, Down, Dead }
        readonly float[] nextPulse = new float[(int)Signal.Dead + 1];
        public RectTransform safe, card;
        public HudWarningEdges edges;
        public Image glyph, rule, escapeTrack, escapeFill;
        public TMP_Text title, detail;
        Signal signal;
        DiverMotor observed;
        RaidWorld observedWorld;
        [Header("Predator warning")]
        [SerializeField, Range(.05f, .85f)] float pursuitOpacity = .43f;
        [SerializeField, Range(.1f, 1f)] float windupOpacity = .61f;
        [SerializeField, Range(.2f, 1f)] float impactOpacity = .92f;
        [SerializeField, Min(.02f)] float fadeIn = .18f, fadeOut = .32f;
        [SerializeField, Min(.1f)] float impactDuration = .58f;
        [SerializeField, Min(.01f)] float bearingSmoothing = .065f;

        int impactSequence, airBand, threatId = -1;
        float lastHealth, hurtUntil, opened, pulseStarted;
        float threatGoal, threatAlpha, hitAlpha, hitAt = float.NegativeInfinity;
        float threatAngle, threatVelocity;
        bool trackingAngle;
        Vector3 threatOrigin, hitOrigin;
        Camera eye;
        ThreatDirector observedThreats;
        Color tint;
        bool critical;

        internal void Refresh(UiContext context, float air)
        {
            var now = Time.unscaledTime;
            var player = context.Player;
            var threats = context.Threats;
            if (observed != player || observedWorld != context.World || observedThreats != threats)
            {
                observed = player;
                observedWorld = context.World;
                observedThreats = threats;
                eye = null;
                ClearPredatorEdges();
                impactSequence = 0;
                if (threats) threats.TryGetPredatorImpact(player, out impactSequence, out _);
                lastHealth = player.Health;
                hurtUntil = 0;
                airBand = 0;
                signal = Signal.None;
                System.Array.Clear(nextPulse, 0, nextPulse.Length);
            }
            if (!eye) eye = player.GetComponentInChildren<Camera>();
            threatGoal = 0;
            bool available = !player.IsDead && !player.IsInside && !UiInputGate.Modal;
            if (available && threats &&
                threats.TryGetPredatorThreat(player, threatId, out int source, out var origin, out bool committed))
            {
                threatId = source;
                threatOrigin = origin;
                threatGoal = committed ? windupOpacity : pursuitOpacity;
            }
            else threatId = -1;

            bool directedHit = false;
            if (threats && threats.TryGetPredatorImpact(player, out int sequence, out var impactPosition) &&
                sequence != impactSequence)
            {
                impactSequence = sequence;
                if (available)
                {
                    hitOrigin = impactPosition;
                    hitAt = now;
                    hurtUntil = 0;
                    directedHit = true;
                }
            }
            if (!directedHit && now - hitAt >= impactDuration && player.Health < lastHealth - 1 &&
                !player.IsHypoxic && !player.IsTrapped && !player.IsDead)
                hurtUntil = now + 1.7f;
            lastHealth = player.Health;
            if (player.IsInside) airBand = 0;
            else if (air <= .10f) airBand = 2;
            else if (air <= .20f || airBand > 0 && air < .24f) airBand = airBand == 2 && air < .13f ? 2 : 1;
            else airBand = 0;
            Signal next = Choose(context, now);
            if (next == Signal.None)
            {
                signal = next;
                Active(card, false);
                return;
            }
            UiText.Warning(next, context, air, out var name, out var advice, out var mark, out critical);
            if (next != signal)
            {
                signal = next;
                bool fresh = now >= nextPulse[(int)next];
                opened = fresh ? now : now - 5;
                pulseStarted = fresh ? now : now - 2;
                if (fresh) nextPulse[(int)next] = now + 9;
            }
            bool expanded = now - opened < 4.5f || next is Signal.Down or Signal.Dead or Signal.Trap or Signal.Hypoxia;
            tint = critical ? UiTheme.Red : UiTheme.Amber;
            if (next == Signal.Dead) tint = UiTheme.Muted;
            bool sub = expanded && advice.Length > 0;
            float scale = HudEdgePanel.ReadableScale(GetComponentInParent<Canvas>());
            card.localScale = Vector3.one * scale;
            float width = Mathf.Min(350, Mathf.Max(202, safe.rect.width * .39f / scale));
            Active(card, true);
            bool breaking = next == Signal.Trap && player.CanBreakRaidGrip;
            UiKit.Place(card, Vector2.zero, Vector2.zero, new(27, 162), new(width, breaking ? 87 : sub ? 76 : 44));
            HudEdgePanel.AtTop(glyph.rectTransform, 12, sub ? -13 : -7, 30, 30);
            HudEdgePanel.AtTop(title.rectTransform, 49, sub ? -7 : -6, width - 59, 32);
            HudEdgePanel.AtTop(detail.rectTransform, 49, -35, width - 58, 36);
            glyph.color = rule.color = title.color = tint;
            glyph.sprite = DiveInstruments.Art(mark);
            Set(title, name);
            Active(detail, sub);
            if (sub) Set(detail, advice);
            Active(escapeTrack, breaking);
            if (breaking)
            {
                float progress = player.TryGetComponent<RescueTool>(out var rescue) ? rescue.DisplayProgress : 0;
                HudEdgePanel.AtTop(escapeTrack.rectTransform, 49, -73, width - 65, 5);
                escapeFill.rectTransform.anchorMin = Vector2.zero;
                escapeFill.rectTransform.anchorMax = new Vector2(progress, 1);
                escapeFill.rectTransform.offsetMin = escapeFill.rectTransform.offsetMax = Vector2.zero;
            }

        }

        Signal Choose(UiContext context, float now)
        {
            var player = context.Player;
            if (player.IsDead) return Signal.Dead;
            if (player.IsHypoxic) return Signal.Hypoxia;
            if (now < hurtUntil) return Signal.Impact;
            if (player.AirReserveRemaining > 0) return Signal.Reserve;
            if (airBand == 2) return Signal.CriticalAir;
            if (DiverMotor.PressureEnabled && !player.IsInside && player.PressureStress >= player.tuning.stressDanger) return Signal.CriticalPressure;
            if (context.DefendingReservoir && (!context.Threats.DefenseActive || context.Threats.DefenseAlarm)) return Signal.Wave;
            if (airBand == 1) return Signal.Oxygen;
            if (DiverMotor.PressureEnabled && !player.IsInside && player.PressureStress >= player.tuning.stressWarning) return Signal.Pressure;
            return Signal.None;
        }

        internal static bool AttackNearby(UiContext context)
        {
            var threats = context.Threats;
            return threats && context.Player && !context.Player.IsInside && !context.Player.IsDead &&
                threats.TryGetPredatorThreat(context.Player, -1, out _, out _, out _);
        }

        internal void Animate()
        {
            var app = UiRoot.Instance;
            if (!observed || !eye || !app || !app.Context.Connected || observed.IsDead ||
                app.Page != UiPage.None || UiInputGate.WorldLoading || !gameObject.activeInHierarchy)
            {
                ClearPredatorEdges();
                return;
            }

            float dt = Time.unscaledDeltaTime;
            threatAlpha = Mathf.MoveTowards(threatAlpha, threatGoal, dt / Mathf.Max(.02f, threatGoal > threatAlpha ? fadeIn : fadeOut));
            Vector2 direction = threatAlpha > .001f ? Bearing(eye.transform, threatOrigin) : Vector2.zero;
            if (threatAlpha > .001f && direction != Vector2.zero)
            {
                float target = Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg;
                if (trackingAngle)
                    threatAngle = Mathf.SmoothDampAngle(threatAngle, target, ref threatVelocity, bearingSmoothing, Mathf.Infinity, dt);
                else { threatAngle = target; threatVelocity = 0; trackingAngle = true; }
                float rad = threatAngle * Mathf.Deg2Rad;
                direction = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
            }
            else trackingAngle = false;

            float age = Mathf.Clamp01((Time.unscaledTime - hitAt) / Mathf.Max(.1f, impactDuration));
            float impulse = Mathf.Clamp01(app.Settings.hitImpulse);
            float hitGoal = impactOpacity * Mathf.Lerp(.55f, 1f, impulse) * (1f - age * age);
            hitAlpha = Mathf.MoveTowards(hitAlpha, hitGoal, dt * (hitGoal > hitAlpha ? 18f : 7f));
            float flash = Mathf.Clamp01(1f - (Time.unscaledTime - pulseStarted) / .95f);
            float vital = signal is Signal.None or Signal.Dead ? 0f :
                (critical ? .11f : .045f) + impulse * flash * flash * (critical ? .55f : .28f);
            Vector2 hitDirection = hitAlpha > .001f ? Bearing(eye.transform, hitOrigin) : Vector2.zero;
            edges.Present(direction, threatAlpha, hitDirection, hitAlpha, tint, vital);
        }

        // A level target in front maps to the top, directly behind to the bottom.
        // On the flanks, elevation moves the hot spot continuously along the screen edge.
        internal static Vector2 Bearing(Transform view, Vector3 source)
        {
            Vector3 offset = source - view.position;
            if (offset.sqrMagnitude < .000001f) return Vector2.zero;
            Vector3 local = view.InverseTransformDirection(offset.normalized);
            float horizontal = new Vector2(local.x, local.z).magnitude;
            if (horizontal < .0001f) return local.y >= 0 ? Vector2.up : Vector2.down;

            float azimuth = Mathf.Atan2(local.x, local.z);
            float elevation = Mathf.Atan2(local.y, horizontal);
            float angle = azimuth - elevation * (local.x / horizontal);
            // Within a small cone overhead or underfoot, the horizontal azimuth loses
            // meaning. Converge smoothly to the corresponding vertical edge.
            const float polarCone = .22f;
            if (horizontal < polarCone)
            {
                float pole = local.y >= 0 ? 0f : Mathf.PI * (azimuth < 0 ? -1f : 1f);
                angle = Mathf.Lerp(pole, angle, Mathf.SmoothStep(0f, 1f, horizontal / polarCone));
            }
            return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
        }

        void ClearPredatorEdges()
        {
            threatId = -1;
            threatGoal = threatAlpha = hitAlpha = 0;
            hitAt = float.NegativeInfinity;
            trackingAngle = false;
            edges.enabled = false;
        }
    }
}
