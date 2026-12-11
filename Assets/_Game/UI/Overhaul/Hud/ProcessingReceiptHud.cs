using TMPro;
using UnityEngine;

namespace Raid.UI
{
    public sealed class ProcessingReceiptHud : UiView
    {
        public TMP_Text lifeStatus;
        public CanvasGroup fade;
        public UiSoundFeedback sound;
        public RectTransform cycleFoot;
        public ResourceGainRow rowTemplate;
        [Min(0)] public float rowSpacing = 3f;
        [Min(0)] public float previewSeconds = .35f;
        [Min(.05f)] public float transferSeconds = .95f;
        [Min(.05f)] public float fadeSeconds = .18f;
        [Min(.1f)] public float holdSeconds = 1f;

        const int FoodRow = 4;
        const int FishLossRow = 5;
        readonly ResourceGainRow[] rows = new ResourceGainRow[FishLossRow + 1];
        RaidWorld world;
        DiverMotor seenDead;
        float diedAt, refreshAt;
        Vector2 firstRow;
        float minimumWidth;

        internal bool Visible => gameObject.activeInHierarchy && HasReceipt;
        readonly RectTransform[] materialFields = new RectTransform[FoodRow];
        internal RectTransform[] MaterialFields => materialFields;
        internal RectTransform FirstVisibleMaterial
        {
            get
            {
                foreach (var field in materialFields)
                    if (field && field.gameObject.activeInHierarchy) return field;
                return null;
            }
        }
        internal bool HasReceipt
        {
            get
            {
                foreach (var row in rows)
                    if (row && row.gameObject.activeSelf) return true;
                return false;
            }
        }
        const float StateHeight = 76f;
        internal static float TopInset(UiRoot app) =>
            app.toastPanel && app.toastPanel.gameObject.activeSelf ? 54f : 20f;

        public override void Bind(UiRoot app)
        {
            base.Bind(app);
            fade.blocksRaycasts = fade.interactable = false;
            firstRow = rowTemplate.Root.anchoredPosition;
            minimumWidth = rowTemplate.Root.rect.width;
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i] = i == 0 ? rowTemplate : Instantiate(rowTemplate, cycleFoot);
                var icon = i == FishLossRow ? DiveInstruments.ReservoirFishIcon :
                    DiveInstruments.Art(i == FoodRow ? DiveInstruments.Mark.Crate : MaterialStrip.Icon(i));
                row.name = i == FishLossRow ? "Потеря улова" : i == FoodRow ? "Пища" : MaterialStrip.Label(i);
                row.Initialize(icon, i == FoodRow, i == FishLossRow);
                if (i < FoodRow) materialFields[i] = row.Root;
                Active(row, false);
            }
            lifeStatus.richText = lifeStatus.parseCtrlCharacters = false;
            Active(lifeStatus, false);
            Active(this, false);
        }

        internal void Tick(RaidWorld source, bool connected)
        {
            if (!connected) source = null;
            if (!ReferenceEquals(world, source))
            {
                Dispose();
                world = source;
                if (world)
                {
                    world.WalletChanged += ApplyBalances;
                    world.ReservoirStockChanged += ApplyStock;
                }
            }
            if (!world) { Active(this, false); return; }
            var player = App.Context.Player;
            bool dead = player && player.IsDead;
            if (!dead) seenDead = null;
            if (dead && seenDead != player)
            {
                seenDead = player;
                diedAt = Time.unscaledTime;
                refreshAt = 0;
            }

            // Bank changes received at a monitor or in a menu stay merged until the HUD returns.
            bool show = App.Page == UiPage.None && !UiInputGate.MonitorLook && !UiInputGate.WorldLoading &&
                !App.CheatsOpen && (dead || HasReceipt);
            Active(this, show);
            if (!show) return;
            Rect area = Screen.safeArea;
            if (Screen.width > 0 && Screen.height > 0)
            {
                Root.anchorMin = new Vector2(area.xMin/Screen.width, area.yMin/Screen.height);
                Root.anchorMax = new Vector2(area.xMax/Screen.width, area.yMax/Screen.height);
                Root.offsetMin = Root.offsetMax = Vector2.zero;
            }
            Active(lifeStatus, dead);
            if (dead)
            {
                var top = new Vector2(.5f, 1);
                float width = Mathf.Min(700, Root.rect.width * .53f);
                UiKit.Place(lifeStatus.rectTransform, top, top, new Vector2(0, -TopInset(App)), new Vector2(width, StateHeight));
                if (Time.unscaledTime >= refreshAt)
                {
                    refreshAt = Time.unscaledTime + .12f;
                    Set(lifeStatus, LifeText(player));
                }
            }

            if (!HasReceipt) return;
            FollowCycle();
            float widthNeeded = minimumWidth;
            foreach (var row in rows)
                if (row.gameObject.activeSelf) widthNeeded = Mathf.Max(widthNeeded, row.MeasureWidth());
            Vector2 at = firstRow;
            foreach (var row in rows)
            {
                if (!row.gameObject.activeSelf) continue;
                var position = at + Vector2.right * row.EntranceOffset;
                if (row.Root.anchoredPosition != position) row.Root.anchoredPosition = position;
                if (!Mathf.Approximately(row.Root.rect.width, widthNeeded))
                    row.Root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, widthNeeded);
                row.Advance(Time.unscaledDeltaTime, App.Settings.reduceInterfaceMotion, holdSeconds, fadeSeconds);
                at.y -= row.Root.rect.height * row.Root.localScale.y + rowSpacing;
            }
        }

        void FollowCycle()
        {
            var instruments = App.hud.instruments;
            var cycle = (RectTransform)instruments.normalFeeding.parent;
            // Each canvas has its own scaler. Project the live right edge and the lowest
            // visible reading, including the stock and reserve outside the daytime panel.
            var hud = App.hudCanvas;
            var camera = hud.renderMode == RenderMode.ScreenSpaceOverlay ? null : hud.worldCamera;
            Vector2 ScreenPoint(RectTransform rect, Vector2 corner) =>
                RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(corner));
            Vector2 foot = ScreenPoint(cycle, cycle.rect.max);
            void Include(RectTransform item)
            {
                if (item.gameObject.activeInHierarchy)
                    foot.y = Mathf.Min(foot.y, ScreenPoint(item, item.rect.min).y);
            }
            Include(instruments.normalFeeding);
            Include(instruments.urgentFeeding);
            Include(instruments.defense);
            Include(instruments.foodReserve.rectTransform);
            Include(instruments.stock.rectTransform);
            var canvas = App.receiptCanvas;
            float scale = hud.scaleFactor / Mathf.Max(.01f, canvas.scaleFactor);
            if (!Mathf.Approximately(cycleFoot.localScale.x, scale)) cycleFoot.localScale = Vector3.one * scale;
            camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(Root, foot, camera, out var local))
                cycleFoot.localPosition = local;
        }

        string LifeText(DiverMotor player)
        {
            bool eaten = player.SwallowedByVessel;
            if (eaten && Time.unscaledTime - diedAt < 1.6f) return "Вы умерли";
            string watch = HudKeyLabel.For(player.WatchBinding, "ЛКМ");
            string board = HudKeyLabel.For(player.ReturnBinding, "E");
            if (player.Spectating)
            {
                string status = "Наблюдение · " + UiText.HudPlayerName(player.Spectating);
                return player.CanRespawn ? status + "\n" + board + " — вернуться на подлодку" : status;
            }
            string header = eaten ? "Вы умерли" : "Вы погибли";
            bool canWatch = player.HasSpectatorTarget;
            if (player.CanRespawn) return header + ", нажмите " + board + " чтобы вернуться на подлодку" +
                (canWatch ? " или " + watch + ", чтобы наблюдать за членом команды" : "");
            return canWatch ? header + ", нажмите " + watch + ", чтобы наблюдать за членом команды" : header;
        }

        void ApplyBalances(MaterialCost before, MaterialCost after, int oldFood, int newFood)
        {
            for (int i = 0; i <= FoodRow; ++i)
            {
                int previous = i == FoodRow ? oldFood : MaterialStrip.Amount(before, i);
                int current = i == FoodRow ? newFood : MaterialStrip.Amount(after, i);
                if (current != previous) rows[i].Apply(current, Mathf.Max(0, current - previous), previewSeconds, transferSeconds);
            }
        }

        void ApplyStock(int current, int lost) => rows[FishLossRow].Apply(current, lost, previewSeconds, transferSeconds);

        internal void Dispose()
        {
            if (!ReferenceEquals(world, null))
            {
                world.WalletChanged -= ApplyBalances;
                world.ReservoirStockChanged -= ApplyStock;
            }
            world = null;
            foreach (var row in rows) Active(row, false);
            seenDead = null;
        }
    }
}
