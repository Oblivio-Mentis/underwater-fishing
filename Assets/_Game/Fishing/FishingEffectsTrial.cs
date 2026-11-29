#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;

namespace Raid
{
    internal sealed class FishingEffectsTrial : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-raid-vfx-effects");
            if(at>=0 && at+1<args.Length && args[at+1]=="off")
                new GameObject("Clean animation comparison").AddComponent<FishingEffectsTrial>();
        }

        float nextScan;
        void LateUpdate()
        {
            if(Time.unscaledTime<nextScan)return;
            nextScan=Time.unscaledTime+.12f;
            foreach(var particles in FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None))
                particles.forceRenderingOff=true;
            foreach(var wake in FindObjectsByType<TrailRenderer>(FindObjectsSortMode.None))
                wake.forceRenderingOff=true;
        }
    }
}
#endif
