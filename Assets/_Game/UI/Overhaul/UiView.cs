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
