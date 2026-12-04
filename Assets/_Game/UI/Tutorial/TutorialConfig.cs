using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid.UI
{
    [CreateAssetMenu(menuName = "RAID/UI/Tutorial settings")]
    public sealed class TutorialConfig : ScriptableObject
    {
        [Min(0)] public float firstHintDelay = 2.5f;
        [Min(0)] public float freeSwimDelay = 4;
        [Min(.5f)] public float informationSeconds = 4;
        [Range(.05f, 1)] public float fadeSeconds = .28f;
        [Min(.5f)] public float pulseSeconds = 1.8f;
        [Range(12, 56)] public float arrowSize = 26;
        [Range(12, 38)] public float textSize = 23;
        [Range(25, 160)] public float edgeInset = 64;
        [Serializable] public struct Entry
        {
            public string id;
            [TextArea(1,3)] public string text;
            [Tooltip("0 uses the scenario duration.")] [Min(0)] public float duration;
        }
        public Entry[] hints = Array.Empty<Entry>();
        readonly Dictionary<string, Entry> byId = new(StringComparer.Ordinal);
        void OnEnable() => Reindex();
        void OnValidate() => Reindex();
        void Reindex()
        {
            byId.Clear();
            if (hints == null) return;
            foreach (var e in hints)
                if (!string.IsNullOrEmpty(e.id)) byId[e.id] = e;
        }
        internal bool Lookup(string id, out Entry entry) => byId.TryGetValue(id, out entry);
    }
}
