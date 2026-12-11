using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class HudCrewIndicator : MonoBehaviour
    {
        Image icon;
        TMP_Text caption;
        TMP_Text state;
        internal CrewVitalsDial dial;
        internal DiverMotor diver;
        internal bool present;
        CanvasGroup opacity;
        internal Vector3 CaptionRight => caption.rectTransform.TransformPoint(
            new Vector3(caption.rectTransform.rect.xMax,0));

        internal void Initialize(UiCrewRowView row, Sprite portrait)
        {
            icon=row.icon; caption=row.caption; state=row.state;
            if (!TryGetComponent(out opacity)) opacity = gameObject.AddComponent<CanvasGroup>();
            opacity.alpha=0;
            foreach (Transform child in transform)
                child.gameObject.SetActive(child==caption.transform || child==icon.transform || child==state.transform);
            var ring = new GameObject("Health and oxygen",typeof(RectTransform),typeof(CanvasRenderer),typeof(CrewVitalsDial));
            var rect=(RectTransform)ring.transform;
            rect.SetParent(transform,false);
            UiKit.Place(rect,Vector2.zero,new Vector2(0,.5f),new Vector2(0,46),Vector2.one*92);
            dial=ring.GetComponent<CrewVitalsDial>();
            dial.raycastTarget=false;
            icon.sprite=portrait;
            icon.preserveAspect=true;
            UiKit.Place(icon.rectTransform,Vector2.zero,Vector2.one*.5f,new Vector2(46,46),Vector2.one*53);
            UiKit.Place(caption.rectTransform,Vector2.zero,new Vector2(0,.5f),new Vector2(109,46),new Vector2(880,74));
            caption.alignment=TextAlignmentOptions.MidlineLeft;
            caption.enableAutoSizing=true; caption.fontSizeMin=14; caption.fontSizeMax=23;
            caption.fontSize=23; caption.fontWeight=FontWeight.Medium;
            caption.characterSpacing=0;
            caption.richText=caption.parseCtrlCharacters=false;
            caption.fontStyle &= ~FontStyles.UpperCase;
            if (!caption.TryGetComponent<Shadow>(out var shadow)) shadow = caption.gameObject.AddComponent<Shadow>();
            shadow.effectColor=new Color(.015f,.041f,.052f,.85f);
            shadow.effectDistance=new Vector2(.7f,-1.15f);
            caption.overflowMode=TextOverflowModes.Overflow;
            caption.textWrappingMode=TextWrappingModes.Normal;
            UiKit.Place(state.rectTransform,Vector2.zero,new Vector2(0,.5f),new Vector2(81,19),new Vector2(22,28));
        }

        internal void Display(DiverMotor player)
        {
            bool joining=!gameObject.activeSelf || diver!=player;
            if (joining)
            {
                opacity.alpha=MotionOff ? 1 : 0;
                gameObject.SetActive(true);
                diver=player;
            }
            string name=UiText.HudPlayerName(player);
            if (joining || caption.text!=name)
            {
                UiKit.Set(caption,name);
                float naturalWidth=caption.GetPreferredValues(name,Mathf.Infinity,Mathf.Infinity).x;
                caption.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,Mathf.Min(880,naturalWidth+8));
            }
            present=true;
            dial.SetReadings(player.IsDead?0:Mathf.Clamp01(player.Health/100f),
                Mathf.Clamp01(player.Oxygen/Mathf.Max(1,player.AirCapacity)));
            string life=player.IsDead ? "×" : "";
            if(state.text!=life) state.text=life;
        }

        static bool MotionOff => UiRoot.Instance?.Settings?.reduceInterfaceMotion == true;
        void Update()
        {
            float goal=present ? 1 : 0;
            opacity.alpha=MotionOff?goal:Mathf.MoveTowards(opacity.alpha,goal,Time.unscaledDeltaTime/.16f);
            if(!present && opacity.alpha<=0) { diver=null; gameObject.SetActive(false); }
        }
        void OnDisable() { present=false; diver=null; }
    }
}
