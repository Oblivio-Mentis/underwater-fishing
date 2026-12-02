using System;
using System.Threading;
using Raid.Voice;
using UnityEngine;

namespace Raid
{
    [DisallowMultipleComponent, RequireComponent(typeof(AudioSource))]
    internal sealed class VoicePcmSource : MonoBehaviour
    {
        AudioSource source;
        AudioClip carrier;
        VoicePcm pcm;
        int largestBlock;
        internal int MaxCallbackFrames => Volatile.Read(ref largestBlock);

        internal void Bind(VoicePcm buffer, int rate)
        {
            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            // A short resident mono loop establishes the source's native channel format.
            // Steam speech comes exclusively from the bounded ring, once per DSP block.
            const int size = 1024;
            var samples = new float[size];
            for (int i = 0; i < size; i++) samples[i] = .5f;
            carrier = AudioClip.Create("Voice DSP carrier", size, 1, rate, false);
            carrier.SetData(samples, 0);
            Volatile.Write(ref pcm, buffer);
            source.clip = carrier;
            source.loop = true;
            source.Play();
        }

        void OnAudioFilterRead(float[] block, int channels)
        {
            var buffer = Volatile.Read(ref pcm);
            if (buffer == null || channels < 1) { Array.Clear(block, 0, block.Length); return; }
            int frames = block.Length / channels;
            if (frames > largestBlock) Volatile.Write(ref largestBlock, frames);
            buffer.Read(block, channels, true);
        }
        void OnDisable()
        {
            if (source) source.Stop();
            Volatile.Write(ref pcm, null);
        }
        void OnDestroy()
        {
            if (source && source.clip == carrier) source.clip = null;
            if (carrier) Destroy(carrier);
        }
    }
}
