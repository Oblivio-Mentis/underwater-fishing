using UnityEngine;

namespace Raid
{
    public sealed partial class DiverMotor
    {
        const double MotionTimeout = .75;
        const float OwnerSmoothingSeconds = .05f;

        MovementSnapshot[] motion;
        int motionHead, motionCount;
        double playbackTime, lastMotionArrival;
        bool bufferingMotion;
        Vector3 presentedPosition;
        Quaternion presentedRotation;
        float presentedPitch;

        internal bool UsesRemoteSnapshots => IsClientInitialized && !IsServerInitialized && !IsOwner;
        internal bool HasPresentedMotion => UsesRemoteSnapshots && motionCount != 0;
        internal Vector3 PresentedPosition => HasPresentedMotion ? presentedPosition : transform.position;
        internal Quaternion PresentedRotation => HasPresentedMotion ? presentedRotation : transform.rotation;
        internal Transform SnapshotVisualRoot { get; set; }
        internal Transform VoiceAnchor => HasPresentedMotion && SnapshotVisualRoot ? SnapshotVisualRoot : transform;

        void ClearClientMovement()
        {
            receivedMovement = sampledInput = false;
            receivedMotion = default;
            inputTickBudget = 0;
            ClearMotionBuffer();
        }

        void ClearMotionBuffer()
        {
            motionHead = motionCount = 0;
            playbackTime = lastMotionArrival = 0;
            bufferingMotion = true;
        }

        MovementSnapshot MotionAt(int index) => motion[(motionHead + index) % motion.Length];

        void DiscardOldestMotion()
        {
            motionHead = (motionHead + 1) % motion.Length;
            motionCount--;
        }

        void ReceiveMovement(MovementSnapshot sample, bool reliable)
        {
            if (!IsClientInitialized || IsServerInitialized || (!reliable && !receivedMovement)) return;
            if (double.IsNaN(sample.ServerTime) || double.IsInfinity(sample.ServerTime) || sample.ServerTime < 0
                || !FiniteVector(sample.Position) || !FiniteVector(sample.Velocity) || !Finite(sample.Pitch))
                return;
            float rotationLength = Quaternion.Dot(sample.Rotation, sample.Rotation);
            if (!Finite(rotationLength) || rotationLength < .01f) return;
            sample.Rotation = sample.Rotation.normalized;

            bool first = !receivedMovement;
            bool newEpoch = first || IsNewer(sample.TeleportSequence, receivedMotion.TeleportSequence);
            if (!first && (!IsNewer(sample.Sequence, receivedMotion.Sequence)
                || sample.ServerTime < receivedMotion.ServerTime
                || sample.TeleportSequence != receivedMotion.TeleportSequence && !newEpoch))
                return;

            receivedMovement = true;
            receivedMotion = sample;
            if (IsOwner)
            {
                if (first)
                {
                    transform.SetPositionAndRotation(sample.Position, sample.Rotation);
                    _yaw = sample.Rotation.eulerAngles.y;
                    _pitch = sample.Pitch;
                }
                return;
            }

            // The client-side gameplay proxy follows the latest server pose. Only
            // the visual hierarchy uses the buffered or extrapolated pose.
            transform.SetPositionAndRotation(sample.Position, sample.Rotation);
            double arrival = Time.unscaledTimeAsDouble;
            if (newEpoch || motionCount == 0 || arrival - lastMotionArrival >= MotionTimeout
                || sample.ServerTime - MotionAt(motionCount - 1).ServerTime >= MotionTimeout)
            {
                ResetRemoteMotion(sample);
                return;
            }

            var latest = MotionAt(motionCount - 1);
            if (sample.ServerTime == latest.ServerTime)
                motion[(motionHead + motionCount - 1) % motion.Length] = sample;
            else
                AppendMotion(sample);
            lastMotionArrival = arrival;
        }

        static bool FiniteVector(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);

        void ResetRemoteMotion(MovementSnapshot sample)
        {
            ClearMotionBuffer();
            AppendMotion(sample);
            playbackTime = sample.ServerTime;
            lastMotionArrival = Time.unscaledTimeAsDouble;
            ApplyPresentedMotion(sample.Position, sample.Rotation, sample.Pitch);
            VisualPoseRevision++;
            audioPosition = sample.Position;
            audioTravel = 0;
        }

        void AppendMotion(MovementSnapshot sample)
        {
            motion ??= new MovementSnapshot[Mathf.Max(2, tuning.snapshotBufferCapacity)];
            if (motionCount == motion.Length) DiscardOldestMotion();
            motion[(motionHead + motionCount) % motion.Length] = sample;
            motionCount++;
        }

        void PresentRemoteMotion()
        {
            if (motionCount == 0) return;
            double delay = Mathf.Max(.01f, tuning.snapshotInterpolationDelay);
            double extrapolationLimit = Mathf.Clamp(tuning.snapshotExtrapolationLimit, 0, .10f);
            var latest = MotionAt(motionCount - 1);
            playbackTime = System.Math.Max(playbackTime, MotionAt(0).ServerTime);
            double lead = latest.ServerTime - playbackTime;
            if (bufferingMotion && (lead >= delay - .001 || motionCount == motion.Length))
                bufferingMotion = false;
            if (!bufferingMotion)
            {
                // Advance on a server-relative timeline, with small corrections for buffer drift.
                double rate = 1 + Mathf.Clamp((float)(lead - delay) * 2f, -.08f, .08f);
                playbackTime = System.Math.Min(latest.ServerTime + extrapolationLimit,
                    playbackTime + Time.deltaTime * rate);
            }

            while (motionCount > 1 && MotionAt(1).ServerTime <= playbackTime) DiscardOldestMotion();
            var from = MotionAt(0);
            if (motionCount == 1)
            {
                float horizon = Mathf.Clamp((float)(playbackTime - from.ServerTime), 0, (float)extrapolationLimit);
                ApplyPresentedMotion(from.Position + from.Velocity * horizon, from.Rotation, from.Pitch);
                return;
            }

            var to = MotionAt(1);
            double duration = to.ServerTime - from.ServerTime;
            float blend = duration > 0 ? Mathf.Clamp01((float)((playbackTime - from.ServerTime) / duration)) : 1f;
            ApplyPresentedMotion(Vector3.Lerp(from.Position, to.Position, blend),
                Quaternion.Slerp(from.Rotation, to.Rotation, blend), Mathf.LerpAngle(from.Pitch, to.Pitch, blend));
        }

        void ApplyPresentedMotion(Vector3 position, Quaternion rotation, float pitch)
        {
            presentedPosition = position;
            presentedRotation = rotation;
            presentedPitch = pitch;
        }

        void AdvanceOwnerMotion()
        {
            float blend = 1f - Mathf.Exp(-Time.deltaTime / OwnerSmoothingSeconds);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, receivedMotion.Position, blend),
                Quaternion.Slerp(transform.rotation, receivedMotion.Rotation, blend));
        }
    }
}
