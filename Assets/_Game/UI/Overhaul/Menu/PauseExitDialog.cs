using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Raid.UI
{
    // The existing pause owns local input and HUD dimming for the entire confirmation.
    internal sealed class PauseExitDialog
    {
        static readonly int BlurStep = Shader.PropertyToID("_ExitBlurStep");
        static readonly ProfilerMarker Paint = new("IGUI06.ExitPresentation");
        readonly UiRoot app;
        readonly Canvas[] sources;
        readonly float[] distances;
        readonly InputSystemUIInputModule input;
        readonly RectTransform surface, layout, marker;
        readonly CanvasGroup fade;
        readonly RawImage backdrop;
        readonly TMP_Text stayText, leaveText;
        readonly Material filter, softText;
        readonly System.Action<RenderTargetIdentifier, CommandBuffer> capture;
        internal readonly PauseExitChoice Stay, Leave;
        Camera camera;
        RenderTexture horizontal, vertical;
        bool closing, leaving, armed, moved, captured;
        float openedAt;
        Vector2 openingPointer;
        Rect safeArea;
        Vector2Int raster;

        internal bool Visible => surface.gameObject.activeSelf;

        internal PauseExitDialog(UiRoot app, InputSystemUIInputModule input)
        {
            this.app = app;
            this.input = input;
            sources = new[] { app.hudCanvas, app.overlayCanvas, app.receiptCanvas };
            distances = new float[sources.Length];
            capture = Capture;
            var art = app.menu.exitDialog;
            filter = new Material(art.blurShader) { hideFlags = HideFlags.DontSave };

            surface = UiKit.Node(app.transform, "Pause exit confirmation");
            surface.gameObject.SetActive(false);
            var canvas = surface.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = app.receiptCanvas.sortingOrder + 1;
            surface.gameObject.AddComponent<GraphicRaycaster>();
            fade = surface.gameObject.AddComponent<CanvasGroup>();
            backdrop = UiKit.Node(surface, "Live world and HUD").gameObject.AddComponent<RawImage>();
            UiKit.Fill(backdrop.rectTransform);
            // This transparent hit surface also blocks the first frame before the camera has drawn.
            UiKit.Fill(UiKit.Panel(surface, "Modal input", Color.clear, true).rectTransform);
            layout = UiKit.Node(surface, "Safe layout");
            Place(layout, 0, 0, 1920, 1080);
            softText = new Material(art.stay.caption.fontSharedMaterial) { hideFlags = HideFlags.DontSave };
            softText.EnableKeyword("UNDERLAY_ON");
            softText.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(1,1,1,.11f));
            softText.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0);
            softText.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0);
            softText.SetFloat(ShaderUtilities.ID_UnderlayDilate, .04f);
            softText.SetFloat(ShaderUtilities.ID_UnderlaySoftness, .95f);
            Label(art.stay.caption, layout, UiText.PauseExitTitle, 66, 0, 174, 1350, TextAlignmentOptions.Center);
            var body = Label(art.stay.caption, layout, UiText.PauseExitBody, 35, 0, 100, 1200, TextAlignmentOptions.Center);
            body.alpha = .84f;
            Stay = Row(UiText.StayInGame, -10, out stayText);
            Leave = Row(UiText.ConfirmMainExit, -102, out leaveText);
            Stay.navigation = new Navigation { mode=Navigation.Mode.Explicit, selectOnUp=Leave, selectOnDown=Leave };
            Leave.navigation = new Navigation { mode=Navigation.Mode.Explicit, selectOnUp=Stay, selectOnDown=Stay };
            Stay.onClick.AddListener(() => { if (CanChoose) Cancel(); });
            Leave.onClick.AddListener(Confirm);
            var line = UiKit.Node(layout, "Focus marker").gameObject.AddComponent<RawImage>();
            line.texture = Resources.Load<Texture2D>("PauseExitMarker");
            line.raycastTarget = false;
            marker = line.rectTransform;
            Place(marker, -167, -10, 32, 92);
        }

        static void Place(RectTransform r, float x, float y, float w, float h) =>
            UiKit.Place(r, Vector2.one * .5f, Vector2.one * .5f, new Vector2(x,y), new Vector2(w,h));

        TMP_Text Label(TMP_Text template, RectTransform parent, string text, float size, float x, float y, float w, TextAlignmentOptions align)
        {
            var label = Object.Instantiate(template, parent, false);
            label.name = text;
            label.text = text;
            label.fontSharedMaterial = softText;
            label.fontStyle = FontStyles.Normal;
            label.fontSize = size;
            label.characterSpacing = 2.4f;
            label.enableAutoSizing = false;
            label.alignment = align;
            label.margin = Vector4.zero;
            label.color = Color.white;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            Place(label.rectTransform, x, y, w, size * 1.65f);
            return label;
        }

        PauseExitChoice Row(string title, float y, out TMP_Text text)
        {
            var hit = UiKit.Panel(layout, title, Color.clear, true);
            Place(hit.rectTransform, 0, y, 370, 84);
            var button = hit.gameObject.AddComponent<PauseExitChoice>();
            button.dialog = this;
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.None;
            text = Label(app.menu.exitDialog.stay.caption,hit.rectTransform,title,51,38,0,300,TextAlignmentOptions.MidlineLeft);
            return button;
        }

        internal void Open()
        {
            if (Visible || app.Page != UiPage.Pause || !app.Context.Connected || app.HasDialog || UiInputGate.WorldLoading) return;
            camera = app.Context.Player.GetComponentInChildren<Camera>();
            if (!camera) return;
            app.HidePauseForExit();
            for (int i=0; i<sources.Length; i++)
            {
                var canvas = sources[i];
                distances[i] = canvas.planeDistance;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = camera.nearClipPlane + .015f;
            }
            closing = leaving = armed = moved = captured = false;
            openingPointer = Mouse.current?.position.ReadValue() ?? Vector2.zero;
            openedAt = Time.unscaledTime;
            surface.gameObject.SetActive(true);
            fade.alpha = 0;
            fade.interactable = true;
            backdrop.enabled = false;
            marker.anchoredPosition = new Vector2(-167,-10);
            stayText.alpha = 1;
            leaveText.alpha = .78f;
            Fit();
            CameraCaptureBridge.AddCaptureAction(camera, capture);
            Stay.Select();
        }

        void Fit()
        {
            var area = Screen.safeArea;
            if (area.width < 1 || area.height < 1) return;
            var size = new Vector2Int(Screen.width,Screen.height);
            if (horizontal && area == safeArea && size == raster) return;
            safeArea = area;
            raster = size;
            var scale = Mathf.Min(area.width/1920f, area.height/1080f);
            layout.localScale = Vector3.one * scale;
            layout.anchoredPosition = area.center - new Vector2(Screen.width,Screen.height)*.5f;
            int w = Mathf.Max(1,(Screen.width+1)/2), h = Mathf.Max(1,(Screen.height+1)/2);
            if (horizontal && horizontal.width==w && horizontal.height==h) return;
            ReleaseTargets();
            horizontal = Target(w,h,"Pause exit horizontal");
            vertical = Target(w,h,"Pause exit vertical");
            backdrop.texture = vertical;
            captured = backdrop.enabled = false;
            filter.SetFloat(BlurStep,.00275f*h/w);
        }

        static RenderTexture Target(int w, int h, string name)
        {
            var rt = new RenderTexture(w,h,0,RenderTextureFormat.ARGB32) {
                name=name, filterMode=FilterMode.Bilinear, wrapMode=TextureWrapMode.Clamp
            };
            rt.Create();
            return rt;
        }

        void Capture(RenderTargetIdentifier image, CommandBuffer commands)
        {
            commands.Blit(image,horizontal,filter,0);
            commands.Blit(horizontal,vertical,filter,1);
            captured = true;
        }

        internal void Tick()
        {
            if (!Visible) return;
            using var sample=Paint.Auto();
            if (!camera || UiInputGate.WorldLoading) { Dismiss(); return; }
            Fit();
            backdrop.enabled = captured;
            bool snap = app.Settings.reduceInterfaceMotion;
            float target = closing ? 0 : 1;
            fade.alpha = snap ? target : Mathf.MoveTowards(fade.alpha,target,Time.unscaledDeltaTime/.18f);
            if (closing && fade.alpha<=0) { Dismiss(); app.RestorePauseFromExit(); return; }
            if (leaving || closing) return;
            if (!Application.isFocused || app.Context.Session?.lobby?.OverlayActive==true) { armed=false; return; }
            if (Time.unscaledTime-openedAt>=.18f && Mouse.current?.leftButton.isPressed!=true && input.submit?.action?.IsPressed()!=true) armed=true;
            var current=EventSystem.current.currentSelectedGameObject;
            if (current!=Leave.gameObject && current!=Stay.gameObject) Stay.Select();
            bool exit=current==Leave.gameObject;
            float t=snap?1:1-Mathf.Exp(-24*Time.unscaledDeltaTime);
            var pos=marker.anchoredPosition;
            pos.y=Mathf.Lerp(pos.y,exit?-102:-10,t);
            marker.anchoredPosition=pos;
            stayText.alpha=Mathf.Lerp(stayText.alpha,exit?.78f:1,t);
            leaveText.alpha=Mathf.Lerp(leaveText.alpha,exit?1:.78f,t);
        }

        bool CanChoose => Visible && armed && !closing && !leaving && Application.isFocused && app.Context.Session?.lobby?.OverlayActive!=true;
        internal bool CanHover(Vector2 point)
        {
            if ((point-openingPointer).sqrMagnitude>4) moved=true;
            return Visible && moved && !closing && !leaving;
        }
        internal void Cancel()
        {
            if (!Visible || closing || leaving) return;
            closing=true;
            fade.interactable=false;
        }
        void Confirm()
        {
            if (!CanChoose) return;
            leaving=true;
            fade.interactable=false;
            Dismiss();
            app.LeaveSession();
        }

        internal void Dismiss()
        {
            if (!Visible) return;
            if (camera) CameraCaptureBridge.RemoveCaptureAction(camera,capture);
            for (int i=0;i<sources.Length;i++)
            {
                var canvas=sources[i];
                if (!canvas) continue;
                canvas.renderMode=RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera=null;
                canvas.planeDistance=distances[i];
            }
            camera=null;
            surface.gameObject.SetActive(false);
            ReleaseTargets();
        }

        void ReleaseTargets()
        {
            backdrop.texture=null;
            if (horizontal) { horizontal.Release(); Object.Destroy(horizontal); horizontal=null; }
            if (vertical) { vertical.Release(); Object.Destroy(vertical); vertical=null; }
        }

        internal void Dispose()
        {
            if (surface && Visible) Dismiss();
            else if (camera) CameraCaptureBridge.RemoveCaptureAction(camera,capture);
            Object.Destroy(filter);
            Object.Destroy(softText);
        }
    }
}
