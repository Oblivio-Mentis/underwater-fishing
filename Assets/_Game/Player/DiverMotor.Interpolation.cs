using UnityEngine;

namespace Raid
{
    public sealed partial class DiverMotor
    {
        const double MotionTimeout = .75;
        const double MotionRecoverySeconds = .12;
        const float OwnerSmoothingSeconds = .05f;

        MovementSnapshot[] motion;
        int motionHead, motionCount;
        double playbackTime, lastMotionArrival;
        bool bufferingMotion, recoveringMotion;
        double recoveryEndTime;
        Vector3 presentedPosition, recoveryPosition;
        Quaternion presentedRotation, recoveryRotation;
        float presentedPitch, recoveryPitch;

        internal bool UsesRemoteSnapshots => IsClientInitialized && !IsServerInitialized && !IsOwner;
        internal bool HasPresentedMotion => UsesRemoteSnapshots && motionCount != 0;
        internal Vector3 PresentedPosition => HasPresentedMotion ? presentedPosition : transform.position;
        internal Quaternion PresentedRotation => HasPresentedMotion ? presentedRotation : transform.rotation;
        internal DiverSuitVisual ObserverSuit { get; set; }
        internal Transform VoiceAnchor
        {
            get
            {
                var root = ObserverSuit ? ObserverSuit.InterpolatedRoot : null;
                return root ? root : transform;
            }
        }

        void ClearClientMovement()
        {
            receivedMovement = false;
            ClearInputSample();
            receivedMotion = default;
            inputTickBudget = 0;
            ClearMotionBuffer();
        }

        void ClearMotionBuffer()
        {
            motionHead = motionCount = 0;
            playbackTime = lastMotionArrival = 0;
            bufferingMotion = true;
            recoveringMotion = false;
            recoveryEndTime = 0;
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
                if (newEpoch)
                {
                    transform.SetPositionAndRotation(sample.Position, sample.Rotation);
                    ClearInputSample();
                    ResetOwnerPresentation();
                    VisualPoseRevision++;
                }
                if (first)
                {
                    _yaw = sample.Rotation.eulerAngles.y;
                    _pitch = sample.Pitch;
                }
                return;
            }

            // The client-side gameplay proxy follows the latest server pose. Only
            // the visual hierarchy uses the buffered or extrapolated pose.
            transform.SetPositionAndRotation(sample.Position, sample.Rotation);
            double arrival = Time.unscaledTimeAsDouble;
            if (newEpoch || motionCount == 0)
            {
                ResetRemoteMotion(sample);
                return;
            }

            var latest = MotionAt(motionCount - 1);
            if (arrival - lastMotionArrival >= MotionTimeout || sample.ServerTime - latest.ServerTime >= MotionTimeout)
            {
                motionHead = motionCount = 0;
                bufferingMotion = recoveringMotion = true;
                recoveryEndTime = 0;
                AppendMotion(sample);
            }
            else if (sample.ServerTime == latest.ServerTime)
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
            double startTime = System.Math.Max(playbackTime, MotionAt(0).ServerTime);
            double lead = latest.ServerTime - startTime;
            if (bufferingMotion)
            {
                if (lead < delay - .001 && motionCount != motion.Length) return;
                bufferingMotion = false;
                if (recoveringMotion)
                {
                    recoveringMotion = false;
                    recoveryPosition = presentedPosition;
                    recoveryRotation = presentedRotation;
                    recoveryPitch = presentedPitch;
                    recoveryEndTime = startTime + MotionRecoverySeconds;
                    playbackTime = startTime;
                    return;
                }
            }

            // Advance on the server-relative timeline and stop at the extrapolation limit.
            double endTime = latest.ServerTime + extrapolationLimit;
            double rate = 1 + Mathf.Clamp((float)(lead - delay) * 2f, -.08f, .08f);
            playbackTime = System.Math.Max(startTime, System.Math.Min(endTime, startTime + Time.deltaTime * rate));

            while (motionCount > 1 && MotionAt(1).ServerTime <= playbackTime) DiscardOldestMotion();
            var from = MotionAt(0);
            if (motionCount == 1)
            {
                float horizon = Mathf.Clamp((float)(playbackTime - from.ServerTime), 0, (float)extrapolationLimit);
                ApplyPlaybackMotion(from.Position + from.Velocity * horizon, from.Rotation, from.Pitch);
                if (playbackTime >= endTime)
                {
                    bufferingMotion = recoveringMotion = true;
                    recoveryEndTime = 0;
                }
                return;
            }

            var to = MotionAt(1);
            double duration = to.ServerTime - from.ServerTime;
            float blend = duration > 0 ? Mathf.Clamp01((float)((playbackTime - from.ServerTime) / duration)) : 1f;
            ApplyPlaybackMotion(Vector3.Lerp(from.Position, to.Position, blend),
                Quaternion.Slerp(from.Rotation, to.Rotation, blend), Mathf.LerpAngle(from.Pitch, to.Pitch, blend));
        }

        void ApplyPlaybackMotion(Vector3 position, Quaternion rotation, float pitch)
        {
            if (playbackTime < recoveryEndTime)
            {
                float blend = 1f - (float)((recoveryEndTime - playbackTime) / MotionRecoverySeconds);
                position = Vector3.Lerp(recoveryPosition, position, blend);
                rotation = Quaternion.Slerp(recoveryRotation, rotation, blend);
                pitch = Mathf.LerpAngle(recoveryPitch, pitch, blend);
            }
            ApplyPresentedMotion(position, rotation, pitch);
        }

        void ResetOwnerPresentation()
        {
            eyeFollowing = false;
            eyeVelocity = Vector3.zero;
            followedEye = transform.position + Vector3.up * .6f;
            audioPosition = transform.position;
            audioTravel = 0;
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
