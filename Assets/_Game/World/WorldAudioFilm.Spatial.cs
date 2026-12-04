#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using Raid.Nereid;
using Raid.UI;
using Unity.Collections;
using UnityEngine;

namespace Raid
{
    internal sealed partial class WorldAudioFilm
    {
        const int SpatialFps = 50;
        readonly RaycastHit[] spatialHits = new RaycastHit[32];

        Vector3 ReferenceEye(bool water, bool wall, out Vector3 axis)
        {
            var vessel = NereidVessel.Active.transform;
            axis = vessel.forward;
            if (water) return vessel.TransformPoint(new Vector3(30, 2, 0));
            for (float z = -25; z < 22; z += 1)
            for (float x = -6; x <= 6; x += 1)
            {
                var a = vessel.TransformPoint(new Vector3(x, 1.65f, z));
                var b = a + axis * 3;
                if (WorldAcoustics.Wetness(a) < .01f && WorldAcoustics.Wetness(b) < .01f &&
                    !Physics.CheckSphere(a, .25f, 1, QueryTriggerInteraction.Ignore) &&
                    !Physics.CheckSphere(b, .25f, 1, QueryTriggerInteraction.Ignore) &&
                    WorldAcoustics.Obstructed(a, b, spatialHits) == wall) return a;
            }
            throw new InvalidOperationException("No dry 3 m reference, wall=" + wall);
        }

        async void MeasureSpatial()
        {
            const int settle = 28, measure = 50;
            var voices = new VoicePlayback[3];
            var anchors = new GameObject[3];
            bool complete = false;
            try
            {
                Directory.CreateDirectory(folder);
                double timeout = Time.realtimeSinceStartupAsDouble + 100;
                while (!LocalOnly(UiRoot.Instance) || !(showcase = FindAnyObjectByType<WorldAudioShowcase>())) {
                    if (Time.realtimeSinceStartupAsDouble > timeout) throw new TimeoutException("Local world");
                    await Awaitable.NextFrameAsync();
                }
                var ui = UiRoot.Instance;
                ui.ShowPage(UiPage.None);
                var player = ui.Context.Player;
                var eye = player.GetComponentInChildren<Camera>().transform;
                var listeners = FindObjectsByType<AudioListener>();
                if (listeners.Length != 1) throw new InvalidOperationException("Listener count " + listeners.Length);
                var listener = listeners[0].transform;
                var pool = showcase.GetComponent<WorldSoundPool>();
                var pooled = pool.GetComponentsInChildren<AudioSource>();
                showcase.SetFilmPose(false, true, 0, 0, 3);
                sampleRate = AudioSettings.outputSampleRate;
                if (sampleRate != 48000 || AudioSettings.GetConfiguration().speakerMode != AudioSpeakerMode.Stereo)
                    throw new InvalidOperationException("Expected 48 kHz stereo");
                previousRate = Time.captureFramerate;
                if (!AudioRenderer.Start()) throw new IOException("Offline renderer unavailable");
                rendering = true;
                Time.captureFramerate = SpatialFps;
                AudioListener.volume = 1;
                ui.audio.mixer.SetFloat("MusicVolume", -80);
                ui.audio.mixer.SetFloat("UiVolume", -80);
                var samples = new float[sampleRate / SpatialFps];
                var pcm = new byte[samples.Length * 2];
                uint seed = 41;
                for (int i = 0; i < samples.Length; i++) {
                    seed = unchecked(seed * 1664525u + 1013904223u);
                    short v = (short)(((int)(seed >> 16) - 32768) / 5);
                    samples[i] = v / 32768f;
                    pcm[i * 2] = (byte)v;
                    pcm[i * 2 + 1] = (byte)(v >> 8);
                }
                worldMarker = AudioClip.Create("Spatial trial reference", samples.Length, 1, sampleRate, false);
                worldMarker.SetData(samples, 0);
                marker = new GameObject("Pool reference");
                var parents = new AudioSource[3];
                for (int i = 0; i < 3; i++) {
                    anchors[i] = new GameObject("PCM reference " + i);
                    voices[i] = new VoicePlayback(anchors[i].transform, true, ui.audio.VoiceGroup, 3, 35);
                    parents[i] = anchors[i].GetComponentInChildren<AudioSource>();
                }
                var pcmSlots = parents[0].GetComponentsInChildren<AudioSource>();
                File.WriteAllText(Path.Combine(folder, "device.txt"), Application.unityVersion + ", " +
                    AudioSettings.GetSpatializerPluginName() + ", stereo 48000 Hz, listener " + listener.name);
                using var raw = new BinaryWriter(File.Create(Path.Combine(folder, "mix.s16le")));
                using var log = File.CreateText(Path.Combine(folder, "windows.csv"));
                log.WriteLine("medium,path,pose,frame,start,frames,distance,angle,wall,listenerWet,sourceWet,gain,cutoff,spatial,virtual,underruns,renderUs,frameMs,listenerError,listenerAngle,activePool");
                var output = new byte[16384];
                for (int phase = 0; phase < 6; phase++) {
                    bool wet = phase == 1 || phase == 3 || phase == 5;
                    bool sfx = phase == 2 || phase == 3;
                    bool wall = phase == 4, load = phase == 5;
                    var origin = ReferenceEye(wet, wall, out var axis);
                    var point = origin + axis * 3;
                    ui.audio.mixer.SetFloat("EffectsVolume", sfx || load ? 0 : -80);
                    int poses = wall || load ? 1 : 12;
                    for (int pose = 0; pose < poses; pose++)
                    for (int frame = 0; frame < settle + measure; frame++) {
                        if (!rendering || !LocalOnly(ui)) throw new InvalidOperationException("Lost local render scope");
                        player.Teleport(origin - Vector3.up * .6f);
                        float yaw = pose < 8 ? pose * 45 : pose == 10 ? (frame - settle) * 360f / measure :
                            pose == 11 && frame >= settle + measure / 2 ? 180 : 0;
                        Vector3 look = pose == 8 ? -Vector3.up : pose == 9 ? Vector3.up : Quaternion.AngleAxis(yaw, Vector3.up) * axis;
                        player.LookAtConsole(origin + look * 5);
                        marker.transform.position = point;
                        if (sfx || load) pool.Loop(WorldSound.Winch, marker.transform, 1, worldMarker);
                        if (load && frame % 20 == 0) pool.Shot(WorldSound.PredatorBite, point);
                        int speakers = load ? 3 : sfx ? 0 : 1;
                        for (int i = 0; i < speakers; i++) {
                            anchors[i].transform.position = origin + Quaternion.AngleAxis(i * 90, Vector3.up) * axis * 3 - Vector3.up * .6f;
                            voices[i].WriteQaPcm(pcm);
                            voices[i].Tick(null, player, 1, 1, Time.unscaledTimeAsDouble);
                        }
                        await Awaitable.EndOfFrameAsync();
                        if (!rendering || !LocalOnly(ui)) throw new InvalidOperationException("Lost local render scope");
                        AudioSource active = null;
                        foreach (var src in pooled) {
                            if (src.clip == worldMarker) active = src;
                            src.mute = !load && src.clip != worldMarker;
                        }
                        if (sfx && !active) throw new InvalidOperationException("Pool reference missing");
                        int n = AudioRenderer.GetSampleCountForCaptureFrame();
                        using var block = new NativeArray<float>(2 * n, Allocator.Temp);
                        long t = Stopwatch.GetTimestamp();
                        if (!AudioRenderer.Render(block)) throw new IOException("Failed stereo render");
                        double us = (Stopwatch.GetTimestamp() - t) * 1e6 / Stopwatch.Frequency;
                        if (frame >= settle && n > 0) {
                            long offset = raw.BaseStream.Position / 4;
                            for (int j = 0; j < block.Length; j++) {
                                short v = (short)(Mathf.Clamp(block[j], -1, 1) * 32767);
                                output[j*2] = (byte)v; output[j*2+1] = (byte)(v >> 8);
                            }
                            raw.Write(output, 0, block.Length * 2);
                            var src = sfx ? active : pcmSlots[1];
                            float gain = src.volume, cutoff = src.GetComponent<AudioLowPassFilter>().cutoffFrequency;
                            log.WriteLine(FormattableString.Invariant(
                                $"{(wet ? "water" : wall ? "dry-wall" : "dry")},{(load ? "load" : sfx ? "sfx" : "pcm")},{pose},{frame-settle},{offset},{n},{Vector3.Distance(listener.position,point):F3},{Vector3.Angle(listener.forward,point-listener.position):F2},{WorldAcoustics.Obstructed(listener.position,point,spatialHits)},{WorldAcoustics.Wetness(listener.position):F2},{WorldAcoustics.Wetness(point):F2},{gain:F4},{cutoff:F0},{src.spatialize},{src.isVirtual},{voices[0].Underruns},{us:F2},{Time.unscaledDeltaTime*1000:F3},{Vector3.Distance(eye.position,listener.position):F3},{Quaternion.Angle(eye.rotation,listener.rotation):F3},{pool.ActiveCount}"));
                        }
                        await Awaitable.NextFrameAsync();
                    }
                }
                complete = true;
            }
            catch (Exception e) { UnityEngine.Debug.LogException(e); }
            finally {
                foreach (var voice in voices) voice?.Dispose();
                foreach (var anchor in anchors) if (anchor) Destroy(anchor);
                End();
                Application.Quit(complete ? 0 : 1);
            }
        }
    }
}
#endif
