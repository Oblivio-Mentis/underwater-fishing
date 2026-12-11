using UnityEngine;
using UnityEngine.Audio;

namespace Raid.UI
{
    [DefaultExecutionOrder(1100)] // Follow late camera impulses before the mix is rendered.
    public sealed class UiAudioController : MonoBehaviour
    {
        public AudioMixer mixer;
        public AudioMixerGroup music, effects, ui;
        public AudioSource uiSource;
        public UiSoundSet defaults;
        float nextChangeAt;

        public AudioMixerGroup VoiceGroup { get; private set; }
        internal float VoiceGain => targetVoice;
        float currentVoice=1, targetVoice=1;
        public AudioClip score;
        AudioSource musicSource;
        AudioListener listener, menuListener;

        // A menu listener follows the rendered view. A listener authored on a camera already moves with it.
        internal Transform HearingPoint {
            get {
                if (menuListener && Camera.main is Camera eye) return eye.transform;
                return listener && listener.isActiveAndEnabled ? listener.transform : null;
            }
        }
        SettingsMixTransition mixTransition;
        float launchVolume, muteAt;
        Vector4 current, target=Vector4.one;
        bool started, silencing;

        void Start()
        {
            launchVolume=SilentPlayerLaunch.Requested ? 0f : AudioListener.volume;
            BindListener();
            if(mixer){
                var voices=mixer.FindMatchingGroups("VoiceChat");
                if(voices.Length>0)VoiceGroup=voices[0];
            }
            currentVoice=targetVoice;current=target;started=true;WriteMix();
            if(score && music){
                musicSource=gameObject.AddComponent<AudioSource>();musicSource.playOnAwake=false;
                musicSource.spatialBlend=0;musicSource.outputAudioMixerGroup=music;
                musicSource.clip=score;musicSource.loop=true;musicSource.Play();
            }
        }
        void BindListener()
        {
            listener=FindAnyObjectByType<AudioListener>();
            if(!listener){
                var location=new GameObject("Menu listener");
                location.transform.SetParent(transform,false);
                listener=menuListener=location.AddComponent<AudioListener>();
            }
            if (!listener.TryGetComponent<AudioSource>(out _) && !listener.TryGetComponent(out mixTransition))
                mixTransition=listener.gameObject.AddComponent<SettingsMixTransition>();
        }
        void LateUpdate()
        {
            if (!listener) BindListener();
            if(menuListener && Camera.main is Camera eye)menuListener.transform.SetPositionAndRotation(eye.transform.position,eye.transform.rotation);
            if(started && current.x==0 && Time.unscaledTime>=muteAt)AudioListener.volume=0;
            if(!started||(current==target && currentVoice==targetVoice))return;
            currentVoice=Mathf.MoveTowards(currentVoice,targetVoice,Time.unscaledDeltaTime*18);
            current=Vector4.MoveTowards(current,target,Time.unscaledDeltaTime*18);
            if((current-target).sqrMagnitude<.0000001f)current=target;
            WriteMix();
        }
        public void Apply(UiSettings settings)
        {
            if(settings==null)return;
            targetVoice=Mathf.Clamp01(settings.voiceVolume);
            target=new Vector4(settings.masterVolume,settings.musicVolume,settings.effectsVolume,settings.uiVolume);
        }
        void WriteMix()
        {
            if(!mixer)return;
            mixTransition?.GainChanged();
            SetVolume("VoiceVolume",currentVoice);
            SetVolume("MasterVolume",current.x);SetVolume("MusicVolume",current.y);
            SetVolume("EffectsVolume",current.z);SetVolume("UiVolume",current.w);
            if(current.x>0){silencing=false;AudioListener.volume=launchVolume;}
            else if(!silencing){silencing=true;muteAt=Time.unscaledTime+.12f;}
        }
        void OnDestroy(){
            if(mixTransition)Destroy(mixTransition);
            if(started)AudioListener.volume=launchVolume;
        }
        void SetVolume(string parameter, float value)
        {
            mixer.SetFloat(parameter, value <= .0001f ? -80f : Mathf.Log10(Mathf.Clamp01(value)) * 20f);
        }

        public void Play(AudioClip clip, float volume = 1f)
        {
            if (started && clip != null && uiSource != null) uiSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        float nextCrewProgressAt;
        internal void PlayCrewProgress()
        {
            if (!defaults || Time.unscaledTime < nextCrewProgressAt) return;
            nextCrewProgressAt = Time.unscaledTime + .45f;
            Play(defaults.crewProgress, .75f);
        }

        public void PlayChange(AudioClip clip)
        {
            if (Time.unscaledTime < nextChangeAt) return;
            nextChangeAt = Time.unscaledTime + .055f;
            Play(clip, .7f);
        }
    }
}
