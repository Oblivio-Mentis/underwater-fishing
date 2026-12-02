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
        float light = -1;
        internal void Select(bool value) => selected = value;
        void Update()
        {
            float goal = selected ? 1 : 0;
            float next = light < 0 || UiRoot.Instance?.Settings?.reduceInterfaceMotion == true ? goal : Mathf.MoveTowards(light, goal, Time.unscaledDeltaTime * 7);
            if (next == light && selectionFrame.enabled == (next > .001f)) return;
            light = next;
            selectionFrame.enabled = light > .001f;
            selectionFrame.canvasRenderer.SetAlpha(light);
            rim.color = Color.Lerp(new Color(.66f,.74f,.72f,.42f),new Color(.82f,.92f,.89f,.85f),light);
            selectionFrame.color = Color.Lerp(UiTheme.Muted, Color.white, light);
        }
    }
}
