using UnityEngine;
using UnityEngine.Serialization;

namespace Raid
{
    [CreateAssetMenu(menuName = "RAID/Diver tuning")]
    public sealed class DiverTuning : ScriptableObject
    {
        public float swimSpeed = 4f;
        [Tooltip("Open-water current speed in metres per second. Flooded rooms shelter the swimmer.")]
        [Min(0)] public float ambientCurrentSpeed = .16f;
        public float sprintMultiplier = 1.6f;
        public float verticalSpeed = 2f;
        public float lookSensitivity = 0.12f;
        [Header("Captured view")]
        [Range(1,35)] public float gripLookYaw = 18f;
        [Range(1,25)] public float gripLookPitch = 12f;
        [Tooltip("Seconds for the jaws to cover the visor or withdraw after release.")]
        [Min(.05f)] public float remoraEnterSeconds = .58f, remoraExitSeconds = .30f;
        [Tooltip("Maximum forced squid turn in degrees per second, excluding voluntary free look.")]
        [Min(1)] public float squidTurnSpeed = 320f;
        [Tooltip("Acceleration and braking of the squid turn in degrees per second squared.")]
        [Min(1)] public float squidTurnAcceleration = 1250f;
        public float oxygenCapacity = 240f;
        public float oxygenRecovery = 20f;
        [Tooltip("Maximum seconds of air retained while the pressure lock floods on departure.")]
        [Min(0)] public float airlockBreathingWindow = 10f;
        [Min(.1f)] public float suffocationDamagePerSecond = 4.5f;
        [Min(0)] public float onboardHealingPerSecond = 5f;
        public float safeDepth = 35f;
        public float inputTimeout = 0.3f;
        [Header("Network replication")]
        [Min(1)] public int inputSendRate = 30, movementSnapshotRate = 30;
        [FormerlySerializedAs("sendInterval"), Min(.02f)]
        public float gameplayStateSendInterval = .05f;
        [Header("Survival")]
        public float helplessWindow = 45f;
        public float rescueOxygen = 30f;
        public float rescueSeconds = 3f;
        public float trappedDuration = 12f;
        public float stressWarning = 50f;
        public float stressDanger = 85f;
        public float stressOxygenDrain = 6f;
        [Header("Network interpolation")]
        [Min(2)] public int snapshotBufferCapacity = 16;
        [Min(.01f)] public float snapshotInterpolationDelay = .12f;
        [Range(0, .10f)] public float snapshotExtrapolationLimit = .10f;
    }
}
