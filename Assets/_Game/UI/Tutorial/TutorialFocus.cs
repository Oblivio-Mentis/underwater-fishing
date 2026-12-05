using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // Project the live field, even when it is on a physical monitor. Leave its
    // contents untouched and feather the surrounding scene into darkness.
    sealed class TutorialFocus : MaskableGraphic
    {
        const int Segments = 80;
        Vector2 centre, radius, desiredCentre, desiredRadius;
        float opacity, roundness;
        readonly Vector3[] corners = new Vector3[4];

        bool IncludePoint(Vector3 world,Camera projection,Camera overlay,ref Vector2 min,ref Vector2 max)
        {
            if (projection && projection.WorldToViewportPoint(world).z <= projection.nearClipPlane) return false;
            var pixel=RectTransformUtility.WorldToScreenPoint(projection,world);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform,pixel,overlay,out var local)) return false;
            min=Vector2.Min(min,local);
            max=Vector2.Max(max,local);
            return true;
        }

        bool Include(RectTransform item, Camera projection, Camera overlay, ref Vector2 min, ref Vector2 max)
        {
            if (!item || !item.gameObject.activeInHierarchy) return false;
            item.GetWorldCorners(corners);
            foreach (var corner in corners)
            {
                if (projection && projection.WorldToViewportPoint(corner).z <= projection.nearClipPlane) return false;
            }
            foreach (var corner in corners) IncludePoint(corner,projection,overlay,ref min,ref max);
            return true;
        }

        internal void Present(TutorialHint hint, Camera eye, bool reduced)
        {
            float dt = Time.unscaledDeltaTime;
            var overlay=canvas && canvas.rootCanvas.renderMode!=RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
            var min=Vector2.positiveInfinity;
            var max=Vector2.negativeInfinity;
            bool visible=false;
            roundness=.45f;
            if (hint.Target is RectTransform target && !hint.SpotlightWorld)
            {
                Camera projection = hint.Canvas && hint.Canvas.renderMode == RenderMode.ScreenSpaceOverlay
                    ? null : hint.Canvas && hint.Canvas.worldCamera ? hint.Canvas.worldCamera : eye;
                visible=Include(target,projection,overlay,ref min,ref max);
                Include(hint.FocusEnd,projection,overlay,ref min,ref max);
                if (hint.FocusGroup!=null)
                    foreach (var item in hint.FocusGroup) Include(item,projection,overlay,ref min,ref max);
            }
            else if (eye && (hint.SpotlightWorld || hint.Id is "tour.feed" or "tour.process"))
            {
                var world=hint.WorldHighlight ? hint.WorldHighlight : hint.Target;
                var station=world ? world.GetComponentInParent<ShipConsole>() : null;
                if (station && station.dispatchButton && station.screenAnchor &&
                    TutorialHighlights.ButtonSize(station.dispatchButton,station.screenAnchor,out var diameter))
                {
                    var face=station.screenAnchor;
                    roundness=1;
                    for (int i=0;i<24;i++)
                    {
                        float a=2*Mathf.PI*i/24;
                        var edge=face.position+.5f*(face.right*(diameter.x*Mathf.Cos(a))+face.up*(diameter.y*Mathf.Sin(a)));
                        visible|=IncludePoint(edge,eye,overlay,ref min,ref max);
                    }
                }
                else if (world && world.TryGetComponent<BoxCollider>(out var box))
                {
                    for (int i=0;i<8;i++)
                    {
                        var sign=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                        var corner=world.TransformPoint(box.center+.5f*Vector3.Scale(box.size,sign));
                        visible|=IncludePoint(corner,eye,overlay,ref min,ref max);
                    }
                }
            }
            if (visible)
            {
                var screen=rectTransform.rect;
                visible=min.x<screen.xMax && min.y<screen.yMax && max.x>screen.xMin && max.y>screen.yMin;
                if (visible)
                {
                    min=Vector2.Max(screen.min,min);
                    max=Vector2.Min(screen.max,max);
                    desiredCentre=(min+max)*.5f;
                    desiredRadius=(max-min)*.5f+new Vector2(9,7);
                }
            }
            if (opacity <= 0 || reduced) { centre=desiredCentre; radius=desiredRadius; }
            else
            {
                float move = 1-Mathf.Exp(-dt*12);
                centre=Vector2.Lerp(centre,desiredCentre,move);
                radius=Vector2.Lerp(radius,desiredRadius,move);
            }
            float next = Mathf.MoveTowards(opacity,visible?1:0,dt*4);
            if (opacity==0 && next==0) return;
            opacity = next;
            SetVerticesDirty();
        }
        internal void Clear() { opacity=0; SetVerticesDirty(); }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (opacity<=0) return;
            float outer = rectTransform.rect.size.magnitude * 2;
            float corner=Mathf.Min(radius.x,radius.y)*roundness;
            float feather=Mathf.Clamp(Mathf.Min(radius.x,radius.y)*.35f,12,30);
            for (int i=0;i<Segments;i++)
            {
                float angle = 2*Mathf.PI*i/Segments;
                Vector2 normal = new(Mathf.Cos(angle),Mathf.Sin(angle));
                float sx=i<Segments/4 || i>=Segments*3/4 ? 1 : -1;
                float sy=i<Segments/2 ? 1 : -1;
                Vector2 boundary=centre+new Vector2(sx*(radius.x-corner),sy*(radius.y-corner))+normal*corner;
                mesh.AddVert(boundary,Color.clear,Vector2.zero);
                mesh.AddVert(boundary+normal*(feather*.25f),new Color(0,0,0,.10f*opacity),Vector2.zero);
                mesh.AddVert(boundary+normal*(feather*.65f),new Color(0,0,0,.49f*opacity),Vector2.zero);
                mesh.AddVert(boundary+normal*feather,new Color(0,0,0,.76f*opacity),Vector2.zero);
                mesh.AddVert(centre+normal*outer,new Color(0,0,0,.76f*opacity),Vector2.zero);
            }
            for (int i=0;i<Segments;i++)
                for (int j=0;j<4;j++)
                {
                    int a=i*5+j, b=((i+1)%Segments)*5+j;
                    mesh.AddTriangle(a,b,a+1); mesh.AddTriangle(a+1,b,b+1);
                }
        }
    }
}
