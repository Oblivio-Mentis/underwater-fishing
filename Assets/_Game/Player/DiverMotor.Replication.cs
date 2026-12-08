using FishNet.Connection;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;

namespace Raid
{
    public sealed partial class DiverMotor
    {
        public struct MovementSnapshot
        {
            public uint Sequence, TeleportSequence;
            public double ServerTime;
            public Vector3 Position, Velocity;
            public Quaternion Rotation;
            public float Pitch;
        }

        MovementSnapshot serverMotion, receivedMotion;
        bool receivedMovement, sampledInput;
        uint inputSequence, lastServerInputSequence, inputSampleEpoch;
        int inputTickBudget, movementTickBudget;
        Vector3 inputAxes;
        float inputYaw, inputPitch, inputSampleTime, _bodyPitch, jumpExpiresAt;
        bool inputSprint;

        Vector3 AuthoritativePosition => IsServerInitialized || !receivedMovement ? transform.position : receivedMotion.Position;
        float AuthoritativePitch => IsServerInitialized ? _bodyPitch : receivedMotion.Pitch;
        float AuthoritativeYaw => !IsServerInitialized && receivedMovement
            ? receivedMotion.Rotation.eulerAngles.y : IsServerInitialized && IsDead ? deathYaw : transform.eulerAngles.y;
        bool CanSendMovement => IsServerInitialized || receivedMovement;
        uint InputEpoch => IsServerInitialized ? serverMotion.TeleportSequence : receivedMotion.TeleportSequence;
        float InputTimeout => Mathf.Max(.02f, tuning.inputTimeout);

        void StartServerMovement()
        {
            lastServerInputSequence = 0;
            movementTickBudget = 0;
            CaptureMovement(Time.fixedTimeAsDouble, discontinuity: true);
            TimeManager.OnPostTick += SendMovementOnTick;
        }

        void StopServerMovement() => TimeManager.OnPostTick -= SendMovementOnTick;

        void StartClientMovement()
        {
            ClearClientMovement();
            inputSequence = 0;
            TimeManager.OnTick += SendInputOnTick;
        }

        void StopClientMovement()
        {
            TimeManager.OnTick -= SendInputOnTick;
            ClearClientMovement();
        }

        // Integer tick budget also supports rates that do not divide the global TickRate.
        bool CanSendOnTick(ref int budget, int requestedRate)
        {
            int tickRate = TimeManager.TickRate;
            budget += Mathf.Clamp(requestedRate, 1, tickRate);
            if (budget < tickRate) return false;
            budget %= tickRate;
            return true;
        }

        void SendMovementOnTick()
        {
            if (!IsServerInitialized || !CanSendOnTick(ref movementTickBudget, tuning.movementSnapshotRate)) return;
            double time = Time.fixedTimeAsDouble;
            if (time <= serverMotion.ServerTime) return;
            CaptureMovement(time);
            ObserveMovement(serverMotion);
        }

        void CaptureMovement(double time, bool discontinuity = false)
        {
            // Sample after Unity's movement scripts, including external pushes and tethers.
            Vector3 position = transform.position;
            double elapsed = time - serverMotion.ServerTime;
            serverMotion.Velocity = !discontinuity && elapsed > 0
                ? (position - serverMotion.Position) / (float)elapsed : Vector3.zero;
            serverMotion.Position = position;
            serverMotion.Rotation = transform.rotation;
            serverMotion.Pitch = _bodyPitch;
            serverMotion.ServerTime = time;
            serverMotion.Sequence++;
            if (discontinuity) serverMotion.TeleportSequence++;
        }

        void PublishMovementDiscontinuity()
        {
            ClearServerInput();
            if (IsClientInitialized && IsOwner)
            {
                ClearInputSample();
                ResetOwnerPresentation();
            }
            CaptureMovement(Time.fixedTimeAsDouble, discontinuity: true);
            ObserveMovement(serverMotion, Channel.Reliable);
        }

        public override void OnSpawnServer(NetworkConnection connection)
        {
            // Send a current, reliable baseline to late observers as well as the owner.
            var baseline = serverMotion;
            baseline.Position = transform.position;
            baseline.Rotation = transform.rotation;
            baseline.Pitch = _bodyPitch;
            baseline.ServerTime = Time.fixedTimeAsDouble;
            baseline.Velocity = Vector3.zero;
            TargetMovement(connection, baseline);
        }

        [TargetRpc]
        void TargetMovement(NetworkConnection connection, MovementSnapshot snapshot) =>
            ReceiveMovement(snapshot, reliable: true);

        [ObserversRpc]
        void ObserveMovement(MovementSnapshot snapshot, Channel channel = Channel.Unreliable) =>
            ReceiveMovement(snapshot, channel == Channel.Reliable);

        public override void OnOwnershipServer(NetworkConnection previousOwner)
        {
            lastServerInputSequence = 0;
            ClearServerInput();
        }

        void ClearServerInput()
        {
            _serverInput = Vector3.zero;
            _serverSprint = _serverJumpQueued = false;
            _lastInputTime = float.NegativeInfinity;
        }

        public override void OnOwnershipClient(NetworkConnection previousOwner)
        {
            if (!IsOwner && previousOwner != LocalConnection) return;
            ClearInputSample();
            ClearMotionBuffer();
            if (receivedMovement && UsesRemoteSnapshots) ResetRemoteMotion(receivedMotion);
        }

        void ClearInputSample()
        {
            sampledInput = false;
            inputAxes = Vector3.zero;
            inputYaw = inputPitch = inputSampleTime = 0;
            inputSprint = false;
        }

        // Shared by normal input and the editor's existing tour driver.
        void SubmitInput(Vector3 axes, float yaw, float pitch, bool sprint)
        {
            inputAxes = axes;
            inputYaw = yaw;
            inputPitch = pitch;
            inputSprint = sprint;
            inputSampleTime = Time.unscaledTime;
            inputSampleEpoch = InputEpoch;
            sampledInput = true;
        }

        void SendInputOnTick()
        {
            if (!IsClientInitialized || !IsOwner || IsDead || !CanSendMovement || !sampledInput
                || inputSampleEpoch != InputEpoch
                || Time.unscaledTime - inputSampleTime > InputTimeout
                || !CanSendOnTick(ref inputTickBudget, tuning.inputSendRate))
                return;
            ReceiveInput(inputAxes, inputYaw, inputPitch, inputSprint, ++inputSequence, inputSampleEpoch);
        }

        [ServerRpc(RequireOwnership = true)]
        void ReceiveInput(Vector3 axes, float yaw, float pitch, bool sprint, uint sequence, uint epoch,
            Channel channel = Channel.Unreliable)
        {
            if (IsDead || epoch != serverMotion.TeleportSequence || !IsNewer(sequence, lastServerInputSequence)
                || !Finite(axes.x) || !Finite(axes.y) || !Finite(axes.z) || !Finite(yaw) || !Finite(pitch))
                return;

            lastServerInputSequence = sequence;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (IsServerInitialized && Time.unscaledTime < qaAimUntil)
            {
                var direction = qaAimPoint - (transform.position + Vector3.up * .6f);
                if (direction.sqrMagnitude > .001f)
                {
                    var angles = Quaternion.LookRotation(direction).eulerAngles;
                    yaw = Mathf.Repeat(angles.y, 360f);
                    pitch = Mathf.Clamp(Mathf.DeltaAngle(0, angles.x), -85f, 85f);
                }
            }
#endif
            if (!CheatNoclip && UsesIndoorWalking(transform.position))
            {
                Vector2 planar = Vector2.ClampMagnitude(new Vector2(axes.x, axes.z), 1f);
                _serverInput = new Vector3(planar.x, 0, planar.y);
            }
            else
            {
                _serverInput = Vector3.ClampMagnitude(axes, 1f);
                _serverJumpQueued = false;
            }
            _serverYaw = Mathf.Repeat(yaw, 360f);
            _serverPitch = Mathf.Clamp(pitch, -85f, 85f);
            _serverSprint = sprint;
            _lastInputTime = Time.unscaledTime;
        }

        [ServerRpc(RequireOwnership = true)]
        void RequestJump(uint epoch)
        {
            if (epoch != serverMotion.TeleportSequence || IsDead || IsHelpless || IsTrapped || CheatNoclip
                || !_wasWalking || !UsesIndoorWalking(transform.position))
                return;
            _serverJumpQueued = true;
            jumpExpiresAt = Time.unscaledTime + InputTimeout;
        }

        static bool IsNewer(uint value, uint previous) => unchecked((int)(value - previous)) > 0;
    }
}
