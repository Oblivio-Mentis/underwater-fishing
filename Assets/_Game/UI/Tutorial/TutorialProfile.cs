using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid.UI
{
    internal sealed class TutorialProfile
    {
        [Serializable] sealed class Reading
        {
            public string id;
            public float seconds;
        }
        [Serializable] sealed class Record
        {
            public bool enabled = true;
            public List<string> learned = new();
            public List<Reading> readingProgress = new();
        }

        readonly string key, preferenceKey;
        readonly Record record;
        bool dirty;
        float nextSave;
        public bool Enabled { get; private set; }

        static Record Load(string name)
        {
            if (!PlayerPrefs.HasKey(name)) return null;
            try { return JsonUtility.FromJson<Record>(PlayerPrefs.GetString(name)); }
            catch (ArgumentException) { return null; }
        }

        public TutorialProfile(string identity, string campaign = null)
        {
            preferenceKey = "RAID.Tutorial.Enabled." + identity;
            key = "RAID.Tutorial.v" + TeamProgress.CurrentTutorialVersion + "." + identity + "." + campaign;
            record = Load(key) ?? new Record();
            record.learned ??= new();
            record.readingProgress ??= new();
            Enabled = PlayerPrefs.HasKey(preferenceKey) ? PlayerPrefs.GetInt(preferenceKey) != 0 :
                Load("RAID.Tutorial.v1." + identity)?.enabled ?? true;
        }

        public bool Done(string id) => record.learned.Contains(id);
        public void Complete(string id)
        {
            if (Done(id)) return;
            record.learned.Add(id);
            record.readingProgress.RemoveAll(item => item.id == id);
            dirty = true;
        }

        public void ReadVisible(string id, float delta, float duration)
        {
            if (delta <= 0 || Done(id)) return;
            var progress = record.readingProgress.Find(item => item.id == id);
            if (progress == null) record.readingProgress.Add(progress = new Reading { id = id });
            progress.seconds += delta;
            dirty = true;
            if (progress.seconds >= duration) Complete(id);
        }

        public void SetEnabled(bool value)
        {
            Enabled = value;
            PlayerPrefs.SetInt(preferenceKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void Clear()
        {
            record.learned.Clear();
            record.readingProgress.Clear();
            dirty = true;
            Flush();
        }
        public void FlushIfDue()
        {
            if (dirty && Time.unscaledTime >= nextSave) Flush();
        }
        public void Flush()
        {
            if (!dirty) return;
            PlayerPrefs.SetString(key, JsonUtility.ToJson(record));
            PlayerPrefs.Save();
            nextSave = Time.unscaledTime + 1f;
            dirty = false;
        }
    }
}
