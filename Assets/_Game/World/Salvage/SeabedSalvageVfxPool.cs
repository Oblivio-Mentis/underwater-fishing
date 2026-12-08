using UnityEngine;

namespace Raid.World
{
    public sealed class SeabedSalvageVfxPool : MonoBehaviour
    {
        struct Slot
        {
            public GameObject root;
            public ParticleSystem[] systems;
            public float until;
        }

        static SeabedSalvageVfxPool instance;
        readonly Slot[] slots = new Slot[8];

        internal static void Play(Vector3 ground, Quaternion rotation, SeabedSalvageResource resource, float scale)
        {
            if (!instance)
            {
                var root = new GameObject("Seabed collection VFX");
                instance = root.AddComponent<SeabedSalvageVfxPool>();
            }
            instance.PlayInstance(ground, rotation, resource, scale);
        }

        internal static void Tick()
        {
            if (!instance) return;
            for (int i = 0; i < instance.slots.Length; i++)
            {
                var slot = instance.slots[i];
                if (!slot.root || slot.until <= 0 || Time.unscaledTime < slot.until) continue;
                foreach (var system in slot.systems) system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                slot.until = 0;
                instance.slots[i] = slot;
            }
        }

        internal static void Stop()
        {
            if (instance) Destroy(instance.gameObject);
            instance = null;
        }

        void PlayInstance(Vector3 ground, Quaternion rotation, SeabedSalvageResource resource, float scale)
        {
            int index = 0;
            float oldest = float.PositiveInfinity;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].until <= 0) { index = i; break; }
                if (slots[i].until < oldest) { oldest = slots[i].until; index = i; }
            }
            var slot = slots[index];
            if (!slot.root)
            {
                var prefab = Resources.Load<GameObject>("SeabedSalvage/CollectVFX");
                if (!prefab) return;
                slot.root = Instantiate(prefab, transform, false);
                slot.systems = slot.root.GetComponentsInChildren<ParticleSystem>();
            }
            slot.root.transform.SetPositionAndRotation(ground + rotation * Vector3.up * .08f, rotation);
            slot.root.transform.localScale = Vector3.one * Mathf.Clamp(scale, .85f, 1.4f);
            var tint = resource switch
            {
                SeabedSalvageResource.Biomass => new Color(.23f, .30f, .25f, .68f),
                SeabedSalvageResource.Chitin => new Color(.36f, .34f, .29f, .68f),
                SeabedSalvageResource.Scrap => new Color(.27f, .32f, .34f, .62f),
                _ => new Color(.25f, .33f, .36f, .62f)
            };
            foreach (var system in slot.systems)
            {
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = system.main;
                main.startColor = system.name == "Sediment" ? tint :
                    new Color(tint.r * 1.12f, tint.g * 1.12f, tint.b * 1.12f, tint.a);
                system.Play();
            }
            slot.until = Time.unscaledTime + .85f;
            slots[index] = slot;
        }
    }
}
