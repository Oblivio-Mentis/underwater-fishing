using System;
using System.Threading;
using UnityEngine;

namespace Raid.UI
{
    // Exposed mixer gains can jump between DSP blocks. Bridge only the boundary error
    // during a settings edit, leaving the waveform inside the block and the steady gain intact.
    [DisallowMultipleComponent, RequireComponent(typeof(AudioListener))]
    internal sealed class SettingsMixTransition : MonoBehaviour
    {
        readonly float[] last = new float[8], previous = new float[8];
        int edit, observedEdit, activeFrames, rampFrames, sampleRate, previousChannels;

        void Awake()
        {
            sampleRate = Math.Max(1, AudioSettings.outputSampleRate);
            rampFrames = Math.Max(2, sampleRate / 200);
        }

        public void GainChanged() => Interlocked.Increment(ref edit);

        void OnAudioFilterRead(float[] samples, int channels) => Process(samples, channels);

        internal void Process(float[] samples, int channels)
        {
            if (channels < 1 || channels > last.Length || samples.Length < channels * 2) return;
            int frames = samples.Length / channels;
            int version = Volatile.Read(ref edit);
            if (version != observedEdit)
            {
                observedEdit = version;
                activeFrames = sampleRate / 8;
            }

            if (activeFrames > 0 && previousChannels == channels)
            {
                int count = Math.Min(frames, rampFrames);
                for (int c = 0; c < channels; c++)
                {
                    float next = last[c] + (last[c] - previous[c]);
                    float correction = next - samples[c];
                    if (Math.Abs(correction) < .00025f) continue;
                    for (int i = 0; i < count; i++)
                    {
                        float t = (float)i / (count - 1);
                        samples[i * channels + c] += correction * (1f - t * t * (3f - 2f * t));
                    }
                }
            }
            activeFrames = Math.Max(0, activeFrames - frames);
            previousChannels = channels;
            Array.Copy(samples, samples.Length - channels * 2, previous, 0, channels);
            Array.Copy(samples, samples.Length - channels, last, 0, channels);
        }
    }
}
