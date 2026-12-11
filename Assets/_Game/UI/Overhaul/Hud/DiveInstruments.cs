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
        float mapHeading;
        readonly List<(float distance, FishActor fish)> fishEchoes=new();
        readonly Image[] fishDots=new Image[64];
        DiverMotor[] previousPeers;
        Vector3[] previousPositions;
        float[] sampledAt,peerCourse;
        static Sprite diverMark, ownMark;
        static Sprite DiverMark(bool local=false)
        {
            var cached=local ? ownMark : diverMark;
            if(cached) return cached;
            const int side=40;
            var texture=new Texture2D(side,side,TextureFormat.RGBA32,false);
            var pixels=new Color32[side*side];
            for(int y=0;y<side;y++) for(int x=0;x<side;x++)
            {
                float dx=(x+.5f)/side-.5f, dy=(y+.5f)/side-.5f;
                float circle=.33f-Mathf.Sqrt(dx*dx+(dy+.10f)*(dy+.10f));
                float tip=Mathf.Min(dy+.10f,(.47f-dy)*.65f-Mathf.Abs(dx));
                pixels[y*side+x]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01(.5f+side*(local ? Mathf.Min((.46f-dy)*.55f-Mathf.Abs(dx),dy+.38f-Mathf.Max(0,.15f-Mathf.Abs(dx))) : Mathf.Max(circle,tip)))));
            }
            texture.SetPixels32(pixels); texture.Apply(false,true);
            cached=Sprite.Create(texture,new Rect(0,0,side,side),Center);
            if (local) ownMark=cached; else diverMark=cached;
            return cached;
        }
        DiverMotor vitalsOwner;
        float targetHealth, targetAir;
        TMP_Text feedingGoal;
        bool cycleHadGoal, cycleWasSatisfied;
        void OnDisable()
        {
            receivedHudState=tourVitals=tourStock=tourFeeding=false;
            tutorialCycleOpacity=0;
            if (vitalOpacity) vitalOpacity.alpha=0;
            if (crewGroup) crewGroup.alpha=0;
            if (navigation) Active(navigation,false);
            ApplyCycleOpacity();
            foreach (var alarm in alarms)
                if (alarm != null)
                {
                    alarm.Strength = 0;
                    alarm.Group.ignoreParentGroups = alarm.Layer.overrideSorting = false;
                    alarm.Halo.color = Color.clear;
                }
            vitalsOwner=null;
            ResetReadings();
        }

        void LateUpdate()
        {
            PlaceInstruments();
            AnimateTourGroups();
            if (vitalsOwner && vitals.gameObject.activeInHierarchy)
            {
                float dt=Time.unscaledDeltaTime;
                UpdateAlarm(alarms[0], targetHealth, healthBar, healthValue);
                UpdateAlarm(alarms[1], targetAir, oxygenBar, oxygenValue);
                float remaining=healingUntil-Time.unscaledTime;
                if(remaining>0 && targetHealth >= .20f && healthBar.fillAmount>healingStart)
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
            if (chart && chart.isActiveAndEnabled && mapDiver && UiRoot.Instance.Context.World)
            {
                ProjectRadar(UiRoot.Instance.Context,mapDiver);
                chart.Navigate(mapDiver.PresentedPosition,mapHeading,mapLevel);
            }
        }
        static void UpdateAlarm(VitalAlarm alarm, float value, Image bar, TMP_Text caption)
        {
            bool critical = value < .20f;
            bool steady = UiRoot.Instance.Settings.reduceInterfaceMotion;
            alarm.Strength = critical ? 1f : steady ? 0f : Mathf.MoveTowards(alarm.Strength, 0, Time.unscaledDeltaTime * 5);
            bool raised = alarm.Strength > 0;
            if (alarm.Layer.overrideSorting != raised)
            {
                alarm.Layer.overrideSorting = raised;
                if (raised) alarm.Layer.sortingOrder = 140;
            }
            alarm.Group.ignoreParentGroups = raised;
            float wave = steady ? 1 : .5f + .5f * Mathf.Cos(Time.unscaledTime * (2 * Mathf.PI / 1.1f));
            var red = new Color(.745f,.294f,.294f) * Mathf.Lerp(.72f,1f,wave);
            red.a = 1;
            var ink = Color.Lerp(Pearl, red, alarm.Strength);
            bar.color = caption.color = alarm.Icon.color = ink;
            red.a = Mathf.Lerp(.2f,.65f,wave) * alarm.Strength;
            alarm.Halo.color = red;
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
            RefreshCycle(context);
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
                if(target)target.Display(player);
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
                bool fish = !carrying && tool.CatchIdInSlot(i) > 0;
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
                var net=stack.kind=="net" ? context.View?.rigs.Find(r=>r.serial==stack.serial) : null;
                if (net!=null) count=net.contents.Count;
                slot.Present(i, context.Harpoon?.SlotBinding(i), selected, item, empty && !selected ? Quiet : Pearl, count, net!=null ? count>0 : count > 1,net!=null);
            }
        }

        void RefreshCycle(UiContext context)
        {
            var view = context.View;
            bool visible = view != null && context.Tuning != null;
            Active(normalFeeding, visible && tourFeeding);
            Active(urgentFeeding, false);
            Active(defense, false);
            Active(stock, visible && tourStock);
            Active(stockIcon, visible && tourStock);
            if (!visible) return;

            var progress = view.manualCycle;
            int seconds = Mathf.CeilToInt(context.World.DisplayCycleSeconds(view));
            if (previousMinimum != seconds)
            {
                Set(minimum, FeedingCycleText.Time(seconds));
                previousMinimum = seconds;
            }
            int currentStock = view.crewHeldFish;
            bool resizeCounts = currentStock != previousStock;
            if (resizeCounts)
            {
                var value = UiNumber.Integer(currentStock);
                if (previousStock >= 0) SetAccented(stock, value);
                else Set(stock, value);
                previousStock = currentStock;
            }
            if (progress.fedFish != previousFood || progress.requiredFish != previousRequirement)
            {
                if (progress.satisfied && cycleHadGoal && !cycleWasSatisfied && !UiRoot.Instance.Settings.reduceInterfaceMotion)
                    PulseNumber(minimum);
                Set(feedingGoal, FeedingCycleText.Goal(progress));
                Set(foodReserve, progress.fedFish + " / " + progress.requiredFish);
                feedingGoal.color = foodReserve.color = progress.satisfied ? UiTheme.Cyan : Pearl;
                foodIcon.color = progress.satisfied ? UiTheme.Cyan : Quiet;
                previousFood = progress.fedFish;
                previousRequirement = progress.requiredFish;
                cycleHadGoal = true;
                cycleWasSatisfied = progress.satisfied;
                resizeCounts = true;
            }
            if (resizeCounts) LayoutCycleCounts();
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
            fishEchoes.Clear();
            float limit=chart ? chart.range : 68;
            foreach(var obj in context.World.ClientManager.Objects.Spawned.Values)
            {
                if(!obj || !obj.TryGetComponent<FishActor>(out var fish) || !fish.InHabitat || fish.IsStowed ||
                    fish.depthTier!=mapLevel || fish.Mode is FishMode.Captured or FishMode.Transported) continue;
                var point=fish.transform.position;
                var offset=point-diver.PresentedPosition;
                float distance=offset.x*offset.x+offset.z*offset.z;
                if(distance<=limit*limit) fishEchoes.Add((distance,fish));
            }
            fishEchoes.Sort((a,b)=> {
                int order=a.distance.CompareTo(b.distance);
                return order!=0 ? order : a.fish.ObjectId.CompareTo(b.fish.ObjectId);
            });
        }

        void ProjectRadar(UiContext context,DiverMotor diver)
        {
            Vector3 facing=Vector3.ProjectOnPlane(diver.ViewHeading*Vector3.forward,Vector3.up);
            if(facing.sqrMagnitude>.0001f) mapHeading=Mathf.Atan2(facing.x,facing.z)*Mathf.Rad2Deg;
            float yaw=mapHeading;
            float radius=ChartRadius;
            for (int i = 0; i < cardinals.Length; i++)
            {
                float angle = (i * 90f - yaw) * Mathf.Deg2Rad;
                cardinals[i].rectTransform.anchoredPosition = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (radius + 18f);
            }
            var boat = Raid.Nereid.NereidVessel.Active;
            Plot(submarine, diver, boat ? boat.transform.position : context.World.tuning.terminalPosition, true, yaw);
            submarine.color=new Color32(236,244,244,255);
            submarine.rectTransform.sizeDelta=new Vector2(32,26);
            int threats = 0;
            if (context.Threats && predators != null)
                for(int i=0;i<context.Threats.SonarActorCount && threats<predators.Length;i++)
                {
                    var actor=context.Threats.DefenseActorAt(i);
                    predators[threats].color=new Color32(190,75,75,255);
                    if(Plot(predators[threats],diver,actor.position,false,yaw)) threats++;
                }
            if (predators != null) for (;threats<predators.Length;threats++) predators[threats].enabled=false;
            for(int i=0;i<fishDots.Length;i++)
            {
                if(i>=fishEchoes.Count || !fishEchoes[i].fish) {if(fishDots[i])fishDots[i].enabled=false;continue;}
                if(!fishDots[i])
                {
                    var dot=fishDots[i]=Instantiate(predators[0],radarDial,false);
                    dot.name="Fish echo"; dot.raycastTarget=false; dot.color=new Color32(115,170,145,255);
                    dot.rectTransform.sizeDelta=new Vector2(5,5); dot.transform.SetSiblingIndex(submarine.transform.GetSiblingIndex());
                }
                Plot(fishDots[i],diver,fishEchoes[i].fish.transform.position,false,yaw);
            }
            previousPeers??=new DiverMotor[contacts.Length];
            previousPositions??=new Vector3[contacts.Length];
            sampledAt??=new float[contacts.Length];
            peerCourse??=new float[contacts.Length];
            int used = 0;
            foreach (var player in context.Players)
            {
                if (player == null || player == diver || player.IsDead || used >= contacts.Length) continue;
                var body=player.ObserverSuit ? player.ObserverSuit.InterpolatedRoot : null;
                var pos=body ? body.position : player.PresentedPosition;
                bool rebound=previousPeers[used]!=player;
                if (rebound || Time.unscaledTime-sampledAt[used]>=.12f)
                {
                    var motion=Vector3.ProjectOnPlane(pos-previousPositions[used],Vector3.up);
                    peerCourse[used]=!rebound && motion.sqrMagnitude>.0004f ?
                        Mathf.Atan2(motion.x,motion.z)*Mathf.Rad2Deg : (body ? body.eulerAngles.y : player.PresentedRotation.eulerAngles.y);
                    previousPositions[used]=pos;
                    sampledAt[used]=Time.unscaledTime;
                }
                var marker=contacts[used];
                marker.sprite=DiverMark(); marker.color=new Color32(236,244,244,255); marker.raycastTarget=false;
                marker.rectTransform.sizeDelta=Vector2.one*12;
                Plot(marker,diver,pos,true,yaw);
                marker.rectTransform.localRotation=Quaternion.Euler(0,0,yaw-peerCourse[used]);
                previousPeers[used++]=player;
            }
            for (; used < contacts.Length; used++) contacts[used].enabled = false;
        }

        float ChartRadius => chart ? Mathf.Min(chart.rectTransform.rect.width,chart.rectTransform.rect.height)*.5f : radarDial.rect.width*.45f;

        bool Plot(Image image, DiverMotor diver, Vector3 point, bool clampToRim, float yaw)
        {
            var offset = Quaternion.Euler(0,-yaw,0)*(point-diver.PresentedPosition);
            float radius=ChartRadius;
            float range=chart ? chart.range : 68;
            var direction=new Vector2(offset.x,offset.z);
            image.enabled=clampToRim || direction.sqrMagnitude<=range*range;
            var blip=direction*(radius/range);
            image.rectTransform.anchorMin=image.rectTransform.anchorMax=image.rectTransform.pivot=Center;
            image.rectTransform.anchoredPosition=Vector2.ClampMagnitude(blip,radius);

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
