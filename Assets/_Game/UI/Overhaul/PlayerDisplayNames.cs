using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Steamworks;
using UnityEngine;

namespace Raid.UI
{
    internal sealed class PlayerDisplayNames : MonoBehaviour
    {
        sealed class Entry
        {
            public string Raw, Display;
            public float Retry;
        }
        readonly Dictionary<ulong, Entry> names = new();
        Callback<PersonaStateChange_t> changes;
        bool Ready
        {
            get
            {
                var ctx = UiRoot.Instance?.Context;
                return ctx != null && ctx.Connected && ctx.Session.SteamMode &&
                       ctx.Session.lobby && ctx.Session.lobby.IsInitialized;
            }
        }

        internal string For(DiverMotor player)
        {
            string fallback = "Игрок " + (player.OwnerId + 1);
            ulong id = player.VoiceIdentity;
            if (id == 0 || !Ready) return fallback;
            changes ??= Callback<PersonaStateChange_t>.Create(change => names.Remove(change.m_ulSteamID));
            if (!names.TryGetValue(id, out var entry)) names[id] = entry = new Entry();
            if (entry.Display == null && Time.unscaledTime >= entry.Retry)
            {
                entry.Retry = Time.unscaledTime + 5;
                var member = new CSteamID(id);
                bool pending = !player.IsOwner && SteamFriends.RequestUserInformation(member, true);
                if (!pending)
                {
                    entry.Raw = player.IsOwner ? SteamFriends.GetPersonaName() : SteamFriends.GetFriendPersonaName(member);
                    var name = Clean(entry.Raw);
                    if (name != "[unknown]" && HasVisibleGlyph(name)) entry.Display = name;
                }
            }
            return entry.Display ?? fallback;
        }

        static bool HasVisibleGlyph(string name)
        {
            var font = UiKit.Font;
            for (int i = 0; i < name.Length; i++)
            {
                if (char.IsWhiteSpace(name[i])) continue;
                if (!font) return true;
                if (char.IsSurrogatePair(name,i))
                {
                    int scalar = char.ConvertToUtf32(name,i++);
                    if (font.HasCharacter(scalar) || font.fallbackFontAssetTable?.Exists(f => f && f.HasCharacter(scalar)) == true) return true;
                }
                else if (font.HasCharacter(name[i],true)) return true;
            }
            return false;
        }

        internal static string Clean(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var result = new StringBuilder();
            bool gap = false;
            var elements = StringInfo.GetTextElementEnumerator(raw);
            for (int count = 0; count < 60 && elements.MoveNext() && elements.ElementIndex < 256;)
            {
                string element = elements.GetTextElement();
                if (element.Length > 32) continue;
                if (char.IsControl(element[0]) || char.IsWhiteSpace(element[0])) { gap = result.Length > 0; continue; }
                if (char.GetUnicodeCategory(element, 0) == UnicodeCategory.Format) continue;
                if (gap)
                {
                    if (count + 1 >= 60) break;
                    result.Append(' ');
                    count++;
                }
                result.Append(element);
                gap = false;
                count++;
            }
            return result.ToString();
        }

        void Update() { if (changes != null && !Ready) ResetSession(); }
        void ResetSession() { changes?.Dispose(); changes = null; names.Clear(); }
        void OnDestroy() => ResetSession();
    }
}
