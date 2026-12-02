using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public abstract class UiView : MonoBehaviour
    {
        protected UiRoot App { get; private set; }
        public RectTransform Root => (RectTransform)transform;

        public virtual void Bind(UiRoot app) => App = app;

        protected static void Set(TMP_Text text, string value)
        {
            if (text != null && text.text != value) text.text = value;
        }

        protected static void SetAccented(TMP_Text text, string value)
        {
            if (!text || text.text == value) return;
            bool accent = text.isActiveAndEnabled && !string.IsNullOrEmpty(text.text)
                && UiRoot.Instance?.Settings?.reduceInterfaceMotion == false;
            text.text = value;
            if (accent) PulseNumber(text);
        }

        protected static void PulseNumber(TMP_Text text)
        {
            text.canvasRenderer.SetColor(new Color(.72f, .92f, .90f));
            text.CrossFadeColor(Color.white, .18f, true, false);
        }

        protected static void Active(Component component, bool value)
        {
            if (component != null && component.gameObject.activeSelf != value) component.gameObject.SetActive(value);
        }

        protected static void Fraction(Image image, float value)
        {
            if (image == null) return;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = 0;
            image.fillAmount = Mathf.Clamp01(value);
        }
    }
}
