using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace Raid.UI
{
    public sealed class UiHotbarSlotView : MonoBehaviour
    {
        public InstrumentFrame selectionFrame;
        public Image rim, well, icon;
        public TMP_Text key, amount;
        bool selected;
        float light;
        internal void Select(bool value) => selected = value;
        void Update()
        {
            light = Mathf.MoveTowards(light,selected ? 1f : 0f,Time.unscaledDeltaTime*7f);
            selectionFrame.enabled = light > .001f;
            selectionFrame.canvasRenderer.SetAlpha(light);
            rim.color = Color.Lerp(new Color(.66f,.74f,.72f,.42f),new Color(.82f,.92f,.89f,.85f),light);
            icon.rectTransform.localScale = Vector3.one*(1f+.10f*light);
            icon.rectTransform.anchoredPosition = new Vector2(0,Mathf.Sin(light*Mathf.PI)*3);
        }
    }
}
