using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    // A ship screen has one pointer, fixed to the owner's sightline. Desktop menus use the Input System module.
    internal sealed class ReticleBoardInput
    {
        readonly GraphicRaycaster raycaster;
        readonly PointerEventData pointer;
        readonly List<RaycastResult> hits = new List<RaycastResult>(16);
        GameObject hovered, pressed, dragged;
        Vector2 lastPoint, graphPress;
        SkillGraphPan graphCapture;
        public bool CapturesGraph => graphCapture != null;
        public bool PressingSkill => pressed && pressed.GetComponent<SkillPurchaseButton>();
        public string ControlName => hovered == null ? "" : hovered.name;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool PointsAt(Button control) => control && pointer.pointerCurrentRaycast.gameObject &&
            ExecuteEvents.GetEventHandler<IPointerClickHandler>(pointer.pointerCurrentRaycast.gameObject) == control.gameObject;
#endif

        public ReticleBoardInput(GraphicRaycaster raycaster, EventSystem events)
        {
            this.raycaster = raycaster;
            pointer = new PointerEventData(events) { button = PointerEventData.InputButton.Left, pointerId = -1 };
        }

        public bool Update(Vector2 center, bool down, bool up, float wheel, bool held = false)
        {
            pointer.position = center;
            hits.Clear();
            raycaster.Raycast(pointer, hits);
            pointer.pointerCurrentRaycast = hits.Count == 0 ? default : hits[0];
            GameObject hit = pointer.pointerCurrentRaycast.gameObject;
            GameObject next = ExecuteEvents.GetEventHandler<IPointerEnterHandler>(hit);
            bool purchased=false;
            if (next != hovered)
            {
                if (hovered != null) ExecuteEvents.Execute(hovered, pointer, ExecuteEvents.pointerExitHandler);
                hovered = next;
                pointer.pointerEnter = next;
                if (next != null) ExecuteEvents.Execute(next, pointer, ExecuteEvents.pointerEnterHandler);
            }
            if (wheel != 0 && hit != null)
            {
                pointer.scrollDelta = new Vector2(0, wheel);
                ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.scrollHandler);
            }
            if (down && !CapturesGraph && hit != null)
            {
                pointer.pressPosition = center;
                pointer.pointerPressRaycast = pointer.pointerCurrentRaycast;
                pressed = ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerDownHandler);
                if (pressed == null) pressed = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
                pointer.pointerPress = pressed;
                dragged = ExecuteEvents.GetEventHandler<IDragHandler>(hit);
                pointer.pointerDrag = dragged;
                graphCapture = dragged ? dragged.GetComponent<SkillGraphPan>() : null;
                RectTransform space = graphCapture ? graphCapture.View.graphViewport : (RectTransform)raycaster.transform;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(space, center, raycaster.eventCamera, out lastPoint);
                graphPress = lastPoint;
                if (dragged != null) ExecuteEvents.Execute(dragged, pointer, ExecuteEvents.initializePotentialDrag);
            }
            bool dragScrollbar=dragged!=null && hovered==dragged && dragged.GetComponent<Scrollbar>()!=null;
            bool dragSlider=dragged!=null && dragged.TryGetComponent<UiReticleSlider>(out _);
            if (graphCapture && !down && held && !up)
            {
                var space = graphCapture.View.graphViewport;
                var camera = raycaster.eventCamera;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(space, center, camera, out var point))
                {
                    Vector2 pressOnScreen = RectTransformUtility.WorldToScreenPoint(camera, space.TransformPoint(graphPress));
                    float threshold = graphCapture.deadZonePixels * (camera ? camera.pixelHeight : Screen.height) / 1080f;
                    if (!pointer.dragging && (center - pressOnScreen).sqrMagnitude > threshold * threshold)
                    {
                        if (pressed && pressed.TryGetComponent<SkillPurchaseButton>(out var perk)) perk.CancelHold();
                        pointer.dragging = true;
                        float offset=(center-pressOnScreen).magnitude;
                        lastPoint=Vector2.Lerp(graphPress,point,threshold/offset);
                        ExecuteEvents.Execute(dragged, pointer, ExecuteEvents.beginDragHandler);
                    }
                    if (pointer.dragging)
                    {
                        pointer.delta = point - lastPoint;
                        if (pointer.delta.sqrMagnitude > .0001f) ExecuteEvents.Execute(dragged, pointer, ExecuteEvents.dragHandler);
                        lastPoint = point;
                    }
                }
            }
            else if (!down && pressed!=null && (dragScrollbar || dragSlider))
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)raycaster.transform,center,raycaster.eventCamera,out var point))
                {
                    Vector2 delta=point-lastPoint;
                    if(dragScrollbar || pointer.dragging || delta.sqrMagnitude>=4)
                    {
                        if(!pointer.dragging) ExecuteEvents.Execute(dragged,pointer,ExecuteEvents.beginDragHandler);
                        pointer.dragging=true;
                        pointer.delta=delta;
                        ExecuteEvents.Execute(dragged,pointer,ExecuteEvents.dragHandler);
                        lastPoint=point;
                    }
                }
            }
            if (pressed && pressed.TryGetComponent<SkillPurchaseButton>(out var learning))
            {
                if (up || !held || pointer.dragging || hit == null || hit.GetComponentInParent<SkillPurchaseButton>() != learning)
                    learning.CancelHold();
                else purchased = learning.AdvanceHold();
            }
            if (!held && !down && !up && graphCapture) Release();
            bool clicked = false;
            if (up)
            {
                var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
                var click = pressed != null && pressed == target && !pointer.dragging;
                var prior = pressed;
                Release();
                if (click)
                {
                    var control = prior.GetComponent<Selectable>();
                    if (control == null || control.IsInteractable())
                        clicked = ExecuteEvents.Execute(prior, pointer, ExecuteEvents.pointerClickHandler);
                }
            }
            return clicked || purchased;
        }

        public void Clear()
        {
            if (hovered != null) ExecuteEvents.Execute(hovered, pointer, ExecuteEvents.pointerExitHandler);
            hovered = null;
            pointer.pointerEnter = null;
            Release();
        }

        void Release()
        {
            if (pressed != null) ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerUpHandler);
            if (dragged != null && pointer.dragging) ExecuteEvents.Execute(dragged, pointer, ExecuteEvents.endDragHandler);
            graphCapture = null;
            dragged = null;
            pressed = null;
            pointer.pointerPress = null;
            pointer.pointerDrag = null;
            pointer.dragging = false;
        }
    }
}
