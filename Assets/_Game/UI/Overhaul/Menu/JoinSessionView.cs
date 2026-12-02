using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Raid.UI
{
    // Apply Tab after TMP has processed deferred field activation from the same mouse click.
    [DefaultExecutionOrder(100)]
    public sealed class JoinSessionView : MonoBehaviour
    {
        public CanvasGroup group;
        public MainMenuChoice steam, connect, back;
        public TMP_InputField code;
        public JoinCodeFrame frame;
        public TMP_Text message;
        UiRoot app;
        bool enabling, joining, online;
        string error;
        float steamAccent;
        float measuredWidth;
        Selectable[] controls;
        RaidSession Session => app.Context.Session;
        SteamLobby Lobby => Session ? Session.lobby : null;
        public bool Online => online;

        public void Bind(UiRoot root)
        {
            app=root;
            code.richText=false;
            code.textComponent.richText=false;
            code.textComponent.enableAutoSizing=false;
            ((TMP_Text)code.placeholder).enableAutoSizing=false;
            controls=new Selectable[] { steam.button,code,connect.button,back.button };
            steam.button.onClick.AddListener(EnableSteam);
            connect.button.onClick.AddListener(Join);
            back.button.onClick.AddListener(app.ClosePanel);
            code.onValueChanged.AddListener(Edit);
            code.onEndEdit.AddListener(Validate);
        }

        void Edit(string _) { error=null; Refresh(); }

        void Validate(string value)
        {
            if (app.Page==UiPage.JoinSession && !joining && !string.IsNullOrWhiteSpace(value) && !SteamLobby.TryParseLobby(value,out _))
                error=UiText.JoinInvalid;
            Refresh();
        }

        void OnDestroy()
        {
            if (controls==null) return;
            steam.button.onClick.RemoveListener(EnableSteam);
            connect.button.onClick.RemoveListener(Join);
            back.button.onClick.RemoveListener(app.ClosePanel);
            code.onValueChanged.RemoveListener(Edit);
            code.onEndEdit.RemoveListener(Validate);
        }

        public void Open()
        {
            enabling=joining=false;
            error=null;
            online=Lobby && Lobby.IsOnline;
            Refresh();
        }

        public void Focus() => Select(online ? (Selectable)code : steam.button);

        static void Select(Selectable control)
        {
            if (control.IsInteractable()) EventSystem.current?.SetSelectedGameObject(control.gameObject);
        }

        void EnableSteam()
        {
            if (app.Page!=UiPage.JoinSession || enabling || !steam.button.IsInteractable()) return;
            enabling=true;
            error=null;
            Refresh();
            StartCoroutine(EnableService());
        }

        IEnumerator EnableService()
        {
            yield return null;
            if (app.Page!=UiPage.JoinSession) yield break;
            Lobby?.Enable();
            enabling=false;
            if (!Lobby || !Lobby.IsOnline) error=UiText.SteamOffline;
            Refresh();
            Select(online ? (Selectable)code : steam.button);
        }

        void Join()
        {
            if (app.Page!=UiPage.JoinSession || joining || !connect.button.IsInteractable()) return;
            var lobby=Lobby;
            if (!lobby || !lobby.CanRequest || !lobby.IsOnline || !SteamLobby.TryParseLobby(code.text,out _)) { Refresh(); return; }
            error=null;
            joining=true;
            lobby.Join(code.text.Trim());
            Refresh();
            if (joining) Select(back.button);
        }

        public void Close()
        {
            StopAllCoroutines();
            if (joining && Session) Session.Disconnect();
            enabling=joining=false;
            error=null;
            if (Session) Session.SetStatus("");
        }

        public void Refresh()
        {
            if (!app || app.Page!=UiPage.JoinSession) return;
            var lobby=Lobby;
            bool available=lobby && lobby.IsOnline;
            if (online && !available) error=UiText.SteamOffline;
            if (!online && available) steamAccent=1;
            online=available;
            var phase=lobby ? lobby.State : SteamLobby.Phase.Idle;
            if (joining && phase is (SteamLobby.Phase.Error or SteamLobby.Phase.Idle)) {
                joining=false;
                error=lobby && !string.IsNullOrEmpty(lobby.ErrorText) ? lobby.ErrorText : UiText.JoinFailed;
            }
            steam.button.interactable=!enabling && !online && !joining && lobby && lobby.CanRequest;
            code.interactable=!joining;
            connect.button.interactable=!enabling && !joining && online && lobby.CanRequest && SteamLobby.TryParseLobby(code.text,out _);
            SetLabel(steam,enabling ? UiText.SteamPending : online ? UiText.MenuSteamInitialized : UiText.MenuSteamEnable);
            SetLabel(connect,joining ? UiText.JoinPending : UiText.JoinAction);
            string hint=joining && phase==SteamLobby.Phase.WaitingForHost ? UiText.HostPending : error;
            float messageY=hint==UiText.SteamOffline ? .542f : .383f;
            var messageRect=message.rectTransform;
            if (messageRect.anchorMin.y!=messageY)
                messageRect.anchorMin=messageRect.anchorMax=new Vector2(messageRect.anchorMin.x,messageY);
            UiKit.Set(message,hint ?? "");
            float width=code.textViewport.rect.width;
            if (width>0 && Mathf.Abs(width-measuredWidth)>.5f) {
                measuredWidth=width;
                var text=code.textComponent;
                float digits=text.GetPreferredValues("88888888888888888888").x;
                if (digits>0) code.pointSize=Mathf.Clamp(Mathf.Floor((width-4)*text.fontSize/digits),12,31);
            }
            for(int i=0;i<controls.Length;i++) {
                var nav=controls[i].navigation;
                nav.selectOnUp=Adjacent(i,-1); nav.selectOnDown=Adjacent(i,1);
                controls[i].navigation=nav;
            }
        }

        static void SetLabel(MainMenuChoice item,string text)
        {
            UiKit.Set(item.caption,text); UiKit.Set(item.halo,text);
        }

        Selectable Adjacent(int index,int direction)
        {
            for(int n=0;n<controls.Length;n++) {
                index=(index+direction+controls.Length)%controls.Length;
                if(controls[index].IsInteractable()) return controls[index];
            }
            return back.button;
        }

        void LateUpdate()
        {
            if (!app || app.Page!=UiPage.JoinSession) return;
            float step=app.Settings.reduceInterfaceMotion ? 1 : Time.unscaledDeltaTime*8;
            var events=EventSystem.current;
            frame.SetFocus(code.isFocused || (events && events.currentSelectedGameObject==code.gameObject),step);
            steamAccent=Mathf.MoveTowards(steamAccent,0,step*.65f);
            steam.caption.canvasRenderer.SetAlpha(1-.48f*steamAccent);
            if (online && steamAccent>0) steam.halo.alpha=.24f*steamAccent;
            var keys=Keyboard.current;
            if (!Application.isFocused || !events || keys==null || !keys.tabKey.wasPressedThisFrame || (Lobby && Lobby.OverlayActive)) return;
            int current=System.Array.FindIndex(controls,c=>c.gameObject==events.currentSelectedGameObject);
            Select(Adjacent(current<0 ? 0 : current,keys.shiftKey.isPressed ? -1 : 1));
        }
    }
}
