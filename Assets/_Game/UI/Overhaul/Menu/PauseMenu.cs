using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Raid.UI
{
    internal sealed class PauseMenu
    {
        static readonly ProfilerMarker PaintMarker = new("IGUI03.PauseMenu");
        readonly UiRoot app;
        readonly CanvasGroup view, hud, vitals, navigation, equipment;
        readonly Image scrim;
        readonly RectTransform layout;
        readonly Material material;
        readonly InputSystemUIInputModule input;
        bool navigationHeld;
        readonly PauseChoice[] choices = new PauseChoice[3];
        bool showing, dimmed;
        float dim;
        int entered;

        internal CanvasGroup Group => view;
        public PauseMenu(UiRoot app, InputSystemUIInputModule input)
        {
            this.app = app;
            this.input = input;
            var surface = UiKit.Node(app.overlayCanvas.transform, "Pause menu");
            UiKit.Fill(surface);
            surface.SetSiblingIndex(app.confirmationView.Root.GetSiblingIndex());
            view = surface.gameObject.AddComponent<CanvasGroup>();
            view.alpha = 0;
            view.blocksRaycasts = false;
            layout = UiKit.Node(surface, "Actions");
            Place(layout, 0, 0, 628, 448);
            var heading = UiKit.Label(layout, "Title", "Пауза", 70, Color.white, FontWeight.Bold);
            heading.alignment = TextAlignmentOptions.Center;
            Place(heading.rectTransform, 0, 178, 628, 92);
            material = new Material(Resources.Load<Shader>("PauseContour"));
            string[] labels = { "Продолжить", "Настройки", "Выйти в главное меню" };
            for (int i = 0; i < labels.Length; i++)
            {
                var row = UiKit.Node(layout, labels[i]);
                Place(row, 0, 28 - 105 * i, 628, 82);
                var graphic = row.gameObject.AddComponent<PauseContour>();
                graphic.material = material;
                var button = row.gameObject.AddComponent<PauseChoice>();
                button.menu = this;
                button.transition = Selectable.Transition.None;
                button.targetGraphic = graphic;
                button.surface = graphic;
                button.icon = i;
                button.caption = UiKit.Label(row, "Label", labels[i], 34, Color.white, FontWeight.SemiBold);
                Place(button.caption.rectTransform, 79, 0, 378, 68);
                button.caption.alignment = TextAlignmentOptions.MidlineLeft;
                button.caption.textWrappingMode = TextWrappingModes.NoWrap;
                int index = i;
                button.onClick.AddListener(() => Activate(index));
                choices[i] = button;
                button.Render(0, true);
            }
            for (int i = 0; i < choices.Length; i++)
                choices[i].navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = choices[(i+2)%3], selectOnDown = choices[(i+1)%3] };
            surface.gameObject.SetActive(false);
            scrim = UiKit.Panel(app.hudCanvas.transform, "Pause world shade", Color.clear);
            UiKit.Fill(scrim.rectTransform);
            scrim.transform.SetAsFirstSibling();
            scrim.gameObject.SetActive(false);
            var instruments = app.hud.instruments;
            hud = Layer(app.hud.Root);
            vitals = Layer(instruments.vitals);
            navigation = Layer(instruments.navigation);
            equipment = Layer(instruments.hotbar);
        }

        static CanvasGroup Layer(Transform target) => target.TryGetComponent<CanvasGroup>(out var group) ? group : target.gameObject.AddComponent<CanvasGroup>();
        static void Place(RectTransform node, float x, float y, float width, float height) =>
            UiKit.Place(node, Vector2.one * .5f, Vector2.one * .5f, new Vector2(x, y), new Vector2(width, height));
        internal void Set(bool visible, bool chain, bool immediate)
        {
            showing = visible;
            dimmed = chain;
            view.interactable = view.blocksRaycasts = visible;
            if (visible)
            {
                entered = Time.frameCount;
                navigationHeld = Mathf.Abs(NavigationY) > .22f;
                view.gameObject.SetActive(true);
            }
            if (chain) scrim.gameObject.SetActive(true);
            Tick(immediate);
        }
        internal void Focus(bool exit = false) => EventSystem.current?.SetSelectedGameObject(choices[exit ? 2 : 0].gameObject);
        float NavigationY => input.move?.action?.ReadValue<Vector2>().y ?? 0f;

        internal bool TakeNavigation(AxisEventData move)
        {
            if (!showing || navigationHeld || Time.frameCount == entered ||
                move.moveDir != MoveDirection.Up && move.moveDir != MoveDirection.Down ||
                Mathf.Abs(NavigationY) < .55f) return false;
            navigationHeld = true;
            return true;
        }
        void Activate(int index)
        {
            if (!showing || !view.interactable || entered == Time.frameCount || app.Page != UiPage.Pause) return;
            if (index == 0) app.ClosePanel();
            else if (index == 1) app.ShowPage(UiPage.Settings);
            else app.OpenPauseExit();
        }
        internal void Tick(bool immediate = false)
        {
            using var sample = PaintMarker.Auto();
            if (navigationHeld && Mathf.Abs(NavigationY) <= .22f) navigationHeld = false;
            float dt = Time.unscaledDeltaTime;
            bool snap = immediate || app.Settings.reduceInterfaceMotion;
            float next = snap ? (dimmed ? 1 : 0) : Mathf.MoveTowards(dim, dimmed ? 1 : 0, dt / .16f);
            if (dim != next)
            {
                dim = next;
                float baseAlpha = Mathf.Lerp(1, .72f, dim);
                hud.alpha = baseAlpha;
                vitals.alpha = Mathf.Lerp(1, .45f, dim) / baseAlpha;
                app.hud.instruments.SetCyclePauseOpacity(Mathf.Lerp(1, .40f, dim) / baseAlpha);
                navigation.alpha = equipment.alpha = Mathf.Lerp(1, .30f, dim) / baseAlpha;
                app.hud.instruments.CrewOpacity = navigation.alpha;
                scrim.color = new Color(.009f, .030f, .035f, .29f * dim);
            }
            if (dim == 0 && !dimmed && scrim.gameObject.activeSelf) scrim.gameObject.SetActive(false);
            if (!view.gameObject.activeSelf) return;
            var canvas = (RectTransform)app.overlayCanvas.transform;
            float scale = Mathf.Min(1, Mathf.Min(canvas.rect.height / 940f, canvas.rect.width / 720f));
            if (!Mathf.Approximately(layout.localScale.x, scale)) layout.localScale = Vector3.one * scale;
            view.alpha = snap ? (showing ? 1 : 0) : Mathf.MoveTowards(view.alpha, showing ? 1 : 0, dt / .15f);
            if (view.alpha == 0 && !showing) { view.gameObject.SetActive(false); return; }
            foreach (var choice in choices) choice.Render(dt, snap);
        }
        internal void Dispose() => Object.Destroy(material);
    }
}
