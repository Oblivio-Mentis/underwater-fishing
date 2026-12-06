using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class DiveInstruments : UiView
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
        [SerializeField, Range(.5f, 1f), Tooltip("Scale of teammate portraits, vitals and callsigns.")]
        float crewRowScale = .68f;
        float CrewRowStride => 102f * crewRowScale;
        float CrewPanelWidth => 305f * crewRowScale;
        public UiHotbarSlotView[] slots;
        public RectTransform hotbar, navigation, vitals;
        public RectTransform pressureRow;
        public Image healthBar, oxygenBar, pressureBar;
        public TMP_Text healthValue, oxygenValue, pressureValue;
        public RectTransform normalFeeding, urgentFeeding, defense;
        public TMP_Text minimum, maximum, foodReserve, urgentCaption, urgentValue;
        public TMP_Text stock, defenseWave, defenseShield, defenseEnemies, defenseStock;
        public Image stockIcon, foodIcon;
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
        void OnDisable()
        {
            receivedHudState=tourVitals=tourStock=tourFeeding=false;
            tutorialCycleOpacity=0;
            if (vitalOpacity) vitalOpacity.alpha=0;
            if (crewGroup) crewGroup.alpha=0;
            if (navigation) Active(navigation,false);
            ApplyCycleOpacity();
            vitalsOwner=null;
            cycleStyle=-1;
            ResetReadings();
        }

        void LateUpdate()
        {
            PlaceInstruments();
            AnimateTourGroups();
            if (vitalsOwner && vitals.gameObject.activeInHierarchy)
            {
                float dt=Time.unscaledDeltaTime;
                float remaining=healingUntil-Time.unscaledTime;
                if(remaining>0 && healthBar.fillAmount>healingStart)
                {
                    healing.rectTransform.anchorMin=new Vector2(healingStart,0);
                    healing.rectTransform.anchorMax=new Vector2(healthBar.fillAmount,1);
                    healing.color=new Color(.84f,1,.91f,Mathf.Clamp01(remaining/.22f)*.8f);
                    healing.enabled=true;
                }
                else if(healing.enabled)healing.enabled=false;
                oxygenBar.fillAmount=Mathf.MoveTowards(oxygenBar.fillAmount,targetAir,dt*2);
                if (Time.unscaledTime>=trailUntil)
                    healthTrail.fillAmount=Mathf.MoveTowards(healthTrail.fillAmount,targetHealth,dt*5);
            }
            if (chart && chart.isActiveAndEnabled && mapDiver)
                chart.Navigate(mapDiver.transform.position,mapDiver.transform.eulerAngles.y,mapLevel);
        }
        public Image[] contacts;
        public TMP_Text[] cardinals;
        public Image[] vitalIcons;
        public CanvasGroup crewGroup;
        internal float CrewOpacity { get; set; } = 1;
        [Tooltip("Sprites ordered as the Mark enum. Used for icons driven by gameplay data.")]
        public Sprite[] instrumentIcons;

        public void Refresh(UiContext context, float air, bool unobstructed)
        {
            if (context?.Player == null || context.Player.tuning == null) return;
            var local = context.Player;
            var diver = local.Spectating != null ? local.Spectating : local;
            if (diver != local) air = Mathf.Clamp01(diver.Oxygen / diver.AirCapacity);
            TutorialVisibility(context);
            RefreshCrew(context, local);
            RefreshVitals(diver, air);
            RefreshHotbar(context, local, diver);
            RefreshCycle(context, diver);
            RefreshRadar(context, diver, unobstructed && !limited);
        }

        void RefreshCrew(UiContext context, DiverMotor local)
        {
            foreach(var indicator in indicators)indicator.present=false;
            foreach(var player in context.Players)
            {
                if(!player || player==local || !player.IsClientInitialized)continue;
                HudCrewIndicator target=null;
                foreach(var indicator in indicators)
                {
                    if(indicator.diver==player) { target=indicator;break; }
                    if(!target && !indicator.diver)target=indicator;
                }
                if(target)target.Display(player, context.Session?.Voice?.IsDiverSpeaking(player.OwnerId)==true);
            }
            // Keep existing players in their own rows while a leaving row fades.
            int visible=0;
            foreach(var indicator in indicators)
            {
                if(!indicator.gameObject.activeSelf)continue;
                var rect=(RectTransform)indicator.transform;
                var at=new Vector2(0,-visible++*CrewRowStride);
                if(rect.anchoredPosition!=at)rect.anchoredPosition=at;
            }
            crewGroup.alpha=visible>0 && !limited ? CrewOpacity : 0;
        }

        void RefreshVitals(DiverMotor diver, float air)
        {
            float health = Mathf.Clamp01(diver.Health / 100f);
            float stress = Mathf.Clamp01(diver.PressureStress / 100f);
            bool snap = vitalsOwner != diver || diver.IsDead || UiRoot.Instance.Settings.reduceInterfaceMotion;
            if(snap || health<targetHealth)healingUntil=0;
            if(snap)
            {
                healthTrail.fillAmount=health;
                Percentage(healthValue,ref previousHealth,Mathf.CeilToInt(diver.Health));
            }
            else if(health<targetHealth)
            {
                healthTrail.color=new Color(.83f,.62f,.60f,.70f);
                healthTrail.fillAmount=Mathf.Max(healthTrail.fillAmount,targetHealth);
                trailUntil=Time.unscaledTime+.09f;
            }
            else if(health>targetHealth)
            {
                healthTrail.color=new Color(.70f,.91f,.82f,.83f);
                healthTrail.fillAmount=health;
                // Overlay just the newly restored length. The main gauge and number are already current.
                healingStart=targetHealth;
                healingUntil=Time.unscaledTime+.22f;
            }
            targetHealth=health; targetAir=air;
            Fraction(healthBar,health);
            if(snap || air<.25f || Mathf.Abs(oxygenBar.fillAmount-air)>.12f)Fraction(oxygenBar,air);
            vitalsOwner=diver;
            Fraction(pressureBar,1-stress);
            healthBar.color=diver.IsHypoxic || health<.2f ? UiTheme.Red : health<.45f ? UiTheme.Amber : Pearl;
            oxygenBar.color=air<.14f ? UiTheme.Red : air<.25f ? UiTheme.Amber : new Color(.79f,.89f,.90f);
            pressureBar.color=stress>.8f ? UiTheme.Red : stress>.55f ? UiTheme.Amber : Quiet;
            Percentage(healthValue,ref previousHealth,Mathf.CeilToInt(diver.Health));
            Percentage(oxygenValue,ref previousAir,Mathf.RoundToInt(air*100));
            Percentage(pressureValue,ref previousPressure,Mathf.RoundToInt((1-stress)*100));
            Active(pressureRow, DiverMotor.PressureEnabled && !limited);
        }

        void RefreshHotbar(UiContext context, DiverMotor local, DiverMotor diver)
        {
            var tool = diver == local ? context.Harpoon : diver.GetComponent<HarpoonTool>();
            Active(hotbar, tool != null && !diver.IsDead);
            if (tool == null) return;
            int availableSlots = tool.SlotCount;
            var salvage = tool.CarriedSalvage;
            var carriedRig = tool.CarriedInvention;
            bool heavy = tool.HoldingHeavyCatch;
            var hand = DialMark(5);
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                bool available = i < availableSlots;
                Active(slot, available);
                if (!available) continue;

                bool selected = i == tool.ActiveSlot;
                bool carrying = selected && (heavy || salvage || carriedRig != null);
                var stack = carrying ? default : tool.InventionInSlot(i);
                var fish = carrying ? null : tool.FishInSlot(i);
                Sprite item;
                bool empty = false;
                if ((carrying && carriedRig != null) || stack.count > 0)
                {
                    string key = carrying ? carriedRig.kind : stack.kind;
                    item = key switch { "trap"=>DialMark(8), "cage"=>DialMark(9), "basket"=>DialMark(10), _=>PackIcon(key) };
                }
                else if ((carrying && heavy) || fish)
                {
                    var species = CatchMark(carrying ? tool.CargoSpeciesForLoad : tool.CatchSpeciesInSlot(i));
                    var plate = UiRoot.Instance.terminal.cardArt;
                    item = plate ? plate.Illustration(species) : Art(species);
                }
                else if (carrying && salvage) item = DialMark(7);
                else if (tool.HasBallInSlot(i)) item = PackIcon("Ball");
                else if (i == 0 && tool.OwnsHarpoon) item = DialMark(4);
                else { item = hand; empty = true; }

                int count = carrying ? 0 : stack.count > 0 ? stack.count : tool.FishCountInSlot(i);
                slot.Present(i, context.Harpoon?.SlotBinding(i), selected, item, empty && !selected ? Quiet : Pearl, count, stack.count > 0 || count > 1);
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
            Active(normalFeeding, ordinary && tourFeeding);
            Active(urgentFeeding, tourFeeding && (urgent || warning));
            Active(defense, combat && tourFeeding);
            Active(stock, hasView && !combat && tourStock);
            Active(stockIcon, hasView && !combat && tourStock);
            if (!hasView) { cycleStyle = -1; return; }
            int style = combat ? 3 : warning ? 2 : urgent ? 1 : ordinary ? 0 : 4;
            if (cycleStyle >= 0 && cycleStyle != style && style != 4 && !combat && !UiRoot.Instance.Settings.reduceInterfaceMotion)
            {
                var value = combat ? defenseWave : ordinary ? minimum : urgentCaption;
                PulseNumber(value);
            }
            cycleStyle = style;

            int currentStock = view.ReservoirCount;
            long baseNutrition = 0;
            foreach (var item in view.tank)
            {
                if (item == null || item.IsSalvage) continue;
                if (item.destination == CatchDestination.Process && context.World.IsInFishPipe(item.id)) continue;
                baseNutrition += item.offering;
            }
            int capacity=view.ReservoirCapacity(context.Tuning);
            bool resizeCounts = currentStock != previousStock || capacity != previousCapacity;
            if(resizeCounts)
            {
                var value=UiNumber.Integer(currentStock)+" / "+UiNumber.Integer(capacity);
                if(previousStock>=0) SetAccented(stock,value); else Set(stock,value);
                previousStock=currentStock; previousCapacity=capacity;
            }
            if (ordinary)
            {
                int required = view.CurrentFoodRequirement(context.Tuning);
                long available = view.TutorialFeedingPending ? view.TutorialKrakenFood(context.Tuning) :
                    view.offeringPoints + baseNutrition * view.FoodValue(1);
                if (available != previousFood || required != previousRequirement)
                {
                    Set(foodReserve, TeamProgress.FoodText(available) + " / " + TeamProgress.FoodText(required));
                    foodReserve.color = available >= required ? UiTheme.Cyan : Pearl;
                    foodIcon.color = available >= required ? UiTheme.Cyan : Quiet;
                    resizeCounts = true;
                    previousFood = available;
                    previousRequirement = required;
                }
                int early=Mathf.CeilToInt(view.EarliestFeedingRemaining);
                int late=Mathf.CeilToInt(view.LatestFeedingRemaining);
                if(early!=previousMinimum){Set(minimum,UiNumber.CompactTime(early)+" –");previousMinimum=early;}
                if(late!=previousMaximum){Set(maximum,UiNumber.CompactTime(late));previousMaximum=late;}
            }
            if (resizeCounts || lastCountMode != ordinary) LayoutCycleCounts(ordinary);
            if (urgent)
            {
                Set(urgentCaption, UiText.FeedTheKraken);
                Set(urgentValue, UiNumber.CompactTime(view.feedingStartRemaining));
                float window = view.TutorialFeedingPending ? TeamProgress.TutorialFeedingSeconds : context.Tuning.feeding.feedingStartSeconds;
                float fraction = 1 - Mathf.Clamp01(view.feedingStartRemaining / Mathf.Max(.01f, window));
                urgentCaption.color = urgentValue.color = Color.Lerp(UiTheme.Amber, UiTheme.Red, fraction);
            }
            else if (warning)
            {
                Set(urgentCaption, UiText.DefenseCountdown);
                Set(urgentValue, UiNumber.CompactTime(threats.DefenseCountdown));
                urgentCaption.color = urgentValue.color = UiTheme.Amber;
            }
            PresentDefenseReadout(context,currentStock,combat);
        }

        void RefreshRadar(UiContext context, DiverMotor diver, bool unobstructed)
        {
            bool show = unobstructed && !diver.IsInside && !diver.IsDead;
            Active(navigation, show);
            if (!show) return;
            int metres=Mathf.RoundToInt(diver.Depth);
            if(metres!=previousDepth){Set(depth,"−"+metres+" м");previousDepth=metres;}
            mapDiver = diver;
            mapLevel = context.World.CurrentDepth;
            float yaw = diver.transform.eulerAngles.y;
            float scale = radarDial ? Mathf.Min(radarDial.rect.width,radarDial.rect.height)/310f : 1f;
            for (int i = 0; i < cardinals.Length; i++)
            {
                float angle = (i * 90f - yaw) * Mathf.Deg2Rad;
                cardinals[i].rectTransform.anchoredPosition = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (162f * scale);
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
