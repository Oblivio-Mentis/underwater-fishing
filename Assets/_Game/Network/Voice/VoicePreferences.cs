using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    // One bounded local record; display names and temporary FishNet connection ids never become keys.
    [Serializable]
    internal sealed class VoicePreferences
    {
        [Serializable] internal sealed class Entry { public string id; public float gain=1; public bool muted; }
        const string Key="RAID.voice.peers.v1";
        public List<Entry> entries=new List<Entry>();
        [NonSerialized] Dictionary<string,float> preview;
        [NonSerialized] string storeKey = Key;
        public bool HasPreview => preview != null && preview.Count != 0;
        public static VoicePreferences Load() => Load(Key);
        internal static VoicePreferences Load(string storageKey)
        {
            var json=PlayerPrefs.GetString(storageKey,"");
            if(json.Length>0 && json.Length<=16000)
            {
                try {
                    var value=JsonUtility.FromJson<VoicePreferences>(json);
                    if(value?.entries!=null && value.entries.Count<=64){
                        value.entries.RemoveAll(e=>e==null || !ulong.TryParse(e.id,out _) || float.IsNaN(e.gain));
                        foreach(var e in value.entries)e.gain=Mathf.Clamp01(e.gain);
                        value.storeKey=storageKey;
                        return value;
                    }
                } catch(ArgumentException) { }
            }
            return new VoicePreferences { storeKey = storageKey };
        }
        public Entry Find(string id)
        {
            foreach(var entry in entries)if(entry.id==id)return entry;
            return null;
        }
        public float Gain(string id) => preview != null && preview.TryGetValue(id,out var gain) ? gain : Find(id)?.gain ?? 1f;
        public float PreviewGain(string id,float gain)
        {
            float saved=Find(id)?.gain ?? 1f;
            gain=Mathf.Clamp01(gain);
            if(gain==saved) preview?.Remove(id);
            else (preview ??= new Dictionary<string,float>())[id]=gain;
            return gain;
        }
        public void SaveMute(string id,bool muted) => Save(id,Find(id)?.gain ?? 1f,muted,storeKey);
        public void FinishPreview(bool commit)
        {
            if(!HasPreview)return;
            if(commit)
            {
                foreach(var edit in preview) Store(edit.Key,edit.Value,Find(edit.Key)?.muted ?? false);
                PlayerPrefs.SetString(storeKey,JsonUtility.ToJson(this));
            }
            preview.Clear();
        }
        public void Save(string id,float gain,bool muted) => Save(id,gain,muted,storeKey);
        internal void Save(string id,float gain,bool muted,string storageKey)
        {
            Store(id,gain,muted);
            PlayerPrefs.SetString(storageKey,JsonUtility.ToJson(this));
        }
        void Store(string id,float gain,bool muted)
        {
            var entry=Find(id);
            if(entry!=null)entries.Remove(entry);
            else entry=new Entry{id=id};
            entry.gain=Mathf.Clamp01(gain);entry.muted=muted;
            if(entry.gain!=1 || muted)entries.Add(entry);
            if(entries.Count>64)entries.RemoveAt(0);
        }
    }
}
