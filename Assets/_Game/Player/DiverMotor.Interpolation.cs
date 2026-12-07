using FishNet.Connection;
using UnityEngine;

namespace Raid
{
    public sealed partial class DiverMotor
    {
        const int MotionCapacity = 32;
        const double MotionHeartbeat = .20;
        const double MotionTimeout = .75;

        struct MotionSnapshot
        {
            public double Time;
            public uint Sequence, Epoch;
            public Vector3 Position;
            public Quaternion Rotation;
            public float Pitch;
        }

        MotionSnapshot[] motion;
        int motionHead, motionCount;
        double playbackTime, lastMotionArrival;
        bool bufferingMotion;
        float presentedPitch;
        internal bool UsesRemoteSnapshots => IsClientInitialized && !IsServerInitialized && !IsOwner;

        void StampMotion(ref DiverState state, bool discontinuity = false)
        {
            // Movement is authored on Unity's fixed simulation clock. Transitions
            // between steps share the latest fixed timestamp and advance the epoch.
            double time = Time.fixedTimeAsDouble;
            var previous = _state.Value;
            if (!discontinuity && time - state.MotionTime < MotionHeartbeat
                && state.Position.Equals(previous.Position) && state.BodyRotation.Equals(previous.BodyRotation)
                && state.Pitch == previous.Pitch && state.Yaw == previous.Yaw)
                return;

            state.MotionTime = System.Math.Max(state.MotionTime, time);
            state.MotionSequence++;
            if (discontinuity) state.MotionEpoch++;
        }

        void StartMotionPresentation()
        {
            _state.OnChange += ReceiveMotion;
            InitializeMotionPresentation();
        }

        void StopMotionPresentation()
        {
            _state.OnChange -= ReceiveMotion;
            ClearMotion();
        }

        public override void OnOwnershipClient(NetworkConnection previousOwner)
        {
            if (IsOwner || previousOwner == LocalConnection) InitializeMotionPresentation();
        }

        void InitializeMotionPresentation()
        {
            ClearMotion();
            if (UsesRemoteSnapshots) ReceiveMotion(default, _state.Value, false);
        }

        void ClearMotion()
        {
            motionHead = motionCount = 0;
            playbackTime = lastMotionArrival = 0;
            presentedPitch = 0;
            bufferingMotion = true;
        }

        MotionSnapshot MotionAt(int index) => motion[(motionHead + index) % MotionCapacity];

        void DiscardOldestMotion()
        {
            motionHead = (motionHead + 1) % MotionCapacity;
            motionCount--;
        }

        void ReceiveMotion(DiverState _, DiverState state, bool asServer)
        {
            if (asServer || !UsesRemoteSnapshots || state.MotionEpoch == 0) return;
            if (double.IsNaN(state.MotionTime) || double.IsInfinity(state.MotionTime) || state.MotionTime < 0
                || !Finite(state.Position.x) || !Finite(state.Position.y) || !Finite(state.Position.z)
                || !Finite(state.Pitch) || !Finite(state.Yaw))
                return;

            Quaternion rotation = state.Dead ? state.BodyRotation : Quaternion.Euler(0, state.Yaw, 0);
            float rotationLength = Quaternion.Dot(rotation, rotation);
            if (!Finite(rotationLength) || rotationLength < .01f) return;

            var sample = new MotionSnapshot
            {
                Time = state.MotionTime,
                Sequence = state.MotionSequence,
                Epoch = state.MotionEpoch,
                Position = state.Position,
                Rotation = rotation.normalized,
                Pitch = state.Pitch
            };
            double arrival = Time.unscaledTimeAsDouble;
            if (motionCount != 0)
            {
                var latest = MotionAt(motionCount - 1);
                if (unchecked((int)(sample.Sequence - latest.Sequence)) <= 0 || sample.Time < latest.Time
                    || unchecked((int)(sample.Epoch - latest.Epoch)) < 0)
                    return;

                if (sample.Epoch == latest.Epoch && arrival - lastMotionArrival < MotionTimeout
                    && sample.Time - latest.Time < MotionTimeout)
                {
                    if (sample.Time == latest.Time)
                        motion[(motionHead + motionCount - 1) % MotionCapacity] = sample;
                    else
                        AppendMotion(sample);
                    lastMotionArrival = arrival;
                    return;
                }
            }

            ClearMotion();
            AppendMotion(sample);
            playbackTime = sample.Time;
            lastMotionArrival = arrival;
            ApplyMotion(sample.Position, sample.Rotation, sample.Pitch);
            VisualPoseRevision++;
            audioPosition = sample.Position;
            audioTravel = 0;
        }

        void AppendMotion(MotionSnapshot sample)
        {
            motion ??= new MotionSnapshot[MotionCapacity];
            if (motionCount == MotionCapacity) DiscardOldestMotion();
            motion[(motionHead + motionCount) % MotionCapacity] = sample;
            motionCount++;
        }

        void PresentRemoteMotion()
        {
            if (motionCount == 0) return;
            double delay = Mathf.Max(.01f, tuning.snapshotInterpolationDelay);
            var latest = MotionAt(motionCount - 1);
            playbackTime = System.Math.Max(playbackTime, MotionAt(0).Time);
            double lead = latest.Time - playbackTime;
            if (bufferingMotion && (lead >= delay - .001 || motionCount == MotionCapacity))
                bufferingMotion = false;
            if (!bufferingMotion)
            {
                // Correct drift gradually and hold the final pose if packets run out.
                double rate = 1 + Mathf.Clamp((float)(lead - delay) * 2f, -.08f, .08f);
                playbackTime = System.Math.Min(latest.Time, playbackTime + Time.deltaTime * rate);
                bufferingMotion = playbackTime >= latest.Time;
            }

            while (motionCount > 1 && MotionAt(1).Time <= playbackTime) DiscardOldestMotion();
            var from = MotionAt(0);
            if (motionCount == 1)
            {
                ApplyMotion(from.Position, from.Rotation, from.Pitch);
                return;
            }

            var to = MotionAt(1);
            double duration = to.Time - from.Time;
            float blend = duration > 0 ? Mathf.Clamp01((float)((playbackTime - from.Time) / duration)) : 1f;
            ApplyMotion(Vector3.Lerp(from.Position, to.Position, blend),
                Quaternion.Slerp(from.Rotation, to.Rotation, blend), Mathf.Lerp(from.Pitch, to.Pitch, blend));
        }

        void ApplyMotion(Vector3 position, Quaternion rotation, float pitch)
        {
            // This branch runs on the controller-disabled observer proxy.
            transform.SetPositionAndRotation(position, rotation);
            presentedPitch = pitch;
        }
    }
}
