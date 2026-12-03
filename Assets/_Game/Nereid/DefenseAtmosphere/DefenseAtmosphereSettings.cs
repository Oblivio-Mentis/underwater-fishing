using UnityEngine;

namespace Raid.Nereid
{
    [CreateAssetMenu(menuName = "RAID/Defense/Atmosphere")]
    public sealed class DefenseAtmosphereSettings : ScriptableObject
    {
        [Header("Swarm")]
        [Range(35,60)] public int silhouetteCount = 53;
        [Min(6f)] public float orbitRadius = 56f;
        [Min(0f)] public float radiusVariation = 24f;
        [Tooltip("Radius where the lead pod can split into the first attack.")]
        [Min(18f)] public float handoffRadius = 32f;
        [Tooltip("Seconds between successive ranks entering the bank toward the submarine.")]
        [Range(.5f,2.5f)] public float strikeRankDelay=1.32f;
        [Tooltip("Arc swept by the lead school as it leaves the distant bank, in degrees.")]
        [Range(20f,70f)] public float strikeBankArc=45;
        [Range(0f,9f)] public float heightVariation = 7.4f;
        [Range(.25f,3f)] public float swimSpeed = 1f;
        [Tooltip("Body length multiplier shared by the encircling shoal, active attackers and their hit volumes.")]
        [Range(1f,3f)] public float bodyScale = 2.1f;
        [Range(0f,.5f)] public float sizeVariation = .29f;
        [Min(10f)] public float clearDrawingDistance = 350f;
        [Min(10f)] public float darkDrawingDistance = 330f;
        [Range(0f,3f)] public float eyeGlow = 1.52f;
        [Header("Water displaced by a passing school")]
        [Min(.1f)] public float schoolCurrentRadius=8.5f;
        [Range(0,3)] public float schoolCurrentStrength=1.24f;
        [Header("Distant living bank")]
        [Tooltip("Number of animated shoal centres shared by the GPU-rendered fish.")]
        [Range(100,550)] public int cloudCount=510;
        [Tooltip("Additional three-dimensional silhouettes swimming in each centre's current.")]
        [Range(0,8)] public int cloudFollowers=6;
        [Tooltip("Contrast of the distant bank in open water; search beams can briefly reveal its front rank.")]
        [Range(0,1)] public float cloudVisibility=.52f;
        [Range(.7f,2.2f)] public float cloudBodyScale=1.42f;
        [Tooltip("Angular compression and gaps between fronts of the encircling bank.")]
        [Range(0f,1f)] public float cloudFrontContrast=.84f;
        [Min(20)] public float cloudRadius=34;
        [Tooltip("Distance multiplier shared by the offshore bank, its lead-in and its visibility range.")]
        [Range(1,12)] public float cloudDistanceScale=9;
        public float BankRadius => cloudRadius*cloudDistanceScale;
        public float BankViewDistance => cloudDrawingDistance*cloudDistanceScale;
        [Min(10)] public float cloudHeight=45;
        [Min(35)] public float cloudDrawingDistance=64;
        [Range(.1f,.48f)] public float cloudOrbitSpeed=.12f;
        [Header("Water displaced by attackers")]
        [Tooltip("Strength of the detached vortices and air pockets on a tail kick or mantle contraction.")]
        [Range(0f,1.5f)] public float strokeWakeStrength=.86f;
        [Tooltip("Minimum seconds between neighbouring pressure pockets from a swimming fish.")]
        [Range(.28f,1.2f)] public float strokeWakeSpacing=.52f;
        public Material silhouetteMaterial;
        [Tooltip("Rammer, Remora, Thief, Abductor, Stalker. Use vertex colours and two submeshes, pigment then eyes.")]
        public Mesh[] silhouetteMeshes = new Mesh[5];
        [Tooltip("Distant closed low-detail bodies, in the same species order.")]
        public Mesh[] cloudFollowerMeshes = new Mesh[5];
        [Tooltip("Higher-detail silhouettes used for the large, widely spaced adults of each species.")]
        public Mesh[] cloudPrincipalMeshes = new Mesh[5];

    }
}
