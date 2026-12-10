using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    internal sealed class TutorialDisplay
    {
        readonly Canvas canvas;
        readonly CanvasGroup group;
        readonly RectTransform area, arrow;
        readonly TutorialChevron chevron;
        readonly TMP_Text caption;
        readonly Image backing;
        readonly Sprite shadeSprite;
        readonly Material captionMaterial;
        readonly TutorialConfig config;
        readonly TutorialHighlights highlights = new();
        readonly TutorialInlineKeys inline;
        readonly TutorialFocus focus;
        float lastWidth = -1, textHeight;
        internal bool CanFocus(TutorialHint hint, Camera eye) => focus.TryBounds(hint, eye, out _, out _);
        internal void StationHighlights(List<Transform> targets) => highlights.Stations(targets);

        internal void FilterControlHints(ref HudHint hint)
        {
            if (group.alpha < .45f) return;
            bool first = inline.Describes(hint.first,hint.inputAction,hint);
            if (inline.Describes(hint.second,null,hint)) hint.second=default;
            if (inline.Describes(hint.third,null,hint)) hint.third=default;
            if (first) { hint.first=default; hint.inputAction=null; }
        }
        TutorialHint shown;
        bool positioned;
        Vector2 velocity;
        float headingSpeed;
        internal string VisibleId => group.alpha >= .999f ? shown.Id : null;
        internal float VisibleTime { get; private set; }
        internal float ReadableDelta { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal RectTransform ReviewArrow => arrow;
        internal RectTransform ReviewCaption => caption.rectTransform;
        internal TutorialFocus ReviewFocus => focus;
        internal bool ReviewKey(string name) => inline.ShowsKey(name);
#endif

        internal TutorialDisplay(Canvas canvas, TutorialConfig config)
        {
            this.canvas = canvas;
            this.config = config;
            area = UiKit.Node(canvas.transform, "Обучение");
            UiKit.Fill(area);
            group = area.gameObject.AddComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;
            group.alpha = 0;
            focus = UiKit.Node(area,"Фокус прибора").gameObject.AddComponent<TutorialFocus>();
            UiKit.Fill(focus.rectTransform);
            focus.raycastTarget = false;
            arrow = UiKit.Node(area, "Направление");
            UiKit.Place(arrow, Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, Vector2.one * config.arrowSize);
            chevron = arrow.gameObject.AddComponent<TutorialChevron>();
            chevron.raycastTarget = false;
            backing=UiKit.Panel(area,"Тень под текстом",Color.white);
            var shade=Resources.Load<Sprite>("UiOverhaul/SoftShade");
            if (shade)
            {
                // Stretch the dark central region while keeping the existing soft edges
                // the same thickness for a short label or a long wrapped sentence.
                Rect rect=shade.rect;
                float border=Mathf.Min(rect.width,rect.height)*.46f;
                shadeSprite=Sprite.Create(shade.texture,rect,Vector2.one*.5f,shade.pixelsPerUnit,
                    0,SpriteMeshType.FullRect,Vector4.one*border);
                backing.sprite=shadeSprite;
                backing.type=Image.Type.Sliced;
                backing.pixelsPerUnitMultiplier=4;
            }
            backing.enabled=false;
            caption = UiKit.Label(area, "Подсказка", "", config.textSize, Color.white);
            caption.alignment = TextAlignmentOptions.Center;
            caption.fontSizeMin = 28;
            caption.richText = true;
            inline = new TutorialInlineKeys(caption);
            caption.raycastTarget = false;
            captionMaterial = new Material(caption.fontSharedMaterial);
            captionMaterial.EnableKeyword("UNDERLAY_ON");
            captionMaterial.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(.015f,.025f,.03f,.95f));
            captionMaterial.SetFloat(ShaderUtilities.ID_UnderlayDilate, .5f);
            captionMaterial.SetFloat(ShaderUtilities.ID_UnderlaySoftness, .28f);
            caption.fontSharedMaterial = captionMaterial;
            caption.UpdateMeshPadding();
        }

        internal void Hide()
        {
            group.alpha = 0;
            arrow.gameObject.SetActive(false);
            highlights.Clear();
            focus.Clear();
            shown = default;
            VisibleTime = 0;
            positioned = false;
            velocity = Vector2.zero;
            headingSpeed = 0;
        }

        static Vector2 ScreenToCanvas(RectTransform rect, Vector2 pixel)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, pixel, null, out var local);
            return local;
        }
        // Screen-space overlay and diegetic monitor controls have different projections.
        static bool Project(TutorialHint hint, Camera eye, out Vector2 pixel, out bool behind)
        {
            pixel = default;
            behind = false;
            if (hint.HasTarget && !hint.Target) return false;
            if (!hint.HasTarget && !hint.HasPosition) return false;
            Vector3 position = hint.Target ? hint.Target.TransformPoint(hint.Offset) : hint.Position;
            if (hint.Canvas && hint.Canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                pixel = RectTransformUtility.WorldToScreenPoint(null, position);
                return true;
            }
            Camera projection = hint.Canvas && hint.Canvas.worldCamera ? hint.Canvas.worldCamera : eye;
            if (!projection) return false;
            var screen = projection.WorldToScreenPoint(position);
            pixel = screen;
            behind = screen.z < projection.nearClipPlane;
            if (screen.z < 0) pixel = projection.pixelRect.center * 2 - pixel;
            return true;
        }

        static bool Urgent(string id) => id is "fish.lesson.yellow" or "fish.lesson.red" or "fish.lesson.lost"
            or "Oxygen.Gauge" or "Oxygen.Return" or "Pressure" or "Rescue.Self" or "Rescue.Crew" or "Rescue.Predator" or "D05";

        internal void Draw(TutorialHint desired, Camera eye, bool reducedMotion)
        {
            ReadableDelta = 0;
            float dt = Time.unscaledDeltaTime;
            float step = dt / Mathf.Max(.05f, config.fadeSeconds);
            bool sameHint = desired.Id == shown.Id;
            if (!sameHint) Hide();
            else if (shown.Target != desired.Target)
            {
                positioned = false;
                velocity = Vector2.zero;
                headingSpeed = 0;
            }
            if (shown.Text != desired.Text) VisibleTime = 0;
            shown = desired;
            if (shown.Id == null) return;
            bool critical = Urgent(shown.Id);
            group.alpha = critical ? 1 : Mathf.MoveTowards(group.alpha, 1, step);
            if (group.alpha >= .999f)
            {
                ReadableDelta = sameHint && VisibleTime > 0 ? dt : 0;
                VisibleTime += dt;
            }
            bool action = shown.Id is "manual.hold" or "manual.reel" or "manual.stamina" or "fish.lesson.yellow" or "fish.lesson.red";
            float size = action ? config.actionTextSize : config.textSize;
            bool sizeChanged = caption.fontSizeMax != size;
            if (sizeChanged) caption.fontSize = caption.fontSizeMax = size;
            caption.fontSizeMin = action ? 32 : 28;
            bool textChanged = inline.Update(shown.Text) || sizeChanged;
            var safe = Screen.safeArea;
            Vector2 min = ScreenToCanvas(area, safe.min);
            Vector2 max = ScreenToCanvas(area, safe.max);
            Vector2 centre = (min + max) * .5f;
            Vector2 half = (max - min) * .5f;
            float glowRadius = config.arrowSize * .79f * (1 + config.arrowScalePulse);
            float fit = Mathf.Min(1, Mathf.Min(half.x, half.y) * .48f / glowRadius);
            glowRadius *= fit;
            float inset=Mathf.Min(Mathf.Max(config.edgeInset,glowRadius),Mathf.Min(half.x,half.y)*.49f);
            Vector2 bounds = Vector2.Max(Vector2.one * 8, half - Vector2.one * inset);
            var textRect = caption.rectTransform;
            float width=Mathf.Min(800,half.x*1.20f);
            var instruments=UiRoot.Instance ? UiRoot.Instance.hud.instruments : null;
            if (instruments) width=instruments.CaptionWidth(area,centre.x,width);
            bool resized=lastWidth!=width;
            if (resized || textChanged)
            {
                textHeight=Mathf.Max(30,Mathf.Ceil(caption.GetPreferredValues(caption.text,width,Mathf.Infinity).y)+7);
                lastWidth=width;
            }
            var topCentre=new Vector2(.5f,1);
            float margin=2 * half.y * config.captionTopFraction;
            UiKit.Place(textRect,topCentre,topCentre,
                new Vector2(centre.x-area.rect.center.x,max.y-area.rect.yMax-margin),new Vector2(width,textHeight));
            if (textChanged || resized)
            {
                backing.enabled=shadeSprite && !string.IsNullOrEmpty(shown.Text);
                float naturalWidth=caption.GetPreferredValues(caption.text,width,Mathf.Infinity).x;
                backing.rectTransform.sizeDelta=new Vector2(Mathf.Min(naturalWidth,width)+62,textHeight+43);
                backing.rectTransform.anchorMin=backing.rectTransform.anchorMax=topCentre;
            }
            backing.rectTransform.anchoredPosition=textRect.anchoredPosition+Vector2.down*(textHeight*.5f);
            if (textChanged || resized || caption.havePropertiesChanged) inline.Place();
            float cycle = Mathf.Cos(Time.unscaledTime * 2 * Mathf.PI / Mathf.Max(.5f,config.pulseSeconds));
            float pulse = reducedMotion ? .3f : .5f - .5f*cycle;
            highlights.Draw(shown,pulse);
            bool hudStep=shown.Id is "H01" or "H02" or "H.Stock" or "H.Kraken" or "H.Window";
            focus.Present(hudStep || shown.FocusOnly || shown.SpotlightUI ? shown : default,eye,reducedMotion);
            arrow.localScale=Vector3.one * fit * (reducedMotion ? 1f : 1f + config.arrowScalePulse * (2*pulse-1));
            chevron.Glow(Mathf.Lerp(config.arrowGlowMinimum,config.arrowGlowMaximum,reducedMotion ? .6f : pulse));
            bool projected = Project(shown, eye, out var pixel, out bool behind);
            bool hasArrow = !shown.FocusOnly && projected;
            if (arrow.gameObject.activeSelf != hasArrow) arrow.gameObject.SetActive(hasArrow);
            if (!hasArrow) return;

            Vector2 delta = ScreenToCanvas(area, pixel) - centre;
            Vector2 direction, dest;
            if (behind || Mathf.Abs(delta.x) > bounds.x || Mathf.Abs(delta.y) > bounds.y)
            {
                // A point directly behind has no unique turn direction; keep a stable side.
                if (delta.sqrMagnitude < 4) delta = positioned && arrow.anchoredPosition.x < centre.x ? Vector2.left : Vector2.right;
                float scale = Mathf.Max(Mathf.Abs(delta.x) / bounds.x, Mathf.Abs(delta.y) / bounds.y);
                dest = centre + delta / Mathf.Max(.00001f, scale);
                direction = delta;
            }
            else
            {
                Vector2 target = centre + delta;
                float gap = Mathf.Max(config.arrowSize * fit, glowRadius + 14);
                dest = target + Vector2.up * gap;
                if (dest.y < centre.y - bounds.y)
                    dest = target + (delta.x <= 0 ? Vector2.right : Vector2.left) * gap;
                dest = centre + Vector2.Max(-bounds, Vector2.Min(bounds, dest - centre));
                direction = target - dest;
                if (direction.sqrMagnitude < 1) direction = Vector2.down;
            }
            // Keep the entire chevron clear of the caption, the reticle and the indicated control.
            var shade = backing.rectTransform;
            Rect label = shade.rect;
            label.position += (Vector2)shade.localPosition;
            var targetPixel = centre + delta;
            bool Clear(Vector2 at)
            {
                if (backing.enabled && (new Vector2(Mathf.Clamp(at.x,label.xMin,label.xMax), Mathf.Clamp(at.y,label.yMin,label.yMax)) - at).sqrMagnitude < glowRadius * glowRadius) return false;
                if ((at - centre).sqrMagnitude < (glowRadius + 16) * (glowRadius + 16)) return false;
                return behind || (at - targetPixel).sqrMagnitude >= (glowRadius + 20) * (glowRadius + 20);
            }
            if (!Clear(dest))
            {
                bool placed = false;
                for (int i = 0; i < 8; i++)
                {
                    float radians = i * Mathf.PI / 4f;
                    Vector2 candidate = targetPixel + new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * (glowRadius + 80);
                    candidate = centre + Vector2.Max(-bounds, Vector2.Min(bounds, candidate - centre));
                    if (!Clear(candidate)) continue;
                    dest = candidate;
                    direction = targetPixel - dest;
                    positioned = false;
                    placed = true;
                    break;
                }
                if (!placed) { arrow.gameObject.SetActive(false); return; }
            }
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90;
            arrow.anchoredPosition = positioned && !reducedMotion ?
                Vector2.SmoothDamp(arrow.anchoredPosition, dest, ref velocity, .105f, Mathf.Infinity, dt) : dest;
            if (positioned && !reducedMotion) angle = Mathf.SmoothDampAngle(arrow.localEulerAngles.z, angle, ref headingSpeed, .11f, Mathf.Infinity, dt);
            arrow.localRotation = Quaternion.Euler(0,0,angle);
            positioned = true;

        }
        internal void Dispose()
        {
            highlights.Dispose();
            Object.Destroy(captionMaterial);
            if (shadeSprite) Object.Destroy(shadeSprite);
            if (area) Object.Destroy(area.gameObject);
        }
    }

    // Concentric tapered chevrons give the small white marker a soft halo at any UI scale.
    internal sealed class TutorialChevron : MaskableGraphic
    {
        float intensity;
        internal void Glow(float value)
        {
            if (Mathf.Abs(value-intensity)<.012f) return;
            intensity=value;
            SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float s=rectTransform.rect.width;
            for (int band=0;band<=8;band++)
            {
                float spread=1-band/8f;
                float w=s*(.066f+spread*intensity*.16f);
                // Keep a dark edge to the core on bright windows. The surrounding
                // white falloff broadens and brightens independently of the solid tip.
                Color tint=band==8 ? Color.white : band==7 ? new Color(.035f,.055f,.06f,.55f) :
                    new Color(1,1,1,Mathf.Clamp01((1.03f-spread)*intensity*.43f));
                int start = vh.currentVertCount;
                for (int j = -1; j <= 1; j++)
                {
                    float y = (j == 0 ? .28f : -.1f) * s;
                    float x = j * s * .34f;
                    vh.AddVert(new Vector3(x,y + w,0), tint, Vector2.zero);
                    vh.AddVert(new Vector3(x,y - w,0), tint, Vector2.zero);
                }
                for (int j = 0; j < 4; j += 2)
                {
                    vh.AddTriangle(start+j,start+j+2,start+j+1);
                    vh.AddTriangle(start+j+1,start+j+2,start+j+3);
                }
            }
        }
    }
}
