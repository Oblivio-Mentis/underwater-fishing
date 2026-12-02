using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class UiFishTileView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        public Button button;
        public Image background, selectionFill, icon;
        public TMP_Text caption, count;
        public InstrumentFrame rim;
        public CanvasGroup ink;
        public ReservoirPlateGlint glint;
        [HideInInspector] public string species;
        Coroutine motion;
        bool inside, down;
        int previous = -1;
        float focus, pressure, revealAt = -10, pulseAt = -10, glintAt = -10;
        static readonly Color RestText = new Color32(190, 213, 208, 255);
        static readonly Color RestCount = new Color32(226, 239, 230, 255);
        static readonly Color Pearl = new Color32(242, 255, 249, 255);
        static bool Reduced => UiRoot.Instance?.Settings?.reduceInterfaceMotion == true;

        public void BindSpecies(string key, Sprite plate)
        {
            if (species == key) return;
            species = key;
            caption.text = ReelReadout.Species(key);
            icon.sprite = plate;
            previous = -1;
            if (glint) glint.SetMaterialDirty();
        }

        public void SetStock(int amount, int assigned)
        {
            if (previous != amount)
            {
                count.text = UiNumber.Integer(amount);
                if (previous >= 0) { pulseAt = Time.unscaledTime; Wake(); }
                previous = amount;
            }
            selectionFill.enabled = assigned > 0 && amount > 0;
            selectionFill.fillAmount = amount > 0 ? assigned / (float)amount : 0;
        }

        void OnEnable() => Reveal();
        public void Reveal(float delay = 0)
        {
            revealAt = glintAt = Time.unscaledTime + delay;
            Wake();
        }
        public void Recall() { glintAt = pulseAt = Time.unscaledTime; Wake(); }
        public void OnPointerEnter(PointerEventData data)
        {
            inside = true; glintAt = Time.unscaledTime; Wake();
        }
        public void OnPointerExit(PointerEventData data) { inside = down = false; Wake(); }
        public void OnPointerDown(PointerEventData data) { down = button.IsInteractable(); Wake(); }
        public void OnPointerUp(PointerEventData data) { down = false; Wake(); }
        void OnDisable()
        {
            if (motion != null) StopCoroutine(motion);
            motion = null; inside = down = false; focus = pressure = 0;
            pulseAt = -10;
        }
        void Wake()
        {
            if (ink && isActiveAndEnabled && motion == null) motion = StartCoroutine(Paint());
        }
        IEnumerator Paint()
        {
            bool busy;
            do
            {
                float now = Time.unscaledTime;
                float step = Reduced ? 1 : Time.unscaledDeltaTime * 8;
                focus = Mathf.MoveTowards(focus, inside ? 1 : 0, step);
                pressure = Mathf.MoveTowards(pressure, down ? 1 : 0, step * 2);
                float reveal = Reduced ? 1 : Mathf.SmoothStep(0, 1, (now - revealAt) / .30f);
                float pulse = Reduced ? 0 : Mathf.Clamp01(1 - (now - pulseAt) / .52f);
                float scan = (now - glintAt) / .42f;
                ink.alpha = reveal;
                icon.color = Color.Lerp(new Color(.83f,.90f,.88f), Color.white, Mathf.Max(focus, pressure));
                caption.color = Color.Lerp(RestText, Pearl, focus);
                count.color = Color.Lerp(RestCount, Color.white, Mathf.Max(focus,pulse));
                count.rectTransform.localScale = Vector3.one * (1 + .085f * pulse);
                rim.enabled = focus > .01f || pressure > .01f;
                if (rim.enabled)
                {
                    Color edge = Pearl;
                    edge.a = .52f * focus + .34f * pressure;
                    rim.color = edge;
                }
                glint.enabled = !Reduced && scan >= 0 && scan < 1;
                if (glint.enabled) { glint.progress = scan; glint.SetVerticesDirty(); }
                busy = reveal < 1 || pulse > 0 || !Reduced && scan < 1 ||
                    focus != (inside ? 1 : 0) || pressure != (down ? 1 : 0);
                yield return null;
            } while (busy || inside != (focus > .999f) || down != (pressure > .999f) ||
                     !Reduced && Time.unscaledTime < Mathf.Max(glintAt+.42f, pulseAt+.52f));
            motion = null;
        }
    }
}
