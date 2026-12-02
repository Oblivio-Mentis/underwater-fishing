#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using Raid.Nereid;
using Raid.UI;
using UnityEngine;

namespace Raid
{
    internal sealed partial class WorldAudioFilm
    {
        VoicePlayback sceneVoice;
        GameObject marker;
        AudioClip worldMarker;
        WorldSoundPool worldPool;
        Transform cameraEye;
        StreamWriter measurements;
        byte[] voiceTone;

        void BeginSceneFilm(UiRoot ui)
        {
            if (!NereidAirlock.Active) throw new InvalidOperationException("Scene airlock missing");
            if (sampleRate != 48000) throw new InvalidOperationException("Scene reference requires 48 kHz");
            cameraEye = ui.Context.Player.GetComponentInChildren<Camera>().transform;
            worldPool = showcase.GetComponent<WorldSoundPool>();
            marker = new GameObject("Offline scene measurement position");
            sceneVoice = new VoicePlayback(marker.transform, true, ui.audio.VoiceGroup, 3, 35);
            voiceTone = new byte[sampleRate/Fps*2];
            for (int i = 0; i < voiceTone.Length/2; i++) {
                short value = (short)(5400 * Math.Sin(2 * Math.PI * 440 * i / sampleRate));
                voiceTone[i*2] = (byte)value;
                voiceTone[i*2+1] = (byte)(value >> 8);
            }
            // Stable low and high markers expose relative attenuation through the actual pooled SFX path.
            var signal = new float[sampleRate];
            for (int i = 0; i < signal.Length; i++) {
                float phase = 2 * Mathf.PI * i / sampleRate;
                signal[i] = .13f * (Mathf.Sin(600 * phase) + Mathf.Sin(6000 * phase));
            }
            worldMarker = AudioClip.Create("Offline two-tone acoustic reference", signal.Length, 1, sampleRate, false);
            worldMarker.SetData(signal, 0);
            measurements = File.CreateText(Path.Combine(folder, "scene-acoustics.tsv"));
            measurements.WriteLine("frame\tpath\tdistance_m\tlistener_wet\tsource_wet\tpool_cutoff_hz\tpool_gain");
            showcase.SetFilmPose(false, true, 0, 0, 3);
        }

        void UpdateSceneFilm(UiRoot ui)
        {
            var player = ui.Context.Player;
            if (frames < Fps*10) {
                int phase = frames/(2*Fps);
                float distance = phase < 2 ? 3 : phase == 2 ? 16 : phase == 3 ? 30 : 40;
                Vector3 direction = phase == 0 ? -cameraEye.right : phase == 1 ? cameraEye.right : cameraEye.forward;
                marker.transform.position = cameraEye.position + distance*direction - Vector3.up*.6f;
                sceneVoice.WriteQaPcm(voiceTone);
                // No packets are enqueued, so Tick only exercises the ordinary acoustics and speaking state.
                sceneVoice.Tick(null, player, 1, 1, Time.unscaledTimeAsDouble);
                return;
            }
            if (sceneVoice != null) {
                sceneVoice.Dispose();
                sceneVoice = null;
            }

            var airlock = NereidAirlock.Active.transform;
            // Keep the eye on the chamber side. Control and sea-side positions are equidistant.
            Vector3 eye = airlock.TransformPoint(new Vector3(7.35f, 1.65f, .20f));
            var clearPosition = new Vector3(7.35f, 1.65f, 2.80f);
            var barrierPosition = new Vector3(9.95f, 1.65f, .20f);
            bool barrier = frames >= Fps*13 && frames < Fps*17;
            marker.transform.position = airlock.TransformPoint(barrier ? barrierPosition : clearPosition);
            player.Teleport(eye - Vector3.up*.6f);
            player.LookAtConsole(marker.transform.position);
            worldPool.Loop(WorldSound.Winch, marker.transform, 1, worldMarker);
        }

        void WriteSceneSample()
        {
            bool world = frames >= Fps*10;
            Vector3 point = marker.transform.position + (world ? Vector3.zero : Vector3.up*.6f);
            var eye = cameraEye.position;
            float gain = -1, cutoff = -1;
            if (world) worldPool.ReadEmitter(WorldSound.Winch, out gain, out cutoff);
            string path = world ? "pool" : "voice";
            measurements.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0}\t{1}\t{2:F3}\t{3:F3}\t{4:F3}\t{5:F1}\t{6:F5}", frames, path,
                Vector3.Distance(eye,point), WorldAcoustics.Wetness(eye), WorldAcoustics.Wetness(point),
                cutoff, gain));
        }

        void EndSceneFilm()
        {
            sceneVoice?.Dispose();
            sceneVoice = null;
            measurements?.Dispose();
            measurements = null;
            if (marker) Destroy(marker);
            if (worldMarker) Destroy(worldMarker);
        }
    }
}
#endif
