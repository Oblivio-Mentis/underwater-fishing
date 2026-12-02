using System;
using System.Collections.Generic;
using Raid.UI;
using Raid.Voice;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Raid
{
    [DisallowMultipleComponent]
    public sealed class RaidVoice : MonoBehaviour
    {
        [SerializeField,Min(.1f)] float nearDistance=3;
        [SerializeField,Min(1)] float farDistance=35;
        readonly SteamVoiceCodec codec=new SteamVoiceCodec();
        VoiceCapture capture;
        SteamVoiceChannel channel;
        RaidSession session;
        VoicePreferences preferences;
        InputAction talk;
        InputActionRebindingExtensions.RebindingOperation rebind;
        readonly List<InputAction> enabledActions = new();
        bool bindingsChanged = true;
        public string BindingConflict { get; private set; }
        internal bool TalkPressed => talk.enabled && BindingConflict == null && talk.IsPressed();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal string ReviewTalkPath => talk.bindings[0].effectivePath;
#endif
        Action<VoiceDestination,byte[],int> deliver;
        Action<VoicePeer,uint,byte[],int> accept;
        string binding;
        readonly VoiceActivation activation=new VoiceActivation();
        bool testing, micBlocked, chatBlocked;
        double retryVoiceAt, nextWarning;
        int previousMode=-1;
        byte phase;
        DiverMotor listener;
        double now;
        float saveAt=-1;
        public bool Recording => capture?.Recording==true && !testing;
        public bool Testing => testing;
        public bool MicSuppressed => micBlocked || chatBlocked;
        public bool Rebinding => rebind!=null;
        public bool Available => session && session.lobby && session.lobby.IsInitialized && session.lobby.IsOnline;
        public bool CaptureError => capture?.Error==true;
        public float Level { get; private set; }
        public IReadOnlyList<VoicePeer> Peers => channel?.Peers ?? Array.Empty<VoicePeer>();

        static readonly Unity.Profiling.ProfilerMarker TickMarker=new Unity.Profiling.ProfilerMarker("Raid.Voice.Update");
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        bool metrics;
        double reportAt;
#endif
        void Awake()
        {
            session=GetComponent<RaidSession>();
            capture=new VoiceCapture(codec);preferences=VoicePreferences.Load();
            deliver=Deliver;accept=Accept;
            talk=new InputAction("Crew push-to-talk",InputActionType.Button,UiSettings.DefaultVoiceBinding);
            talk.Enable();
            InputSystem.onActionChange += InputsChanged;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            metrics=Array.IndexOf(Environment.GetCommandLineArgs(),"-raid-voice-metrics")>=0;
#endif
        }

        public void PreviewPrivacy(bool chatEnabled,int micMode)
        {
            if(!chatEnabled)chatBlocked=true;
            if(micMode==2 || (previousMode==1 && micMode!=1))micBlocked=true;
            if(chatBlocked || micBlocked)Revoke();
            if(chatBlocked)channel?.End();
        }
        public void CommitPrivacy(){Revoke();micBlocked=chatBlocked=false;}
        public void SetTest(bool enabled)
        {
            if(enabled==testing)return;
            Revoke();
            if(enabled && !Rebinding && Application.isFocused && !chatBlocked && !micBlocked &&
                UiRoot.Instance?.Settings is UiSettings s && s.voiceChat && s.micMode!=2)
            {
                if(session.lobby && !session.lobby.IsInitialized)session.lobby.Enable();
                testing=Available;
            }
        }
        void InputsChanged(object source, InputActionChange change)
        {
            if (change is InputActionChange.ActionEnabled or InputActionChange.ActionDisabled or
                InputActionChange.ActionMapEnabled or InputActionChange.ActionMapDisabled or InputActionChange.BoundControlsChanged)
                bindingsChanged = true;
        }

        string FindBindingConflict(string path)
        {
            string key = VoiceBindingRules.KeyName(path);
            return key == null ? UiText.TalkKey : VoiceBindingRules.ReservedAction(key) ??
                VoiceBindingRules.LiveAction(path, talk, enabledActions);
        }

        public void BeginRebind(Action<string> applied, Action<string,string> rejected)
        {
            CancelRebind();Revoke();talk.Disable();
            rebind=talk.PerformInteractiveRebinding()
                .WithControlsHavingToMatchPath("<Keyboard>/*")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnPotentialMatch(op=>{
                    if(op.selectedControl is KeyControl key){
                        string path="<Keyboard>/"+key.name;
                        string conflict = FindBindingConflict(path);
                        if(conflict == null){
                            op.Complete();return;
                        }
                        rejected?.Invoke(path, conflict);
                    }
                    if(op.selectedControl!=null)op.RemoveCandidate(op.selectedControl);
                })
                .OnApplyBinding((op,path)=>applied?.Invoke(path))
                .OnComplete(_=>FinishRebind())
                .OnCancel(_=>FinishRebind());
            rebind.Start();
        }
        public void CancelRebind(){rebind?.Cancel();}
        void FinishRebind(){rebind?.Dispose();rebind=null;activation.Revoke();talk.Enable();}
        void Revoke()
        {
            testing=false;Level=0;activation.Revoke();
            if(session && session.lobby && session.lobby.IsInitialized)capture?.Revoke();
        }
        public float PeerGain(ulong id)=>channel?.Find(id)?.Gain ?? 1;
        public bool PeerMuted(ulong id)=>channel?.Find(id)?.Muted ?? false;
        public bool PeerGainsDirty => preferences.HasPreview;
        public void PreviewPeerGain(ulong id,float gain)
        {
            var p=channel?.Find(id);
            if(p==null || float.IsNaN(gain))return;
            p.Gain=preferences.PreviewGain(p.Key,gain);
        }
        public void FinishPeerGains(bool commit)
        {
            if (!preferences.HasPreview) return;
            preferences.FinishPreview(commit);
            foreach (var p in Peers) p.Gain = preferences.Gain(p.Key);
        }
        public void SetPeerMuted(ulong id,bool muted)
        {
            var p=channel?.Find(id);if(p==null)return;
            p.Muted=muted;if(muted)p.Silence();
            preferences.SaveMute(p.Key,muted);
            saveAt=Time.unscaledTime+.4f;
        }
        public bool IsSpeaking(ulong id)=>channel?.Find(id)?.Playback?.Speaking==true;
        public bool IsDiverSpeaking(int ownerId)
        {
            for(int i=0;i<Peers.Count;i++)
                if(Peers[i].Diver && Peers[i].Diver.OwnerId==ownerId)return Peers[i].Playback?.Speaking==true;
            return false;
        }

        void Update()
        {
            if(saveAt>=0 && Time.unscaledTime>=saveAt){PlayerPrefs.Save();saveAt=-1;}
            if(!session.lobby || !session.lobby.IsInitialized || Time.realtimeSinceStartupAsDouble<retryVoiceAt)return;
            try { using (TickMarker.Auto()) Tick(); }
            catch(Exception e)
            {
                double clock=Time.realtimeSinceStartupAsDouble;
                retryVoiceAt=clock+2;
                try { Shutdown(); } catch(Exception) { }
                if(clock>=nextWarning){
                    nextWarning=clock+15;
                    Debug.LogWarning("Steam voice will retry ("+e.GetType().Name+").");
                }
            }
        }
        void Tick()
        {
            var app=UiRoot.Instance;
            if(!app || app.Settings==null){Revoke();return;}
            var settings=app.Settings;
            now=Time.realtimeSinceStartupAsDouble;
            bool online=session.lobby.IsOnline;
            bool chat=online && settings.voiceChat && !chatBlocked;
            listener=app.Context.Player;
            bool liveAvatar=listener && listener.LocalViewReady && !listener.IsDead &&
                listener.VoiceIdentity!=0 && online && listener.VoiceIdentity==Steamworks.SteamUser.GetSteamID().m_SteamID;
            byte next=SelectPhase(chat && session.SteamMode,UiInputGate.WorldLoading,session.lobby.State,
                session.Connected,liveAvatar,app.Context.World && app.Context.World.IsClientInitialized && app.Context.World.TravelRemaining<=0);
            if(next!=phase || (previousMode!=-1 && settings.micMode!=previousMode))Revoke();
            phase=next;previousMode=settings.micMode;
            if(online && session.lobby.VoiceRoom.IsLobby())channel??=new SteamVoiceChannel(session.lobby,preferences);
            channel?.Sync(online ? session.lobby.VoiceRoom : default,phase,now);
            UpdatePeers(app);
            channel?.Receive(now,accept);
            if(!Rebinding && binding!=settings.voiceBinding)
            {
                binding=settings.voiceBinding;talk.ApplyBindingOverride(UiSettings.ValidateVoiceBinding(binding));activation.Revoke();
                bindingsChanged=true;
            }
            if(bindingsChanged && !Rebinding)
            {
                bindingsChanged=false;
                string conflict=FindBindingConflict(talk.bindings[0].effectivePath);
                if(conflict!=BindingConflict)activation.Revoke();
                BindingConflict=conflict;
            }
            bool allowed=chat && !micBlocked && settings.micMode!=2 && app.AllowsVoiceInput(Application.isFocused,Rebinding);
            if(!allowed || (testing && app.Page!=UiPage.Settings))Revoke();
            bool pressed=TalkPressed;
            var wanted=activation.Select(allowed,phase!=0,settings.micMode,testing,pressed,out bool allowTail);
            capture.Tick(wanted,allowTail,now,deliver);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if(metrics && channel!=null && now>=reportAt){
                reportAt=now+5;
                Debug.Log($"Voice totals peers={Peers.Count} sentBytes={channel.SentBytes} receivedBytes={channel.ReceivedBytes} drops={channel.Dropped}");
                for(int i=0;i<Peers.Count;i++){
                    var p=Peers[i]; var playback=p.Playback;
                    Debug.Log($"Voice slot {i} sentBytes={p.Sent} receivedBytes={p.Received} sendDrops={p.Drops} queued={playback?.Queued??0} late={playback?.Late??0} duplicates={playback?.Duplicates??0} underruns={playback?.Underruns??0}");
                }
            }
#endif
            Level=Mathf.MoveTowards(Level,0,Time.unscaledDeltaTime*1.5f);
        }
        internal static byte SelectPhase(bool active, bool loading, SteamLobby.Phase lobby, bool connected, bool ownedAvatar, bool worldReady)
        {
            if (!active || loading) return 0;
            if (lobby==SteamLobby.Phase.Prepared || lobby==SteamLobby.Phase.WaitingForHost) return 1;
            return (byte)(lobby==SteamLobby.Phase.InGame && connected && ownedAvatar && worldReady ? 2 : 0);
        }

        void UpdatePeers(UiRoot app)
        {
            for(int i=0;i<Peers.Count;i++)
            {
                var peer=Peers[i];DiverMotor avatar=null;
                if(phase==2){
                    var crew=DiverMotor.VisibleCrew;
                    for(int j=0;j<crew.Count;j++){
                        var d=crew[j];
                        if(d && d.IsClientInitialized && !d.IsOwner && !d.IsDead && d.VoiceIdentity==peer.Id){avatar=d;break;}
                    }
                }
                if(avatar!=peer.Diver || peer.Muted || now-peer.LastFrame>1.5)peer.Silence();
                peer.Diver=avatar;
                peer.Playback?.Tick(codec,listener,peer.Gain,app.audio.VoiceGain*app.Settings.masterVolume,now);
            }
        }
        void Accept(VoicePeer peer,uint sequence,byte[] buffer,int length)
        {
            var group=UiRoot.Instance.audio.VoiceGroup;
            if(!group || peer.Gain<=0)return;
            Transform anchor=phase==2 ? peer.Diver.transform : transform;
            peer.Playback??=new VoicePlayback(anchor,phase==2,group,nearDistance,farDistance);
            peer.LastFrame=now;peer.Playback.Push(sequence,buffer,length,now);
        }
        void Deliver(VoiceDestination destination,byte[] data,int length)
        {
            if(destination==VoiceDestination.Team){channel?.Send(data,length);return;}
            if(!testing || !codec.Decode(data,length,VoicePcm.Rate,out var samples,out int bytes))return;
            float sum=0;
            for(int i=0;i<bytes;i+=2){float v=VoicePcm.Sample(samples[i],samples[i+1]);sum+=v*v;}
            Level=Mathf.Clamp01(Mathf.Sqrt(sum/(bytes/2))*3);
        }
        internal void LeaveRoom(){Revoke();phase=0;channel?.End();}
        internal void Shutdown()
        {
            Revoke(); phase=0;
            var old=channel; channel=null;
            old?.Dispose();
        }
        void OnApplicationFocus(bool focus){if(!focus){CancelRebind();Revoke();}}
        void OnEnable() => AudioSettings.OnAudioConfigurationChanged+=OnAudioChanged;
        void OnAudioChanged(bool deviceChanged)
        {
            if(deviceChanged)Revoke();
            for(int i=0;i<Peers.Count;i++)Peers[i].Silence();
        }
        void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged-=OnAudioChanged;
            CancelRebind();LeaveRoom();
        }
        void OnDestroy(){InputSystem.onActionChange-=InputsChanged;Shutdown();talk?.Dispose();if(saveAt>=0)PlayerPrefs.Save();}
    }
}
