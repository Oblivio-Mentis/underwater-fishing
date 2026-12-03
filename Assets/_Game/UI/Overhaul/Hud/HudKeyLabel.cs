using System;
using UnityEngine.InputSystem;

namespace Raid.UI
{
    internal static class HudKeyLabel
    {
        internal static string For(InputAction action, string fallback)
        {
            if (action == null || action.bindings.Count == 0) return fallback;
            return FromPath(action.bindings[0].effectivePath);
        }

        internal static string FromPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "—";
            if (path.Equals("<Mouse>/leftButton", StringComparison.OrdinalIgnoreCase)) return "ЛКМ";
            if (path.Equals("<Mouse>/rightButton", StringComparison.OrdinalIgnoreCase)) return "ПКМ";
            if (path.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase))
                return path.Substring(11).ToUpperInvariant();
            return InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
        }
    }
}
