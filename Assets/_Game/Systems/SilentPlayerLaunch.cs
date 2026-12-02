using System;
using UnityEngine;

namespace Raid
{
    internal static class SilentPlayerLaunch
    {
        internal static readonly bool Requested = Array.Exists(Environment.GetCommandLineArgs(), arg =>
            string.Equals(arg, "-noaudio", StringComparison.OrdinalIgnoreCase));
        // Leave mixer settings and the player's saved preferences intact for normal launches.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void ApplyLaunchOptions()
        {
            if (Requested)
                AudioListener.volume = 0f;
        }
    }
}
