using UnityEngine;

namespace Raid.UI
{
    public sealed partial class DiveInstruments
    {
        Vector2 layoutMin,layoutMax;
        Rect lastSafe;
        CanvasGroup cycleOpacity;
        float pauseOpacity=1f, tutorialCycleOpacity;
        CanvasGroup vitalOpacity;
        bool limited, tourVitals, tourStock, tourFeeding, receivedHudState;

        internal float CaptionWidth(RectTransform overlay,float centre,float width)
        {
            if (cycle && cycleOpacity && cycleOpacity.alpha>.01f && cycle.gameObject.activeInHierarchy)
            {
                float left=overlay.InverseTransformPoint(cycle.TransformPoint(new Vector3(cycle.rect.xMin,cycle.rect.yMax,0))).x;
                width=Mathf.Min(width,2*(left-centre-16));
            }
            if (crewGroup && crewGroup.alpha>.01f && crewGroup.gameObject.activeInHierarchy)
            {
                var crew=(RectTransform)crewGroup.transform;
                float right=overlay.InverseTransformPoint(crew.TransformPoint(new Vector3(crew.rect.xMax,crew.rect.yMax,0))).x;
                foreach (var row in indicators)
                    if (row && row.present)
                        right=Mathf.Max(right,overlay.InverseTransformPoint(row.CaptionRight).x);
                width=Mathf.Min(width,2*(centre-right-16));
            }
            return Mathf.Max(88,width);
        }

        void TutorialVisibility(UiContext context)
        {
            var tutorial = UiRoot.Instance.Tutorial;
            limited = tutorial && tutorial.ConcealInstruments;
            tourVitals = context.View != null && (!tutorial || tutorial.ShowTourVitals);
            tourStock = context.View != null && (!tutorial || tutorial.ShowTourStock);
            tourFeeding = context.View?.manualCycle.FeedingAvailable == true;
            if (!receivedHudState && !limited)
            {
                vitalOpacity.alpha=tourVitals?1:0;
                tutorialCycleOpacity=tourStock || tourFeeding ? 1 : 0;
            }
            receivedHudState=true;
            if (!tourVitals) vitalOpacity.alpha = 0;
            if (!tourStock && !tourFeeding) tutorialCycleOpacity = 0;
            AnimateTourGroups();
        }

        void AnimateTourGroups()
        {
            if (!vitalOpacity) return;
            float amount = Time.unscaledDeltaTime * 4;
            vitalOpacity.alpha = Mathf.MoveTowards(vitalOpacity.alpha,tourVitals ? 1 : 0,amount);
            tutorialCycleOpacity = Mathf.MoveTowards(tutorialCycleOpacity,tourStock || tourFeeding ? 1 : 0,amount);
            ApplyCycleOpacity();
        }

        internal void SetCyclePauseOpacity(float opacity)
        {
            pauseOpacity=opacity;
            ApplyCycleOpacity();
        }

        void ApplyCycleOpacity()
        {
            if(cycleOpacity)cycleOpacity.alpha=pauseOpacity*tutorialCycleOpacity;
        }

        void PlaceInstruments()
        {
            if(!hudCanvas)return;
            var safe=Screen.safeArea;
            if(safe.width<=0 || safe.height<=0)return;
            float wideInset=Mathf.Max(0,(safe.width-safe.height*2.04f)*.5f);
            Vector2 min=new((safe.xMin+wideInset)/Screen.width,safe.yMin/Screen.height);
            Vector2 max=new((safe.xMax-wideInset)/Screen.width,safe.yMax/Screen.height);
            if(lastSafe!=safe || min!=layoutMin || max!=layoutMax)
            {
                lastSafe=safe; layoutMin=min; layoutMax=max;
                Root.anchorMin=min; Root.anchorMax=max; Root.offsetMin=Root.offsetMax=Vector2.zero;
            }
            int visibleSlots=0;
            foreach(var slot in slots)if(slot.gameObject.activeSelf)visibleSlots++;
            float width=Mathf.Max(1,visibleSlots*80-8);
            float freeWidth=Root.rect.width-2*Mathf.Max(vitals.rect.width+41,navigation.rect.width+42);
            float slotScale=Mathf.Clamp(freeWidth/width,.72f,1);
            if(!Mathf.Approximately(hotbar.localScale.x,slotScale))hotbar.localScale=Vector3.one*slotScale;
        }
    }
}
