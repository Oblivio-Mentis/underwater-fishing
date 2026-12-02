using System;
using System.Threading;

namespace Raid.Voice
{
    // Unity's DSP requests small interleaved blocks. Standard device rates decode directly
    // into the device clock; only devices outside Steam's 11025..48000 range need conversion.
    public sealed class VoicePcm
    {
        public const int Rate = 24000;
        readonly float[] ring;
        readonly int outputRate, inputRate;
        readonly object sync = new object();
        int read, count, phase;
        float previous;
        bool primed;
        int audibleBlocks;
        public int Underruns { get; private set; }

        public VoicePcm(int outputRate = Rate, int inputRate = 0)
        {
            this.outputRate = outputRate;
            this.inputRate = inputRate > 0 ? inputRate : outputRate;
            ring = new float[outputRate / 5];
        }
        public bool TakeSignal() => Interlocked.Exchange(ref audibleBlocks, 0) != 0;
        public static float Sample(byte low, byte high) => (short)(low | (high << 8)) / 32768f;

        public void Clear()
        {
            lock (sync)
            {
                count = read = phase = 0;
                previous = 0;
                primed = false;
                Interlocked.Exchange(ref audibleBlocks, 0);
            }
        }

        public void Write(byte[] pcm, int bytes)
        {
            int samples = bytes / 2;
            if (samples == 0) return;
            lock (sync)
            {
                int produced = (int)(((long)samples * outputRate + phase) / inputRate);
                if (count + produced > ring.Length) { count = read = 0; primed = false; }
                int tail = (read + count) % ring.Length;
                // Keep the newest part of a decoder block following a long frame.
                int skip = Math.Max(0, produced - ring.Length);
                if (inputRate == outputRate)
                {
                    for (int i = skip; i < samples; i++)
                    {
                        ring[tail] = Sample(pcm[i * 2], pcm[i * 2 + 1]);
                        if (++tail == ring.Length) tail = 0;
                    }
                }
                else
                {
                    for (int i = 0; i < samples; i++)
                    {
                        float next = Sample(pcm[i * 2], pcm[i * 2 + 1]);
                        phase += outputRate;
                        while (phase >= inputRate)
                        {
                            phase -= inputRate;
                            if (skip > 0) { skip--; continue; }
                            ring[tail] = next + (previous - next) * phase / outputRate;
                            if (++tail == ring.Length) tail = 0;
                        }
                        previous = next;
                    }
                }
                count += Math.Min(produced, ring.Length);
            }
        }

        public void Read(float[] output) => TakeFrames(output);

        // A scheduled native clip can be shorter than its capacity. Never replay data from an older slice.
        public int TakeFrames(float[] output, bool allowShortStart = false)
        {
            lock (sync)
            {
                if (count == 0 || (!primed && !allowShortStart && count < outputRate / 32))
                {
                    if (primed && count == 0) { primed = false; Underruns++; }
                    Array.Clear(output, 0, output.Length);
                    return 0;
                }
                primed = true;
                int frames = Math.Min(output.Length, count);
                float energy = 0;
                for (int i = 0; i < frames; i++)
                {
                    float sample = ring[read];
                    if (++read == ring.Length) read = 0;
                    output[i] = sample;
                    energy += sample * sample;
                }
                Array.Clear(output, frames, output.Length - frames);
                count -= frames;
                if (frames < output.Length) { primed = false; Underruns++; }
                if (energy > .000016f * frames) Interlocked.Exchange(ref audibleBlocks, 1);
                return frames;
            }
        }
    }
}
