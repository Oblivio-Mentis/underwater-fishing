using UnityEngine;
using UnityEngine.Audio;

namespace Raid.UI
{
    public sealed class UiAudioController : MonoBehaviour
    {
        public AudioMixer mixer;
        public AudioMixerGroup music, effects, ui;
        public AudioSource uiSource;
        public UiSoundSet defaults;
        float nextChangeAt;

        public void Apply(UiSettings settings)
        {
            if (mixer == null || settings == null) return;
            SetVolume("MasterVolume", settings.masterVolume);
            SetVolume("MusicVolume", settings.musicVolume);
            SetVolume("EffectsVolume", settings.effectsVolume);
            SetVolume("UiVolume", settings.uiVolume);
        }

        void SetVolume(string parameter, float value)
        {
            mixer.SetFloat(parameter, value <= .0001f ? -80f : Mathf.Log10(Mathf.Clamp01(value)) * 20f);
        }

        public void Play(AudioClip clip, float volume = 1f)
        {
            if (clip != null && uiSource != null) uiSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        public void PlayChange(AudioClip clip)
        {
            if (Time.unscaledTime < nextChangeAt) return;
            nextChangeAt = Time.unscaledTime + .055f;
            Play(clip, .7f);
        }
    }
}
