using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class MainMenuExitDialog : MonoBehaviour
    {
        public CanvasGroup fade;
        public RawImage background;
        public RectTransform layout, marker;
        public TMP_Text question;
        public MainMenuChoice stay, quit;
        public Shader blurShader;

        enum State { Closed, Open, Closing, Quitting }
        State state;
        UiRoot app;
        Action onQuit;
        Action onCampaignConfirmed;
        MainMenuChoice origin;
        TMP_Text detail;
        Vector2 questionPosition;
        Camera cameraSource;
        Canvas source;
        CanvasGroup menuGroup;
        GraphicRaycaster frontRaycaster;
        InputSystemUIInputModule input;
        RenderTexture horizontal, blurred;
        Material blur;
        int previousMask;
        float previousFar, previousPlane, openedAt;
        bool previousInteraction, previousRaycasts, previousFrontInput, armed;
        bool movedPointer, quitRequested;
        Vector2 openingPointer;
        static readonly int BlurStep=Shader.PropertyToID("_ExitBlurStep");
        public bool Visible => state!=State.Closed;

        internal void Bind(UiRoot root,Action quitApplication)
        {
            app=root;onQuit=quitApplication;
            source=root.overlayCanvas;
            menuGroup=root.menu.Root.GetComponent<CanvasGroup>();
            transform.SetParent(root.receiptCanvas.transform,false);
            UiKit.Fill((RectTransform)transform);
            if(!root.receiptCanvas.TryGetComponent(out frontRaycaster)){
                frontRaycaster=root.receiptCanvas.gameObject.AddComponent<GraphicRaycaster>();
                frontRaycaster.enabled=false;
            }
            input=EventSystem.current.GetComponent<InputSystemUIInputModule>();
            questionPosition=question.rectTransform.anchoredPosition;
            detail=Instantiate(question,layout);
            detail.name="Campaign archive notice";
            detail.fontSize=38;
            detail.rectTransform.anchoredPosition=new Vector2(0,104);
            detail.rectTransform.sizeDelta=new Vector2(1350,104);
            detail.gameObject.SetActive(false);
            stay.exitOwner=quit.exitOwner=this;
            stay.button.onClick.AddListener(()=>{if(armed)Cancel();});
            quit.button.onClick.AddListener(Confirm);
        }

        public void Open()
        {
            if(app.Page!=UiPage.Main)return;
            OpenPrompt(app.menu.mainQuit.GetComponent<MainMenuChoice>(),null);
        }

        internal void OpenCampaign(MainMenuChoice choice,Action confirmed)
        {
            if(app.Page!=UiPage.CampaignSelection)return;
            OpenPrompt(choice,confirmed);
        }

        void OpenPrompt(MainMenuChoice choice,Action confirmed)
        {
            if(Visible || quitRequested || app.HasDialog || app.Context.Connected)return;
            cameraSource=app.Context.Session?.menuCamera;
            if(!cameraSource)return;
            origin=choice;
            onCampaignConfirmed=confirmed;
            bool campaign=confirmed!=null;
            question.text=campaign ? UiText.CampaignConfirm : UiText.MenuQuitTitle;
            question.rectTransform.anchoredPosition=questionPosition+Vector2.up*(campaign ? 90 : 0);
            detail.text=UiText.CampaignConfirmBody;
            detail.gameObject.SetActive(campaign);
            ConfigureRow(stay,campaign ? UiText.Cancel : UiText.StayInGame,campaign);
            ConfigureRow(quit,campaign ? UiText.CampaignNew : UiText.ConfirmMainExit,campaign);
            if(!blur)blur=new Material(blurShader){hideFlags=HideFlags.DontSave};
            previousMask=cameraSource.cullingMask;previousFar=cameraSource.farClipPlane;
            previousPlane=source.planeDistance;
            // Keep the existing menu camera and canvas. Only the thin UI plane is visible to the camera.
            float near=cameraSource.nearClipPlane;
            cameraSource.farClipPlane=near+.3f;
            cameraSource.cullingMask=1<<app.menu.gameObject.layer;
            source.renderMode=RenderMode.ScreenSpaceCamera;source.worldCamera=cameraSource;
            source.planeDistance=near+.1f;
            previousInteraction=menuGroup.interactable;previousRaycasts=menuGroup.blocksRaycasts;
            previousFrontInput=frontRaycaster.enabled;frontRaycaster.enabled=true;
            app.menu.presentation.heldChoice=origin;
            menuGroup.interactable=false;menuGroup.blocksRaycasts=false;
            state=State.Open;armed=false;openedAt=Time.unscaledTime;
            movedPointer=false;openingPointer=Mouse.current?.position.ReadValue()??Vector2.zero;
            gameObject.SetActive(true);
            FitAndAllocate();
            CameraCaptureBridge.AddCaptureAction(cameraSource,Capture);
            fade.alpha=app.Settings.reduceInterfaceMotion?1:0;
            stay.caption.color=Color.white;quit.caption.color=new Color(1,1,1,.71f);
            marker.anchoredPosition=new Vector2(-151,0);
            stay.button.Select();
        }

        static void ConfigureRow(MainMenuChoice row,string text,bool campaign)
        {
            var rect=(RectTransform)row.transform;
            float width=campaign ? 600 : 334;
            var size=rect.sizeDelta;
            // Widen the hit area to the right while keeping the selection marker aligned.
            rect.anchoredPosition+=Vector2.right*((width-size.x)/2);
            rect.sizeDelta=new Vector2(width,size.y);
            row.caption.text=row.halo.text=text;
            foreach(var label in new[]{row.caption,row.halo})
                label.rectTransform.sizeDelta=new Vector2(width,label.rectTransform.sizeDelta.y);
        }

        void FitAndAllocate()
        {
            int w=Mathf.Max(1,(Screen.width+1)/2), h=Mathf.Max(1,(Screen.height+1)/2);
            if(!horizontal || w!=horizontal.width || h!=horizontal.height){
                ReleaseTargets();
                horizontal=Target(w,h,"Exit blur horizontal");blurred=Target(w,h,"Exit blur vertical");
                background.texture=blurred;
                blur.SetFloat(BlurStep,.00275f*h/w);
            }
            var area=Screen.safeArea;
            var canvas=(RectTransform)transform;
            if(Screen.width<=0 || Screen.height<=0)return;
            var size=canvas.rect.size;
            float sx=size.x/Screen.width, sy=size.y/Screen.height;
            layout.anchoredPosition=new Vector2((area.center.x-Screen.width*.5f)*sx,(area.center.y-Screen.height*.5f)*sy);
            float scale=Mathf.Min(area.width*sx/1920f,area.height*sy/1080f);
            layout.localScale=new Vector3(scale,scale,1);
        }

        static RenderTexture Target(int w,int h,string name)
        {
            var rt=new RenderTexture(w,h,0,RenderTextureFormat.ARGB32){name=name,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            rt.Create();return rt;
        }

        void Capture(RenderTargetIdentifier image,CommandBuffer commands)
        {
            commands.Blit(image,horizontal,blur,0);
            commands.Blit(horizontal,blurred,blur,1);
        }

        void Update()
        {
            FitAndAllocate();
            bool reduced=app.Settings.reduceInterfaceMotion;
            float target=state==State.Closing?0:1;
            fade.alpha=reduced?target:Mathf.MoveTowards(fade.alpha,target,Time.unscaledDeltaTime/.19f);
            if(state==State.Closing && fade.alpha<=0){Finish(true);return;}
            if(state!=State.Open)return;
            var events=EventSystem.current;
            if(!Application.isFocused){armed=false;return;}
            if(!armed && Time.unscaledTime-openedAt>=.16f && Mouse.current?.leftButton.isPressed!=true &&
                input.submit?.action?.IsPressed()!=true)armed=true;
            if(input.cancel?.action?.WasPressedThisFrame()==true){Cancel();return;}
            bool onQuit=events.currentSelectedGameObject==quit.gameObject;
            if(!onQuit && events.currentSelectedGameObject!=stay.gameObject)stay.button.Select();
            float t=reduced?1:1-Mathf.Exp(-24*Time.unscaledDeltaTime);
            var position=marker.anchoredPosition;
            position.y=Mathf.Lerp(position.y,onQuit?-108:0,t);marker.anchoredPosition=position;
            Tint(stay,!onQuit,t);Tint(quit,onQuit,t);
        }
        static void Tint(MainMenuChoice row,bool selected,float t)
        {
            float alpha=Mathf.Lerp(row.caption.alpha,selected?1:.71f,t);
            row.caption.alpha=alpha;row.halo.alpha=.12f*alpha;
        }

        public void Cancel()
        {
            if(state!=State.Open)return;
            armed=false;state=State.Closing;
            if(app.Settings.reduceInterfaceMotion)Finish(true);
        }
        internal bool AcceptHover(Vector2 position)
        {
            if((position-openingPointer).sqrMagnitude>1)movedPointer=true;
            return movedPointer && state==State.Open;
        }
        void Confirm()
        {
            if(state!=State.Open || !armed || !Application.isFocused)return;
            if(onCampaignConfirmed!=null)
            {
                var confirmed=onCampaignConfirmed;
                Finish(true);
                confirmed();
                return;
            }
            quitRequested=true;state=State.Quitting;armed=false;fade.interactable=false;
            onQuit();
        }

        public void DismissForNavigation(){if(Visible)Finish(false);}

        void Finish(bool restoreFocus)
        {
            var choice=origin;
            origin=null;
            onCampaignConfirmed=null;
            state=State.Closed;
            CameraCaptureBridge.RemoveCaptureAction(cameraSource,Capture);
            source.renderMode=RenderMode.ScreenSpaceOverlay;source.worldCamera=null;source.planeDistance=previousPlane;
            if(cameraSource){cameraSource.cullingMask=previousMask;cameraSource.farClipPlane=previousFar;}
            menuGroup.interactable=previousInteraction;menuGroup.blocksRaycasts=previousRaycasts;
            frontRaycaster.enabled=previousFrontInput;
            app.menu.presentation.heldChoice=null;
            fade.interactable=true;
            gameObject.SetActive(false);
            ReleaseTargets();
            if(restoreFocus && choice && choice.button.IsInteractable())choice.button.Select();
        }
        void ReleaseTargets()
        {
            background.texture=null;
            if(horizontal){horizontal.Release();Destroy(horizontal);horizontal=null;}
            if(blurred){blurred.Release();Destroy(blurred);blurred=null;}
        }
        void OnDestroy()
        {
            if(cameraSource)CameraCaptureBridge.RemoveCaptureAction(cameraSource,Capture);
            if(background)ReleaseTargets();
            if(blur)Destroy(blur);
        }
    }
}
