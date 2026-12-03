using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Raid.UI
{
    // One screen-space group for life state and the ordered results of confirmed deposits.
    public sealed class ProcessingReceiptHud : UiView
    {
        public TMP_Text title, lifeStatus;
        public CanvasGroup fade;
        public UiSoundFeedback sound;
        [Min(.05f)] public float fadeSeconds = .18f;
        [Min(.1f)] public float holdSeconds = 1f;
        readonly Queue<string> pending = new();
        RaidWorld world;
        DiverMotor seenDead;
        float age, diedAt, refreshAt;
        bool playing;

        internal bool Visible => gameObject.activeInHierarchy && playing && title.alpha > .1f;
        internal bool HasReceipt => playing || pending.Count != 0;
        internal const float StateHeight = 76f, ReceiptHeight = 38f;
        internal static float TopInset(UiRoot app) =>
            app.toastPanel && app.toastPanel.gameObject.activeSelf ? 54f : 20f;

        public override void Bind(UiRoot app)
        {
            base.Bind(app);
            fade.blocksRaycasts = fade.interactable = false;
            foreach (var line in new[] { title, lifeStatus })
            {
                line.raycastTarget = false;
                line.color = Color.white;
                line.alignment = TextAlignmentOptions.Center;
                line.textWrappingMode = TextWrappingModes.Normal;
                line.enableAutoSizing = true;
                line.fontSizeMin = 16;
                line.fontSizeMax = 22;
            }
        }

        internal void Tick(RaidWorld source, bool connected)
        {
            if (!connected) source = null;
            if (!ReferenceEquals(world, source))
            {
                Dispose();
                world = source;
                if (world) world.ProcessingFinished += Credit;
            }
            if (!world || !connected) { Active(this, false); return; }
            var player = App.Context.Player;
            bool dead = player && player.IsDead;
            if (!dead) seenDead = null;
            if (dead && seenDead != player)
            {
                seenDead = player;
                diedAt = Time.unscaledTime;
                refreshAt = 0;
            }

            // Keep the queue while another screen or a physical monitor has focus.
            bool show = App.Page == UiPage.None && !UiInputGate.MonitorLook && (dead || HasReceipt);
            Active(this, show);
            if (!show) return;
            Rect area = Screen.safeArea;
            if (Screen.width > 0 && Screen.height > 0)
            {
                Root.anchorMin = new Vector2(area.xMin/Screen.width, area.yMin/Screen.height);
                Root.anchorMax = new Vector2(area.xMax/Screen.width, area.yMax/Screen.height);
                Root.offsetMin = Root.offsetMax = Vector2.zero;
            }
            var top = new Vector2(.5f, 1);
            float width = Mathf.Min(700, Root.rect.width * .53f);
            float inset = TopInset(App);
            Active(lifeStatus, dead);
            if (dead)
            {
                UiKit.Place(lifeStatus.rectTransform, top, top, new Vector2(0,-inset), new Vector2(width, StateHeight));
                if (Time.unscaledTime >= refreshAt)
                {
                    refreshAt = Time.unscaledTime + .12f;
                    Set(lifeStatus, LifeText(player));
                }
                inset += StateHeight;
            }
            if (!playing && pending.Count > 0)
            {
                Set(title, pending.Dequeue());
                playing = true;
                age = 0;
            }
            Active(title, playing);
            if (!playing) return;
            UiKit.Place(title.rectTransform, top, top, new Vector2(0,-inset), new Vector2(width, ReceiptHeight));
            float duration = 2 * fadeSeconds + holdSeconds;
            title.alpha = Mathf.SmoothStep(0, 1, Mathf.Min(age, duration-age)/fadeSeconds);
            age += Time.unscaledDeltaTime;
            if (age >= duration) { playing = false; Active(title, false); }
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

        void Credit(MaterialCost yield, MaterialCost before, MaterialCost after, bool fromSalvage)
        {
            bool first = true;
            for (int i = 0; i < 4; ++i)
            {
                int delta = MaterialStrip.Amount(after, i) - MaterialStrip.Amount(before, i);
                if (delta <= 0) continue;
                if (first)
                {
                    pending.Enqueue(fromSalvage ? "Поднятый груз принёс" : "Переработка принесла");
                    first = false;
                }
                string label = MaterialStrip.Label(i);
                pending.Enqueue(label.Substring(0, 1) + label.Substring(1).ToLowerInvariant() +
                    " + " + UiNumber.Integer(delta) + " г");
            }
        }

        internal void Dispose()
        {
            if (!ReferenceEquals(world, null)) world.ProcessingFinished -= Credit;
            world = null;
            pending.Clear();
            playing = false;
            seenDead = null;
        }
    }
}
