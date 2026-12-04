using System;
using Raid.Voice;
using UnityEngine;

namespace Raid
{
    // Only decoded speech is scheduled. An orphaned source can finish at most one short, non-looping clip.
    [DisallowMultipleComponent, RequireComponent(typeof(AudioSource))]
    internal sealed class VoicePcmSource : MonoBehaviour
    {
        sealed class Slot
        {
            internal AudioSource source;
            internal AudioClip clip;
            internal AudioLowPassFilter filter;
            internal VoiceDirectionFilter direction;
            internal double until;
        }

        readonly Slot[] slots = new Slot[3];
        AudioSource settings;
        AudioLowPassFilter lowpass;
        WorldSoundBank acoustics;
        VoicePcm pcm;
        float[] samples;
        int rate;
        double nextDsp, lastRead;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        long scheduledFrames;
        internal string OutputMetrics()
        {
            int playing = 0, virtualized = 0, spatialized = 0;
            foreach (var slot in slots) {
                if (slot.source.spatialize) spatialized++;
                if (!slot.source.isPlaying) continue;
                playing++;
                if (slot.source.isVirtual) virtualized++;
            }
            return $"scheduledFrames={scheduledFrames} playingSlots={playing} virtualSlots={virtualized} hrtfSlots={spatialized}";
        }
#endif
        internal int BlockFrames => samples?.Length ?? 0;

        internal void Bind(VoicePcm buffer, int outputRate, WorldSoundBank spatialAcoustics = null)
        {
            settings = GetComponent<AudioSource>();
            settings.playOnAwake = false;
            lowpass = GetComponent<AudioLowPassFilter>();
            rate = outputRate;
            acoustics = spatialAcoustics;
            pcm = buffer;
            samples = new float[Math.Max(1, rate / 25)];
            for (int i = 0; i < slots.Length; i++)
            {
                var child = new GameObject("Voice PCM");
                child.transform.SetParent(transform, false);
                var source = child.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.rolloffMode = settings.rolloffMode;
                source.minDistance = settings.minDistance;
                source.maxDistance = settings.maxDistance;
                source.dopplerLevel = settings.dopplerLevel;
                source.spread = settings.spread;
                source.priority = settings.priority;
                var clip = AudioClip.Create("Decoded voice", samples.Length, 1, rate, false);
                source.outputAudioMixerGroup = settings.outputAudioMixerGroup;
                source.clip = clip;
                slots[i] = new Slot {
                    source = source, clip = clip,
                    filter = lowpass ? child.AddComponent<AudioLowPassFilter>() : null,
                    direction = acoustics ? child.AddComponent<VoiceDirectionFilter>() : null
                };
            }
        }

        void LateUpdate()
        {
            if (pcm == null) return;
            if (!settings || !settings.isActiveAndEnabled) { StopSlots(); pcm.Clear(); return; }
            double clock = AudioSettings.dspTime;
            double seconds = (double)samples.Length / rate;
            var response = acoustics
                ? VoiceDirectionFilter.Response(UI.UiRoot.Instance?.Audio?.HearingPoint, transform.position, acoustics)
                : default;
            foreach (var slot in slots)
            {
                var target = slot.source;
                if (target.spatialize != settings.spatialize)
                    target.spatialize = settings.spatialize;
                // The voice filter works on the left and right output of the spatializer.
                bool postEffects = !slot.direction && settings.spatializePostEffects;
                if (target.spatializePostEffects != postEffects) target.spatializePostEffects = postEffects;
                if (slot.direction)
                {
                    slot.direction.SetResponse(response, rate);
                    slot.direction.UpdateInterpolation(target);
                }
                target.volume = settings.volume;
                target.mute = settings.mute;
                target.spatialBlend = settings.spatialBlend;
                if (slot.filter && lowpass) {
                    slot.filter.cutoffFrequency = lowpass.cutoffFrequency;
                    slot.filter.lowpassResonanceQ = lowpass.lowpassResonanceQ;
                }
            }

            // Three reusable slots cover render-frame jitter. The mixer schedules their starts on its clock.
            foreach (var slot in slots)
            {
                if (nextDsp >= clock + seconds * 2) break;
                if (slot.until > clock) continue;
                int frames = pcm.TakeFrames(samples, nextDsp > clock || clock-lastRead >= seconds);
                if (frames == 0) break;
                lastRead = clock;
                if (!slot.clip.SetData(samples, 0)) { StopSlots(); pcm.Clear(); return; }
                double start = Math.Max(clock, nextDsp);
                slot.source.PlayScheduled(start);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                scheduledFrames += frames;
#endif
                nextDsp = start + (double)frames / rate;
                slot.until = start + seconds;
            }
        }

        void StopSlots()
        {
            foreach (var slot in slots)
            {
                if (slot == null) continue;
                if (slot.source) slot.source.Stop();
                slot.until = 0;
            }
            nextDsp = 0;
        }

        void OnDisable()
        {
            StopSlots();
            pcm?.Clear();
        }

        void OnDestroy()
        {
            StopSlots();
            foreach (var slot in slots)
            {
                if (slot == null) continue;
                if (slot.source) { slot.source.clip = null; Destroy(slot.source.gameObject); }
                if (slot.clip) Destroy(slot.clip);
            }
        }
    }
}
