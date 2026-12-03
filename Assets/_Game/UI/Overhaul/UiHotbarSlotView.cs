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
        bool selected, initialized;
        float light=-1, reveal=1;
        int previousCount=-1;
        Image departure;
        float departureLeft;
        Color iconInk;
        static readonly string[] Keys={"1","2","3","4","5","6","7","8","9","0"};
        internal void Style()
        {
            var root=(RectTransform)transform;
            root.sizeDelta=Vector2.one*72;
            rim.enabled=false;
            well.rectTransform.sizeDelta=Vector2.one*67;
            well.color=new Color(.025f,.075f,.083f,.45f);
            selectionFrame.rectTransform.sizeDelta=-Vector2.one*3;
            selectionFrame.corner=10; selectionFrame.stroke=1.35f;
            selectionFrame.fill=.018f; selectionFrame.halo=1.55f;
            selectionFrame.enabled=true;
            selectionFrame.transform.SetAsFirstSibling();
            departure=Instantiate(icon,icon.transform.parent);
            departure.name="Departing item";
            departure.raycastTarget=false;departure.preserveAspect=true;
            departure.rectTransform.sizeDelta=new Vector2(57,52);
            departure.rectTransform.anchoredPosition=new Vector2(1,-1);
            departure.enabled=false;
            icon.preserveAspect=true;
            icon.rectTransform.sizeDelta=new Vector2(57,52);
            icon.rectTransform.anchoredPosition=new Vector2(1,-1);
            key.rectTransform.anchoredPosition=new Vector2(-22,22);
            key.fontSize=14; key.enableAutoSizing=false;
            key.alignment=TextAlignmentOptions.Center;
            amount.alignment=TextAlignmentOptions.MidlineRight;
            amount.rectTransform.anchoredPosition=new Vector2(10,-21);
            amount.fontSize=16;
        }
        internal void Present(int index,bool active,Sprite item,Color tint,int count,bool showCount)
        {
            selected=active;
            key.text=Keys[index%Keys.Length];
            if (icon.sprite!=item || !initialized)
            {
                departureLeft=0;
                departure.enabled=false;
                if(initialized && icon.sprite && !MotionOff)
                {
                    departure.sprite=icon.sprite;
                    departure.color=new Color(.83f,.91f,.89f,.42f);
                    departure.enabled=true;
                    departureLeft=.115f;
                }
                icon.sprite=item;
                icon.enabled=item;
                reveal=initialized && item && !MotionOff ? 0 : 1;
                icon.canvasRenderer.SetAlpha(reveal);
            }
            iconInk=tint;
            if (count!=previousCount || showCount && !amount.gameObject.activeSelf)
            {
                if(showCount) amount.text="×"+count;
                if(initialized && showCount && !MotionOff)
                {
                    amount.canvasRenderer.SetColor(new Color(.62f,.88f,.83f));
                    amount.CrossFadeColor(Color.white,.2f,true,false);
                }
                previousCount=count;
            }
            if(amount.gameObject.activeSelf!=showCount)amount.gameObject.SetActive(showCount);
            initialized=true;
        }
        static bool MotionOff => UiRoot.Instance?.Settings?.reduceInterfaceMotion==true;
        void OnDisable(){ initialized=false; light=-1; previousCount=-1; }
        void Update()
        {
            if(!initialized)return;
            float goal=selected?1:0;
            float next=light<0 || MotionOff ? goal : Mathf.MoveTowards(light,goal,Time.unscaledDeltaTime/.13f);
            if(next!=light)
            {
                light=next;
                selectionFrame.color=Color.Lerp(new Color(.70f,.80f,.78f,.51f),new Color(.92f,.98f,.95f,.99f),light);
                key.color=Color.Lerp(new Color(.68f,.75f,.74f),Color.white,light);
            }
            if(icon.color!=iconInk)icon.color=iconInk;
            if(departure.enabled)
            {
                departureLeft=MotionOff?0:Mathf.Max(0,departureLeft-Time.unscaledDeltaTime);
                departure.canvasRenderer.SetAlpha(departureLeft/.115f);
                if(departureLeft<=0)departure.enabled=false;
            }
            if(reveal>=1)return;
            reveal=MotionOff?1:Mathf.Min(1,reveal+Time.unscaledDeltaTime/.15f);
            icon.canvasRenderer.SetAlpha(reveal);
        }
    }
}