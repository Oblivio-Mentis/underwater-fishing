using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid.UI
{
    // One small preference record per local player. The campaign save belongs to the host.
    internal sealed class TutorialProfile
    {
        [Serializable] sealed class Record
        {
            public bool enabled = true;
            public string[] learned = Array.Empty<string>();
            public long lastCatch, lastCargo;
            public int exampleQuantity = 5, lanternQuantity;
            public string examplePage;
        }
        readonly string key, preferenceKey;
        readonly HashSet<string> learned = new(StringComparer.Ordinal);
        bool dirty;
        public bool Enabled { get; private set; }
        public long LastCatch { get; private set; }
        public int ExampleQuantity { get; private set; }
        public int LanternQuantity { get; private set; }
        public string ExamplePage { get; private set; }
        public long LastCargo { get; private set; }
        public TutorialProfile(string identity,string campaign=null)
        {
            preferenceKey = "RAID.Tutorial.v1." + identity;
            key = string.IsNullOrEmpty(campaign) ? preferenceKey : preferenceKey + "." + campaign;
            Record record = null;
            try { if (PlayerPrefs.HasKey(key)) record = JsonUtility.FromJson<Record>(PlayerPrefs.GetString(key)); }
            catch (ArgumentException) { Debug.LogWarning("Cannot read saved tutorial progress."); }
            Enabled = record?.enabled ?? true;
            if (key!=preferenceKey && PlayerPrefs.HasKey(preferenceKey))
            {
                try { Enabled = JsonUtility.FromJson<Record>(PlayerPrefs.GetString(preferenceKey))?.enabled ?? true; }
                catch (ArgumentException) { }
            }
            ExampleQuantity = Mathf.Clamp(record?.exampleQuantity ?? 5,0,25);
            LanternQuantity = Mathf.Clamp(record?.lanternQuantity ?? 0,0,15);
            ExamplePage = record?.examplePage;
            LastCatch = record?.lastCatch ?? 0;
            LastCargo = record?.lastCargo ?? 0;
            if (record?.learned != null) learned.UnionWith(record.learned);
        }
        public bool Done(string id) => learned.Contains(id);
        public void Complete(string id) { dirty |= learned.Add(id); }
        public void SetEnabled(bool value)
        {
            if (Enabled==value) return;
            Enabled=value;
            if (key!=preferenceKey)
            {
                var defaults=new TutorialProfile(preferenceKey.Substring("RAID.Tutorial.v1.".Length));
                defaults.SetEnabled(value);
            }
            dirty=true;
            Flush();
        }
        public void RememberCatch(long id) { dirty |= LastCatch != id; LastCatch = id; }
        public void RememberCargo(long id) { dirty |= LastCargo != id; LastCargo = id; }
        public void RememberExample(int count) { dirty |= ExampleQuantity != count; ExampleQuantity=count; }
        public void RememberLantern(int count) { dirty |= LanternQuantity != count; LanternQuantity=count; }
        public void RememberPage(string species) { dirty |= ExamplePage != species; ExamplePage=species; }
        public void Clear() { learned.Clear(); ExampleQuantity=5; LanternQuantity=0; ExamplePage=null; LastCatch = LastCargo = 0; dirty = true; Flush(); }
        public void Flush()
        {
            if (!dirty) return;
            var ids = new string[learned.Count];
            learned.CopyTo(ids);
            Array.Sort(ids, StringComparer.Ordinal);
            PlayerPrefs.SetString(key, JsonUtility.ToJson(new Record { enabled = Enabled, learned = ids, lastCatch = LastCatch, lastCargo = LastCargo, exampleQuantity = ExampleQuantity, lanternQuantity=LanternQuantity, examplePage=ExamplePage }));
            PlayerPrefs.Save();
            dirty = false;
        }
    }
}
