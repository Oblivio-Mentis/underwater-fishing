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
            internal double until;
        }

        readonly Slot[] slots = new Slot[3];
        AudioSource settings;
        AudioLowPassFilter lowpass;
        VoicePcm pcm;
        float[] samples;
        int rate;
        double nextDsp, lastRead;
        internal int BlockFrames => samples?.Length ?? 0;

        internal void Bind(VoicePcm buffer, int outputRate)
        {
            settings = GetComponent<AudioSource>();
            settings.playOnAwake = false;
            lowpass = GetComponent<AudioLowPassFilter>();
            rate = outputRate;
            pcm = buffer;
            samples = new float[Math.Max(1, rate / 25)];
            for (int i = 0; i < slots.Length; i++)
            {
                var child = new GameObject("Voice PCM");
                child.transform.SetParent(transform, false);
                var source = child.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                var clip = AudioClip.Create("Decoded voice", samples.Length, 1, rate, false);
                source.clip = clip;
                slots[i] = new Slot {
                    source = source, clip = clip,
                    filter = lowpass ? child.AddComponent<AudioLowPassFilter>() : null
                };
            }
        }

        void LateUpdate()
        {
            if (pcm == null) return;
            if (!settings || !settings.isActiveAndEnabled) { StopSlots(); pcm.Clear(); return; }
            double clock = AudioSettings.dspTime;
            double seconds = (double)samples.Length / rate;
            foreach (var slot in slots)
            {
                var target = slot.source;
                target.outputAudioMixerGroup = settings.outputAudioMixerGroup;
                target.volume = settings.volume;
                target.mute = settings.mute;
                target.spatialBlend = settings.spatialBlend;
                target.rolloffMode = settings.rolloffMode;
                target.minDistance = settings.minDistance;
                target.maxDistance = settings.maxDistance;
                target.dopplerLevel = settings.dopplerLevel;
                target.spread = settings.spread;
                target.priority = settings.priority;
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