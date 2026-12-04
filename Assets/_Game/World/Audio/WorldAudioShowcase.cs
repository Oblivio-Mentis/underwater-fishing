#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace Raid
{
    // Enabled only by the explicit QA launch flag. Exercises panning without capturing a microphone.
    internal sealed class WorldAudioShowcase : MonoBehaviour
    {
        WorldSoundPool pool;
        AudioSource signal;
        AudioLowPassFilter filter;
        AudioClip chirp;
        bool play, orbit, spatial = true, submerged, occluded, film;
        float azimuth, elevation, radius = 4;
        float heading;

        internal void SetFilmPose(bool playing, bool use3D, float azimuth, float elevation,
            float range, bool water = false, bool door = false)
        {
            film = true;
            orbit = false;
            heading = 0;
            play = playing;
            spatial = use3D;
            this.azimuth = azimuth;
            this.elevation = Mathf.Clamp(elevation, -90, 90);
            radius = Mathf.Clamp(range, 1, 38);
            submerged = water;
            occluded = door;
        }

        internal void Bind(WorldSoundPool owner, WorldSoundBank bank)
        {
            pool = owner;
            var emitter = new GameObject("Synthetic audio reference");
            emitter.transform.SetParent(transform, false);
            signal = emitter.AddComponent<AudioSource>();
            signal.playOnAwake = false;
            signal.loop = true;
            signal.outputAudioMixerGroup = bank.effects;
            signal.volume = .3f;
            signal.rolloffMode = AudioRolloffMode.Linear;
            signal.minDistance = 2;
            signal.maxDistance = 35;
            signal.dopplerLevel = 0;
            filter = emitter.AddComponent<AudioLowPassFilter>();
            const int rate = 24000;
            var samples = new float[rate];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / rate;
                float phase = 2 * Mathf.PI * (310 * t + 1450 * t * t);
                float envelope = Mathf.Clamp01(t * 70) * Mathf.Clamp01((.55f - t) * 12);
                samples[i] = envelope * (.25f * Mathf.Sin(phase) + .1f * Mathf.Sin(phase * 3) + .06f * Mathf.Sin(phase * 7));
            }
            chirp = AudioClip.Create("AUDIO-01 synthetic sweep", samples.Length, 1, rate, false);
            chirp.SetData(samples, 0);
            signal.clip = chirp;
        }

        void Update()
        {
            var viewer = Camera.main;
            if (!viewer || !signal) return;
            if (orbit) heading = Mathf.Repeat(heading + Time.unscaledDeltaTime * 28, 360);
            var offset = Quaternion.Euler(-elevation, azimuth + heading, 0) * Vector3.forward;
            signal.transform.position = viewer.transform.TransformPoint(radius * offset);
            GameSpatialAudio.Apply(signal, spatial ? 1f : 0f);
            filter.enabled = spatial;
            filter.cutoffFrequency = WorldAcoustics.Cutoff(submerged ? 1 : 0, submerged ? 1 : 0,
                Mathf.InverseLerp(signal.minDistance, signal.maxDistance, radius), occluded);
            signal.volume = occluded && spatial ? .23f : .3f;
            if (play && !signal.isPlaying) signal.Play();
            if (!play && signal.isPlaying) signal.Stop();
        }

        void OnGUI()
        {
            if (film) return;
            GUILayout.BeginArea(new Rect(8, 8, 294, 360), GUI.skin.box);
            GUILayout.Label("AUDIO-01  /  synthetic reference");
            play = GUILayout.Toggle(play, "Play sweep");
            orbit = GUILayout.Toggle(orbit, "Orbit");
            spatial = GUILayout.Toggle(spatial, "3D panning");
            submerged = GUILayout.Toggle(submerged, "Water profile (off = interior)");
            occluded = GUILayout.Toggle(occluded, "Closed-door profile (off = open)");
            GUILayout.Label($"Azimuth {azimuth:0}°   Elevation {elevation:0}°");
            azimuth = GUILayout.HorizontalSlider(azimuth, -180, 180);
            elevation = GUILayout.HorizontalSlider(elevation, -90, 90);
            GUILayout.Label($"Distance {radius:0.0} m");
            radius = GUILayout.HorizontalSlider(radius, 1, 38);
            GUILayout.Label($"Active world emitters {pool.ActiveCount} / 12");
            GUILayout.EndArea();
        }

        void OnDestroy()
        {
            if (signal) signal.Stop();
            if (chirp) Destroy(chirp);
        }
    }
}
#endif
