using UnityEngine;
using UnityEngine.EventSystems;

namespace Raid.UI
{
    public sealed class SkillGraphPan : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IEndDragHandler, IDragHandler, IScrollHandler
    {
        [Min(1)] public float deadZonePixels = 8;
        public SkillTreeView View;
        public void OnPointerDown(PointerEventData data) { }
        public void OnBeginDrag(PointerEventData data) => View.GrabGraph();
        public void OnEndDrag(PointerEventData data) { }
        public void OnDrag(PointerEventData data)
        {
            var viewport=View.graphViewport;
            var camera=data.pressEventCamera;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport,data.position,camera,out var current) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport,data.position-data.delta,camera,out var previous))
                View.Drag(current-previous);
        }
        public void OnScroll(PointerEventData data) => View.Zoom(data);
    }
}
