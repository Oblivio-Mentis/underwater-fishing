using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Mark = Raid.UI.DiveInstruments.Mark;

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
        int bite, airBand;
        float lastHealth, lastAir, hurtUntil, hurtSide, opened, pulseStarted;
        Color tint;
        bool critical;

        internal void Refresh(UiContext context, float air)
        {
            var now = Time.unscaledTime;
            var player = context.Player;
            var threats = context.Threats;
            if (observed != player || observedWorld != context.World)
            {
                observed = player;
                observedWorld = context.World;
                bite = threats ? threats.BiteSequence : 0;
                lastHealth = player.Health;
                lastAir = player.Oxygen;
                hurtUntil = 0;
                airBand = 0;
                signal = Signal.None;
                System.Array.Clear(nextPulse, 0, nextPulse.Length);
            }
            if (threats && bite != threats.BiteSequence)
            {
                bite = threats.BiteSequence;
                if (threats.BiteVictim == player.OwnerId) { hurtUntil = now + 1.9f; hurtSide = -Vector3.Dot(player.transform.right, threats.BiteDirection.normalized); }
            }
            if (player.Health < lastHealth - 1 && !player.IsHypoxic && !player.IsTrapped && !player.IsDead && hurtUntil < now)
            { hurtUntil = now + 1.7f; hurtSide = 0; }
            if (threats && !player.IsInside && lastAir - player.Oxygen >= 3 && !player.IsTrapped && !player.IsDead && hurtUntil < now)
            {
                var reef = threats.Reef;
                float facing = 0;
                bool eel = reef.Deep && reef.EelPhase >= 2 && (reef.Eel - player.transform.position).sqrMagnitude < 16;
                if (eel) facing = Vector3.Dot(player.transform.right, (reef.Eel - player.transform.position).normalized);
                if (eel) { hurtUntil = now + 1.7f; hurtSide = facing; }
            }
            lastHealth = player.Health;
            lastAir = player.Oxygen;
            if (player.IsInside) airBand = 0;
            else if (air <= .10f) airBand = 2;
            else if (air <= .20f || airBand > 0 && air < .24f) airBand = airBand == 2 && air < .13f ? 2 : 1;
            else airBand = 0;
            Signal next = Choose(context, now);
            if (next == Signal.None)
            {
                signal = next;
                Active(card, false);
                edges.enabled = false;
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
            edges.enabled = next != Signal.Dead;
            Animate();
        }

        Signal Choose(UiContext context, float now)
        {
            var player = context.Player;
            if (player.IsDead) return Signal.Dead;
            if (player.IsTrapped) return Signal.Trap;
            if (player.IsHelpless) return Signal.Down;
            if (player.IsHypoxic) return Signal.Hypoxia;
            if (now < hurtUntil) return Signal.Impact;
            if (player.AirReserveRemaining > 0) return Signal.Reserve;
            if (airBand == 2) return Signal.CriticalAir;
            if (!player.IsInside && AttackNearby(context)) return Signal.Attack;
            if (DiverMotor.PressureEnabled && !player.IsInside && player.PressureStress >= player.tuning.stressDanger) return Signal.CriticalPressure;
            if (context.DefendingReservoir && (!context.Threats.DefenseActive || context.Threats.DefenseAlarm)) return Signal.Wave;
            if (airBand == 1) return Signal.Oxygen;
            if (DiverMotor.PressureEnabled && !player.IsInside && player.PressureStress >= player.tuning.stressWarning) return Signal.Pressure;
            return Signal.None;
        }

        internal static bool AttackNearby(UiContext context)
        {
            var threats = context.Threats;
            if (!threats) return false;
            if (threats.RaidHunterTargets(context.Player.OwnerId)) return true;
            if (!threats.Reef.Active) return false;
            Vector3 here = context.Player.transform.position;
            if (ReefHabitats.InShelter(here)) return false;
            var reef = threats.Reef;
            return threats.OceanAttackNear(here, context.Player.OwnerId) || (threats.AnglerStage == ThreatDirector.HuntStage.Pursuit && (threats.AnglerPosition - here).sqrMagnitude < 169) || reef.Deep && reef.EelPhase == 2 && (reef.Eel - here).sqrMagnitude < 49;
        }

        internal void Animate()
        {
            if (!edges.enabled || !card.gameObject.activeInHierarchy) return;
            float elapsed = Time.unscaledTime - pulseStarted;
            float envelope = Mathf.Clamp01(1 - elapsed / .95f);
            float impact = UiRoot.Instance != null ? Mathf.Clamp01(UiRoot.Instance.Settings.hitImpulse) : 1f;
            float steady = critical ? .11f : .045f;
            edges.Set(tint, steady + impact * envelope * envelope * (critical ? .55f : .28f), signal == Signal.Impact ? hurtSide : 0);
        }
    }
}
