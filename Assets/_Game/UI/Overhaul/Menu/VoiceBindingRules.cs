using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Raid.UI
{
    internal static class VoiceBindingRules
    {
        const string Prefix = "<Keyboard>/";

        // Disabled maps and direct Keyboard.current readers still own these keys in other
        // game states. Keep them reserved in the lobby and menus as well.
        internal static string ReservedAction(string key) => key.ToLowerInvariant() switch
        {
            "w" or "a" or "s" or "d" or "space" or "leftctrl" or "rightctrl" or "leftshift" or "rightshift" or "c" => "движение",
            "v" => "сканирование воды",
            "b" => "гидрорывок",
            "f" => "спасение",
            "e" => "взаимодействие",
            "q" or "r" => "снаряжение",
            "g" or "h" or "j" or "k" => "Гоша и оборудование",
            "t" or "y" or "u" or "i" or "o" => "изобретения",
            "l" => "освещение",
            "x" or "f9" => "команды разработки",
            "0" or "1" or "2" or "3" or "4" or "5" or "6" or "7" or "8" or "9" => "выбор слота",
            "escape" or "tab" or "enter" or "numpadenter" or "backspace" or "delete" or
                "uparrow" or "downarrow" or "leftarrow" or "rightarrow" or "home" or "end" or
                "pageup" or "pagedown" => "навигация и управление оборудованием",
            "leftalt" or "rightalt" or "leftmeta" or "rightmeta" => "системные сочетания",
            _ => null
        };

        internal static string KeyName(string path) => path != null && path.Length > Prefix.Length &&
            path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? path.Substring(Prefix.Length) : null;

        internal static bool IsKeyboardKey(string key)
        {
            var layout = InputSystem.LoadLayout("Keyboard");
            if (layout == null || string.IsNullOrEmpty(key)) return false;
            foreach (var control in layout.controls)
                if (control.layout == "Key" && string.Equals(control.name.ToString(), key, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        internal static InputActionRebindingExtensions.RebindingOperation CreateRebind(InputAction talk,
            Func<string,string> conflictFor, Action<string> applied, Action<string,string> rejected)
        {
            string accepted = null;
            return talk.PerformInteractiveRebinding()
                .WithExpectedControlType<KeyControl>()
                .WithControlsHavingToMatchPath("<Keyboard>/*")
                .WithControlsExcluding("<Keyboard>/anyKey")
                .WithCancelingThrough("<Keyboard>/escape")
                // Every candidate must pass the game's checks. Disable Input System's default
                // 50 ms delayed auto-completion, which can accept a remaining synthetic control.
                .OnMatchWaitForAnother(0)
                .OnPotentialMatch(op => {
                    while (op.selectedControl != null)
                    {
                        var candidate = op.selectedControl;
                        if (candidate is KeyControl key && !key.synthetic)
                        {
                            string path = Prefix + key.name;
                            string conflict = conflictFor(path);
                            if (conflict == null)
                            {
                                accepted = path;
                                op.Complete();
                                return;
                            }
                            rejected?.Invoke(path,conflict);
                        }
                        op.RemoveCandidate(candidate);
                    }
                })
                .OnApplyBinding((_,_) => { if (accepted != null) applied?.Invoke(accepted); });
        }

        // Consult the resolved controls, including binding overrides and composite parts.
        // The caller refreshes this list only on a binding change or a rebind candidate.
        internal static string LiveAction(string path, InputAction talk, List<InputAction> enabled)
        {
            string key = KeyName(path);
            if (key == null) return null;
            enabled.Clear();
            InputSystem.ListEnabledActions(enabled);
            foreach (var action in enabled)
            {
                if (action == talk) continue;
                foreach (var control in action.controls)
                    if (control is KeyControl && string.Equals(control.name, key, StringComparison.OrdinalIgnoreCase))
                        return action.name;
            }
            return null;
        }
    }
}
