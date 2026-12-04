using System;
using UnityEngine;

namespace Raid
{
    // These bindings live on ordinary Unity prefabs. The authoritative player never becomes
    // a child of the presentation, and neither the mesh nor a replacement clip moves the camera.
    public sealed class DiverAvatarRig : MonoBehaviour
    {
        public enum Action
        {
            Idle, Walk, Sprint, Swim, Harpoon, Aim, Reel, Shoot, CarryFish, CarrySalvage,
            HoldBall, WindThrow, Throw, SwapEquipment, PetGosha, PressPanel, Knockdown, Dead
        }

        [Serializable]
        public sealed class Motion
        {
            public Action action;
            public AnimationClip clip;
            [Min(.01f)] public float speed = 1;
            [Tooltip("Hold a finger pose from this clip while locomotion drives the arms.")]
            public bool holdPose;
            [Range(0,1)] public float normalizedPose;
        }

        [Serializable]
        public sealed class Chain
        {
            public Transform upper, lower, end;
            [Tooltip("Bone rotations relative to the shoulder/elbow/wrist or hip/knee/ankle target frames.")]
            public Quaternion upperBind = Quaternion.identity, lowerBind = Quaternion.identity, endBind = Quaternion.identity;
            Quaternion palmFrame=Quaternion.identity;
            Vector3 palmOffset;

            internal void CalibratePalm(int side)
            {
                palmOffset=new Vector3(side*.02f,.03f,.09f);
                if(!end)return;
                Transform index=null,pinky=null,middle=null;
                foreach(Transform joint in end)
                {
                    if(joint.name.EndsWith("Index1",StringComparison.Ordinal))index=joint;
                    if(joint.name.EndsWith("Pinky1",StringComparison.Ordinal))pinky=joint;
                    if(joint.name.EndsWith("Middle1",StringComparison.Ordinal))middle=joint;
                }
                if(!index || !pinky || !middle)return;
                var toWrist=endBind*Quaternion.Inverse(end.rotation);
                var distal=toWrist*(middle.position-end.position);
                var across=toWrist*(index.position-pinky.position);
                var normal=-side*Vector3.Cross(across,distal).normalized;
                palmFrame=Quaternion.LookRotation(normal,distal);
                palmOffset=distal*.68f+normal*.021f;
            }

            internal void PlacePalm(Vector3 contact,Quaternion facing,out Vector3 wrist,out Quaternion rotation)
            {
                rotation=facing*Quaternion.Inverse(palmFrame);
                wrist=contact-rotation*palmOffset;
            }

            internal void Drive(Transform a, Transform b, Transform c, Quaternion segmentFrame)
            {
                upper.SetPositionAndRotation(a.position, a.rotation * segmentFrame * upperBind);
                lower.SetPositionAndRotation(b.position, b.rotation * segmentFrame * lowerBind);
                end.SetPositionAndRotation(c.position, c.rotation * endBind);
            }
        }

        public Transform model, head;
        public Quaternion headBind = Quaternion.identity;
        public Chain leftArm, rightArm, leftLeg, rightLeg;
        public Renderer leftSleeve, rightSleeve;
        [Tooltip("Emissive front glass of the inspection lamp on the animated crew helmet.")]
        public Renderer helmetLens;

        [Header("Harpoon support while moving")]
        [Tooltip("Travel of the left shoulder in metres. X is right, Y is up and Z is forward. The support glove stays on the barrel.")]
        public Vector3 movingSupportShoulder = new(.035f, -.065f, .076f);
        [Tooltip("Elbow bend direction for the moving support arm, in view or character space.")]
        public Vector3 movingSupportPole = new(-.06f, -1f, .05f);

        [Header("First-person hand targets")]
        [Tooltip("Camera-space resting position of the right shoulder. The left arm mirrors X.")]
        public Vector3 shoulderOrigin = new Vector3(.18f, -.19f, .045f);
        [Tooltip("Back of the right suit armhole in camera space. The left mirrors X.")]
        public Vector3 shoulderReturn = new(.18f, -.26f, -.235f);
        [Tooltip("Forward travel of the shoulder girdle when reaching for a distant target (metres).")]
        [Range(0, .08f)] public float shoulderTravel = .045f;
        [Tooltip("Camera-space resting position of the right wrist. The left wrist mirrors X.")]
        public Vector3 restingWrist = new Vector3(.22f, -.215f, .37f);
        [Tooltip("Unarmed right wrist on deck. The left hand mirrors X.")]
        public Vector3 deckRestingWrist = new(.24f,-.265f,.32f);
        [Tooltip("Weapon-space wrist position and rotation while supporting the barrel.")]
        public Vector3 supportWrist = new Vector3(-.038f, -.057f, .116f);
        public Vector3 supportAngles = new Vector3(-14, 28, 50);
        [Tooltip("Weapon-space wrist position and rotation while holding the trigger grip.")]
        public Vector3 triggerWrist = new Vector3(.055f, -.132f, -.097f);
        public Vector3 triggerAngles = new Vector3(-37, -39, -70);
        [Header("First-person held objects (camera space)")]
        [Tooltip("Local offset of the receiver and both hand grips while two lines hold a catch.")]
        public Vector3 cooperativeGripOffset = new(.062f, -.071f, .094f);
        [Tooltip("Camera-space resting position outside precision aim.")]
        public Vector3 harpoonHip = new(.267f, -.198f, .352f), harpoonAim = new(0, -.135f, .35f);
        [Tooltip("Inspection posture, blending to the sight line when aiming.")]
        public Vector3 harpoonHipAngles = new(-3f, -10f, -4f);
        public Vector3 ballRest = new(.05f, -.16f, .43f), ballWind = new(.192f, -.036f, .326f), ballRelease = new(.10f, -.095f, .575f);
        [Tooltip("Wrist positions relative to the surface model's centre while cradling the ball.")]
        public Vector3 ballSupportWrist = new(-.1395f, -.0603f, -.1433f), ballThrowWrist = new(.1283f, -.0555f, -.1318f);
        public Vector3 ballWindRoll = new(-28f,5f,-44f);
        public Vector3 ballSupportAngles = new(-26.4f, -33.54f, 97.94f), ballThrowAngles = new(-21.95f, 35.22f, -95.63f);
        [Range(.15f, .65f)] public float salvageScale = .31f;
        [Tooltip("Right wrist offset from the salvage socket. The left wrist mirrors X.")]
        public Vector3 salvageWristOffset = new(.072f, .028f, -.034f);
        public Vector3 cradleCenter = new(0, -.235f, .54f);
        [Range(.4f, 1f)] public float cradleScale = .64f;

        [Tooltip("Optional local-space animation clips on the model hierarchy. Unkeyed bones follow the gameplay pose.")]
        public Motion[] motions = Array.Empty<Motion>();

        Transform[] bones;
        Vector3[] restPositions, restScales;
        Quaternion[] restRotations;
        [Header("Finger animation")]
        [Tooltip("Seconds to blend the glove from its displayed shape into a newly selected grip.")]
        [Range(.02f,.25f)] public float fingerSettleTime = .12f;

        // Only fingers cross-fade. The gun and both IK wrists stay on their sockets during the blend.
        Transform[] fingerBones;
        Quaternion[] previousFingers, blendFrom;
        float fingerBlendDuration, fingerBlendTime;
        bool fingersSampled;
        Motion playing;
        float elapsed;
        internal static readonly Quaternion DownwardSegment = Quaternion.LookRotation(Vector3.down, Vector3.forward);

        // A rigid receiver has to fit both arms at once. These spheres are expressed in
        // receiver-origin space, so translating the receiver keeps both hand poses intact.
        internal Vector3 ReachableHarpoon(Vector3 origin, Quaternion rotation, Vector3 leftShoulder,
            float leftReach, Vector3 rightShoulder, float rightReach, bool supporting)
        {
            Vector3 rightCenter = rightShoulder - rotation * triggerWrist;
            Vector3 right = rightCenter + Vector3.ClampMagnitude(origin - rightCenter, rightReach);
            if (!supporting) return right;
            Vector3 leftCenter = leftShoulder - rotation * supportWrist;
            if ((right - leftCenter).sqrMagnitude <= leftReach * leftReach) return right;
            Vector3 left = leftCenter + Vector3.ClampMagnitude(origin - leftCenter, leftReach);
            if ((left - rightCenter).sqrMagnitude <= rightReach * rightReach) return left;
            // Both spheres constrain the receiver. Project onto their common circle.
            Vector3 span = leftCenter - rightCenter;
            float distance = span.magnitude;
            if (distance < .0001f) return right;
            Vector3 axis = span / distance;
            float along = (rightReach * rightReach - leftReach * leftReach + distance * distance) / (2f * distance);
            Vector3 center = rightCenter + axis * Mathf.Clamp(along, -rightReach, rightReach);
            Vector3 radial = Vector3.ProjectOnPlane(origin - center, axis);
            float radius = Mathf.Sqrt(Mathf.Max(0f, rightReach * rightReach - along * along));
            return center + Vector3.ClampMagnitude(radial, radius);
        }

        internal Chain Arm(int index) => index == 0 ? leftArm : rightArm;
        internal Chain Leg(int index) => index == 0 ? leftLeg : rightLeg;

        internal void Prepare()
        {
            leftArm?.CalibratePalm(-1);
            rightArm?.CalibratePalm(1);
            if (motions.Length == 0 || !model) return;
            // Standalone Unity requires an Animator on the sampling root for native .anim clips.
            if (!model.TryGetComponent<Animator>(out _))
                model.gameObject.AddComponent<Animator>();
            bones = model.GetComponentsInChildren<Transform>(true);
            fingerBones = Array.FindAll(bones, t =>
                (leftArm.end && t != leftArm.end && t.IsChildOf(leftArm.end)) ||
                (rightArm.end && t != rightArm.end && t.IsChildOf(rightArm.end)));
            previousFingers = new Quaternion[fingerBones.Length];
            blendFrom = new Quaternion[fingerBones.Length];
            restPositions = new Vector3[bones.Length];
            restScales = new Vector3[bones.Length];
            restRotations = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                restPositions[i] = bones[i].localPosition;
                restScales[i] = bones[i].localScale;
                restRotations[i] = bones[i].localRotation;
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal float SampledFingerAngle()
        {
            float angle = 0;
            if (playing == null || bones == null) return angle;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != rightArm.end && bones[i].IsChildOf(rightArm.end))
                    angle = Mathf.Max(angle, Quaternion.Angle(restRotations[i], bones[i].localRotation));
            }
            return angle;
        }
#endif

        internal void BeginPose()
        {
            if (!fingersSampled) return;
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].SetLocalPositionAndRotation(restPositions[i], restRotations[i]);
                bones[i].localScale = restScales[i];
            }
        }

        internal void FinishPose(Action action, float dt)
        {
            Motion next = null;
            foreach (var motion in motions)
                if (motion != null && motion.action == action && motion.clip != null) { next = motion; break; }
            if (fingerBones == null) return;
            if (playing != next)
            {
                Array.Copy(previousFingers, blendFrom, previousFingers.Length);
                bool release = action == Action.Shoot || action == Action.Throw;
                fingerBlendDuration = !fingersSampled ? 0f : release ? .022f : fingerSettleTime;
                fingerBlendTime = 0f;
            }
            elapsed = playing == next ? elapsed + dt : 0;
            playing = next;
            if (next != null)
            {
                float duration = next.clip.length;
                float sample = elapsed * next.speed;
                if (duration > 0) sample = next.clip.isLooping ? Mathf.Repeat(sample, duration) : Mathf.Min(sample, duration);
                if (next.holdPose) sample = next.normalizedPose * duration;
                next.clip.SampleAnimation(model.gameObject, sample);
            }
            fingerBlendTime += dt;
            bool blending = fingerBlendTime < fingerBlendDuration;
            float weight = blending ? Mathf.SmoothStep(0f, 1f, fingerBlendTime / fingerBlendDuration) : 1f;
            for (int i = 0; i < fingerBones.Length; i++)
            {
                var joint = fingerBones[i];
                if (blending) joint.localRotation = Quaternion.Slerp(blendFrom[i], joint.localRotation, weight);
                previousFingers[i] = joint.localRotation;
            }
            fingersSampled = true;
        }
    }
}
