using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;
using Key = Raid.UI.HudInputGlyph.Control;

namespace Raid.UI
{
    // One instance per local HUD. Target selection and input stay with their existing owners.
    [DefaultExecutionOrder(390)]
    internal sealed class InteractionPrompt : MonoBehaviour
    {
        InteractionPromptStyle style;
        const float Padding=14, HalfHeight=24;
        static readonly ProfilerMarker Sample=new("IGUI02.InteractionPrompt");
        static readonly int BoundsId=Shader.PropertyToID("_Bounds"), PanelId=Shader.PropertyToID("_Panel"),
            PointId=Shader.PropertyToID("_Point"), StateId=Shader.PropertyToID("_State");
        UiRoot app;
        RectTransform safe, panel, outline;
        TextMeshProUGUI keyText, title;
        Material ink;
        Canvas canvas;
        DiverMotor owner;
        Camera eye;
        HudHint current;
        bool wanted, locked, above, dirtyBinding=true;
        float phase, width, divider, halfHeight;
        Key shownKey;
        InputAction shownAction;
        string shownTitle;
        Vector4 previousBounds,previousPoint,previousState;
        internal bool ShowsCargo => wanted && current.cargoProgress && panel.gameObject.activeSelf;

        internal static InteractionPrompt Create(UiRoot root,RectTransform area,TMP_FontAsset font)
        {
            var obj=new GameObject("Interaction prompt",typeof(RectTransform));
            obj.transform.SetParent(area,false);
            var view=obj.AddComponent<InteractionPrompt>();
            view.app=root;
            view.safe=area;
            view.canvas=area.GetComponentInParent<Canvas>().rootCanvas;
            view.panel=(RectTransform)obj.transform;
            view.panel.anchorMin=view.panel.anchorMax=Vector2.one*.5f;
            view.panel.pivot=new Vector2(0,.5f);
            var surface=new GameObject("White contour",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
            view.outline=(RectTransform)surface.transform;
            view.outline.SetParent(view.panel,false);
            var graphic=surface.GetComponent<Image>();
            graphic.raycastTarget=false;
            graphic.maskable=false;
            view.style=Resources.Load<InteractionPromptStyle>("InteractionPromptStyle");
            view.ink=new Material(view.style.contour);
            view.ink.SetVector("_Optics",new Vector4(view.style.strokeRadius,view.style.halo,view.style.backing,0));
            graphic.material=view.ink;
            view.keyText=view.MakeText("Control",font,26,TextAlignmentOptions.Center);
            view.title=view.MakeText("Action",font,view.style.actionSize,TextAlignmentOptions.MidlineLeft);
            view.title.characterSpacing=2;
            view.Clear();
            return view;
        }

        TextMeshProUGUI MakeText(string label,TMP_FontAsset font,float size,TextAlignmentOptions alignment)
        {
            var child=new GameObject(label,typeof(RectTransform),typeof(CanvasRenderer));
            child.transform.SetParent(panel,false);
            var text=child.AddComponent<TextMeshProUGUI>();
            text.font=font;
            text.fontSize=size;
            text.fontStyle=FontStyles.Normal;
            text.richText=false;
            text.alignment=alignment;
            text.raycastTarget=false;
            text.maskable=false;
            text.textWrappingMode=TextWrappingModes.Normal;
            text.overflowMode=TextOverflowModes.Overflow;
            text.color=Color.white;
            return text;
        }

        void Awake()
        {
            InputSystem.onActionChange+=InputChanged;
            InputSystem.onDeviceChange+=DeviceChanged;
        }
        void OnDisable()
        {
            current=default;
            phase=0;
            wanted=false;
        }
        void OnDestroy()
        {
            InputSystem.onActionChange-=InputChanged;
            InputSystem.onDeviceChange-=DeviceChanged;
            if(ink)Destroy(ink);
        }
        void InputChanged(object action,InputActionChange change)
        {
            if(change==InputActionChange.BoundControlsChanged)dirtyBinding=true;
        }
        void DeviceChanged(InputDevice device,InputDeviceChange change) => dirtyBinding=true;

        internal void Clear()
        {
            wanted=false;
            phase=0;
            current=default;
            if(gameObject.activeSelf)gameObject.SetActive(false);
        }

        internal void Present(HudHint hint)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var allocation=InteractionSample.Measure();
#endif
            if(!app.CanPresentInteraction){Clear();return;}
            if(!hint.spatial || (!hint.fixedPoint && !hint.anchor))
            {
                wanted=false;
                return;
            }
            var control=hint.first;
            if(string.IsNullOrEmpty(control.label))control=!string.IsNullOrEmpty(hint.second.label)?hint.second:hint.third;
            bool unavailable=string.IsNullOrEmpty(control.label) || control.key==Key.None;
            string label=unavailable ? hint.note??control.label : control.label;
            if(string.IsNullOrEmpty(label)){Clear();return;}
            bool same=current.spatial && current.anchor==hint.anchor && current.fixedPoint==hint.fixedPoint && current.targetId==hint.targetId;
            if(!gameObject.activeSelf)gameObject.SetActive(true);
            if(phase>0 && (!same || shownTitle!=label || locked!=unavailable))
                phase=Mathf.Min(phase,1-style.changeTime/style.showTime);
            // Keep the first point on a fish or salvage collider while following its transform.
            if(same && hint.anchor)hint.point=current.point;
            current=hint;
            wanted=true;
            if(shownTitle!=label || shownKey!=control.key || locked!=unavailable || shownAction!=hint.inputAction || dirtyBinding)
            {
                shownTitle=label;
                shownKey=control.key;
                shownAction=hint.inputAction;
                locked=unavailable;
                Layout(label,KeyName(control.key,hint.inputAction));
                dirtyBinding=false;
            }
        }

        static string KeyName(Key key,InputAction action)
        {
            if(action!=null && action.controls.Count>0)
            {
                var bound=action.controls[0];
                if(bound is KeyControl keyboardKey)return keyboardKey.displayName.ToUpperInvariant();
                if(bound==Mouse.current?.leftButton)return "ЛКМ";
                if(bound==Mouse.current?.rightButton)return "ПКМ";
                return action.GetBindingDisplayString().ToUpperInvariant();
            }
            var keyboard=Keyboard.current;
            if(key is Key.Left or Key.LiftLeft)return "ЛКМ";
            if(key==Key.Right)return "ПКМ";
            KeyControl physical=key switch {
                Key.E=>keyboard?.eKey, Key.F=>keyboard?.fKey, Key.R=>keyboard?.rKey,
                Key.Q=>keyboard?.qKey, Key.T=>keyboard?.tKey, Key.Y=>keyboard?.yKey,
                Key.U=>keyboard?.uKey, Key.I=>keyboard?.iKey, Key.O=>keyboard?.oKey,
                Key.One=>keyboard?.digit1Key, _=>null
            };
            return physical!=null?physical.displayName.ToUpperInvariant():key==Key.None?"":key.ToString();
        }

        void Layout(string label,string key)
        {
            keyText.text=locked?"":key;
            keyText.fontSize=key.Length>2?24:29;
            divider=locked?47:Mathf.Max(50,keyText.GetPreferredValues(keyText.text).x+24);
            title.text=label.ToUpperInvariant();
            float natural=title.GetPreferredValues(title.text).x;
            float body=Mathf.Clamp(natural+2,91,style.maxActionWidth);
            float textHeight=title.GetPreferredValues(title.text,body,Mathf.Infinity).y;
            halfHeight=Mathf.Max(HalfHeight,Mathf.Ceil(textHeight*.5f)+6);
            if(!locked && current.cargoProgress)halfHeight=Mathf.Max(halfHeight,keyText.GetPreferredValues(key).x*.6f+4);
            width=Mathf.Ceil(divider+Padding+body+halfHeight*.95f+8);
            panel.sizeDelta=new Vector2(width,2*halfHeight);
            Place(keyText.rectTransform,0,-halfHeight,divider,2*halfHeight);
            Place(title.rectTransform,divider+Padding,-halfHeight,body,2*halfHeight);
            ink.SetVector(PanelId,new Vector4(width,halfHeight,divider,0));
        }

        static void Place(RectTransform part,float x,float y,float w,float h)
        {
            part.anchorMin=part.anchorMax=new Vector2(0,.5f);
            part.pivot=Vector2.zero;
            part.anchoredPosition=new Vector2(x,y);
            part.sizeDelta=new Vector2(w,h);
        }

        void LateUpdate()
        {
            using var sample=Sample.Auto();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var allocation=InteractionSample.Measure();
#endif
            if(!app.CanPresentInteraction || (!current.fixedPoint && (!current.anchor || !current.anchor.gameObject.activeInHierarchy)))
            {Clear();return;}
            if(owner!=app.Context.Player || !eye)
            {
                owner=app.Context.Player;
                eye=owner.GetComponentInChildren<Camera>();
            }
            if(!eye){Clear();return;}
            var world=current.fixedPoint?current.point:current.anchor.TransformPoint(current.point);
            var screen=eye.WorldToScreenPoint(world);
            var eventCamera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            if(screen.z<=eye.nearClipPlane || !eye.pixelRect.Contains(screen) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(safe,screen,eventCamera,out var marker) ||
                !safe.rect.Contains(marker))
            {Clear();return;}
            // Reuse the physical pointer's obstruction on loss of aim. No second visibility ray.
            var hit=app.PointerHit;
            bool nearReticle=((Vector2)screen-eye.pixelRect.center).sqrMagnitude<Screen.height*Screen.height*.0064f;
            if(hit.collider && (!wanted || nearReticle) && hit.distance+.25f<Vector3.Distance(eye.transform.position,world) &&
               (!current.anchor || !hit.transform.IsChildOf(current.anchor) && !current.anchor.IsChildOf(hit.transform)) &&
               (!app.PhysicalStation || !current.anchor || !current.anchor.IsChildOf(app.PhysicalStation.transform)))
            {Clear();return;}
            phase=Mathf.MoveTowards(phase,wanted?1:0,Time.unscaledDeltaTime/(wanted?style.showTime:style.hideTime));
            if(phase<=0){Clear();return;}
            var area=safe.rect;
            float scale=HudEdgePanel.ReadableScale(canvas);
            panel.localScale=new Vector3(scale,scale,1);
            var centre=eye.pixelRect.center;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(safe,centre,eventCamera,out var reticle);
            float x=Mathf.Clamp(reticle.x+style.offset.x*scale,area.xMin+style.safeMargin*scale,area.xMax-(width+style.safeMargin)*scale);
            float baseY=reticle.y+style.offset.y*scale;
            if(marker.x>x-12*scale && marker.x<x+(width+12)*scale)
            {
                float distance=Mathf.Abs(marker.y-baseY)/scale;
                if(distance<halfHeight+9)above=true;
                else if(distance>halfHeight+37)above=false;
            }
            else above=false;
            float y=Mathf.Clamp(above?reticle.y-style.offset.y*scale:baseY,area.yMin+(halfHeight+10)*scale,area.yMax-(halfHeight+10)*scale);
            var origin=new Vector2(x,y);
            panel.anchoredPosition=origin-area.center;
            var point=(marker-origin)/scale;
            var min=Vector2.Min(point-Vector2.one*12,new Vector2(-36,-halfHeight-9));
            var max=Vector2.Max(point+Vector2.one*12,new Vector2(width+9,halfHeight+9));
            var bounds=new Vector4(min.x,min.y,max.x,max.y);
            var anchor=new Vector4(point.x,point.y,0,(marker-reticle).sqrMagnitude>36*scale*scale?1:0);
            float hold=current.cargoProgress?app.CargoHoldProgress:current.progress;
            var state=new Vector4(phase,locked?1:0,wanted?hold:0,0);
            if(bounds!=previousBounds)
            {
                Place(outline,min.x,min.y,max.x-min.x,max.y-min.y);
                ink.SetVector(BoundsId,bounds);
                previousBounds=bounds;
            }
            if(anchor!=previousPoint){ink.SetVector(PointId,anchor);previousPoint=anchor;}
            if(state!=previousState)
            {
                ink.SetVector(StateId,state);
                float alpha=Mathf.SmoothStep(0,locked?.82f:1,Mathf.InverseLerp(.16f,.92f,phase));
                if(title.alpha!=alpha){title.alpha=alpha;keyText.alpha=alpha;}
                previousState=state;
            }
        }
    }
}
