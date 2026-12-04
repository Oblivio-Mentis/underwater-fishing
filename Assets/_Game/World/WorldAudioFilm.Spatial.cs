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

        Vector3 VerticalEye(bool wet, Vector3 direction)
        {
            var vessel = NereidVessel.Active.transform;
            if (wet) return vessel.TransformPoint(new Vector3(30, 2, 0));
            for (float y = 1.65f; y <= 8; y += 1)
            for (float z = -25; z < 22; z += 1)
            for (float x = -6; x <= 6; x += 2)
            {
                var a = vessel.TransformPoint(new Vector3(x, y, z));
                var b = a + direction * 3;
                if (WorldAcoustics.Wetness(a) < .01f && WorldAcoustics.Wetness(b) < .01f &&
                    !Physics.CheckSphere(a, .25f, 1, QueryTriggerInteraction.Ignore) &&
                    !Physics.CheckSphere(b, .25f, 1, QueryTriggerInteraction.Ignore) &&
                    !WorldAcoustics.Obstructed(a, b, spatialHits)) return a;
            }
            throw new InvalidOperationException("No clear dry vertical pair, direction=" + direction);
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
                while (!SpatialScope(UiRoot.Instance) || !(showcase = FindAnyObjectByType<WorldAudioShowcase>())) {
                    if (Time.realtimeSinceStartupAsDouble > timeout) throw new TimeoutException("Local world");
                    await Awaitable.NextFrameAsync();
                }
                var ui = UiRoot.Instance;
                ui.ShowPage(UiPage.None);
                var player = ui.Context.Player;
                var eye = player.GetComponentInChildren<Camera>().transform;
                Vector3 peerOrigin = default;
                if (peerMedium != null) {
                    bool settled = false;
                    while (!settled) {
                        if (Time.realtimeSinceStartupAsDouble > timeout || !SpatialScope(ui)) throw new TimeoutException("Replicated test pose");
                        if (File.Exists(PeerPoseFile)) {
                            peerOrigin = JsonUtility.FromJson<Vector3>(File.ReadAllText(PeerPoseFile));
                            settled = Vector3.Distance(eye.position, peerOrigin) < .05f;
                        }
                        await Awaitable.NextFrameAsync();
                    }
                }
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
                byte[] speech = null;
                if (peerSpeech)
                {
                    speech = File.ReadAllBytes(Path.Combine(folder, "speech.s16le"));
                    if (speech.Length < pcm.Length || speech.Length % pcm.Length != 0)
                        throw new InvalidDataException("Expected 48 kHz mono PCM16 in whole 20 ms frames.");
                }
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
                    if (peerSpeech && i == 0)
                    {
                        DiverMotor speaker = null;
                        foreach (var member in DiverMotor.VisibleCrew)
                            if (member && !member.IsOwner) speaker = member;
                        if (!speaker) throw new InvalidOperationException("Replicated speaker missing");
                        anchors[i].transform.SetParent(speaker.transform, false);
                    }
                    voices[i] = new VoicePlayback(anchors[i].transform, true, ui.audio.VoiceGroup, 3, 35);
                    parents[i] = anchors[i].GetComponentInChildren<AudioSource>();
                }
                var fullPacket = new byte[pcm.Length * 2];
                Buffer.BlockCopy(pcm, 0, fullPacket, 0, pcm.Length);
                Buffer.BlockCopy(pcm, 0, fullPacket, pcm.Length, pcm.Length);
                var pcmSlots = parents[0].GetComponentsInChildren<AudioSource>();
                File.WriteAllText(Path.Combine(folder, "device.txt"), Application.unityVersion + ", " +
                    AudioSettings.GetSpatializerPluginName() + ", stereo 48000 Hz, listener " + listener.name);
                using var raw = new BinaryWriter(File.Create(Path.Combine(folder, "mix.s16le")));
                using var log = File.CreateText(Path.Combine(folder, "windows.csv"));
                log.WriteLine("medium,path,pose,frame,start,frames,distance,angle,wall,listenerWet,sourceWet,gain,cutoff,spatial,virtual,underruns,renderUs,frameMs,listenerError,listenerAngle,activePool");
                var output = new byte[16384];
                for (int phase = 0; phase < 14; phase++) {
                    if (peerSpeech && phase != (peerMedium == "water" ? 1 : 0)) continue;
                    // On the independent client only the server moves the listener. Sweep a fixed
                    // source, then present both real game clips in front and behind that listener.
                    if (peerMedium != null && phase != 11 && phase != 12 &&
                        phase != (peerMedium == "water" ? 1 : 0) && phase != (peerMedium == "water" ? 3 : 2)) continue;
                    bool vertical = phase >= 6 && phase <= 9;
                    bool lobby = phase == 10;
                    bool gameClip = phase == 11 || phase == 12;
                    bool onset = phase == 13;
                    var eventId = phase == 11 ? WorldSound.PredatorCall : WorldSound.HarpoonWake;
                    var referenceClip = gameClip ? Resources.Load<WorldSoundBank>("WorldSoundBank").Find(eventId).clip : worldMarker;
                    bool wet = phase == 1 || phase == 3 || phase == 5 || phase == 7 || phase == 9 || phase == 12;
                    if (peerMedium != null) wet = peerMedium == "water";
                    bool sfx = phase == 2 || phase == 3 || phase == 8 || phase == 9 || gameClip;
                    bool wall = phase == 4, load = phase == 5;
                    var axis = NereidVessel.Active.transform.forward;
                    var origin = peerMedium == null ? ReferenceEye(wet, wall, out axis) : peerOrigin;
                    if (lobby || onset) {
                        voices[0].Dispose();
                        voices[0] = new VoicePlayback(anchors[0].transform, onset, ui.audio.VoiceGroup, 3, 35);
                        pcmSlots = anchors[0].GetComponentsInChildren<AudioSource>();
                        // Index 0 is the settings source; the remaining three play the scheduled clips.
                    }
                    ui.audio.mixer.SetFloat("EffectsVolume", sfx || load ? 0 : -80);
                    int poses = phase == 11 ? 11 : lobby || vertical || gameClip ? 2 : wall || load || onset ? 1 : 13;
                    for (int pose = 0; pose < poses; pose++) {
                        if (vertical) {
                            axis = pose == 0 ? Vector3.up : Vector3.down;
                            origin = VerticalEye(wet, axis);
                        }
                        var point = origin + axis * 3;
                        bool movingCall = phase == 11 && pose == 10;
                        bool verticalCall = phase == 11 && (pose == 8 || pose == 9);
                        if (verticalCall) point = origin + (pose == 8 ? Vector3.up : Vector3.down) * 3;
                        if (gameClip) pool.Silence();
                        int captureFrames = phase == 11 ? 105 : gameClip ? 30 : measure;
                        int sinceInjection = 0, firstSignal = -1;
                        float quietPeak = 0;
                        for (int frame = 0; frame < settle + captureFrames; frame++) {
                            if (!rendering || !SpatialScope(ui)) throw new InvalidOperationException("Lost local render scope");
                            if (peerMedium == null) player.Teleport(origin - Vector3.up * .6f);
                            float yaw = pose < 8 ? pose * 45 : pose == 10 ? (frame - settle) * 360f / measure :
                                pose == 11 && frame >= settle + measure / 2 ? 180 : 0;
                            Vector3 look = pose == 8 ? -Vector3.up : pose == 9 ? Vector3.up : Quaternion.AngleAxis(yaw, Vector3.up) * axis;
                            if (pose == 12) look = Quaternion.AngleAxis(-(frame-settle) * 360f / measure, Vector3.up) * axis;
                            if (vertical) look = NereidVessel.Active.transform.forward;
                            if (lobby || phase == 12) look = pose == 0 ? axis : -axis;
                            if (verticalCall) look = axis;
                            if (movingCall) {
                                float progress = Mathf.Clamp01((frame - settle) / (float)(captureFrames - 1));
                                point = origin + Quaternion.AngleAxis(Mathf.Lerp(-90f, 90f, progress), Vector3.up) * axis * 3;
                                look = axis;
                            }
                            player.LookAtConsole(origin + look * 5);
                            marker.transform.position = point;
                            if (gameClip) {
                                if (frame == 0) pool.Shot(eventId, point, follow: movingCall ? marker.transform : null);
                            } else if (sfx || load) pool.Loop(WorldSound.Winch, marker.transform, 1, worldMarker);
                            if (load && frame % 20 == 0) pool.Shot(WorldSound.PredatorBite, point);
                            int speakers = load ? 3 : sfx ? 0 : 1;
                            for (int i = 0; i < speakers; i++) {
                                if (peerSpeech && i == 0)
                                {
                                    if (Vector3.Distance(anchors[i].transform.position + Vector3.up * .6f, point) > .3f)
                                        throw new InvalidOperationException("Replicated speaker moved off the reference position");
                                    int segments = speech.Length / pcm.Length;
                                    int segment = (frame - settle) % segments;
                                    if (segment < 0) segment += segments;
                                    Buffer.BlockCopy(speech, segment * pcm.Length, pcm, 0, pcm.Length);
                                }
                                else anchors[i].transform.position = origin + Quaternion.AngleAxis(i * 90, Vector3.up) * axis * 3 - Vector3.up * .6f;
                                if (onset) {
                                    if (frame >= settle && (frame - settle) % 2 == 0) voices[i].WriteQaPcm(fullPacket);
                                } else if (vertical || lobby) {
                                    if (frame == 0) voices[i].WriteQaPcm(fullPacket);
                                    if (frame % 2 == 0) voices[i].WriteQaPcm(fullPacket);
                                } else voices[i].WriteQaPcm(pcm);
                                voices[i].Tick(null, player, 1, 1, Time.unscaledTimeAsDouble);
                            }
                            await Awaitable.EndOfFrameAsync();
                            if (!rendering || !SpatialScope(ui)) throw new InvalidOperationException("Lost local render scope");
                            AudioSource active = null;
                            foreach (var src in pooled) {
                                if (src.clip == referenceClip) active = src;
                                src.mute = !load && src.clip != referenceClip;
                            }
                            if (sfx && !active) throw new InvalidOperationException("Pool reference missing");
                            if (movingCall && Vector3.Distance(active.transform.position, point) > .02f)
                                throw new InvalidOperationException("Predator voice did not follow its moving source");
                            int n = AudioRenderer.GetSampleCountForCaptureFrame();
                            using var block = new NativeArray<float>(2 * n, Allocator.Temp);
                            long t = Stopwatch.GetTimestamp();
                            if (!AudioRenderer.Render(block)) throw new IOException("Failed stereo render");
                            double us = (Stopwatch.GetTimestamp() - t) * 1e6 / Stopwatch.Frequency;
                            if (onset) {
                                for (int j = 0; j < block.Length; j++) {
                                    float amplitude = Mathf.Abs(block[j]);
                                    if (frame >= 6 && frame < settle) quietPeak = Mathf.Max(quietPeak, amplitude);
                                    if (frame >= settle && firstSignal < 0 && amplitude > .0001f) firstSignal = sinceInjection + j / 2;
                                }
                                if (frame >= settle) sinceInjection += n;
                            }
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
                                    $"{(wet ? "water" : wall ? "dry-wall" : "dry")},{(onset ? "onset" : gameClip ? eventId.ToString() : lobby ? "lobby2d" : load ? "load" : sfx ? "sfx" : "pcm")},{(vertical ? 13 + pose : pose)},{frame-settle},{offset},{n},{Vector3.Distance(listener.position,point):F3},{Vector3.Angle(listener.forward,point-listener.position):F2},{WorldAcoustics.Obstructed(listener.position,point,spatialHits)},{WorldAcoustics.Wetness(listener.position):F2},{WorldAcoustics.Wetness(point):F2},{gain:F4},{cutoff:F0},{src.spatialize},{src.isVirtual},{voices[0].Underruns},{us:F2},{Time.unscaledDeltaTime*1000:F3},{Vector3.Distance(eye.position,listener.position):F3},{Quaternion.Angle(eye.rotation,listener.rotation):F3},{pool.ActiveCount}"));
                            }
                            await Awaitable.NextFrameAsync();
                        }
                        if (onset) {
                            if (quietPeak > .0001f || firstSignal < 0) throw new InvalidOperationException("No isolated PCM onset");
                            File.WriteAllText(Path.Combine(folder,"onset.txt"), FormattableString.Invariant($"rate={sampleRate} frames={firstSignal} quietPeak={quietPeak:R}"));
                            UnityEngine.Debug.Log("Spatial trial " + voices[0].OutputMetrics(listener));
                        }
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
