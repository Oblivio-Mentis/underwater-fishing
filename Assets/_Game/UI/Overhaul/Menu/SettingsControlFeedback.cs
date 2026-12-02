using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    internal sealed class SettingsControlFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        SettingsGlyph glyph;
        Selectable control;
        bool hover, pressed;
        float glow;
        void Awake(){control=GetComponent<Selectable>();glyph=control.targetGraphic as SettingsGlyph;}
        public void OnPointerEnter(PointerEventData e)=>hover=true;
        public void OnPointerExit(PointerEventData e)=>hover=false;
        public void OnPointerDown(PointerEventData e)=>pressed=true;
        public void OnPointerUp(PointerEventData e)=>pressed=false;
        void OnDisable(){pressed=hover=false;glow=0;if(glyph)glyph.Highlight(0);}
        void Update(){
            bool focus=EventSystem.current && EventSystem.current.currentSelectedGameObject==gameObject;
            float target=0;
            if(control.IsInteractable())target=pressed ? 1f : (hover || focus ? .65f : 0f);
            glow=UiRoot.Instance && UiRoot.Instance.Settings.reduceInterfaceMotion
                ? target : Mathf.MoveTowards(glow,target,Time.unscaledDeltaTime*8);
            glyph.Highlight(glow);
        }
    }
}
