using Raid.World;
using UnityEngine;

namespace Raid.Nereid
{
    [CreateAssetMenu(menuName = "RAID/Procedural reef tuning")]
    public sealed class ProceduralReefTuning : ScriptableObject
    {
        public ReefLayoutSettings layout = new();

        [System.Serializable]
        public struct SurveyProp
        {
            public Mesh shell, trim, lamps;
        }

        [Header("Original Pale Shoals models")]
        public SurveyProp surveyWreck, sonarRelay, surveySkiff;

        [Tooltip("Light level, colour and throw of the emergency circuits inside flooded stations.")]
        public Material cabinInterior;

        [Header("Seabed mesh")]
        [Range(4, 12)] public int chunksPerSide = 8;
        [Range(8, 40)] public int cellsPerChunk = 22;

        [Header("Scatter density")]
        [Tooltip("Metres per rock cell. Smaller is denser.")]
        [Min(3)] public float rockCell = 7f;
        [Range(0, 1)] public float rockChance = .62f;
        [Tooltip("Metres per vegetation cell.")]
        [Min(2)] public float growthCell = 4.2f;
        [Range(0, 1)] public float growthChance = .55f;
        [Tooltip("Higher values open wider sandy channels between plant beds and weathered rock groups.")]
        [Range(.25f, .75f)] public float bankThreshold = .52f;
        [Tooltip("Holdfasts per square metre inside a kelp forest.")]
        [Range(.05f, .5f)] public float kelpDensity = .2f;
        public Vector2 forestBladeHeight = new(6f, 13.5f);
        [Tooltip("Height of mature ribbon kelp on the flanks of the mooring banks. Shallow banks grow shorter blades.")]
        [Range(0f, 32f)] public float berthKelpHeight = 24f;
        [Tooltip("Broken seams of coral, eelgrass and gravel outside the cargo pad.")]
        [Range(0, 5)] public int berthCoralPatches = 3;
        [Tooltip("Number of sponge outcrops and low fan colonies along each coral garden.")]
        [Range(0, 5)] public int gardenOutcrops = 3;
        [Tooltip("Strength of the moving shafts above sunlit gardens and the nearest giant kelp grove.")]
        [Range(0, 2)] public float gardenSunlight = 1f;
        [Tooltip("Moving surface-light folds on exposed sandy seabed.")]
        [Range(0,2)] public float sandLightWaves = 1.15f;
        [Header("First reef wildlife")]
        [Range(0,64)] public int backgroundShoals = 44;
        [Range(1,16)] public int visibleShoals = 9;
        [Range(1,3)] public int roamingPacks = 2;

        [Header("Drawing")]
        [Tooltip("Small growth, coral and glow are drawn inside this distance from the eye.")]
        [Min(20)] public float detailRange = 100f;
        [Tooltip("Silhouettes of shallow-water kelp beds fade over the last third of this range (metres).")]
        [Min(30)] public float kelpRange = 145f;
        [Min(40)] public float solidRange = 175f;

        [Header("Salvage")]
        [Tooltip("Seconds before a recovered salvage item reappears at a free dungeon berth.")]
        [Min(5)] public float salvageRespawnSeconds = 150f;
        [Tooltip("A salvage berth is only refilled when no diver is this close to it.")]
        [Min(5)] public float salvageHiddenDistance = 22f;
    }
}
