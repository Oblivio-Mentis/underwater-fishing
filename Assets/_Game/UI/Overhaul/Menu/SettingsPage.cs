using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class SettingsPage : MonoBehaviour
    {
        public CanvasGroup group;
        public RectTransform form;
        public GameObject pauseSurface;
        public ScrollRect scroll;
        public UiSettingRowView[] rows;
        public MainMenuChoice back,apply;
        public Button reset;
        public TMP_Text heading;
        UiRoot app;
        InGameSettingsLayout inGameLayout;
        internal bool InGame => open && inPause;
        UiSettings draft;
        UiSettings previousWindow;
        List<Vector2Int> sizes;
        bool inPause, pending, open, leaveAfterApply;
#if !UNITY_EDITOR
        bool retriedExclusive;
        float requestedAt;
#endif
        float savedFlash;
        GameObject lastFocus;
        readonly List<Selectable> navigation = new();
        SettingBinding[] bindings;

        sealed class SettingBinding
        {
            public Func<int> Read, Maximum;
            public Action<int> Write;
            public Func<int,string> Format;
            public int Minimum;
        }
        public bool Dirty => open && (!draft.Same(app.Settings) || disabledChat || disabledMic || revokedOpenMic || Voice?.PeerGainsDirty == true);
        public bool PendingVideo => pending;
        static string Number(int n)=>n+"%";
        static string Switch(int n)=>n==1 ? UiText.SetOn : UiText.SetOff;
        static SettingBinding Range(int min,int max,Func<int> get,Action<int> put,Func<int,string> format) =>
            new SettingBinding{Minimum=min,Maximum=()=>max,Read=get,Write=put,Format=format};
        static SettingBinding Percent(int min,int max,Func<float> get,Action<float> put) =>
            Range(min,max,()=>Mathf.RoundToInt(get()*100),v=>put(v/100f),Number);

        public void Bind(UiRoot root)
        {
            app=root;
            // Keep the existing binding indices used by pause, voice and tutorial controls.
            // Insert the new row visually after graphics quality in both presentations.
            var graphics = (RectTransform)rows[2].transform;
            var sync = (RectTransform)rows[3].transform;
            float spacing = graphics.anchoredPosition.y - sync.anchoredPosition.y;
            foreach (RectTransform child in scroll.content)
                if (child.anchoredPosition.y < graphics.anchoredPosition.y)
                    child.anchoredPosition += Vector2.down * spacing;
            scroll.content.sizeDelta += Vector2.up * spacing;
            var shadows = Instantiate(rows[2], scroll.content);
            shadows.name = shadows.caption.text = UiText.ShadowQualityLabel;
            ((RectTransform)shadows.transform).anchoredPosition = graphics.anchoredPosition + Vector2.down * spacing;
            Array.Resize(ref rows, rows.Length + 1);
            rows[^1] = shadows;
            bindings=new[] {
                Range(0,2,()=>draft.displayMode,v=>{draft.displayMode=v;SettingsDisplay.Validate(draft,sizes);},i=>UiText.WindowModes[i]),
                new SettingBinding{Read=()=>Mathf.Max(0,sizes.IndexOf(new Vector2Int(draft.resolutionWidth,draft.resolutionHeight))),Maximum=()=>sizes.Count-1,
                    Write=i=>{draft.resolutionWidth=sizes[i].x;draft.resolutionHeight=sizes[i].y;},Format=i=>sizes[i].x+" × "+sizes[i].y},
                Range(0,2,()=>draft.quality,v=>draft.quality=v,i=>UiText.QualityNames[i]),
                Range(0,1,()=>draft.vsync?1:0,v=>draft.vsync=v!=0,Switch),
                Percent(0,100,()=>draft.masterVolume,v=>draft.masterVolume=v),Percent(0,100,()=>draft.musicVolume,v=>draft.musicVolume=v),
                Percent(0,100,()=>draft.effectsVolume,v=>draft.effectsVolume=v),Percent(0,100,()=>draft.cameraShake,v=>draft.cameraShake=v),
                Percent(40,200,()=>draft.sensitivity,v=>draft.sensitivity=v),Range(65,100,()=>Mathf.RoundToInt(draft.fov),v=>draft.fov=v,v=>v+"°"),
                Percent(0,100,()=>draft.uiVolume,v=>draft.uiVolume=v),Percent(90,120,()=>draft.scale,v=>draft.scale=v),
                Percent(0,100,()=>draft.fishingCamera,v=>draft.fishingCamera=v),Percent(0,100,()=>draft.hitImpulse,v=>draft.hitImpulse=v),
                Range(0,1,()=>draft.reduceInterfaceMotion?1:0,v=>draft.reduceInterfaceMotion=v!=0,Switch),
                Range(0,3,()=>draft.shadowQuality,v=>draft.shadowQuality=v,i=>i==0 ? UiText.ShadowsFromPreset : UiText.QualityNames[i-1])
            };
            BindVoice();
            BindTutorial();
            for(int i=0;i<rows.Length;i++) {
                int index=i;var row=rows[i];var binding=bindings[i];
                if(row.slider) {
                    row.slider.minValue=binding.Minimum;row.slider.maxValue=binding.Maximum();row.slider.wholeNumbers=true;
                    row.slider.onValueChanged.AddListener(v=>Change(index,Mathf.RoundToInt(v)));
                    navigation.Add(row.slider);
                } else {
                    row.previous.onClick.AddListener(()=>Change(index,binding.Read()-1));
                    row.next.onClick.AddListener(()=>Change(index,binding.Read()+1));
                    int at = row == shadows ? navigation.IndexOf(rows[3].previous) : navigation.Count;
                    navigation.Insert(at,row.previous);navigation.Insert(at+1,row.next);
                }
            }
            foreach(var item in navigation)item.gameObject.AddComponent<SettingsControlFeedback>();
            navigation.InsertRange(navigation.IndexOf(rows[7].slider), voiceControls);
            reset.onClick.AddListener(()=>{
                draft.Reset();
                ChangeVoicePermission(draft.voiceChat, draft.micMode);
                app.Audio.Apply(draft);
            });
            apply.button.onClick.AddListener(Apply);
            back.button.onClick.AddListener(Back);
            navigation.InsertRange(navigation.IndexOf(rows[7].slider), new Selectable[] { tutorialSwitch, tutorialReset });
            navigation.Add(reset);navigation.Add(back.button);navigation.Add(apply.button);
        }
        public void Open(bool paused)
        {
            if(open)Close();
            open=true;inPause=paused;pending=false;leaveAfterApply=false;savedFlash=0;lastFocus=null;
            sizes=SettingsDisplay.Sizes();draft=app.Settings.Copy();
            SettingsDisplay.Validate(draft,sizes);
            pauseSurface.SetActive(false);
            if(paused)inGameLayout ??= new InGameSettingsLayout(this);
            inGameLayout?.Set(paused,app.Settings.reduceInterfaceMotion);
            CaptureVoiceSpace();
            Layout();scroll.StopMovement();scroll.verticalNormalizedPosition=1;
            RefreshVoiceRoster();
            LayoutVoice();
            Refresh();
        }
        public void Focus()=>EventSystem.current?.SetSelectedGameObject(back.gameObject);
        void Layout()
        {
            if(!form)return;
            var area=((RectTransform)transform).rect.size;
            float s=inPause ? Mathf.Min(1,Mathf.Min(area.x/(InGameSettingsLayout.Width+64),area.y/1044f)) :
                Mathf.Min(area.x/1920f,area.y/1080f);
            form.localScale=new Vector3(s,s,1);
            form.anchoredPosition=inPause ? new Vector2((area.x-InGameSettingsLayout.Width*s)*.5f,58*s) :
                new Vector2(area.x*.071f-136*s,0);
        }
        void OnRectTransformDimensionsChange(){if(open)Layout();}
        void Change(int index,int value)
        {
            if(!open || pending || app.HasDialog)return;
            var b=bindings[index];value=Mathf.Clamp(value,b.Minimum,b.Maximum());
            if(value==b.Read())return;
            b.Write(value);
            if(index is 4 or 5 or 6 or 10)app.Audio.Apply(draft);
            if(!rows[index].slider && !draft.reduceInterfaceMotion)rows[index].Flash();
            Refresh();
        }
        void Refresh()
        {
            for(int i=0;i<rows.Length;i++) {
                var row=rows[i];var b=bindings[i];int v=b.Read();UiKit.Set(row.value,b.Format(v));
                if(row.slider){row.slider.interactable=!pending;row.slider.SetValueWithoutNotify(v);}
                else {
                    bool allow=!pending && (i!=1 || draft.displayMode!=1);
                    row.previous.interactable=allow && v>b.Minimum;
                    row.next.interactable=allow && v<b.Maximum();
                }
            }
            RefreshVoice();
            RefreshTutorial();
            reset.interactable=!pending;
            apply.button.interactable=Dirty&&!pending;
            RefreshNavigation();
        }
        void RefreshNavigation()
        {
            for(int i=0;i<navigation.Count;i++){
                var item=navigation[i];var nav=item.navigation;nav.mode=Navigation.Mode.Explicit;
                nav.selectOnUp=Adjacent(i,-1);nav.selectOnDown=Adjacent(i,1);
                nav.selectOnLeft=nav.selectOnRight=null;
                if(item==apply.button)nav.selectOnLeft=back.button;
                if(item==back.button && apply.button.interactable)nav.selectOnRight=apply.button;
                item.navigation=nav;
            }
        }
        Selectable Adjacent(int i,int direction)
        {
            for(int n=0;n<navigation.Count;n++){
                i=(i+direction+navigation.Count)%navigation.Count;
                if(navigation[i].interactable)return navigation[i];
            }
            return back.button;
        }
        void Save()
        {
            Voice?.FinishPeerGains(true);
            app.CommitSettings(draft);
            Voice?.CommitPrivacy();
            revokedOpenMic = disabledChat = disabledMic = false;
            draft=app.Settings.Copy();pending=false;Refresh();
            savedFlash=draft.reduceInterfaceMotion ? 0 : 1;
        }
        void Apply()
        {
            if(!Dirty||pending||app.HasDialog)return;
            sizes=SettingsDisplay.Sizes();
            SettingsDisplay.Validate(draft,sizes);
            if(draft.SameVideo(app.Settings)){Save();return;}
            // Establish the known-good launch mode before Unity changes the native window.
            previousWindow=app.Settings.Copy();
            previousWindow.displayMode=SettingsDisplay.ModeIndex;
            previousWindow.resolutionWidth=Screen.width;previousWindow.resolutionHeight=Screen.height;
            if(!PlayerPrefs.HasKey("RAIDUI.displayConfigured"))previousWindow.Save();
            SettingsDisplay.Apply(draft);
#if !UNITY_EDITOR
            pending=true;retriedExclusive=false;requestedAt=Time.realtimeSinceStartup;
            Refresh();
#else
            Save();
#endif
        }
        void RollBack()
        {
            if(!open)return;
            if(pending)SettingsDisplay.Apply(previousWindow);
            Voice?.FinishPeerGains(false);
            pending=false;draft=app.Settings.Copy();app.Audio.Apply(draft);Refresh();Focus();
        }
        public void Back()
        {
            if(!open)return;
            if (Voice != null && (Voice.Rebinding || Time.frameCount <= rebindFrame + 1)) { Voice.CancelRebind(); return; }
            if(pending){leaveAfterApply=true;return;}
            if(app.HasDialog){app.CancelConfirmation();return;}
            if(!Dirty){app.LeaveSettings();return;}
            app.SettingsDialog(UiText.DiscardTitle,UiText.DiscardBody,UiText.Discard,UiText.ContinueEditing,app.LeaveSettings,Focus);
        }
        public void Close()
        {
            if(!open)return;
            if(pending)SettingsDisplay.Apply(previousWindow);
            CloseVoice();
            app.Audio.Apply(app.Settings);pending=false;open=false;
            if(inPause)inGameLayout.Set(false,true);
        }
        void OnDisable(){if(open)Close();}
        void OnApplicationQuit(){if(open)Close();}
        int rebindFrame = -10;
        void Update()
        {
            if(!open)return;
            if (Voice != null && Voice.Rebinding) rebindFrame = Time.frameCount;
            if (Time.unscaledTime >= nextRosterRefresh)
            {
                nextRosterRefresh = Time.unscaledTime + .12f;
                RefreshVoice();
                RefreshVoiceRoster();
            }
            if(inPause)inGameLayout.Animate(app.Settings.reduceInterfaceMotion);
#if !UNITY_EDITOR
            if(pending){
                float now=Time.realtimeSinceStartup;
                bool ready=SettingsDisplay.Matches(draft);
                if(ready && now-requestedAt>=.6f)Save();
                else if(!ready && !retriedExclusive && draft.displayMode==0 && Application.isFocused && now-requestedAt>=1f){
                    // Windows can return to borderless while the previous swap chain is being released.
                    retriedExclusive=true;requestedAt=now;SettingsDisplay.Apply(draft);
                }
                else if(!ready && now-requestedAt>=4f)RollBack();
                if(!pending && leaveAfterApply)app.LeaveSettings();
                return;
            }
#endif
            var events=EventSystem.current;
            if(!events||app.HasDialog)return;
            var keyboard=Keyboard.current;
            if(Application.isFocused && keyboard!=null && keyboard.tabKey.wasPressedThisFrame) {
                int i=navigation.FindIndex(x=>x.gameObject==events.currentSelectedGameObject);
                int direction=keyboard.shiftKey.isPressed?-1:1;
                for(int n=0;n<navigation.Count;n++){
                    i=(i+direction+navigation.Count)%navigation.Count;
                    if(navigation[i].IsInteractable()){events.SetSelectedGameObject(navigation[i].gameObject);break;}
                }
            }
            var selected=events.currentSelectedGameObject;
            if(selected!=lastFocus && selected && selected.transform.IsChildOf(scroll.content)){
                var rect=(RectTransform)selected.transform;
                var point=scroll.viewport.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
                float margin=30;var bounds=scroll.viewport.rect;
                float shift=point.y<bounds.yMin+margin ? bounds.yMin+margin-point.y : Mathf.Min(0,bounds.yMax-margin-point.y);
                if(shift!=0){scroll.StopMovement();var p=scroll.content.anchoredPosition;p.y=Mathf.Clamp(p.y+shift,0,scroll.content.rect.height-bounds.height);scroll.content.anchoredPosition=p;}
            }
            lastFocus=selected;
        }
        internal void Paint(MainMenuChoice selected,float blend)
        {
            if(InGame)
            {
                inGameLayout.Paint(blend,savedFlash);
                savedFlash=Mathf.Max(0,savedFlash-Time.unscaledDeltaTime*4);
                return;
            }
            back.Paint(selected==back,blend);apply.Paint(selected==apply,blend);
            if(savedFlash>0){apply.halo.alpha=savedFlash*.38f;savedFlash=Mathf.Max(0,savedFlash-Time.unscaledDeltaTime*4);}
        }
    }
}
