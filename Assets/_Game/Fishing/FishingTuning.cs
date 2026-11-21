using UnityEngine;

namespace Raid
{
    [CreateAssetMenu(menuName = "RAID/Fishing tuning")]
    public sealed class FishingTuning : ScriptableObject
    {
        public float maxRange = 20f;
        public float fireCooldown = 0.6f;
        public float heartbeatInterval = 0.08f;
        public float inputTimeout = 0.35f;
        public float hookSettleSeconds = 0.3f;
        public float swimRadius = 3f;
        public float roamSpeed = 1.45f;
        public float burstPeriod = 3f;
        public float burstDuration = 0.8f;
        public float initialStamina = 7f;
        public float exhaustionRate = 1f;
        public float staminaRecovery = 0.15f;
        public float tensionRise = 0.09f;
        public float burstTensionMultiplier = 4f;
        public float tensionRelease = 0.5f;
        public float reelSpeed = 2.5f;
        public float escapeSpeed = 0.8f;
        public float tugSpeed = 0.7f;
        public float captureRange = 2.2f;
        public float assistRange = 3f;
        public float assistBonus = 0.4f;
        [Range(-1f, 1f)] public float cooperationAlignment = 0.7f;
        [Min(1f)] public float unsupportedBurstMultiplier = 3f;
        public float obstructionGrace = 1.5f;
        public float escapeRecoverySeconds = 2f;
        public float respawnSeconds = 10f;
        public float snapshotInterval = 0.05f;
        public LayerMask hitMask = ~0;
    }
}
