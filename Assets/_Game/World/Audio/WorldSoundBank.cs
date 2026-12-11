using System;
using UnityEngine;
using UnityEngine.Audio;

namespace Raid
{
    public enum WorldSound
    {
        WaterBed, DiverBreath, HarpoonWake, FishTug, FieldImpact, LockFlow,
        PredatorWash, PredatorRush, PredatorBite, PredatorCall, Winch, GoshaSwim, GearWake,
        VendorDispatch, SuitBreath, FeedingWake, WaterlineCrossing,
        DiverKick, DeckStep, DiverHurt, DiverDeath, DiverRescue,
        HarpoonFire, HitOrganic, HitMetal, HitReef, HitShield, HitGear, LineStrain,
        FishCaught, FishFlee, LineSlack, EelSwim, EelLunge, FeedGulp, FeedEnd,
        LockDoorDrive, LockSwitch, FieldHum, FieldBreak, FieldRestore, StockStolen,
        GoshaStep, GoshaSetDown, GoshaHarvest, NetSpread, NetStrain, CageClose,
        CageTug, DryCabinBed, Processing, FishDeposit,
        SalvageBiomass, SalvageChitin, SalvageScrap, SalvageElectronics,
        BarrierAssault, ChargeBlast, CageTouchdown, ExhaustedCatch, ChargeWindup
    }

    [CreateAssetMenu(menuName = "RAID/World sound bank")]
    public sealed class WorldSoundBank : ScriptableObject
    {
        [Serializable]
        public sealed class Cue
        {
            public WorldSound id;
            public AudioClip clip;
            [Range(0, 1)] public float gain = .3f, spatialBlend = 1;
            public Vector2 pitch = Vector2.one;
            [Min(.05f)] public float near = 2, far = 22;
            [Range(0, 255)] public int priority = 128;
            [Range(1, 12)] public int instances = 2;
            public bool loop, occlusion = true;
            [Tooltip("Apply the same directional hearing cues as crew speech to this vocalization.")]
            public bool directionalVoice;
        }

        public AudioMixerGroup effects;
        [Min(.05f)] public float transitionSeconds = .4f;
        [Min(.05f)] public float occlusionInterval = .22f;
        [Range(0, .2f)] public float interiorReflection = .075f;
        [Range(12, 60)] public float reflectionDelayMs = 29;
        public LayerMask obstructionLayers = 1;
        [Header("Crew voice behind a barrier")]
        [Min(0)] public float closeVoiceDistance = 5f;
        [Range(0, 1)] public float closeVoiceGain = .90f, farVoiceGain = .63f;
        [Range(1000, 20000)] public float closeVoiceCutoff = 7800f, farVoiceCutoff = 3300f;
        [Min(.05f)] public float voiceTransitionSeconds = .22f;
        [Header("Crew and creature voice localization")]
        [Range(0f, 6f)] public float voiceEarContrastDb = 3.5f;
        [Range(0f, 6f)] public float voiceRearPresenceDb = 3.5f;
        [Range(0f, 6f)] public float voiceElevationColourDb = 3f;
        public Cue[] cues;

        internal void VoiceBarrier(float distance, float far, out float gain, out float cutoff)
        {
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(closeVoiceDistance, far, distance));
            gain = Mathf.Lerp(closeVoiceGain, farVoiceGain, t);
            cutoff = Mathf.Lerp(closeVoiceCutoff, farVoiceCutoff, t);
        }
        Cue[] lookup;

        void OnEnable() => Reindex();
        void OnValidate() => Reindex();
        void Reindex()
        {
            lookup = new Cue[Enum.GetValues(typeof(WorldSound)).Length];
            if (cues == null) return;
            foreach (var cue in cues)
                if (cue != null && (uint)cue.id < (uint)lookup.Length) lookup[(int)cue.id] = cue;
        }

        public Cue Find(WorldSound id)
        {
            return (uint)id < (uint)lookup.Length ? lookup[(int)id] : null;
        }
    }
}
