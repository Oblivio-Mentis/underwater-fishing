using System;
using UnityEngine.InputSystem;
using Key = Raid.UI.HudInputGlyph.Control;

namespace Raid.UI
{
    internal static class HudKeyLabel
    {
        internal static string For(InputAction action, string fallback)
        {
            if (action == null || action.bindings.Count == 0) return fallback;
            return FromPath(action.bindings[0].effectivePath);
        }

        internal static Key MouseControl(string path)
        {
            const StringComparison ignoreCase = StringComparison.OrdinalIgnoreCase;
            if (string.Equals(path, "<Mouse>/leftButton", ignoreCase)) return Key.Left;
            if (string.Equals(path, "<Mouse>/rightButton", ignoreCase)) return Key.Right;
            if (string.Equals(path, "<Mouse>/middleButton", ignoreCase)) return Key.Middle;
            if (string.Equals(path, "<Mouse>/backButton", ignoreCase)) return Key.Back;
            if (string.Equals(path, "<Mouse>/forwardButton", ignoreCase)) return Key.Forward;
            if (string.Equals(path, "<Mouse>/scroll", ignoreCase) || path?.StartsWith("<Mouse>/scroll/", ignoreCase) == true)
                return Key.Wheel;
            return Key.None;
        }

        internal static string Name(Key key) => key switch
        {
            Key.Left or Key.LiftLeft => "ЛКМ", Key.Right => "ПКМ", Key.Middle => "СКМ",
            Key.Wheel => "Колесо", Key.Back => "М4", Key.Forward => "М5",
            Key.One => "1", Key.None => "", _ => key.ToString()
        };

        internal static string FromPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "—";
            var mouse = MouseControl(path);
            if (mouse != Key.None) return Name(mouse);
            if (path.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase))
                return path.Substring(11).ToUpperInvariant();
            return InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
        }
    }
}
