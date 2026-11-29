using System;
using UnityEngine;

namespace Raid
{
    internal static class SilentPlayerLaunch
    {
        // Leave mixer settings and the player's saved preferences intact for normal launches.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void ApplyLaunchOptions()
        {
            if (Array.Exists(Environment.GetCommandLineArgs(), arg =>
                string.Equals(arg, "-noaudio", StringComparison.OrdinalIgnoreCase)))
                AudioListener.volume = 0f;
        }
    }
}
