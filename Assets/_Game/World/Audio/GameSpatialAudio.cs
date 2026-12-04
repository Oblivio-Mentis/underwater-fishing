using System;
using UnityEngine;
using ValveAudio = SteamAudio;

namespace Raid
{
    // Only the built-in HRTF and Unity spatializer are needed for direct sound.
    // Unity supplies the source/listener matrices and existing distance curve to each DSP instance.
    internal sealed class GameSpatialAudio : MonoBehaviour
    {
        internal static bool Available { get; private set; }
        IntPtr context;
        bool initialized;
        int rate, block;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Available = false;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            if (IntPtr.Size != 8) return;
            var owner = new GameObject("Game spatial audio");
            DontDestroyOnLoad(owner);
            owner.AddComponent<GameSpatialAudio>();
#endif
        }

        internal static void Apply(AudioSource source, float spatialBlend, bool beforeFilters = false)
        {
            bool hrtf = Available && spatialBlend > 0;
            if (source.spatialBlend != spatialBlend) source.spatialBlend = spatialBlend;
            bool afterFilters = hrtf && !beforeFilters;
            if (source.spatializePostEffects != afterFilters) source.spatializePostEffects = afterFilters;
            if (source.spatialize != hrtf) source.spatialize = hrtf;
        }

        void OnEnable()
        {
            AudioSettings.OnAudioConfigurationChanged += Configure;
            Configure(false);
        }

        void Configure(bool deviceChanged)
        {
            Available = false;
            if (AudioSettings.GetSpatializerPluginName() != "Steam Audio Spatializer" ||
                AudioSettings.GetConfiguration().speakerMode != AudioSpeakerMode.Stereo) return;
            int sampleRate = AudioSettings.outputSampleRate;
            AudioSettings.GetDSPBufferSize(out int frameSize, out _);
            if (sampleRate <= 0 || frameSize <= 0) return;
            if (initialized && sampleRate == rate && frameSize == block) {
                Available = true;
                return;
            }

            IntPtr hrtf = IntPtr.Zero;
            try {
                if (context == IntPtr.Zero) {
                    var config = new ValveAudio.ContextSettings {
                        version = ValveAudio.Constants.kVersion, simdLevel = ValveAudio.SIMDLevel.AVX2
                    };
                    Check(ValveAudio.API.iplContextCreate(ref config, out context));
                }
                var audio = new ValveAudio.AudioSettings { samplingRate = sampleRate, frameSize = frameSize };
                var settings = new ValveAudio.HRTFSettings { volume = 1 };
                Check(ValveAudio.API.iplHRTFCreate(context, ref audio, ref settings, out hrtf));
                if (!initialized) {
                    ValveAudio.API.iplUnityInitialize(context);
                    initialized = true;
                }
                ValveAudio.API.iplUnitySetHRTF(hrtf);
                rate = sampleRate;
                block = frameSize;
                Available = true;
                Debug.Log($"Steam Audio direct HRTF 4.8.1 · stereo {rate} Hz / {block}");
            }
            catch (Exception e) {
                Debug.LogWarning("Using Unity 3D audio: " + e.Message);
            }
            finally {
                if (hrtf != IntPtr.Zero) ValveAudio.API.iplHRTFRelease(ref hrtf);
            }
        }

        static void Check(ValveAudio.Error result)
        {
            if (result != ValveAudio.Error.Success) throw new InvalidOperationException(result.ToString());
        }

        void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= Configure;
            Available = false;
            if (initialized) ValveAudio.API.iplUnityTerminate();
            initialized = false;
            if (context != IntPtr.Zero) ValveAudio.API.iplContextRelease(ref context);
        }
    }
}
