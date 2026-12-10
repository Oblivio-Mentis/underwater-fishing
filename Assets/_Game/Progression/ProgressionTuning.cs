using System;
using UnityEngine;

namespace Raid
{
    public enum HoistPhase { Loading, Raising, Unloading, Returning }
    public enum FeedingOutcome { None, Underfed, Enough, Overfed }

    [Serializable]
    public struct MaterialCost
    {
        public int biomass, chitin, scrap, electronics;
        public MaterialCost(int biomass, int chitin = 0, int scrap = 0, int electronics = 0)
        { this.biomass = biomass; this.chitin = chitin; this.scrap = scrap; this.electronics = electronics; }
        public bool Covers(MaterialCost cost) => cost.IsValid && biomass>=cost.biomass && chitin>=cost.chitin &&
            scrap>=cost.scrap && electronics>=cost.electronics;
        public MaterialCost Add(MaterialCost other) => new(checked(biomass+other.biomass),checked(chitin+other.chitin),
            checked(scrap+other.scrap),checked(electronics+other.electronics));
        public bool CanAdd(MaterialCost other) => other.IsValid && other.biomass<=int.MaxValue-biomass &&
            other.chitin<=int.MaxValue-chitin && other.scrap<=int.MaxValue-scrap && other.electronics<=int.MaxValue-electronics;
        public MaterialCost Subtract(MaterialCost other) => new(biomass-other.biomass,chitin-other.chitin,
            scrap-other.scrap,electronics-other.electronics);
        public bool IsEmpty => biomass==0 && chitin==0 && scrap==0 && electronics==0;
        public bool IsValid => biomass >= 0 && chitin >= 0 && scrap >= 0 && electronics >= 0;
    }

    [CreateAssetMenu(menuName = "RAID/Progression Tuning")]
    public sealed class ProgressionTuning : ScriptableObject
    {
        public ManualFeedingTuning manualFeeding = new();
        [Header("Adaptive feeding and day/night cycle")]
        public FeedingTimerSettings feeding = new();
        [Min(1)] public int cargoCapacity = 8;
        [Min(1)] public int reservoirCapacity = 24;
        [Min(.01f)] public float raisingSeconds = 8f;
        [Min(.01f)] public float unloadingSeconds = 3f;
        [Min(.01f)] public float returningSeconds = 6f;
        [Min(1)] public int foodRequired = 4;
        [Min(0)] public int foodPerDepth = 6;
        [Tooltip("Higher values accelerate the increase in food required for later feedings.")]
        [Range(1f,2f)] public float foodGrowthPerCycle = 1.17f;
        [Tooltip("Optional curve maps the number of completed feedings to the appetite progression. Empty uses the cycle number.")]
        public AnimationCurve foodGrowthCurve = new();
        [Min(12)] public int foodHardCap = 2500;
        [Min(0)] public int maximumFoodCarry = 3;
        [Min(1f)] public float hungerInterval = FeedingTimerSettings.DefaultMinimum;
        [Tooltip("Fraction of the feeding interval during which the deadline may occur.")]
        [Range(0f,.5f)] public float hungerWindow = .16f;
        [Range(0f, 1f)] public float maximumStockLossFraction = .35f;
        [Min(0)] public int maximumStockLossCount = 4;
        [Header("Personal active skills")]
        [Range(0,1)] public float oxygenSurgeBoost = .20f;
        [Header("V6 provisional safety settings")]
        [Min(0)] public float wristScannerBaseRange = 8f;
        [Range(0,1)] public float cloakHealthThreshold = .15f;
        [Range(0,1)] public float cloakBaseCatchLoss = .5f;
        public string hydroBinding="<Keyboard>/b";
        [Min(.1f)] public float hydroSeconds=1f,hydroCooldown=12f;
        [Tooltip("Initial acceleration or drag from base cruise speed (m/s²). Both ease as the target velocity approaches.")]
        [Min(.1f)] public float swimStartAcceleration=18f, swimBrakingAcceleration=18f;
        [Min(.1f)] public float scanSeconds=3.5f,scanCooldown=5f;

        public SkillNode Skill(SkillId id) => SkillTreeDefinition.Get(id);
    }
}
