using UnityEngine;

namespace Raid.UI
{
    public sealed partial class DiveInstruments
    {
        // Candidate corners are in screen space, independent of the station's input ray.
        static readonly Vector2[] Corners={ Vector2.one, Vector2.up, Vector2.right, Vector2.zero };
        readonly int[] docks={0,1,3};
        readonly Rect[] reserved=new Rect[3];
        Vector2 layoutMin,layoutMax;
        Rect lastSafe;
        ShipConsole currentScreen;
        CanvasGroup cycleOpacity;
        float dockOpacity=1f, pauseOpacity=1f;
        float nextDock;

        internal void SetCyclePauseOpacity(float opacity)
        {
            pauseOpacity=opacity;
            ApplyCycleOpacity();
        }

        void ApplyCycleOpacity()
        {
            if(cycleOpacity)cycleOpacity.alpha=dockOpacity*pauseOpacity;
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
            var ui=UiRoot.Instance;
            var station=ui && UiInputGate.MonitorLook ? ui.Context?.SelectedConsole : null;
            if(!station || !station.screenAnchor || !ui.overlayCanvas.worldCamera)
            {
                if(currentScreen) { ResetDock();currentScreen=null; }
                return;
            }
            if(station!=currentScreen){currentScreen=station;nextDock=0;}
            bool reduced=ui.Settings.reduceInterfaceMotion;
            if(dockOpacity<1)
            {
                dockOpacity=reduced?1:Mathf.MoveTowards(dockOpacity,1,Time.unscaledDeltaTime/.14f);
                ApplyCycleOpacity();
            }
            if(Time.unscaledTime<nextDock)return;
            nextDock=Time.unscaledTime+.09f;
            var cam=ui.overlayCanvas.worldCamera;
            Vector2 size=station.DisplaySize;
            var bounds=ProjectFace(station.screenAnchor,cam,size);
            int taken=0;
            Vector2 cycleSize=defense.gameObject.activeSelf ? Vector2.Scale(defense.rect.size,defense.localScale) : cycle.rect.size;
            Dock(cycle,0,0,cycleSize,bounds,ref taken,reduced);
            int rows=0;
            foreach(var indicator in indicators)if(indicator.gameObject.activeSelf)rows++;
            if(rows>0)Dock((RectTransform)crewGroup.transform,1,1,new Vector2(CrewPanelWidth,rows*CrewRowStride),bounds,ref taken,reduced);
            if(vitals.gameObject.activeSelf)Dock(vitals,2,3,vitals.rect.size,bounds,ref taken,reduced);
        }

        static Rect ProjectFace(Transform face,Camera cam,Vector2 size)
        {
            Vector2 low=new(float.MaxValue,float.MaxValue),high=new(float.MinValue,float.MinValue);
            for(int i=0;i<4;i++)
            {
                // Extend past the lower bezel to include the station keyboard.
                var point=face.position+face.right*(size.x*((i&1)==0?-.53f:.53f))+
                    face.up*(size.y*(i<2?-.72f:.52f))-face.forward*(i<2?.13f:0);
                Vector2 pixel=cam.WorldToScreenPoint(point);
                low=Vector2.Min(low,pixel);high=Vector2.Max(high,pixel);
            }
            return Rect.MinMaxRect(low.x-3,low.y-3,high.x+3,high.y+3);
        }

        void Dock(RectTransform block,int id,int home,Vector2 size,Rect face,ref int taken,bool reduced)
        {
            int best=docks[id]; float cost=float.MaxValue;
            float sf=hudCanvas.scaleFactor;
            for(int i=0;i<Corners.Length;i++)
            {
                var candidate=Bounds(i,size,sf);
                float area=Overlap(candidate,face);
                for(int j=0;j<taken;j++)area+=2*Overlap(candidate,reserved[j]);
                float score=area/(sf*sf)+(i==home?0:64)+(i==docks[id]?0:260);
                if(score<cost){best=i;cost=score;}
            }
            // Return home when it has deliberately more room than the hysteresis band.
            var homeRect=Bounds(home,size,sf);
            bool homeClear=Overlap(homeRect,face)==0;
            for(int j=0;j<taken && homeClear;j++)homeClear=Overlap(homeRect,reserved[j])==0;
            if(homeClear)best=home;
            if(best!=docks[id] && id==0 && !reduced)
            {
                dockOpacity=.72f;
                ApplyCycleOpacity();
            }
            docks[id]=best;
            Vector2 a=Corners[best];
            block.anchorMin=block.anchorMax=a;
            block.pivot=new Vector2(id==0?1:0,id==2?0:1);
            // The row stack grows down even when moved to a lower corner.
            block.anchoredPosition=new Vector2(a.x==0 ? 35+block.pivot.x*size.x : -35-(1-block.pivot.x)*size.x,
                a.y==0?22+block.pivot.y*size.y:-22-(1-block.pivot.y)*size.y);
            reserved[taken++]=Bounds(best,size,sf);
        }

        Rect Bounds(int corner,Vector2 size,float sf)
        {
            var a=Corners[corner];
            var r=Root.rect;
            Vector2 edge=Root.TransformPoint(new Vector2(a.x==0?r.xMin+35:r.xMax-35,a.y==0?r.yMin+22:r.yMax-22));
            var extent=size*sf;
            return new Rect(edge-Vector2.Scale(a,extent),extent);
        }

        static float Overlap(Rect a,Rect b)=>Mathf.Max(0,Mathf.Min(a.xMax,b.xMax)-Mathf.Max(a.xMin,b.xMin))*
            Mathf.Max(0,Mathf.Min(a.yMax,b.yMax)-Mathf.Max(a.yMin,b.yMin));

        void ResetDock()
        {
            if(!cycle)return;
            docks[0]=0;docks[1]=1;docks[2]=3;
            At(cycle,Vector2.one,Vector2.one,-36,-23,214,105);
            At((RectTransform)crewGroup.transform,Vector2.up,Vector2.up,36,-24,CrewPanelWidth,crewRows.Length*CrewRowStride);
            At(vitals,Vector2.zero,Vector2.zero,35,22,302,DiverMotor.PressureEnabled?108:72);
            dockOpacity=1;
            ApplyCycleOpacity();
        }
    }
}
