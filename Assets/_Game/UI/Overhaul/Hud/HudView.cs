using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class HudView : UiView
    {
        public DiveInstruments instruments;
        public ReelReadout reel;
        public HudSafeArea safe;
        public HudEdgePanel prompts;
        public HudWarnings warnings;
        public AimReticle reticle;
        public FishingPullEdges pullEdges;
        public RectTransform cargoPanel;
        public TMP_Text cargoCount, cargoPhase, scanMarker;
        public Image cargoBar, cageHold;
        InteractionPrompt spatial;
        bool centeredCargoHold;
        internal bool SpatialCargoHold => centeredCargoHold || (spatial && spatial.ShowsCargo);
        internal bool ShowsActionOn(Transform target) => spatial && spatial.ShowsActionOn(target);
        int lastSlot = -1;
        bool lastInside;
        ShipConsole lastMonitor;
        float idleUntil;
        DiverMotor observedPlayer;
        RaidWorld observedWorld;
        string previousWorldMessage;

        public void HitMark(Color tint, float strength) => reticle.Hit(tint, strength);
        public void PullEdge(Vector2 direction, float strength) => pullEdges.Show(direction, strength);

        public override void Bind(UiRoot app)
        {
            base.Bind(app);
            reel.Bind(app);
            prompts.Bind(app);
            prompts.Initialize();
            spatial = InteractionPrompt.Create(app, (RectTransform)safe.transform, prompts.labels[0].font);
            reticle.Initialize(app);
        }

        public void Refresh()
        {
            var context = App.Context;
            if (context == null || !context.Connected || context.Player.tuning == null)
            {
                spatial.Clear();
                observedPlayer = null;
                observedWorld = null;
                return;
            }
            var player = context.Player;
            float oxygenFraction = Mathf.Clamp01(player.Oxygen / Mathf.Max(1, player.AirCapacity));
            safe.Refresh();
            reel.Refresh(context);
            if (context.View != null && context.Tuning != null && !player.IsDead) RefreshCargo(context);
            else Active(cargoPanel, false);
            var tool = context.Harpoon;
            var monitor = UiInputGate.MonitorLook ? context.SelectedConsole : null;
            if (observedPlayer != player || lastMonitor != monitor || lastSlot != (tool ? tool.ActiveSlot : -1) || lastInside != player.IsInside)
            {
                lastSlot = tool ? tool.ActiveSlot : -1;
                lastInside = player.IsInside;
                lastMonitor = monitor;
                idleUntil = Time.unscaledTime + 6;
            }
            RefreshPrompt(context, monitor);
            instruments.Refresh(context, oxygenFraction, !cargoPanel.gameObject.activeSelf);
            if (App.Tutorial && App.Tutorial.ConcealInstruments) Active(cargoPanel, false);
            warnings.Refresh(context, oxygenFraction);
            RefreshEvents(context);
        }

        internal void RefreshPrompt(UiContext context, ShipConsole monitor)
        {
            var hint = context.Player.IsDead ? default : monitor ? UiText.MonitorActions(monitor) : UiText.ContextAction(context);
            bool hadSpatial = hint.spatial;
            if (App.Tutorial) App.Tutorial.FilterControlHints(ref hint);
            float afterSpatial = 0;
            centeredCargoHold=false;
            bool hasRow = hint.first.label!=null || hint.second.label!=null || hint.third.label!=null;
            if (hadSpatial && (hasRow || hint.note!=null))
            {
                spatial.Present(hint);
                if (spatial.gameObject.activeSelf)
                {
                    afterSpatial = spatial.OccupiedHeight;
                    // The physical prompt presents the first available control or its lock reason.
                    if (hint.first.label!=null) hint.first=default;
                    else if (hint.second.label!=null) hint.second=default;
                    else if (hint.third.label!=null) hint.third=default;
                    else hint.note=null;
                    hint.progress=0;
                }
            }
            else
            {
                if (hadSpatial) spatial.Clear(); else spatial.Present(default);
                if (hint.cargoProgress)
                {
                    hint.progress=App.CargoHoldProgress;
                    centeredCargoHold=App.CanPresentInteraction;
                }
            }
            prompts.Show(hint, !monitor && !UiInputGate.Modal && (!hint.idle || Time.unscaledTime < idleUntil) &&
                (!hadSpatial || App.CanPresentInteraction) && (hadSpatial || !spatial.gameObject.activeSelf), afterSpatial);
            Active(reticle, !context.Player.IsDead && !UiInputGate.Modal);
            reticle.ContextColor = hint.caution ? UiTheme.Amber : context.AimedConsole != null || context.AimedFish != null ? UiTheme.Cyan : UiTheme.Text;
        }

        void RefreshCargo(UiContext context)
        {
            var view = context.View;
            var tuning = context.Tuning;
            bool busy = view.hoistPhase != HoistPhase.Loading;
            Active(cargoPanel, Nereid.NereidVessel.Active == null && (context.NearCargo || busy));
            if (!cargoPanel.gameObject.activeSelf) return;
            int capacity = view.Capacity(tuning);
            Set(cargoCount, UiText.HudCargoCount(view.CargoUsed, capacity));
            float duration = Mathf.Max(.01f, view.HoistDuration(view.hoistPhase, tuning));
            Fraction(cargoBar, busy ? 1 - view.hoistRemaining / duration : (float)view.CargoUsed / Mathf.Max(1, capacity));
            bool full = view.CargoUsed >= capacity;
            cargoBar.color = full ? UiTheme.Red : busy ? UiTheme.Cyan : UiTheme.Amber;
            Set(cargoPhase, busy ? UiText.HudHoistTime(view.hoistPhase, view.hoistRemaining) : full ? UiText.HudCargoFull : UiText.HudCargoReady);
            cargoPhase.color = full ? UiTheme.Amber : UiTheme.Muted;
        }

        internal void ShowCargoHold(float progress)
        {
            Active(cageHold.transform.parent, progress > 0);
            Fraction(cageHold, progress);
        }

        internal void AnimateReeling()
        {
            reel.Animate();
            warnings.Animate();
        }

        public void UpdateScan()
        {
            var diver = App.Context.Player;
            bool active = diver != null && diver.MarkerActive && !diver.IsDead;
            Active(scanMarker, active);
            if (!active) return;
            var camera = diver.GetComponentInChildren<Camera>();
            if (camera == null) return;
            var at = camera.WorldToViewportPoint(diver.MarkerPosition);
            var anchor = new Vector2(at.z < .2f ? .5f : Mathf.Clamp(at.x, .20f, .80f), at.z < .2f ? .63f : Mathf.Clamp(at.y, .24f, .76f));
            scanMarker.rectTransform.anchorMin = scanMarker.rectTransform.anchorMax = anchor;
            scanMarker.rectTransform.anchoredPosition = new Vector2(0, 22);
            Set(scanMarker, diver.ScanLabel);
        }

        void RefreshEvents(UiContext context)
        {
            string message = context.World.Message ?? "";
            if (observedPlayer != context.Player || observedWorld != context.World)
            {
                observedPlayer = context.Player;
                observedWorld = context.World;
                previousWorldMessage = message;
                return;
            }
            if (message != previousWorldMessage && message.StartsWith("Feeding: ") && !message.Contains("None")) App.Toast(UiText.WorldMessage(message));
            previousWorldMessage = message;
        }
    }
}
