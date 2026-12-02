using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace Raid.UI
{
    public sealed class UiSettingRowView : MonoBehaviour
    {
        public TMP_Text caption, value;
        public Slider slider;
        public Toggle toggle;
        public TMP_Dropdown dropdown;
        public Button previous, next;
        float glow;
        public void Flash() { glow=1; }
        void Update()
        {
            if(glow<=0)return;
            glow=Mathf.MoveTowards(glow,0,Time.unscaledDeltaTime*5);
            value.color=Color.Lerp(new Color(.83f,.91f,.92f),Color.white,glow);
        }
    }
}
