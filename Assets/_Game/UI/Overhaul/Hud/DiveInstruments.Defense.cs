using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class DiveInstruments
    {
        // The sparse reference uses light and numerals, not another instrument frame.
        static readonly Color DefenseReadoutInk = new(226f / 255f, 240f / 255f, 237f / 255f);
        static readonly Color DefenseReadoutGain = new(247f / 255f, 255f, 252f / 255f);
        static readonly Color DefenseReadoutLoss = new(201f / 255f, 113f / 255f, 113f / 255f);
        const float DefenseReadoutEntrySeconds = .18f;
        const float DefenseReadoutWaveAccentSeconds = .26f;
        const float DefenseReadoutValueAccentSeconds = .20f;

        CanvasGroup defenseReadoutGroup;
        Canvas defenseReadoutCanvas;
        TMP_Text defenseReadoutWaveCaption;
        Image[] defenseReadoutIcons;
        DiverMotor defenseReadoutPlayer;
        RaidWorld defenseReadoutWorld;
        bool defenseReadoutReady;
        bool defenseReadoutObserved;
        bool defenseReadoutCombat;
        bool defenseReadoutHasValues;
        float defenseReadoutOpacity;
        float defenseReadoutEntryStartedAt;
        float defenseReadoutCanvasScale = -1f;
        float defenseReadoutLastPresentAt = -1f;
        int defenseReadoutWave;
        int defenseReadoutShield;
        int defenseReadoutEnemies;
        int defenseReadoutEnemyTotal;
        int defenseReadoutStock;
        int defenseReadoutInitialStock;
        bool defenseReadoutWaveKnown;
        bool defenseReadoutStockKnown;
        readonly float[] defenseReadoutAccentStarted = new float[4];
        readonly bool[] defenseReadoutAccentActive = new bool[4];
        // 0 = none, 1 = station/recovery, 2 = damage/loss. Reusing a slot replaces its accent.
        readonly byte[] defenseReadoutAccentKind = new byte[4];

        void InitializeDefenseReadout()
        {
            if (defenseReadoutReady) return;
            defenseReadoutReady = true;
            if (!defense || !defenseWave || !defenseShield || !defenseEnemies || !defenseStock) return;

            defenseReadoutCanvas = GetComponentInParent<Canvas>();
            defenseReadoutGroup = defense.GetComponent<CanvasGroup>();
            if (!defenseReadoutGroup) defenseReadoutGroup = defense.gameObject.AddComponent<CanvasGroup>();
            defenseReadoutGroup.interactable = false;
            defenseReadoutGroup.blocksRaycasts = false;
            defenseReadoutGroup.alpha = 0f;

            // Grow leftwards from the shared top-right anchor when readability scaling is needed.
            UiKit.Place(defense, Vector2.one, Vector2.one, Vector2.zero, new Vector2(214, 167));
            defenseReadoutWaveCaption = defense.Find("Wave")?.GetComponent<TMP_Text>();
            defenseReadoutIcons = new Image[3];
            for (int i = 0; i < defenseReadoutIcons.Length; i++)
                defenseReadoutIcons[i] = defense.Find("Icon " + (i + 1))?.GetComponent<Image>();

            // Reuse the HUD's existing outlined material; never instantiate a per-row material.
            Material textMaterial = null;
            var ui = UiRoot.Instance;
            if (ui && ui.hud && ui.hud.prompts && ui.hud.prompts.note)
                textMaterial = ui.hud.prompts.note.fontSharedMaterial;
            PrepareDefenseReadoutText(defenseReadoutWaveCaption, 22, 80, 0, 0, textMaterial);
            PrepareDefenseReadoutText(defenseWave, 30, 120, 86, -1, textMaterial);
            // The 164-unit value column fits 100%, em dash, and 999 / 999 without auto-sizing.
            PrepareDefenseReadoutText(defenseShield, 28, 164, 42, -44, textMaterial);
            PrepareDefenseReadoutText(defenseEnemies, 28, 164, 42, -85, textMaterial);
            PrepareDefenseReadoutText(defenseStock, 28, 164, 42, -126, textMaterial);
            if (defenseReadoutWaveCaption)
            {
                defenseReadoutWaveCaption.text = UiText.WaveLabel;
                defenseReadoutWaveCaption.fontWeight = FontWeight.Medium;
            }
            defenseWave.fontWeight = FontWeight.SemiBold;

            for (int i = 0; i < defenseReadoutIcons.Length; i++)
            {
                var icon = defenseReadoutIcons[i];
                if (!icon) continue;
                var mark = DialMark(i switch { 0 => 11, 1 => 12, _ => 6 });
                if (mark) icon.sprite = mark;
                HudEdgePanel.AtTop(icon.rectTransform, 0, -47 - i * 41, 32, 32);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                icon.color = DefenseReadoutInk;
            }
            ResetDefenseReadoutAccents();
            UpdateDefenseReadoutScale();
        }

        static void PrepareDefenseReadoutText(TMP_Text text, float size, float width, float x, float y,
            Material textMaterial)
        {
            if (!text) return;
            HudEdgePanel.AtTop(text.rectTransform, x, y, width, 38);
            text.alignment = TextAlignmentOptions.Left;
            text.enableAutoSizing = false;
            text.fontSize = size;
            text.fontWeight = FontWeight.SemiBold;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            text.margin = Vector4.zero;
            text.color = DefenseReadoutInk;
            if (textMaterial) text.fontSharedMaterial = textMaterial;
        }

        void UpdateDefenseReadoutScale()
        {
            if (!defense || !defenseReadoutCanvas) return;
            float canvasScale = defenseReadoutCanvas.scaleFactor;
            if (Mathf.Abs(canvasScale - defenseReadoutCanvasScale) < .001f) return;
            defenseReadoutCanvasScale = canvasScale;
            float scale = Mathf.Clamp(.76f / Mathf.Max(.1f, canvasScale), 1f, 1.25f);
            defense.localScale = Vector3.one * scale;
        }

        void PresentDefenseReadout(UiContext context, int stockCount, bool combat)
        {
            if (!defenseReadoutReady) InitializeDefenseReadout();
            if (!defenseReadoutGroup || context?.Threats == null) return;
            UpdateDefenseReadoutScale();

            float now = Time.unscaledTime;
            bool reduceMotion = UiRoot.Instance.Settings.reduceInterfaceMotion;
            bool newObservation = defenseReadoutPlayer != context.Player || defenseReadoutWorld != context.World;
            // A hidden pause/terminal HUD must resume from the snapshot, not replay its missed history.
            bool resumed = defenseReadoutLastPresentAt >= 0f && now - defenseReadoutLastPresentAt > .5f;
            defenseReadoutLastPresentAt = now;
            if (newObservation)
            {
                defenseReadoutPlayer = context.Player;
                defenseReadoutWorld = context.World;
                defenseReadoutObserved = false;
            }
            if (newObservation || resumed)
            {
                defenseReadoutHasValues = false;
                defenseReadoutCombat = combat;
                defenseReadoutEntryStartedAt = now - DefenseReadoutEntrySeconds;
                defenseReadoutOpacity = combat ? 1f : 0f;
                ResetDefenseReadoutAccents();
            }

            if (!combat)
            {
                // RefreshCycle remains the authority for normal/urgent visibility and panel lifetime.
                // It has already deactivated this panel on exit, so do not reactivate it for a tween.
                defenseReadoutCombat = false;
                defenseReadoutHasValues = false;
                defenseReadoutOpacity = 0f;
                if (defenseReadoutGroup.alpha > 0f) defenseReadoutGroup.alpha = 0f;
                defenseReadoutObserved = true;
                ResetDefenseReadoutAccents();
                return;
            }

            bool entering = !defenseReadoutCombat && defenseReadoutObserved;
            defenseReadoutCombat = true;
            defenseReadoutObserved = true;
            if (entering)
            {
                defenseReadoutHasValues = false;
                defenseReadoutEntryStartedAt = now;
                ResetDefenseReadoutAccents();
                if (!reduceMotion) StartDefenseReadoutAccent(0, 1, now);
            }
            // Absolute elapsed time keeps the 180 ms fade correct at an 8-10 Hz refresh cadence.
            defenseReadoutOpacity = reduceMotion ? 1f : Mathf.Lerp(.45f, 1f,
                Mathf.Clamp01((now - defenseReadoutEntryStartedAt) / DefenseReadoutEntrySeconds));
            if (Mathf.Abs(defenseReadoutGroup.alpha - defenseReadoutOpacity) > .001f)
                defenseReadoutGroup.alpha = defenseReadoutOpacity;

            // These are replicated snapshots, not HUD-side calculations. Preserve the legacy
            // denominator meanings and telemetry-validity distinction exactly.
            var field = context.Threats.Defense;
            int wave = Mathf.Max(1, field.wave);
            int shield = Mathf.Clamp(Mathf.CeilToInt(field.Ratio * 100), 0, 100);
            bool waveKnown = field.waveTelemetryValid;
            int enemies = field.waveRemaining;
            int enemyTotal = field.waveTotal;
            bool stockKnown = field.initialStockValid;
            int initialStock = field.initialStock;
            bool hadValues = defenseReadoutHasValues;

            if (!hadValues || defenseReadoutWave != wave)
            {
                Set(defenseWave, wave.ToString());
                if (hadValues && !reduceMotion) StartDefenseReadoutAccent(0, 1, now);
                defenseReadoutWave = wave;
            }
            if (!hadValues || defenseReadoutShield != shield)
            {
                Set(defenseShield, shield + "%");
                if (hadValues && !reduceMotion)
                    StartDefenseReadoutAccent(1, shield < defenseReadoutShield ? (byte)2 : (byte)1, now);
                defenseReadoutShield = shield;
            }

            bool enemyValuesChanged = defenseReadoutEnemies != enemies || defenseReadoutEnemyTotal != enemyTotal;
            if (!hadValues || defenseReadoutWaveKnown != waveKnown || waveKnown && enemyValuesChanged)
            {
                Set(defenseEnemies, waveKnown
                    ? UiNumber.Integer(enemies) + " / " + UiNumber.Integer(enemyTotal)
                    : "—");
                if (hadValues && defenseReadoutWaveKnown && waveKnown && enemyValuesChanged && !reduceMotion)
                    StartDefenseReadoutAccent(2, 1, now);
                defenseReadoutWaveKnown = waveKnown;
                defenseReadoutEnemies = enemies;
                defenseReadoutEnemyTotal = enemyTotal;
            }

            bool stockChanged = defenseReadoutStock != stockCount;
            bool stockFormatChanged = defenseReadoutInitialStock != initialStock;
            if (!hadValues || defenseReadoutStockKnown != stockKnown || stockKnown && (stockChanged || stockFormatChanged))
            {
                Set(defenseStock, stockKnown
                    ? UiNumber.Integer(stockCount) + " / " + UiNumber.Integer(initialStock)
                    : "—");
                if (hadValues && defenseReadoutStockKnown && stockKnown && stockChanged && !reduceMotion)
                    StartDefenseReadoutAccent(3, stockCount < defenseReadoutStock ? (byte)2 : (byte)1, now);
                defenseReadoutStockKnown = stockKnown;
                defenseReadoutStock = stockCount;
                defenseReadoutInitialStock = initialStock;
            }
            defenseReadoutHasValues = true;
            AnimateDefenseReadoutAccents(now, reduceMotion);
        }

        void StartDefenseReadoutAccent(int row, byte kind, float now)
        {
            defenseReadoutAccentStarted[row] = now;
            defenseReadoutAccentKind[row] = kind;
            defenseReadoutAccentActive[row] = true;
        }

        void AnimateDefenseReadoutAccents(float now, bool reduceMotion)
        {
            for (int row = 0; row < 4; row++)
            {
                Color color = DefenseReadoutInk;
                if (defenseReadoutAccentActive[row])
                {
                    float duration = row == 0 ? DefenseReadoutWaveAccentSeconds : DefenseReadoutValueAccentSeconds;
                    float remaining = reduceMotion ? 0f : 1f - Mathf.Clamp01((now - defenseReadoutAccentStarted[row]) / duration);
                    if (remaining <= 0f)
                    {
                        defenseReadoutAccentActive[row] = false;
                        defenseReadoutAccentKind[row] = 0;
                    }
                    else
                    {
                        float envelope = remaining * remaining;
                        Color accent = defenseReadoutAccentKind[row] == 2 ? DefenseReadoutLoss : DefenseReadoutGain;
                        color = Color.Lerp(DefenseReadoutInk, accent, envelope);
                    }
                }
                SetDefenseReadoutAccentColor(row, color);
            }
        }

        void SetDefenseReadoutAccentColor(int row, Color color)
        {
            TMP_Text value = row == 0 ? defenseWave : row == 1 ? defenseShield : row == 2 ? defenseEnemies : defenseStock;
            if (value && value.color != color) value.color = color;
            if (row == 0)
            {
                if (defenseReadoutWaveCaption && defenseReadoutWaveCaption.color != color)
                    defenseReadoutWaveCaption.color = color;
                return;
            }
            var icon = defenseReadoutIcons[row - 1];
            if (icon && icon.color != color) icon.color = color;
        }

        void ResetDefenseReadoutAccents()
        {
            for (int row = 0; row < 4; row++)
            {
                defenseReadoutAccentActive[row] = false;
                defenseReadoutAccentKind[row] = 0;
                SetDefenseReadoutAccentColor(row, DefenseReadoutInk);
            }
        }
    }
}
