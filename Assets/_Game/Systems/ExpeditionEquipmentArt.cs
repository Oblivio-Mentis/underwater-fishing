using UnityEngine;

namespace Raid
{
    [CreateAssetMenu(menuName="RAID/Equipment art")]
    public sealed class ExpeditionEquipmentArt : ScriptableObject
    {
        [System.Serializable]
        public sealed class Model
        {
            public string id;
            [Tooltip("Installed size relative to the workshop master. Placement and water ports use this scale.")]
            [Min(.1f)] public float deployedScale = 1;
            [Tooltip("Size of the folded item in the operator's hands.")]
            [Min(.1f)] public float handheldScale = 1;
            public Mesh body, movablePart, signal, eelCaptive;
            internal Mesh[] Parts()=>new[]{body,movablePart,signal,eelCaptive};
        }

        public Material[] materials;
        public Model[] models;
        static ExpeditionEquipmentArt current;
        internal static ExpeditionEquipmentArt Current=>current?current:current=Resources.Load<ExpeditionEquipmentArt>("ExpeditionEquipment");
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()=>current=null;

        System.Collections.Generic.Dictionary<string,Model> byId;
        void OnValidate() => byId = null;
        internal static float Size(string kind, bool handheld = false)
        {
            var art = Current;
            if (!art || string.IsNullOrEmpty(kind) || art.models == null) return 1;
            if (art.byId == null)
            {
                art.byId = new System.Collections.Generic.Dictionary<string,Model>();
                foreach (var entry in art.models)
                    if (entry != null && !string.IsNullOrEmpty(entry.id)) art.byId[entry.id] = entry;
            }
            if (!art.byId.TryGetValue(kind, out var model)) return 1;
            float scale = handheld ? model.handheldScale : model.deployedScale;
            return scale > 0 ? scale : 1;
        }

        internal Mesh[] Find(string id)
        {
            if(models!=null)
                foreach(var entry in models)
                    if(entry!=null && entry.id==id && entry.body && entry.movablePart && entry.signal)
                        return entry.Parts();
            return null;
        }
    }
}
