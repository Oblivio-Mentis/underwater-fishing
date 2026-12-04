using UnityEngine;

namespace Raid
{
    // Crew and creature voices retain their direct sound throughout a full turn.
    // Gentle changes in tone distinguish directions on the median plane.
    internal sealed class VoiceDirectionFilter : MonoBehaviour
    {
        volatile float left = 1f, right = 1f, body, detail, lowPole, highPole;
        readonly float[] low = new float[2], high = new float[2];
        float currentLeft = 1f, currentRight = 1f, currentBody, currentDetail;
        int configuredRate;
        bool interpolated;

        internal void UpdateInterpolation(AudioSource source)
        {
            if (!source.spatialize) interpolated = false;
            else if (!interpolated)
                // Steam Audio Unity 4.8.1: HRTF_INTERPOLATION = 7, Bilinear = 1.
                interpolated = source.SetSpatializerFloat(7, 1f);
        }

        void OnDisable() => interpolated = false;

        internal void SetResponse(Vector4 gains, int rate)
        {
            if (configuredRate != rate)
            {
                lowPole = 1f - Mathf.Exp(-2f * Mathf.PI * 650f / rate);
                highPole = 1f - Mathf.Exp(-2f * Mathf.PI * 2500f / rate);
                configuredRate = rate;
            }
            left = gains.x;
            right = gains.y;
            body = gains.z;
            detail = gains.w;
        }

        internal static Vector4 Response(Transform ear, Vector3 position, WorldSoundBank bank)
        {
            Vector3 local = ear ? ear.InverseTransformDirection(position - ear.position) : Vector3.zero;
            Vector3 direction = local / Mathf.Sqrt(Mathf.Max(.16f, local.sqrMagnitude));
            float side = direction.x;
            float rear = Mathf.Max(0f, -direction.z);
            // Keep the near ear intact. A source on the median plane reaches both ears.
            float left = Mathf.Pow(10f, -Mathf.Max(0f, side) * bank.voiceEarContrastDb / 20f);
            float right = Mathf.Pow(10f, -Mathf.Max(0f, -side) * bank.voiceEarContrastDb / 20f);
            float bodyDb = bank.voiceRearPresenceDb * rear + bank.voiceElevationColourDb * Mathf.Max(0f, -direction.y);
            float body = Mathf.Pow(10f, Mathf.Min(5f, bodyDb) / 20f) - 1f;
            float detail = Mathf.Pow(10f, bank.voiceElevationColourDb * Mathf.Max(0f, direction.y) / 20f) - 1f;
            return new Vector4(left, right, body, detail);
        }

        void OnAudioFilterRead(float[] samples, int channels)
        {
            if (channels < 1 || channels > 2 || samples.Length < channels) return;
            float frames = samples.Length / channels;
            float nextLeft = left, nextRight = right, nextBody = body, nextDetail = detail;
            float dl = (nextLeft - currentLeft) / frames, dr = (nextRight - currentRight) / frames;
            float db = (nextBody - currentBody) / frames, dt = (nextDetail - currentDetail) / frames;
            float lp = lowPole, hp = highPole;
            for (int i = 0; i < samples.Length; i += channels)
            {
                currentLeft += dl;
                currentRight += dr;
                currentBody += db;
                currentDetail += dt;
                for (int c = 0; c < channels; c++)
                {
                    float s = samples[i+c];
                    low[c] += lp * (s - low[c]);
                    high[c] += hp * (s - high[c]);
                    float coloured = s + currentBody * (high[c] - low[c]) + currentDetail * (s - high[c]);
                    samples[i+c] = channels == 1 ? coloured : coloured * (c == 0 ? currentLeft : currentRight);
                }
            }
            currentLeft = nextLeft;
            currentRight = nextRight;
            currentBody = nextBody;
            currentDetail = nextDetail;
        }
    }
}
