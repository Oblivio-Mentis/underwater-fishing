using System;
using UnityEngine;

namespace Raid.World
{
    public enum SeabedSalvageResource : byte { Biomass, Chitin, Scrap, Electronics }

    [Serializable]
    public struct SeabedSalvageWeights
    {
        [Range(0, 100)] public float biomass, chitin, scrap, electronics;
        public float this[SeabedSalvageResource resource] => resource switch
        {
            SeabedSalvageResource.Biomass => biomass,
            SeabedSalvageResource.Chitin => chitin,
            SeabedSalvageResource.Scrap => scrap,
            _ => electronics
        };
        public static SeabedSalvageWeights Of(float biomass, float chitin, float scrap, float electronics) =>
            new() { biomass = biomass, chitin = chitin, scrap = scrap, electronics = electronics };
    }

    [CreateAssetMenu(menuName = "RAID/Seabed salvage tuning")]
    public sealed class SeabedSalvageTuning : ScriptableObject
    {
        [Header("Population for the 224 m first location")]
        [Min(0)] public int targetCount = 240;
        [Min(1)] public int maximumCount = 300;
        [Min(4)] public float cellSize = 12f;
        [Min(2)] public float independentGroupDistance = 8f;
        public Vector2 groupedPileDistance = new(1.8f, 4f);
        [Range(2, 3)] public int maximumGroupSize = 3;
        [Range(0, 1)] public float singleFraction = .60f, groupedFraction = .30f;
        [Min(1)] public int maximumCandidatePasses = 64;

        [Header("Contact")]
        [Range(0, 60)] public float maximumSlope = 30f;
        public Vector2 uniformScale = new(.85f, 1.2f);
        public Vector2 burialDepth = new(.02f, .07f);
        [Min(.1f)] public float footprintHeightTolerance = .24f;
        [Min(.5f)] public float interactionDistance = 2.2f;
        [Min(1)] public float cargoClearance = 8f;
        [Min(1)] public float hullClearance = 12f;

        [Header("Respawn")]
        public bool respawnEnabled = true;
        [Min(1)] public float respawnDelayMin = 120f, respawnDelayMax = 180f;
        [Min(.1f)] public float respawnCheckInterval = 2f;
        [Min(1)] public float respawnMinPlayerDistance = 35f;
        [Min(1)] public float respawnVisibilityDistance = 60f;
        [Min(0)] public float respawnMinPreviousPositionDistance = 12f;
        [Min(.1f)] public float respawnRetryDelay = 10f;
        [Range(1, 8)] public int respawnMaxPerTick = 2;
        [Range(1, 100)] public int respawnPlacementAttempts = 20;

        [Header("Terrain pigment weights")]
        public SeabedSalvageWeights open = SeabedSalvageWeights.Of(30, 30, 25, 15);
        public SeabedSalvageWeights kelp = SeabedSalvageWeights.Of(65, 25, 5, 5);
        public SeabedSalvageWeights rock = SeabedSalvageWeights.Of(25, 45, 20, 10);
        public SeabedSalvageWeights shells = SeabedSalvageWeights.Of(20, 65, 10, 5);
        public SeabedSalvageWeights wreck = SeabedSalvageWeights.Of(5, 10, 50, 35);
        public SeabedSalvageWeights station = SeabedSalvageWeights.Of(10, 10, 35, 45);
    }
}
