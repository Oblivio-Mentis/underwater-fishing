using System;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class UiReticleSlider : Slider, IScrollHandler, IBeginDragHandler, IEndDragHandler
    {
        public Action<int> FineStep;
        public Action DragEnded;
        public Action onBeginDragAction;

        public void OnBeginDrag(PointerEventData data) => onBeginDragAction?.Invoke();

        public void OnEndDrag(PointerEventData data) => DragEnded?.Invoke();

        public void OnScroll(PointerEventData data)
        {
            if (!IsActive() || !IsInteractable() || data.scrollDelta.y == 0) return;
            FineStep?.Invoke(data.scrollDelta.y > 0 ? 1 : -1);
            data.Use();
        }
    }
}
