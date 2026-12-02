using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class DiveInstruments : UiView
    {
        public enum Mark { Helmet, Spear, Glove, Lantern, Bristle, Needle, Ray, Bottle, Jaw, Shield, Submarine, Tile, Compass, SlotOutline, Ball, Biomass, Chitin, Scrap, Electronics, Wrench, Bathymetry, Crate, Rammer, Remora, Thief, Abductor, Stalker, UnknownFish }
        static readonly Vector2 Center = new(.5f, .5f);
        static Sprite[] art;
        static readonly string[] inventionCells = {
            "charge", "vacuum", "net", "trap", "lure", "bubbles", "farm", "cage",
            "winch", "magnet", "oxygen", "robot", "mail", "basket"
        };
        static Texture2D inventionAtlas;
        static readonly Dictionary<string, Sprite> inventionIcons = new();

        public UiCrewRowView[] crewRows;
        public UiHotbarSlotView[] slots;
        public RectTransform hotbar, navigation, vitals;
        public RectTransform pressureRow;
        public Image healthBar, oxygenBar, pressureBar;
        public TMP_Text healthValue, oxygenValue, pressureValue;
        public RectTransform normalFeeding, urgentFeeding, defense;
        public TMP_Text minimum, maximum, urgentCaption, urgentValue;
        public TMP_Text stock, defenseWave, defenseShield, defenseEnemies, defenseStock;
        public Image stockIcon;
        public Image urgentIcon;
        public TMP_Text depth;
        public RectTransform radarDial;
        public Image submarine;
        public SonarChart chart;
        public Image[] predators;
        DiverMotor mapDiver;
        int mapLevel;
        DiverMotor vitalsOwner;
        float targetHealth, targetAir;
        int cycleStyle = -1;
        bool cycleOnLeft;
        Vector2 cycleHome;
        void OnDisable() { vitalsOwner = null; cycleStyle = -1; SetCycleCorner(false); }

        void SetCycleCorner(bool left)
        {
            if (left == cycleOnLeft) return;
            var group = (RectTransform)normalFeeding.parent;
            if (left) cycleHome = group.anchoredPosition;
            group.anchorMin = group.anchorMax = new Vector2(left ? 0 : 1, 1);
            group.anchoredPosition = left ? new Vector2(group.rect.width - cycleHome.x, cycleHome.y) : cycleHome;
            cycleOnLeft = left;
        }

        void KeepCycleClearOfMonitor()
        {
            var ui = UiRoot.Instance;
            if (!ui || (ui.Page != UiPage.SkillTree && (ui.Page != UiPage.Terminal || ui.terminal.navigationPage.gameObject.activeInHierarchy)) ||
                ui.overlayCanvas.renderMode != RenderMode.WorldSpace)
            {
                SetCycleCorner(false);
                return;
            }
            var group = (RectTransform)normalFeeding.parent;
            var cam = ui.overlayCanvas.worldCamera;
            var card = ui.Page == UiPage.SkillTree ? (ui.skills.hubPage.gameObject.activeInHierarchy ? ui.skills.hubPage : ui.skills.branchPage) : ui.terminal.cardPage.gameObject.activeInHierarchy ? ui.terminal.cardPage : ui.terminal.catalogPage;
            var viewport = ui.hudCanvas.pixelRect;
            // Check both the timer and the lower stock line at each possible HUD corner.
            int right = 0, left = 0;
            for (int i = 0; i < 2; i++)
            {
                Vector2 p = RectTransformUtility.WorldToScreenPoint(null, group.TransformPoint(
                    new Vector2(group.rect.center.x, Mathf.Lerp(group.rect.yMin, group.rect.yMax, i == 0 ? .12f : .65f))));
                float margin = cycleOnLeft ? p.x - viewport.xMin : viewport.xMax - p.x;
                if (RectTransformUtility.RectangleContainsScreenPoint(card,new Vector2(viewport.xMax-margin,p.y),cam)) right++;
                if (RectTransformUtility.RectangleContainsScreenPoint(card,new Vector2(viewport.xMin+margin,p.y),cam)) left++;
            }
            SetCycleCorner(right > left);
        }

        void LateUpdate()
        {
            KeepCycleClearOfMonitor();
            if (vitalsOwner && vitals.gameObject.activeInHierarchy)
            {
                float step = Time.unscaledDeltaTime * 10;
                healthBar.fillAmount = Mathf.MoveTowards(healthBar.fillAmount, targetHealth, step);
                oxygenBar.fillAmount = Mathf.MoveTowards(oxygenBar.fillAmount, targetAir, step);
            }
            if (chart && chart.isActiveAndEnabled && mapDiver) chart.Navigate(mapDiver.transform.position,mapDiver.transform.eulerAngles.y,mapLevel);
        }
        public Image[] contacts;
        public TMP_Text[] cardinals;
        public Image[] vitalIcons;
        public CanvasGroup crewGroup;
        [Tooltip("Sprites ordered as the Mark enum. Used for icons driven by gameplay data.")]
        public Sprite[] instrumentIcons;

        public void Refresh(UiContext context, float air, bool unobstructed)
        {
            if (context?.Player == null || context.Player.tuning == null) return;
            var local = context.Player;
            var diver = local.Spectating != null ? local.Spectating : local;
            if (diver != local) air = Mathf.Clamp01(diver.Oxygen / diver.AirCapacity);
            RefreshCrew(context, local);
            RefreshVitals(diver, air);
            RefreshHotbar(context, local, diver);
            RefreshCycle(context, diver);
            RefreshRadar(context, diver, unobstructed);
        }

        void RefreshCrew(UiContext context, DiverMotor local)
        {
            int used = 0;
            foreach (var player in context.Players)
            {
                if (player == null || player == local || !player.IsClientInitialized || used >= crewRows.Length) continue;
                var row = crewRows[used++];
                Active(row, true);
                float health = player.IsDead ? 0 : Mathf.Clamp01(player.Health / 100f);
                float oxygen = Mathf.Clamp01(player.Oxygen / Mathf.Max(1, player.AirCapacity));
                float stress = Mathf.Clamp01(player.PressureStress / 100f);
                Fraction(row.health, health);
                Fraction(row.oxygen, oxygen);
                Fraction(row.pressure, 1 - stress);
                row.health.color = health < .25f ? UiTheme.Red : new Color(.84f,.57f,.59f);
                row.oxygen.color = oxygen < .14f ? UiTheme.Red : oxygen < .25f ? UiTheme.Amber : new Color(.61f,.80f,.89f);
                row.pressure.color = stress > .8f ? UiTheme.Red : stress > .55f ? UiTheme.Amber : new Color(.75f,.66f,.84f);
                Active(row.pressure, DiverMotor.PressureEnabled);
                Set(row.caption, UiText.HudPlayerName(player));
                Set(row.state, player.IsDead ? "×" : player.IsTrapped || player.IsHelpless ? "SOS" : player.IsHypoxic ? "O₂" : "");
                row.state.color = string.IsNullOrEmpty(row.state.text) ? UiTheme.Text : UiTheme.Amber;
            }
            for (int i = used; i < crewRows.Length; i++) Active(crewRows[i], false);
            if (crewGroup != null) crewGroup.alpha = used > 0 ? 1 : 0;
        }

        void RefreshVitals(DiverMotor diver, float air)
        {
            float health = Mathf.Clamp01(diver.Health / 100f);
            float stress = Mathf.Clamp01(diver.PressureStress / 100f);
            bool snap = vitalsOwner != diver || diver.IsDead || UiRoot.Instance.Settings.reduceInterfaceMotion;
            targetHealth = health;
            targetAir = air;
            if (snap || health < .2f || diver.IsHypoxic) Fraction(healthBar, health);
            if (snap || air < .14f) Fraction(oxygenBar, air);
            vitalsOwner = diver;
            Fraction(pressureBar, 1 - stress);
            healthBar.color = diver.IsHypoxic || health < .2f ? UiTheme.Red : health < .45f ? UiTheme.Amber : new Color(.90f,.83f,.83f);
            oxygenBar.color = air < .14f ? UiTheme.Red : air < .25f ? UiTheme.Amber : UiTheme.Text;
            pressureBar.color = stress > .8f ? UiTheme.Red : stress > .55f ? UiTheme.Amber : new Color(.75f,.66f,.84f);
            Set(healthValue, Mathf.CeilToInt(diver.Health) + "%");
            Set(oxygenValue, Mathf.RoundToInt(air * 100) + "%");
            Set(pressureValue, Mathf.RoundToInt((1 - stress) * 100) + "%");
            Active(pressureRow, DiverMotor.PressureEnabled);
        }

        void RefreshHotbar(UiContext context, DiverMotor local, DiverMotor diver)
        {
            var tool = diver == local ? context.Harpoon : diver.GetComponent<HarpoonTool>();
            Active(hotbar, tool != null && !diver.IsDead);
            if (tool == null) return;
            int availableSlots = tool.SlotCount;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                bool available = i < availableSlots;
                Active(slot, available);
                if (!available) continue;
                var fish = i >= 2 ? tool.FishInSlot(i) : null;
                bool ball = tool.HasBallInSlot(i);
                bool salvage = tool.CarriedSalvage != null && i == 1;
                var rig = tool.CarriedInvention;
                bool holdingRig = rig != null && i == 1;
                var stack = tool.InventionInSlot(i);
                bool heavy = i == 1 && tool.HoldingHeavyCatch;
                bool selected = heavy || salvage || holdingRig || i == tool.ActiveSlot && !tool.HandsFull;
                slot.Select(selected);

                slot.key.color = selected ? UiTheme.Text : UiTheme.Muted;
                Set(slot.key, i == 9 ? "0" : (i + 1).ToString());
                bool empty = !(heavy || holdingRig || stack.count > 0 || ball || fish != null || salvage || i == 0 && tool.OwnsHarpoon);
                slot.icon.enabled = true;
                if (holdingRig || stack.count > 0) slot.icon.sprite = PackIcon(holdingRig ? rig.kind : stack.kind);
                else if (heavy || fish != null) slot.icon.sprite = Art(CatchMark(heavy ? tool.CargoSpeciesForLoad : tool.CatchSpeciesInSlot(i)));
                else slot.icon.sprite = PackIcon(empty ? "Glove" : i == 0 ? "Spear" : salvage ? "Crate" : "Ball");
                slot.icon.color = empty && !selected ? new Color(.61f,.75f,.72f,.55f) : Color.white;
                int count = stack.count > 0 ? stack.count : tool.FishCountInSlot(i);
                Active(slot.amount, stack.count > 0 || count > 1);
                if (count > 0) SetAccented(slot.amount, "×" + count);
            }
        }

        void RefreshCycle(UiContext context, DiverMotor diver)
        {
            var view = context.View;
            var threats = context.Threats;
            bool hasView = view != null && context.Tuning != null;
            bool defending = threats != null && threats.DefenseActive;
            var field = threats != null ? threats.Defense : default;
            bool combat = defending && field.wave > 0;
            bool warning = defending && !combat;
            bool urgent = hasView && !defending && view.gamePhase == GameCyclePhase.Feeding && !view.feedingStarted;
            bool ordinary = hasView && !defending && view.gamePhase == GameCyclePhase.Day;
            Active(normalFeeding, ordinary);
            Active(urgentFeeding, urgent || warning);
            Active(defense, combat);
            Active(stock, hasView && !combat);
            Active(stockIcon, hasView && !combat);
            if (!hasView) { cycleStyle = -1; return; }
            int style = combat ? 3 : warning ? 2 : urgent ? 1 : ordinary ? 0 : 4;
            if (cycleStyle >= 0 && cycleStyle != style && style != 4 && !UiRoot.Instance.Settings.reduceInterfaceMotion)
            {
                var value = combat ? defenseWave : ordinary ? minimum : urgentCaption;
                PulseNumber(value);
            }
            cycleStyle = style;

            int currentStock = 0;
            foreach (var item in view.tank) if (item != null && !item.IsSalvage) currentStock++;
            Set(stock, UiNumber.Integer(currentStock) + " / " + UiNumber.Integer(view.ReservoirCapacity(context.Tuning)));
            if (ordinary)
            {
                Set(minimum, UiNumber.CompactTime(view.EarliestFeedingRemaining)+" –");
                Set(maximum, UiNumber.CompactTime(view.LatestFeedingRemaining));
            }
            if (urgent)
            {
                Set(urgentCaption, UiText.FeedTheKraken);
                Set(urgentValue, UiNumber.CompactTime(view.feedingStartRemaining));
                float fraction = 1 - Mathf.Clamp01(view.feedingStartRemaining / Mathf.Max(.01f, context.Tuning.feeding.feedingStartSeconds));
                urgentCaption.color = urgentValue.color = Color.Lerp(UiTheme.Amber, UiTheme.Red, fraction);
            }
            else if (warning)
            {
                Set(urgentCaption, UiText.DefenseCountdown);
                Set(urgentValue, UiNumber.CompactTime(threats.DefenseCountdown));
                urgentCaption.color = urgentValue.color = UiTheme.Amber;
            }
            if (combat)
            {
                SetAccented(defenseWave, Mathf.Max(1, field.wave).ToString());
                SetAccented(defenseShield, Mathf.Clamp(Mathf.CeilToInt(field.Ratio * 100), 0, 100) + "%");
                bool waveKnown = field.waveTelemetryValid;
                SetAccented(defenseEnemies, waveKnown ? UiNumber.Integer(field.waveRemaining) + " / " + UiNumber.Integer(field.waveTotal) : "—");
                bool stockKnown = field.initialStockValid;
                SetAccented(defenseStock, stockKnown ? UiNumber.Integer(currentStock) + " / " + UiNumber.Integer(field.initialStock) : "—");
            }
        }

        void RefreshRadar(UiContext context, DiverMotor diver, bool unobstructed)
        {
            bool show = unobstructed && !diver.IsInside && !diver.IsDead;
            Active(navigation, show);
            if (!show) return;
            Set(depth, "−" + Mathf.RoundToInt(diver.Depth) + " м");
            mapDiver = diver;
            mapLevel = context.World.CurrentDepth;
            float yaw = diver.transform.eulerAngles.y;
            float scale = radarDial ? Mathf.Min(radarDial.rect.width,radarDial.rect.height)/310f : 1f;
            for (int i = 0; i < cardinals.Length; i++)
            {
                float angle = (i * 90f - yaw) * Mathf.Deg2Rad;
                cardinals[i].rectTransform.anchoredPosition = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (151f * scale);
            }
            var boat = Raid.Nereid.NereidVessel.Active;
            Plot(submarine, diver, boat ? boat.transform.position : context.World.tuning.terminalPosition, true, yaw, scale);
            int threats = 0;
            if (context.Threats && predators != null)
                for(int i=0;i<context.Threats.SonarActorCount && threats<predators.Length;i++)
                {
                    var actor=context.Threats.DefenseActorAt(i);
                    if(Plot(predators[threats],diver,actor.position,false,yaw,scale)) threats++;
                }
            if (predators != null) for (;threats<predators.Length;threats++) predators[threats].enabled=false;
            int used = 0;
            foreach (var player in context.Players)
            {
                if (player == null || player == diver || player.IsDead || used >= contacts.Length) continue;
                Plot(contacts[used++], diver, player.transform.position, false, yaw, scale);
            }
            for (; used < contacts.Length; used++) contacts[used].enabled = false;
        }

        bool Plot(Image image, DiverMotor diver, Vector3 point, bool clampToRim, float yaw, float scale)
        {
            var offset = Quaternion.Euler(0, -yaw, 0) * (point - diver.transform.position);
            var blip = new Vector2(offset.x, offset.z) * (143f / (chart ? chart.range : 68f));
            image.enabled = clampToRim || blip.magnitude <= 143;
            blip = Vector2.ClampMagnitude(blip, 140);
            image.rectTransform.anchorMin = image.rectTransform.anchorMax = image.rectTransform.pivot = Center;
            image.rectTransform.anchoredPosition = blip * scale;
            if (clampToRim) image.rectTransform.localRotation = Quaternion.Euler(0, 0, yaw);
            return image.enabled;
        }

        public static Mark CatchMark(string species) => species switch
        {
            "Bristlefish" => Mark.Bristle,
            "Needlefish" => Mark.Needle,
            "Sailray" => Mark.Ray,
            "Lanternfish" => Mark.Lantern,
            "Defense.Rammer" => Mark.Rammer,
            "Defense.Remora" => Mark.Remora,
            "Defense.Thief" => Mark.Thief,
            "Defense.Abductor" => Mark.Abductor,
            "Defense.Stalker" => Mark.Stalker,
            _ => Mark.UnknownFish
        };

        public static Sprite Art(Mark mark)
        {
            var authored = UiRoot.Instance?.hud?.instruments?.instrumentIcons;
            if (authored != null && (int)mark < authored.Length && authored[(int)mark])
                return authored[(int)mark];
            if (art == null || art[0] == null) LoadArt();
            return art[(int)mark];
        }

        static readonly Dictionary<string,Sprite> pack = new(System.StringComparer.Ordinal);
        internal static Sprite PackIcon(string id)
        {
            if (!pack.TryGetValue(id,out var sprite)) pack[id]=sprite=Resources.Load<Sprite>("UiOverhaul/Inventory/"+id);
            return sprite;
        }

        public static Sprite InventionIcon(string kind)
        {
            if (inventionIcons.TryGetValue(kind, out var icon) && icon != null) return icon;
            int cell = System.Array.IndexOf(inventionCells, kind);
            if (!inventionAtlas) inventionAtlas = Resources.Load<Texture2D>("NereidInventionIcons");
            if (inventionAtlas && cell >= 0)
            {
                float w = inventionAtlas.width * .25f, h = inventionAtlas.height * .25f;
                var rect = new Rect(cell % 4 * w, (3 - cell / 4) * h, w, h);
                icon = Sprite.Create(inventionAtlas, rect, Center, 100, 0, SpriteMeshType.FullRect);
                icon.name = kind;
                icon.hideFlags = HideFlags.HideAndDontSave;
            }
            else icon = Art(kind == "basket" ? Mark.Crate : Mark.Wrench);
            inventionIcons[kind] = icon;
            return icon;
        }

        static void LoadArt()
        {
            var instruments = Resources.Load<Texture2D>("DiveInstruments");
            var equipment = Resources.Load<Texture2D>("NereidEquipmentIcons");
            art = new Sprite[(int)Mark.UnknownFish + 1];
            for (int i = 0; i < art.Length; i++)
            {
                if (i > (int)Mark.Crate)
                {
                    art[i] = Resources.Load<Sprite>("UiOverhaul/Generated/" + (Mark)i);
                    continue;
                }
                bool added = i >= (int)Mark.Ball;
                var rect = added ? new Rect((i - (int)Mark.Ball) * 96, 0, 96, 96) : new Rect(i % 8 * 96, (1 - i / 8) * 96, 96, 96);
                Vector4 border = i == (int)Mark.Tile || i == (int)Mark.SlotOutline ? new Vector4(16, 16, 16, 16) : Vector4.zero;
                art[i] = Sprite.Create(added ? equipment : instruments, rect, Center, 100, 0, SpriteMeshType.FullRect, border);
                art[i].name = ((Mark)i).ToString();
                art[i].hideFlags = HideFlags.HideAndDontSave;
            }
        }
    }
}
