using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
namespace Raid.UI
{
    [DefaultExecutionOrder(-10000)]
    public sealed class UiRoot : MonoBehaviour,IUiController
    {
        public static UiRoot Instance {get;private set;}
        [Header("Appearance applied when the game starts")]
        public TMP_FontAsset font;
        public UiPalette palette=new UiPalette();
        [Header("Authored canvases and views")]
        public Canvas overlayCanvas,hudCanvas,receiptCanvas;
        public MenuView menu;
        public HudView hud;
        public ProcessingReceiptHud processingReceipt;
        public TerminalView terminal;
        public CargoView cargo;
        public SkillTreeView skills;
        public UiConfirmationView confirmationView;
        public Image shadeImage,toastPanel;
        public TMP_Text toastText,pendingText;
        public UiAudioController audio;
        public UiAudioController Audio=>audio;
        public UiContext Context {get;}=new UiContext();
        public TutorialConfig tutorialConfig;
        internal TutorialDirector Tutorial { get; private set; }
        public UiSettings Settings {get;private set;}
        public UiPage Page {get;private set;}=UiPage.Main;
        public bool CommandPending {get;private set;}
        public string LastCommandReason {get;private set;}="";
        public bool LastCommandSucceeded {get;private set;}
        static readonly Vector2 BoardSize=new(1180,810);
        CanvasScaler scaler,hudScaler;
        Vector2 overlayReferenceSize,hudReferenceSize;
        GameObject hudOverlay;
        ShipConsole dismissedMonitor, activeSkillStation;
        DiverMotor skillStationPlayer;
        Canvas canvas;
        bool computerSurface;
        Camera viewCamera;
        Nereid.AirlockPad aimedPad;
        ReticleBoardInput boardInput;
        bool reserveGraphUntilRelease;
        float ballPressAt=-1, ballReleasedAt=-10f, releaseWind;
        public bool WindingBall => ballPressAt>=0;
        internal float ReleasedBallWind => Time.unscaledTime-ballReleasedAt<.32f ? releaseWind : 0f;
        public float LocalBallWind => WindingBall && Context.World!=null ? Mathf.Clamp01((Time.unscaledTime-ballPressAt)/Mathf.Max(.1f,Context.World.tuning.ballWindSeconds)) : 0;
        float desiredFov=80, fightZoom, fishingPunch, cooperativelyFramed;
        FishActor previousFramedFish;
        /// <summary>Confirmed hook / tug / bite impulse on the owned camera. Decays back to the fight baseline.</summary>
        public void PushFishingPunch(float degrees)
        {
            fishingPunch=Mathf.Max(fishingPunch,Mathf.Clamp(degrees,0,14));
        }
        public void HitMark(Color color,float strength){if(hud!=null)hud.HitMark(color,strength);}
        public void PullEdge(Vector2 direction,float strength){if(hud!=null)hud.PullEdge(direction,strength);}
        InputSystemUIInputModule inputModule;
        FishSchoolTransition loading;
        PauseMenu pause;
        PauseExitDialog pauseExit;
        int restoredPauseFrame = -1;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal PauseExitDialog ExitForReview => pauseExit;
#endif
        TMP_Text localVoiceLabel;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal string ReviewMicText { get; set; }
        internal TMP_Text ReviewMicLabel => localVoiceLabel;
#endif
        bool leavingSession;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || RAID_IGUI_REVIEW
        internal FishSchoolTransition LoadingForReview => loading;
#endif
        RectTransform canvasRect,shade,confirmation;
        CheatPanel cheats;
        int ignoreWorldPointerThroughFrame = -1;
        internal bool CheatsOpen => cheats?.IsOpen == true;
        internal bool EditingCheatQuantity => cheats?.QuantityFocused == true;
        internal bool AllowsVoiceInput(bool focused, bool rebinding)
        {
            if (!focused || rebinding || UiInputGate.WorldLoading || HasDialog || pauseExit?.Visible == true || CheatsOpen ||
                Context.Session?.lobby?.OverlayActive == true) return false;
            var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (!selected) return true;
            var text = selected.GetComponentInParent<TMP_InputField>();
            if (text && text.IsInteractable() && text.isFocused) return false;
            var legacy = selected.GetComponentInParent<InputField>();
            return !legacy || !legacy.IsInteractable() || !legacy.isFocused;
        }
        internal bool TechnologyOpen => skills?.TechnologyOpen==true;
        CanvasGroup[] modalGroups;
        GameObject cancelConfirmationButton;
        UiPage settingsBack=UiPage.Main;
        UiPage crewBack=UiPage.Pause;
        Action confirmAction, cancelSettingsAction;
        string acceptText, cancelText;
        RaidWorld subscribedWorld;
        bool connectedBefore,overlayBefore,replyReceived,wasPulled,wasDead;
        float nextRefresh,toastUntil,pendingSince,replyAt;
        WorldAction pendingAction;
        long pendingId;
        int requestSequence,pendingRequestId;
        string beforeFingerprint;

#if UNITY_STANDALONE && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void HidePlayerLogOverlay()
        {
            Debug.developerConsoleVisible = false;
            Debug.developerConsoleEnabled = false;
        }
#endif

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void StartFullscreen()
        {
            if (Application.isBatchMode || PlayerPrefs.GetInt("RAIDUI.displayConfigured",0)!=0) return;
            var args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-screen-fullscreen");
            if (option >= 0 && option + 1 < args.Length && args[option + 1] == "0") return;

            // Older builds may have saved a smaller window for this display.
            var monitor = Screen.mainWindowDisplayInfo;
            if (monitor.width > 0 && monitor.height > 0 &&
                (Screen.fullScreenMode != FullScreenMode.FullScreenWindow ||
                 Screen.width != monitor.width || Screen.height != monitor.height))
                Screen.SetResolution(monitor.width, monitor.height, FullScreenMode.FullScreenWindow);
        }
#endif

        void Awake()
        {
            if (!overlayCanvas || !hudCanvas || !menu || !hud || !terminal || !skills || !cargo ||
                !processingReceipt || !confirmationView || !shadeImage)
            {
                Debug.LogError("RAID UI references are incomplete. In the gameplay scene, install the UiRoot prefab via RAID/UI/Install editable UI.",this);
                enabled=false;
                return;
            }
            if(Instance!=null){Destroy(gameObject);return;}Instance=this;UiInputGate.Reset();UiInputGate.Active=true;
            Settings=UiSettings.Load();UiKit.Font=font;
            gameObject.AddComponent<UnderwaterLook>();
            canvas=overlayCanvas;scaler=overlayCanvas.GetComponent<CanvasScaler>();canvasRect=(RectTransform)overlayCanvas.transform;
            hudOverlay=hudCanvas.gameObject;hudScaler=hudCanvas.GetComponent<CanvasScaler>();
            overlayReferenceSize=scaler.referenceResolution;
            hudReferenceSize=hudScaler.referenceResolution;
            shade=shadeImage.rectTransform;confirmation=confirmationView.Root;
            var systems=UnityEngine.Object.FindObjectsByType<EventSystem>();
            EventSystem events=systems.Length>0?systems[0]:new GameObject("RAID011 EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule)).GetComponent<EventSystem>();
            foreach(var system in systems)if(system!=events)system.enabled=false;
            foreach(var module in events.GetComponents<BaseInputModule>())if(!(module is InputSystemUIInputModule))module.enabled=false;
            inputModule=events.GetComponent<InputSystemUIInputModule>();if(inputModule==null)inputModule=events.gameObject.AddComponent<InputSystemUIInputModule>();
            events.sendNavigationEvents=true;
            boardInput=new ReticleBoardInput(overlayCanvas.GetComponent<GraphicRaycaster>(),events);
            Tutorial=gameObject.AddComponent<TutorialDirector>();
            Tutorial.Bind(this);
            menu.Bind(this);hud.Bind(this);processingReceipt.Bind(this);terminal.Bind(this);cargo.Bind(this);skills.Bind(this);confirmationView.Bind(this);
            pause = new PauseMenu(this, inputModule);
            pauseExit = new PauseExitDialog(this, inputModule);
            modalGroups=new[]{pause.Group,menu.Root.GetComponent<CanvasGroup>(),terminal.Root.GetComponent<CanvasGroup>(),cargo.Root.GetComponent<CanvasGroup>(),skills.Root.GetComponent<CanvasGroup>()};
            MakeConfirmation();
            localVoiceLabel = UiKit.Label(overlayCanvas.transform, "Microphone state", "", 19, Color.white);
            // Leave the upper centre free for life state, receipts and action hints.
            UiKit.Place(localVoiceLabel.rectTransform, Vector2.up, Vector2.up, new Vector2(36, -326), new Vector2(220, 30));
            localVoiceLabel.alignment = TextAlignmentOptions.MidlineLeft;
            SettingsDisplay.Validate(Settings,SettingsDisplay.Sizes());
            ApplySettings();ShowPage(UiPage.Main);
        }
        void Start()
        {
            var session = FindAnyObjectByType<RaidSession>();
            if (!session || !session.manager) return;
            loading = new FishSchoolTransition(this, session, inputModule);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-igui-preview") >= 0) loading.Show();
        }

        internal bool PresentWorld(string role, Action connect)
        {
            if (loading == null) return false;
            loading.Begin(role, connect);
            return true;
        }

        internal void TraceWorldLoad(string stage, int seed) => loading?.Trace(stage, "seed=" + seed);
        internal void CancelWorldPresentation() => loading?.Cancel();
        internal void RestoreLocalCursor() => SetCursor();
        internal bool CanActivateDepth(int depth) => loading?.CanActivateDepth(depth) ?? true;

        void MakeConfirmation()
        {
            cancelConfirmationButton=confirmationView.cancel.gameObject;
            confirmationView.cancel.onClick.AddListener(CancelConfirmation);
            acceptText=confirmationView.accept.GetComponentInChildren<TMP_Text>(true).text;
            cancelText=confirmationView.cancel.GetComponentInChildren<TMP_Text>(true).text;
            confirmationView.accept.onClick.AddListener(()=>{var action=confirmAction;cancelSettingsAction=null;CancelConfirmation();action?.Invoke();});
            confirmation.gameObject.SetActive(false);
        }
        public void Confirm(string title,string description,Action confirmed,MaterialCost? materials=null)
        {
            if(CommandPending)return;
            OpenConfirmation(title,description,confirmed);
        }
        void OpenConfirmation(string title,string description,Action confirmed)
        {
            confirmAction=confirmed;
            confirmationView.accept.interactable=true;
            confirmationView.title.text=title;confirmationView.description.text=description;
            confirmation.gameObject.SetActive(true);
            foreach(var group in modalGroups)if(group!=null)group.interactable=false;
            confirmationView.sound?.PlayOpen();
            SetCursor();EventSystem.current?.SetSelectedGameObject(cancelConfirmationButton);
        }
        internal void SettingsDialog(string title,string body,string yes,string no,Action accept,Action cancel)
        {
            confirmationView.SetSettingsLayout(true);
            OpenConfirmation(title,body,accept);
            cancelSettingsAction=cancel;
            confirmationView.accept.GetComponentInChildren<TMP_Text>(true).text=yes;
            confirmationView.cancel.GetComponentInChildren<TMP_Text>(true).text=no;
        }
        internal bool HasDialog => confirmation.gameObject.activeSelf;
        internal void CancelConfirmation()
        {
            var cancelled=cancelSettingsAction;cancelSettingsAction=null;confirmAction=null;
            confirmation.gameObject.SetActive(false);
            confirmationView.SetSettingsLayout(false);
            confirmationView.accept.GetComponentInChildren<TMP_Text>(true).text=acceptText;
            confirmationView.cancel.GetComponentInChildren<TMP_Text>(true).text=cancelText;
            foreach(var group in modalGroups)if(group!=null)group.interactable=true;
            if(Page==UiPage.None)Context.SelectedConsole=null;
            UiInputGate.ResumeAt=Time.unscaledTime+.15f;SetCursor();
            if(Page==UiPage.Main)menu.presentation?.RestoreFocus();
            cancelled?.Invoke();
            if(Page==UiPage.Pause)pause.Focus();
        }
        internal void OpenPauseExit() => pauseExit.Open();
        internal void HidePauseForExit() => pause.Set(false, true, true);
        internal void RestorePauseFromExit()
        {
            if (Page != UiPage.Pause || !Context.Connected || UiInputGate.WorldLoading) return;
            restoredPauseFrame = Time.frameCount;
            pause.Set(true, true, false);
            pause.Focus(true);
        }
        internal void LeaveSession()
        {
            if (leavingSession || Context.Session == null) return;
            leavingSession = true;
            pause.Group.interactable = false;
            Context.Session.Disconnect();
        }
        public void ShowPage(UiPage value)
        {
            pauseExit?.Dismiss();
            if(menu.exitDialog && menu.exitDialog.Visible)menu.exitDialog.DismissForNavigation();
            if(Page==UiPage.Terminal&&value!=UiPage.Terminal)terminal.Close();
            if (value != UiPage.None && CheatsOpen) CloseCheats();
            if(Page==UiPage.Settings && value!=Page) {
                if(HasDialog) CancelConfirmation();
                menu.settings.Close();
            }
            if(value==UiPage.Settings && Page!=UiPage.Settings)settingsBack=Page;
            if(value==UiPage.Crew && Page!=UiPage.Crew)crewBack=Page==UiPage.None?UiPage.Pause:Page;
            if(!Context.Connected && value==UiPage.None)value=UiPage.Main;
            if (Page == UiPage.JoinSession && value != Page && value != UiPage.None) menu.joining.Close();
            if (Page == UiPage.CreateSession && value != Page) {
                if (value != UiPage.None && menu.CreationStarting) return;
                if (value != UiPage.None) menu.CancelCreation();
                else menu.creation.Close();
            }
            if(value == UiPage.Pause && (!Context.Connected || UiInputGate.WorldLoading)) return;
            if(Context.Connected && Context.Player.IsDead && (value == UiPage.Pause || value == UiPage.Settings)) return;
            if(value == UiPage.None && Page != UiPage.None) UiInputGate.WaitForRelease();
            if(value!=UiPage.None)CancelBallGesture();
            bool wasMonitor=computerSurface;
            Page=value;
            if(value!=UiPage.Terminal && value!=UiPage.SkillTree)Context.SelectedConsole=null;
            if(value!=UiPage.SkillTree && value!=UiPage.None)ClearSkillStation();
            boardInput.Clear();
            ConfigureSurface(value);
            if(toastPanel!=null)UiKit.Place(toastPanel.rectTransform,new Vector2(.5f,1),new Vector2(.5f,1),
                new Vector2(0,value==UiPage.None?-270:0),new Vector2(value==UiPage.None?760:1080,38));
            bool menuPage=value==UiPage.Main||value==UiPage.CampaignSlots||value==UiPage.CampaignSelection||value==UiPage.CreateSession||value==UiPage.JoinSession||value==UiPage.Connection||value==UiPage.Crew||value==UiPage.Settings;
            menu.Root.gameObject.SetActive(menuPage);if(menuPage)menu.Open(value);
            terminal.Root.gameObject.SetActive(value==UiPage.Terminal);cargo.Root.gameObject.SetActive(value==UiPage.Cargo);skills.Root.gameObject.SetActive(value==UiPage.SkillTree);
            bool inGameMenu = Context.Connected && (value == UiPage.Pause || value == UiPage.Settings && settingsBack == UiPage.Pause);
            pause.Set(value == UiPage.Pause, inGameMenu, !inGameMenu && value != UiPage.None || !Context.Connected);
            shade.gameObject.SetActive(value!=UiPage.None&&!computerSurface&&!inGameMenu);
            hud.Root.gameObject.SetActive(Context.Connected && (value==UiPage.None || computerSurface || inGameMenu));
            if(!computerSurface && !(wasMonitor && value==UiPage.None))UiInputGate.ResumeAt=Time.unscaledTime+.15f;
            SetCursor();
            if (value == UiPage.Main && menu.presentation && Context.Session) menu.presentation.RestoreFocus();
            else if (value is UiPage.CampaignSlots or UiPage.CampaignSelection) menu.campaignSelection.Focus();
            else if(value==UiPage.Pause)pause.Focus();
            else if (value == UiPage.CreateSession) menu.creation.Focus();
            else if (value == UiPage.JoinSession) menu.joining.Focus();
            else if(value==UiPage.Settings)menu.settings.Focus();
            else if (value == UiPage.Connection && menu.presentation)
                EventSystem.current?.SetSelectedGameObject(menu.back.gameObject);
            else EventSystem.current?.SetSelectedGameObject(null);
            if(inGameMenu)hud.RefreshPrompt(Context,null);
            if(Context.Connected && value==UiPage.Terminal)terminal.Refresh();if(Context.Connected&&value==UiPage.Cargo)cargo.Refresh();
            if(value==UiPage.SkillTree)skills.Refresh();
            Canvas.ForceUpdateCanvases();
        }
        void ConfigureSurface(UiPage page)
        {
            var station=Context.SelectedConsole;
            computerSurface=(page==UiPage.Terminal || page==UiPage.SkillTree) && station!=null && station.screenAnchor!=null;
            // The terminal canvas moves onto the physical monitor. Keep the mic status on screen.
            localVoiceLabel.rectTransform.SetParent(computerSurface ? hudCanvas.transform : overlayCanvas.transform, false);
            canvas.sortingOrder=computerSurface?80:100;
            if(computerSurface)
            {
                canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=Context.Player.GetComponentInChildren<Camera>();
                var face=station.screenAnchor;
                var size=station.DisplaySize;
                canvasRect.sizeDelta=BoardSize;
                canvasRect.SetPositionAndRotation(face.position-face.forward*.006f,face.rotation);
                canvasRect.localScale=new Vector3(size.x/BoardSize.x,size.y/BoardSize.y,station.screenScale);
            }
            else
            {
                canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.worldCamera=null;
                canvasRect.localScale=Vector3.one;canvasRect.localRotation=Quaternion.identity;
            }
        }
        public void ClosePanel()
        {
            if(pauseExit.Visible){pauseExit.Cancel();return;}
            if(menu.exitDialog.Visible){menu.exitDialog.Cancel();return;}
            if(confirmation.gameObject.activeSelf){CancelConfirmation();return;}
            if(Page==UiPage.Settings){menu.settings.Back();return;}
            if(Page==UiPage.CreateSession){ShowPage(menu.creation.BackPage);return;}
            if(Page==UiPage.CampaignSelection){ShowPage(UiPage.CampaignSlots);return;}
            if(Page==UiPage.JoinSession){ShowPage(UiPage.Main);return;}
            if(computerSurface)dismissedMonitor=Context.SelectedConsole;
            if(Page==UiPage.SkillTree)ClearSkillStation();
            ShowPage(Page==UiPage.Settings?settingsBack:Page==UiPage.Crew?crewBack:Context.Connected?UiPage.None:UiPage.Main);
        }
        internal void LeaveSettings() => ShowPage(settingsBack);

        internal void HandleEscape()
        {
            if(confirmation.gameObject.activeSelf)CancelConfirmation();
            else if(CheatsOpen)CloseCheats();
            else if(Page==UiPage.SkillTree && skills.Back())boardInput.Clear();
            else if(Page==UiPage.None)ShowPage(UiPage.Pause);
            else ClosePanel();
        }
        void ClearSkillStation()
        {
            activeSkillStation=null;
            skillStationPlayer=null;
            skills.Close();
        }

        void SetCursor()
        {
            bool overlay=Context.Session!=null&&Context.Session.lobby!=null&&Context.Session.lobby.OverlayActive;
            if(inputModule!=null)
            {
                inputModule.cursorLockBehavior=computerSurface?InputSystemUIInputModule.CursorLockBehavior.ScreenCenter:InputSystemUIInputModule.CursorLockBehavior.OutsideScreen;
                inputModule.enabled=Application.isFocused&&!overlay&&!computerSurface&&!UiInputGate.WorldLoading;
            }
            if(EventSystem.current!=null)EventSystem.current.sendNavigationEvents=!computerSurface && !CheatsOpen;
            UiInputGate.MonitorLook=computerSurface && !overlay && !UiInputGate.WorldLoading;
            UiInputGate.Modal=(!computerSurface && Page!=UiPage.None) || confirmation.gameObject.activeSelf || overlay;
            bool locked=!UiInputGate.WorldLoading && Context.Connected && !CheatsOpen && (!UiInputGate.Modal || UiInputGate.MonitorLook) && Application.isFocused;
            Cursor.lockState=locked?CursorLockMode.Locked:CursorLockMode.None;Cursor.visible=!locked;
        }
        void Update()
        {
            if(menu==null)return;
            UiInputGate.PollRelease();
            pause.Tick();
            pauseExit.Tick();
            var voice = Context.Session?.Voice;
            var lobby = Context.Session?.lobby;
            bool showVoice = Context.Session && Context.Session.SteamMode && lobby &&
                (lobby.AwaitingPlayer || lobby.State == SteamLobby.Phase.InGame && !UiInputGate.WorldLoading);
            string micState = "";
            if (voice != null && (showVoice || voice.Testing))
                micState = UiText.MicStatus(!Settings.voiceChat || Settings.micMode == 2 || voice.MicSuppressed,
                    voice.Available, voice.CaptureError, voice.Testing, voice.Recording);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            micState = ReviewMicText ?? micState;
#endif
            UiKit.Set(localVoiceLabel, micState);
            if (leavingSession && (Context.Session == null || Context.Session.manager.IsOffline))
            {
                leavingSession = false;
                Context.Refresh();
                connectedBefore = false;
                CommandPending = false;
                ShowPage(UiPage.Main);
            }
            if (loading != null && loading.WaitForWorld(Context)) return;
            bool overlay=Context.Session!=null&&Context.Session.lobby!=null&&Context.Session.lobby.OverlayActive;
            if(overlay!=overlayBefore){overlayBefore=overlay;if(Context.Connected && Page==UiPage.None)ShowPage(UiPage.Pause);SetCursor();}
            if (CheatsOpen && (!Context.Connected || Context.Player.IsHelpless)) CloseCheats();
            var keyboard = Keyboard.current;
            if (Application.isFocused && !overlay && keyboard != null && keyboard.xKey.wasPressedThisFrame &&
                !keyboard.ctrlKey.isPressed && !keyboard.leftMetaKey.isPressed && !keyboard.rightMetaKey.isPressed &&
                Context.Connected && Context.World != null && !Context.Player.IsHelpless && (Page == UiPage.None || computerSurface) &&
                !confirmation.gameObject.activeSelf)
            {
                if (CheatsOpen) CloseCheats();
                else
                {
                    if (computerSurface) ClosePanel();
                    CancelBallGesture();
                    cheats ??= new CheatPanel(this);
                    cheats.Open(Context.Player);
                    EventSystem.current?.SetSelectedGameObject(null);
                    SetCursor();
                }
            }
            if(!leavingSession && restoredPauseFrame!=Time.frameCount && Application.isFocused && !overlayBefore && !EditingCheatQuantity && (Page == UiPage.Pause || Time.unscaledTime>=UiInputGate.ResumeAt) && (keyboard?.escapeKey.wasPressedThisFrame==true || pauseExit.Visible && inputModule.cancel?.action?.WasPressedThisFrame()==true))
            {
                HandleEscape();
            }
            Context.Player?.ApplyLookInputForFrame();
            var mouse=Application.isFocused?Mouse.current:null;
            bool pointerAllowed=!UiInputGate.Blocked || UiInputGate.MonitorLook && mouse!=null && !overlayBefore;
            bool interact=Application.isFocused && Keyboard.current?.eKey.wasPressedThisFrame==true &&
                Context.World?.LookAtOwnParcel(Context.Player,out _)!=true;
            bool held=mouse?.leftButton.isPressed==true;
            bool pressed=mouse?.leftButton.wasPressedThisFrame==true;
            bool released=mouse?.leftButton.wasReleasedThisFrame==true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(qaSkillUntil>Time.unscaledTime) { held=true; pressed=false; released=false; pointerAllowed=true; }
            if(qaCargoUntil>Time.unscaledTime)
            {
                held=true;pressed=false;released=false;pointerAllowed=true;
            }
#endif
            var previousPad=aimedPad;
            var previousCargo=CargoButton;
            var previousStation=PhysicalStation;
            bool consumed=false;
            if (CheatsOpen || Time.frameCount <= ignoreWorldPointerThroughFrame)
            {
                Context.World?.ClearVendingAim();
                UiInputGate.PointerReserved = true;
                aimedPad = null;
                CargoButton = null;
                PhysicalStation = null;
            }
            else
            {
                consumed=UpdatePhysicalPointer(pressed,released,mouse==null?0:Mathf.Clamp(mouse.scroll.ReadValue().y,-1,1),
                    pointerAllowed,held);
            }
            if(!pointerAllowed || CheatsOpen || !held)ClearCargoHold();
            else if(cargoLoadHeld && !cargoHoldSeen)
            {
                if(cargoSightLostAt<0)cargoSightLostAt=Time.unscaledTime;
                if(Time.unscaledTime-cargoSightLostAt>.20f)ClearCargoHold();
            }
            else cargoSightLostAt=-1;
            cargoHoldSeen=false;
            hud.ShowCargoHold(hud.SpatialCargoHold ? 0 : CargoHoldProgress);
            skills.Animate(Time.unscaledDeltaTime);
            if(interact && !consumed && !UiInputGate.Blocked && Context.Connected && Page==UiPage.None &&
               (Context.Interaction==UiInteraction.DroppedItem || Context.World?.AimingAtVendingMachine!=true))Interact();
            if(Time.unscaledTime<nextRefresh && CanPresentInteraction &&
               (previousPad!=aimedPad || previousCargo!=CargoButton || previousStation!=PhysicalStation))
                hud.RefreshPrompt(Context,null);
            if(Time.unscaledTime>=nextRefresh)
            {
                nextRefresh=Time.unscaledTime+.1f;Context.Refresh();
                if(subscribedWorld!=Context.World)
                {if(subscribedWorld!=null)subscribedWorld.CommandResponded-=OnCommandReply;subscribedWorld=Context.World;if(subscribedWorld!=null)subscribedWorld.CommandResponded+=OnCommandReply;}
                bool connected=Context.Connected;
                if(!leavingSession && connected!=connectedBefore)
                {
                    connectedBefore=connected;CommandPending=false;
                    if(confirmation.gameObject.activeSelf)CancelConfirmation();ShowPage(connected?UiPage.None:UiPage.Main);
                    if(!connected)Toast(UiText.LostHost,true);
                }
                bool dead=connected && Context.Player.IsDead;
                if(dead && !wasDead)
                {
                    if (toastText.text == UiText.FocusPause) { toastUntil=0; toastPanel.gameObject.SetActive(false); }
                    if(confirmation.gameObject.activeSelf)CancelConfirmation();
                    if(Page!=UiPage.None)ShowPage(UiPage.None);
                }
                wasDead=dead;
                UiInputGate.AllowAssist=Context.Interaction==UiInteraction.Assist;
                if(connected)
                {
                    if (CheatsOpen) cheats.Refresh();
                    if(((Page==UiPage.Terminal || Page==UiPage.SkillTree) && !Context.NearTerminal)||(Page==UiPage.Cargo && !Context.NearCargo))ShowPage(UiPage.None);
                    bool pulled=Context.Harpoon!=null&&Context.Harpoon.IsPulled;
                    if(pulled&&!wasPulled&&Page!=UiPage.None)Toast("Напарник тянет вас к себе. R — отцепиться");
                    wasPulled=pulled;
                    hud.Refresh();if(Page==UiPage.Terminal)terminal.Refresh();else if(Page==UiPage.Cargo)cargo.Refresh();else if(Page==UiPage.SkillTree)skills.Refresh();
                    ApplyCameraSettings();
                    string worldMessage=Context.World.Message;
                    if((worldMessage.StartsWith("SAVE ERROR")||worldMessage.StartsWith("Сохранение несовместимо")||worldMessage.StartsWith("Подача остановлена:")) && worldMessage!=lastSaveMessage){lastSaveMessage=worldMessage;Toast(UiText.WorldMessage(worldMessage),true);}
                    else if(!worldMessage.StartsWith("SAVE ERROR")&&!worldMessage.StartsWith("Сохранение несовместимо")&&!worldMessage.StartsWith("Подача остановлена:"))lastSaveMessage="";
                }
                if(menu.Root.gameObject.activeSelf)menu.Refresh();UpdatePending();
                toastPanel.gameObject.SetActive(Time.unscaledTime<toastUntil);UiKit.Set(pendingText,CommandPending?UiText.WaitCommand:"");
            }
            processingReceipt.Tick(Context.World,Context.Connected);
            hud.AnimateReeling();
            hud.UpdateScan();

        }
        public Nereid.AirlockPad AimedPad => aimedPad;
        internal void CloseCheats()
        {
            if (!CheatsOpen) return;
            cheats.Close();
            ignoreWorldPointerThroughFrame = Time.frameCount + 1;
            EventSystem.current?.SetSelectedGameObject(null);
            SetCursor();
        }
        public bool AimedCargoDispatch => CargoButton;
        internal CargoDispatch CargoButton { get; private set; }
        internal RaycastHit PointerHit { get; private set; }
        internal ShipConsole PhysicalStation { get; private set; }
        internal bool CanPresentInteraction => Context.Connected && Page==UiPage.None && !CheatsOpen &&
            !overlayBefore && !UiInputGate.WorldLoading && !UiInputGate.Modal && !Context.Player.IsHelpless;
        const float CargoHoldSeconds=.76f;
        internal float CargoHoldProgress => !cargoLoadHeld?0:Mathf.Clamp01((Time.unscaledTime-cargoHoldStart)/CargoHoldSeconds);
        bool cargoLoadHeld;
        float cargoHoldStart,cargoSightLostAt=-1;
        Vector3 cargoLoadDirection;
        bool cargoHoldSeen,cargoHoldSent;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        float qaCargoUntil, qaSkillUntil;
        internal void QaHoldCargo(float seconds)
        {
            qaCargoUntil=Time.unscaledTime+seconds;
            UpdatePhysicalPointer(true,false,0,true,held:true);
        }
#endif

        void ClearCargoHold()
        {
            cargoLoadHeld=false;
            cargoHoldSent=false;
            cargoSightLostAt=-1;
        }

        void WatchCargoHold(bool pressed,bool released,bool held,bool allowed,Action finish)
        {
            cargoHoldSeen=true;
            if(!allowed || released){ClearCargoHold();return;}
            if(pressed)
            {
                cargoLoadHeld=true;
                cargoHoldStart=Time.unscaledTime;
                cargoHoldSent=false;
            }
            if(!cargoLoadHeld || !held)
            {ClearCargoHold();return;}
            if(cargoHoldSent || Time.unscaledTime-cargoHoldStart<CargoHoldSeconds)return;
            cargoHoldSent=true;
            finish();
        }

        void CancelBallGesture()
        {
            if(!WindingBall)return;
            ballPressAt=-1;
            if(Context?.World!=null && Context.World.HasGoshaBall(Context.Player))
                Context.World.RequestGosha(GoshaAction.CancelWindUp);
        }

        internal void HandleBallPointer(bool pressed,bool released)
        {
            var world=Context.World;
            if(Page!=UiPage.None || UiInputGate.Modal || Time.unscaledTime<UiInputGate.ResumeAt || world==null || !world.GoshaBallInHands(Context.Player) ||
               world.Gosha.Mode is GoshaMode.Chasing or GoshaMode.Pouncing)
            {
                CancelBallGesture();
                return;
            }
            if(pressed && !WindingBall)
            {
                ballReleasedAt=-10f;
                ballPressAt=Time.unscaledTime;
                world.RequestGosha(GoshaAction.WindUp);
            }
            if(released && WindingBall)
            {
                releaseWind=LocalBallWind;
                ballReleasedAt=Time.unscaledTime;
                ballPressAt=-1;
                world.RequestGosha(GoshaAction.Throw);
            }
        }

        bool UpdatePhysicalPointer(bool clicked,bool released,float scroll,bool allowed,bool held=false)
        {
            UiInputGate.PointerReserved=false;
            aimedPad=null;
            CargoButton=null;
            PhysicalStation=null;
            PointerHit=default;
            var player=Context.Player;
            if(activeSkillStation!=null && (player==null || player!=skillStationPlayer || player.IsHelpless ||
                !player.IsInside || !activeSkillStation.InRange(player)))ClearSkillStation();
            if(WindingBall && (UiInputGate.Modal || !Context.Connected || player==null || player.IsHelpless || overlayBefore || Context.World==null || !Context.World.GoshaBallInHands(player)))CancelBallGesture();
            if(!Context.Connected || player==null || player.IsDead || overlayBefore || (Page!=UiPage.None&&!computerSurface))
            {
                Context.World?.ClearVendingAim();
                return false;
            }
            var cam=player.GetComponentInChildren<Camera>();
            var station=ShipConsole.ResolveSight(player,cam);
            PhysicalStation=station;
            if(station!=dismissedMonitor)dismissedMonitor=null;
            if(computerSurface && (station!=Context.SelectedConsole || player.IsHelpless))
            {
                if(confirmAction!=null)CancelConfirmation();
                ShowPage(UiPage.None);
            }
            if (reserveGraphUntilRelease && (!computerSurface || !allowed || !boardInput.CapturesGraph))
            {
                boardInput.Clear();
                UiInputGate.PointerReserved=true;
                if(released || !held) reserveGraphUntilRelease=false;
                return true;
            }
            var tool=Context.Harpoon;
            if(tool && tool.WindingCharge)
            {
                if(!allowed || Page!=UiPage.None)tool.CancelInventionGesture();
                else if(tool.HandleInventionPointer(clicked,released))
                {
                    Context.World?.ClearVendingAim();
                    UiInputGate.PointerReserved=true;
                    return clicked || released;
                }
            }
            if(Page==UiPage.None && !WindingBall && Context.World?.PointAtVendingMachine(player,clicked && allowed)==true)
            {
                UiInputGate.PointerReserved=true;
                return clicked;
            }
            if(Page!=UiPage.None || WindingBall)Context.World?.ClearVendingAim();
            if(Page==UiPage.None && !WindingBall && tool && tool.AimedDisplayHarpoon(cam))
            {
                UiInputGate.PointerReserved=true;
                if(allowed && clicked)tool.TakeDisplayHarpoon(cam.ViewportPointToRay(new Vector3(.5f,.5f)).direction);
                return clicked;
            }
            if(Context.World!=null && Context.World.GoshaBallInHands(player))
            {
                UiInputGate.PointerReserved=true;
                if(allowed)HandleBallPointer(clicked,released);
                return clicked || released;
            }
            if(Context.World!=null && Context.World.IsHoldingGosha(player))
            {
                UiInputGate.PointerReserved=true;
                return false;
            }
            aimedPad=Nereid.AirlockPad.Aimed(player,cam,out var pointerHit);
            PointerHit=pointerHit;
            CargoButton=Page==UiPage.None?CargoDispatch.Aimed(player,cam):null;
            if(CargoButton)
            {
                UiInputGate.PointerReserved=true;
                bool ready=Context.View?.cargo.Count>0 && !CommandPending;
                ClearCargoHold();
                if (clicked && allowed && ready) Send(WorldAction.Hoist);
                return clicked || released;
            }
            if(Page==UiPage.None && tool)
            {
                bool beginLoad=clicked && held && allowed && tool.FishLoadTarget(out _,out _) &&
                    CargoDispatch.TryLoadAim(Context.World,player,out cargoLoadDirection);
                if(beginLoad || cargoLoadHeld)
                {
                    bool opening=allowed && Context.View?.hoistPhase==HoistPhase.Loading &&
                        CargoDispatch.ServerSeesOpening(Context.World,player,cargoLoadDirection);
                    if(released && opening && !cargoHoldSent)tool.RequestLoadSelected();
                    WatchCargoHold(clicked,released,held,opening,()=>tool.RequestCargoBatch(cargoLoadDirection));
                    UiInputGate.PointerReserved=true;
                    return clicked || released;
                }
            }
            if(clicked && allowed && Page==UiPage.None && tool && tool.ConsumeCargoPrimaryInput())
            {
                UiInputGate.PointerReserved=true;
                return true;
            }
            if(Page==UiPage.None && allowed && station==null && aimedPad==null &&
               Context.World?.PointAtCatchOutlet(player,cam,clicked)==true)
            {
                UiInputGate.PointerReserved=clicked;
                return clicked;
            }
            if(Page==UiPage.None && allowed && station==null && aimedPad==null && tool &&
               tool.HandleInventionPointer(clicked,released))
            {
                UiInputGate.PointerReserved=true;
                return clicked || released;
            }
            UiInputGate.PointerReserved=station!=null || aimedPad!=null;
            if(aimedPad!=null)
            {
                if(clicked && allowed && !player.IsHelpless && aimedPad.CanInteract){aimedPad.Press(player);return true;}
                return false;
            }
            if(station==null || !allowed || player.IsHelpless || station==dismissedMonitor)return false;
            if(station.IsMonitor)
            {
                if (player.TutorialControlsLook && !clicked) return false;
                if(!computerSurface)UseConsole(station);
                return computerSurface && UpdateMonitorReticle(player,cam,station,clicked,released,scroll,allowed,held);
            }
            if(!clicked)return false;
            UseConsole(station);
            return true;
        }

        bool UpdateMonitorReticle(DiverMotor player,Camera cam,ShipConsole station,bool clicked,bool released,float scroll,bool allowed,bool held)
        {
            var screenCenter=cam.pixelRect.center;
            if(clicked && allowed)player.TouchTerminal(station.kind);
            bool result=boardInput.Update(screenCenter,clicked&&allowed,released,allowed?scroll:0,held&&allowed);
            reserveGraphUntilRelease=boardInput.CapturesGraph && held;
            return result;
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public bool QaClickReticle() => UpdatePhysicalPointer(true,true,0,!UiInputGate.Modal || UiInputGate.MonitorLook);
        public bool QaPointAtMonitor() { UpdatePhysicalPointer(false,false,0,true);return computerSurface; }
        public void QaDragReticle(bool down,bool up)
        {
            if(up) qaSkillUntil=0;
            UpdatePhysicalPointer(down,up,0,UiInputGate.MonitorLook,!up);
        }
        public bool QaBuyReticle()
        {
            if (!UiInputGate.MonitorLook) return false;
            UpdatePhysicalPointer(true,false,0,true,true);
            if (!boardInput.PressingSkill) return false;
            qaSkillUntil=Time.unscaledTime+1f;
            return true;
        }
        public bool QaScrollReticle(float steps) => UpdatePhysicalPointer(false,false,steps,!UiInputGate.Modal || UiInputGate.MonitorLook);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool QaPointsAt(Button control) => computerSurface && boardInput.PointsAt(control);
#endif
        public string ReticleControl => computerSurface?boardInput.ControlName:"";
        public bool ProcessingReceiptVisible => processingReceipt?.Visible==true;
        internal RectTransform QaHudRoot => hud.Root;
#endif
        string lastSaveMessage="";
        void Interact()
        {
            if(Context.Player.IsHelpless)return;
            switch(Context.Interaction)
            {
                case UiInteraction.Terminal:
                    if(ShipConsole.Stations.Count==0)UseConsole(null);
                    break;
                case UiInteraction.Cargo:
                    if(Nereid.NereidVessel.Active!=null)break;
                    if(Context.View.hoistPhase!=HoistPhase.Loading)Toast(UiText.CargoLocked);
                    else if(Context.HasCargo && Context.View.CargoUsed+Context.CarriedSize<=Context.View.Capacity(Context.Tuning))Send(WorldAction.LoadCargo);
                    ShowPage(UiPage.Cargo);break;
                case UiInteraction.PetGosha: Context.World.RequestGosha(GoshaAction.Pet);break;
                case UiInteraction.PickUpBall: Context.World.RequestGosha(GoshaAction.PickUp);break;
                case UiInteraction.DroppedItem: Context.Harpoon.RequestPickup(Context.AimedDrop.id);break;
                case UiInteraction.Loot: Send(WorldAction.Collect); break;
            }
        }
        public void UseConsole(ShipConsole station)
        {
            if(!Context.Connected || Context.Player.IsHelpless || confirmAction!=null)return;
            if(station?.IsMonitor!=true && (CommandPending || Context.World.TravelRemaining>0))return;
            if(station?.kind==ShipConsoleKind.SkillTree)
            {
                if(!station.InRange(Context.Player)){Toast(UiText.NeedTerminal,true);return;}
                Context.SelectedConsole=station;
                if(activeSkillStation!=station || skillStationPlayer!=Context.Player)
                {
                    skills.Open();
                    activeSkillStation=station;
                    skillStationPlayer=Context.Player;
                }
                ShowPage(UiPage.SkillTree);
                return;
            }
            if(station!=null&&!station.InRange(Context.Player)){Toast(UiText.NeedTerminal,true);return;}
            if(station==null&&ShipConsole.Stations.Count>0)return;
            if(station!=null && !station.IsMonitor)
            {
                if (station.kind==ShipConsoleKind.Sleep && Context.View?.gamePhase!=GameCyclePhase.Night) return;
                if (Tutorial && Tutorial.MandatoryTour && station.kind is (ShipConsoleKind.Feed or ShipConsoleKind.Process))
                {
                    Tutorial.InspectStationButton(station);
                    return;
                }
                station.dispatchButton?.Press(Context.Player);
                if(station.kind==ShipConsoleKind.Sleep)
                    Context.World.RequestSleep();
                else if(station.kind==ShipConsoleKind.CargoControl)
                    Send(WorldAction.Hoist);
                else ToggleFishRoute(station.kind==ShipConsoleKind.Feed);
                return;
            }
            Context.SelectedConsole=station;
            terminal.SelectTab(station?.kind==ShipConsoleKind.Depths?"depths":"catch");
            ShowPage(UiPage.Terminal);
        }
        void ToggleFishRoute(bool feeding)
        {
            if (Context.View == null) return;
            var action = UiText.FishSwitchAction(Context, feeding, out string label);
            if (!action.HasValue) { Toast(label); return; }
            if (action == WorldAction.StopFeeding || action == WorldAction.StopProcessing)
            {
                var route = feeding ? Context.World.FeedingRoute : Context.World.ProcessingRoute;
                Send(action.Value, route.sequence);
                return;
            }
            long quote = Context.World.SelectionQuote(feeding ? CatchDestination.Feed : CatchDestination.Process);
            if (quote != 0) Send(action.Value, quote);
            else Toast(UiText.QuoteChanged);
        }
        public void Send(WorldAction action,long id=0)
        {
            if(BeginCommand(action,id))Context.World.RequestCommand(action,id,pendingRequestId);
        }
        internal bool TryPlanContact(out Vector3 point)
        {
            point = default;
            var station = Context.SelectedConsole;
            var camera = Context.Player?.GetComponentInChildren<Camera>();
            if (station?.kind != ShipConsoleKind.Reservoir || !station.screenAnchor || !camera) return false;
            var ray = camera.ViewportPointToRay(new Vector3(.5f,.5f,0));
            if (!new Plane(station.screenAnchor.forward,station.screenAnchor.position).Raycast(ray,out var distance)) return false;
            point = ray.GetPoint(distance);
            return true;
        }

        internal void SetFishQuantity(string species, int previous, int requested, Vector3 point, int revision)
        {
            if (CommandPending) return;
            if (BeginCommand(WorldAction.SelectFish, 0))
                Context.World.SetFishQuantity(species, previous, requested, point, pendingRequestId, revision);
        }

        bool BeginCommand(WorldAction action,long id)
        {
            if(!Context.Connected||Context.World==null){Toast(UiText.NotConnected,true);return false;}
            if(CommandPending)return false;
            pendingAction=action;pendingId=id;beforeFingerprint=Fingerprint();pendingSince=Time.unscaledTime;replyReceived=false;CommandPending=true;
            pendingRequestId=++requestSequence;
            return true;
        }
        string Fingerprint()
        {
            var v=Context.View;if(v==null)return "";
            if (pendingAction == WorldAction.SelectFish)
                return Context.World.LocalDraftRevision.ToString();
            if(pendingAction==WorldAction.Process||pendingAction==WorldAction.Feed||pendingAction==WorldAction.HoldFish)
                return Context.World.LocalDraftRevision + "/" + (v.tank.Find(x=>x.id==pendingId)?.destination.ToString() ?? "gone");
            if(pendingAction==WorldAction.LoadCargo)return v.CargoUsed.ToString();if(pendingAction==WorldAction.Hoist)return v.hoistPhase.ToString();
            if(pendingAction==WorldAction.Collect)return Context.Loot.FindAll(x=>Context.Player!=null&&x.CarrierOwnerId==Context.Player.OwnerId).Count.ToString();
            if (pendingAction is WorldAction.ProcessAll or WorldAction.SendProcessingDraft or WorldAction.StopProcessing)
                return Context.World.ProcessingRoute.sequence + "/" + Context.World.ProcessingQueueCount + "/" + v.reservoirSelectionRevision;
            if (pendingAction is WorldAction.FeedAll or WorldAction.SendFeedingDraft or WorldAction.StopFeeding)
            {
                var route = Context.World.FeedingRoute;
                return route.sequence + "/" + route.stopping + "/" + route.active;
            }
            if (pendingAction == WorldAction.SendFish)
                return Context.World.ProcessingRoute.sequence + "/" + Context.World.FeedingRoute.sequence;
            return Context.World.CurrentDepth+"/"+(Context.World.TravelRemaining>0);
        }
        void OnCommandReply(int requestId,bool success,string reason)
        {
            if(!CommandPending||requestId!=pendingRequestId)return;replyReceived=true;replyAt=Time.unscaledTime;LastCommandReason=reason;LastCommandSucceeded=success;
            if(!success)Toast(UiText.CommandReason(reason),true);
        }
        void UpdatePending()
        {
            if(!CommandPending)return;
            if(replyReceived && Time.unscaledTime-replyAt>=.3f && (!LastCommandSucceeded || Fingerprint()!=beforeFingerprint)){CommandPending=false;return;}
            if(Time.unscaledTime-pendingSince>5){CommandPending=false;Toast(replyReceived?UiText.SnapshotTimeout:UiText.CommandTimeout,true);}
        }
        public void Toast(string message,bool dangerous=false)
        {
            UiKit.Set(toastText,message);toastText.color=dangerous?UiTheme.Red:UiTheme.Text;toastPanel.gameObject.SetActive(true);toastUntil=Time.unscaledTime+4.5f;
            var feedback=toastPanel.GetComponent<UiSoundFeedback>();if(dangerous)feedback?.PlayError();else feedback?.PlayNotification();
        }
        readonly SettingsGraphics graphicsSettings = new();

        public void ApplySettings()
        {
            SettingsDisplay.Apply(Settings);
            ApplyLocalSettings();
        }
        void ApplyLocalSettings()
        {
            scaler.referenceResolution=overlayReferenceSize/Settings.scale;
            hudScaler.referenceResolution=hudReferenceSize/Settings.scale;
            audio?.Apply(Settings);
            graphicsSettings.Apply(Settings);
            ApplyCameraSettings();
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void QaMenuLayout(float scale, bool reducedMotion)
        {
            Settings.scale = Mathf.Clamp(scale, .9f, 1.2f);
            Settings.reduceInterfaceMotion = reducedMotion;
            scaler.referenceResolution = overlayReferenceSize / Settings.scale;
        }
#endif
        internal void CommitSettings(UiSettings value)
        {
            Settings=value.Copy();
            ApplyLocalSettings();
            Settings.Save();
        }
        void ApplyCameraSettings()
        {
            if(Context.Player==null)return;Context.Player.LocalLookMultiplier=Settings.sensitivity*Nereid.NereidAim.SensitivityScale;
            viewCamera=Context.Player.GetComponentInChildren<Camera>();desiredFov=Settings.fov;

        }
        // Preserve space for a connected second diver who is already in the player's forward view.
        // Work in camera space so the same margin works on narrow and ultrawide displays.
        float MinimumCrewFov(FishActor fish, float baseline)
        {
            float minimum = 0f;
            float halfHeight = Mathf.Tan(.5f * baseline * Mathf.Deg2Rad);
            foreach (var diver in Context.Players)
            {
                if (!diver || diver == Context.Player || !diver.TryGetComponent<HarpoonTool>(out var tool) || tool.HookedFish != fish) continue;
                Vector3 local = viewCamera.transform.InverseTransformPoint(tool.FishingAnchor);
                if (local.z <= .2f) continue;
                float slope = Mathf.Max((Mathf.Abs(local.x) + .32f) / viewCamera.aspect, Mathf.Abs(local.y) + .55f) / local.z;
                float weight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 1.28f, slope / halfHeight));
                minimum = Mathf.Max(minimum, weight * 2f * Mathf.Atan(slope / .88f) * Mathf.Rad2Deg);
            }
            return Mathf.Min(minimum, baseline);
        }

        void LateUpdate()
        {
            var aim=Nereid.NereidAim.Active;
            if(viewCamera!=null)
            {
                var fish = Page == UiPage.None && Context.Player != null && !Context.Player.IsHelpless && !computerSurface
                    ? Context.Harpoon?.HookedFish : null;
                bool fighting = fish != null && fish.HookCount > 0 && fish.Mode <= FishMode.Tired;
                float target = fighting ? fish.tuning.fightFov + (fish.Surging ? fish.tuning.burstFov : 0) : 0;
                // Once both owners have attached, give the shared quarry more screen space
                // while it stays in the angler's sight. Looking aside immediately releases the composition.
                if (fish!=previousFramedFish) { previousFramedFish=fish; cooperativelyFramed=0; }
                bool together=fighting && fish.HookCount>=2;
                cooperativelyFramed=Mathf.MoveTowards(cooperativelyFramed,together?1f:0f,Time.unscaledDeltaTime*(together?.72f:2.5f));
                if (together && fishingPunch<2f)
                {
                    var toFish=fish.transform.position-viewCamera.transform.position;
                    float centred=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.78f,.97f,Vector3.Dot(toFish.normalized,viewCamera.transform.forward)));
                    float distance=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.55f,4.4f,toFish.magnitude));
                    float baseline = aim != null ? aim.ResolveFieldOfView(Settings.fov) : Settings.fov;
                    float crop = Vfx.FishingArt.CooperativeFraming * centred * distance * cooperativelyFramed;
                    target = Mathf.Max(target - crop, MinimumCrewFov(fish, baseline) - baseline);
                }
                float fishingFov = (target + fishingPunch)*Settings.fishingCamera;
                float response = fishingFov > fightZoom ? 14f : 7f;
                fightZoom = Mathf.Lerp(fightZoom,fishingFov,1-Mathf.Exp(-Time.unscaledDeltaTime*response));
                fishingPunch *= Mathf.Exp(-Time.unscaledDeltaTime*(fighting?4.6f:8f));
                if (!fighting && Mathf.Abs(fightZoom)<.01f && fishingPunch<.01f) { fightZoom=0; fishingPunch=0; }
                if(aim!=null&&!computerSurface&&!UiInputGate.Modal&&Nereid.NereidAim.Blend>0)
                    viewCamera.fieldOfView=aim.ResolveFieldOfView(Settings.fov) + fightZoom;
                else
                {
                    float framedFov = desiredFov;
                    if (computerSurface && (Page == UiPage.SkillTree || Context.SelectedConsole?.kind == ShipConsoleKind.Reservoir) && viewCamera.aspect < 1.65f)
                    {
                        // Keep the usable horizontal angle of the reservoir glass on a narrow viewport.
                        float tangent = Mathf.Tan(desiredFov * Mathf.Deg2Rad * .5f) * 1.65f / viewCamera.aspect;
                        framedFov = 2 * Mathf.Atan(tangent) * Mathf.Rad2Deg;
                    }
                    viewCamera.fieldOfView=Mathf.Lerp(viewCamera.fieldOfView,framedFov+fightZoom,
                        1-Mathf.Exp(-Time.unscaledDeltaTime*18));
                }
            }
        }
        void OnApplicationFocus(bool focused)
        {
            if(menu==null)return;
            if(!focused && !UiInputGate.WorldLoading && Context.Connected && (Page==UiPage.None||computerSurface)){if(confirmAction!=null)CancelConfirmation();ShowPage(UiPage.Pause);if(!Context.Player.IsDead)Toast(UiText.FocusPause);}
            else SetCursor();
        }
        void OnDisable()
        {
            if (pauseExit?.Visible == true) { pauseExit.Dismiss(); RestorePauseFromExit(); }
        }
        void OnDestroy()
        {
            graphicsSettings.Restore();
            pauseExit?.Dispose();
            pause?.Dispose();
            loading?.Dispose();
            if(Instance!=this)return;if(subscribedWorld!=null)subscribedWorld.CommandResponded-=OnCommandReply;
            if(CheatsOpen)cheats.Close();
            terminal?.Close();processingReceipt?.Dispose();skills?.Close();UiInputGate.Reset();Instance=null;Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
        }
    }
}
