using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Raid
{
    [RequireComponent(typeof(CharacterController))]
    public sealed partial class DiverMotor : NetworkBehaviour
    {
        internal const float NormalViewDistance = 160f;
        public static readonly System.Collections.Generic.List<DiverMotor> ServerDivers = new();
        public DiverTuning tuning;
        [Header("Diver presentation")]
        public DiverAvatarRig crewAppearance;
        public DiverAvatarRig firstPersonAppearance;
        public float SpeedMultiplier = 1f, OxygenMultiplier = 1f, SafeDepthBonus, DepthOffset;
        private float _helplessTime, _trappedTime;
        private DepartureAir departureAir;

        public struct DiverState
        {
            public Vector3 Position;
            public float Yaw;
            public float Oxygen;
            public float Health, HypoxicSeconds;
            public float AirCapacity, ReserveAir;
            public bool ReserveSpent;
            public int ReserveCooldown;
            public float Stress;
            public bool Inside;
            public bool Trapped;
            public float Pitch;
            public Quaternion BodyRotation;
            public bool Dead, Consumed, SwallowedByVessel, Sprinting, MayReturn;
            public bool Noclip, FastMovement;
            public bool Lamp;
        }

        private readonly SyncVar<DiverState> _state = new();
        private CharacterController _controller;
        private InputActionMap _actions;
        private InputAction _move, _rise, _sink, _sprint, _look, _release, _capture, _watch, _return, _hydro, _scan;
        private Camera _camera;
        internal bool LocalViewReady => IsClientInitialized && IsOwner && AirCapacity > 0 && _camera && _camera.isActiveAndEnabled && _actions != null && _actions.enabled;
        private Renderer[] _body;
        private Vector3 _serverInput;
        private float _serverYaw, _serverPitch, _lastInputTime, _nextSend;
        private float _yaw, _pitch;
        private bool _serverSprint, _ownsTuning;
        private Vector3 _previousPosition;
        private float _indoorVerticalVelocity;
        private bool _serverJumpHeld, _serverJumpQueued, _localJumpQueued, _wasWalking;

        public float Oxygen => _state.Value.Oxygen;
        public float AirCapacity => _state.Value.AirCapacity > 0 ? _state.Value.AirCapacity : Mathf.Max(1f,tuning.oxygenCapacity*OxygenMultiplier);
        int tutorialLookThroughFrame=-1;
        // A paused or disabled local tutorial can't leave mouse input captured.
        internal bool TutorialControlsLook
        {
            get => Time.frameCount<=tutorialLookThroughFrame;
            set => tutorialLookThroughFrame=value ? Time.frameCount+1 : -1;
        }
        public float LocalLookMultiplier {get;set;} = 1f;
        internal Nereid.NereidFeedingCameraImpulse CameraImpulse {get;private set;}
        public void LookAtConsole(Vector3 point)
        {
            if(!IsOwner || _camera==null)return;
            Vector3 direction=point-_camera.transform.position;
            if(direction.sqrMagnitude<.01f)return;
            var angles=Quaternion.LookRotation(direction).eulerAngles;
            _yaw=angles.y;_pitch=Mathf.Clamp(Mathf.DeltaAngle(0,angles.x),-85,85);
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Vector3 qaSwimTarget;
        private float qaSwimUntil, qaMoveUntil, qaSwimStopDistance;
        private bool qaSwimBackground;
        private Vector2 qaMove;

        // Headless development replay of the ordinary movement axes, independent of mouse look.
        internal void QaMoveOwned(Vector2 axes, float seconds)
        {
            if (!IsOwner) return;
            qaMove = Vector2.ClampMagnitude(axes, 1f);
            qaMoveUntil = Time.unscaledTime + Mathf.Clamp(seconds, 0, 8);
        }

        internal void QaSwimToward(Vector3 point, float seconds, float stopDistance = 3f, bool background = false)
        {
            if (!IsOwner) return;
            qaSwimTarget = point;
            qaSwimUntil = Time.unscaledTime + seconds;
            qaSwimStopDistance = Mathf.Max(0, stopDistance);
            qaSwimBackground = background;
        }
#endif
        public static bool PressureEnabled => false;
        public float PressureStress => PressureEnabled?_state.Value.Stress:0;
        public bool IsInside => _state.Value.Inside;
        public bool IsWalking => !CheatNoclip && UsesIndoorWalking(_state.Value.Position);
        // Ground contacts are authoritative on the server; remote replicas do not run a CharacterController.
        public bool IsGrounded => NetworkObject!=null && IsServerInitialized && _controller!=null && _controller.enabled && _controller.isGrounded;
        public float Depth => Mathf.Max(0f, DepthOffset - _state.Value.Position.y);
        public float Health => _state.Value.Health;
        public bool IsHypoxic => !IsDead && _state.Value.HypoxicSeconds>0;
        public float HypoxiaSeverity => IsHypoxic?Mathf.Clamp01(.12f+_state.Value.HypoxicSeconds/20f):0;
        public bool IsHelpless => IsDead || (Nereid.NereidVessel.Active==null && Oxygen<=0);
        public bool IsTrapped => IsServerInitialized ? _trappedTime > 0f || raidCaptive>0 : _state.Value.Trapped;
        // The helmet lamp state every client needs for water and equipment lighting.
        public bool LampOn => _state.Value.Lamp;
        internal Renderer ObserverLampLens { get; set; }
        public Vector3 HelmetLampOrigin => transform.position + Vector3.up * .6f;
        public Quaternion ViewRotation => Quaternion.Euler(_state.Value.Pitch, _state.Value.Yaw, 0f);

        public void SetLamp(bool on)
        {
            if (!IsOwner || !IsClientInitialized) return;
            SetLampServer(on);
        }

        [ServerRpc]
        private void SetLampServer(bool on)
        {
            var state = _state.Value;
            if (state.Lamp == on) return;
            state.Lamp = on;
            _state.Value = state;
        }
        public Vector3 AimDirection => Quaternion.Euler(_serverPitch, _serverYaw, 0f) * Vector3.forward;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            skillEquipment=GetComponent<HarpoonTool>();
            _controller.enabled = false;
            _body = GetComponentsInChildren<Renderer>();
            if (tuning == null)
            {
                tuning = ScriptableObject.CreateInstance<DiverTuning>();
                _ownsTuning = true;
            }
            _state.UpdateSettings(new SyncTypeSettings(Mathf.Max(0.02f, tuning.sendInterval)));
            raidGripView.OnChange+=RaidGripChanged;
        }

        readonly SyncVar<ulong> voiceIdentity = new();
        internal ulong VoiceIdentity => voiceIdentity.Value;

        public override void OnStartServer()
        {
            ServerDivers.Add(this);
            // FishySteamworks supplies the authenticated owner address, including the host client.
            voiceIdentity.Value = Owner.IsValid && Owner.IsAuthenticated && ulong.TryParse(Owner.GetAddress(), out var id) ? id : 0;
            ResetRaidGrip();
            departureAir = default;
            usedReserve=false;reserveSeconds=reserveReadyAt=dashUntil=dashReadyAt=dryDuration=0;
            rearmedAtDeck=false;swimVelocity=Vector3.zero;
            _controller.enabled = true;
            _previousPosition = transform.position;
            _serverYaw = transform.eulerAngles.y;
            _lastInputTime = float.NegativeInfinity;
            ResetIndoorMovement();
            _wasWalking=UsesIndoorWalking(transform.position);
            _state.Value = new DiverState
            {
                Position = transform.position,
                Yaw = _serverYaw,
                BodyRotation = transform.rotation,
                Oxygen = tuning.oxygenCapacity,
                AirCapacity = tuning.oxygenCapacity,
                Health = 100f,
                Inside = IsSealedInterior(transform.position),
                Lamp = true
            };
        }

        public override void OnStopServer()
        {
            ServerDivers.Remove(this);
            RemoveDeathBody();
            _controller.enabled = false;
            _serverInput = Vector3.zero;
            ResetIndoorMovement();
        }

        public override void OnStartClient()
        {
            observedHealth = -1;
            audioTravel = 0;
            ClientCrew.Add(this);
            seenRaidBreak=raidBreakSequence.Value;
            raidBreakAt=-10;
            if(!IsServerInitialized)
            {
                handFrom=0;
                handChangedAt=Time.unscaledTime;
                raisingHands=RaidGripVisual!=0;
            }
            RaidHandBlend=0;
            FaceGripPose=false;
            if (!IsServerInitialized)
            {
                transform.SetPositionAndRotation(_state.Value.Position, Quaternion.Euler(0f, _state.Value.Yaw, 0f));
            }
            if (!IsOwner) return;
            _yaw = _state.Value.Yaw;
            _pitch = _state.Value.Pitch;
            SetCameraGrip(0);
            eyeFollowing=false;
            _localJumpQueued=false;
            var view = new GameObject("Diver Camera", typeof(Camera));
            view.transform.SetParent(transform, false);
            view.transform.localPosition = Vector3.up * 0.6f;
            view.tag = "MainCamera";
            _camera = view.GetComponent<Camera>();
            _camera.nearClipPlane = 0.05f;
            _camera.farClipPlane = NormalViewDistance;
            _camera.fieldOfView = 80f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = RenderSettings.fogColor;
            if (!FindAnyObjectByType<AudioListener>()) view.AddComponent<AudioListener>();
            if(Nereid.NereidVessel.Active!=null)view.AddComponent<HypoxiaLens>().Bind(this);
            CameraImpulse=view.AddComponent<Nereid.NereidFeedingCameraImpulse>();
            view.AddComponent<FishingFeel>().Bind(this);
            foreach (var bodyRenderer in _body) bodyRenderer.enabled = false;
            BuildInput();
            bool lockCursor=!UI.UiInputGate.Active || (Application.isFocused&&!UI.UiInputGate.Blocked);
            Cursor.lockState = lockCursor?CursorLockMode.Locked:CursorLockMode.None;
            Cursor.visible = !lockCursor;
        }

        public override void OnStopClient()
        {
            ClientCrew.Remove(this);
            Spectating=null;
            mouthSubject=null;
            mouthView=null;
            if(deathShade!=null)Destroy(deathShade.transform.parent.gameObject);
            _localJumpQueued=false;
            if (_camera == null) return;
            _actions?.Disable();
            _actions?.Dispose();
            _actions = null;
            Destroy(_camera.gameObject);
            _camera = null;
            CameraImpulse = null;
            foreach (var bodyRenderer in _body) bodyRenderer.enabled = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void BuildInput()
        {
            _actions = new InputActionMap("Diver");
            _move = _actions.AddAction("Move", InputActionType.Value);
            _move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _rise = _actions.AddAction("Rise", InputActionType.Button, "<Keyboard>/space");
            _sink = _actions.AddAction("Sink", InputActionType.Button, "<Keyboard>/leftCtrl");
            _sprint = _actions.AddAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
            _look = _actions.AddAction("Look", InputActionType.Value, "<Mouse>/delta");
            _release = _actions.AddAction("ReleaseCursor", InputActionType.Button, "<Keyboard>/escape");
            _scan=_actions.AddAction("ScanWater",InputActionType.Button,"<Keyboard>/v");
            _hydro=_actions.AddAction("HydroDash",InputActionType.Button,RaidWorld.Instance?.progression.hydroBinding ?? "<Keyboard>/b");
            _capture = _actions.AddAction("CaptureCursor", InputActionType.Button, "<Mouse>/rightButton");
            _watch = _actions.AddAction("SpectateCrew", InputActionType.Button, "<Mouse>/leftButton");
            _return = _actions.AddAction("ReturnToVessel", InputActionType.Button, "<Keyboard>/e");
            _actions.Enable();
        }

        private void Update()
        {
            if (!IsClientInitialized || !IsOwner || _actions == null) return;
            if (!UI.UiInputGate.Active && _release.WasPressedThisFrame()) SetCursor(false);
            bool pointer = UI.CheatPanel.PointerActive;
            if (!pointer && !UI.UiInputGate.Active && _capture.WasPressedThisFrame() && Application.isFocused) SetCursor(true);
            bool controlling = Application.isFocused && (pointer || Cursor.lockState == CursorLockMode.Locked) && !UI.UiInputGate.Blocked;
            if(IsDead)
            {
                if(controlling && !pointer && _watch.WasPressedThisFrame())CycleSpectator();
                if(controlling && !pointer && CanRespawn && _return.WasPressedThisFrame())RequestRespawn();
                return;
            }
            ApplyLookInputForFrame();
            if(controlling && _hydro.WasPressedThisFrame())StartHydroDash();
            if(controlling && _scan.WasPressedThisFrame())ScanWater();
            bool walking=!CheatNoclip && UsesIndoorWalking(transform.position);
            if(!controlling||!walking)_localJumpQueued=false;
            else if(_rise.WasPressedThisFrame())_localJumpQueued=true;
            if (Time.unscaledTime < _nextSend) return;
            _nextSend = Time.unscaledTime + Mathf.Max(0.02f, tuning.sendInterval);
            Vector2 move = controlling ? _move.ReadValue<Vector2>() : Vector2.zero;
            float vertical = walking ? (controlling&&_localJumpQueued?1f:0f) : controlling ? _rise.ReadValue<float>() - _sink.ReadValue<float>() : 0f;
            bool sprint = walking && controlling && _sprint.IsPressed();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!walking && !UI.UiInputGate.Blocked && Time.unscaledTime < qaMoveUntil) move = qaMove;
            bool qaMaySwim = qaSwimBackground
                ? !UI.UiInputGate.WorldLoading && !UI.UiInputGate.Modal && !UI.UiInputGate.PointerReserved && Time.unscaledTime >= UI.UiInputGate.ResumeAt
                : !UI.UiInputGate.Blocked;
            if (!walking && qaMaySwim && Time.unscaledTime < qaSwimUntil &&
                (qaSwimTarget - (transform.position + Vector3.up * .6f)).sqrMagnitude > qaSwimStopDistance * qaSwimStopDistance)
            {
                LookAtConsole(qaSwimTarget);
                move = Vector2.up;
                vertical = 0;
            }
#endif
            SubmitInput(new Vector3(move.x, vertical, move.y), _yaw, _pitch, sprint);
            _localJumpQueued=false;
        }

        int lastLookFrame=-1;

        internal void ApplyLookInputForFrame()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (IsOwner && Time.unscaledTime < qaAimUntil)
            {
                var direction = qaAimPoint - (transform.position + Vector3.up * .6f);
                if (direction.sqrMagnitude > .001f)
                {
                    var angles = Quaternion.LookRotation(direction).eulerAngles;
                    _yaw = Mathf.Repeat(angles.y, 360f);
                    _pitch = Mathf.Clamp(Mathf.DeltaAngle(0, angles.x), -85f, 85f);
                    if (_camera) _camera.transform.SetPositionAndRotation(transform.position + Vector3.up * .6f,
                        Quaternion.Euler(_pitch, _yaw, 0));
                    SubmitInput(Vector3.zero, _yaw, _pitch, false);
                    return;
                }
            }
#endif
            if(lastLookFrame==Time.frameCount || !IsClientInitialized || !IsOwner || IsDead || _look==null ||
               !Application.isFocused || Cursor.lockState!=CursorLockMode.Locked || UI.CheatPanel.PointerActive ||
               UI.UiInputGate.Blocked && !UI.UiInputGate.MonitorLook)return;
            lastLookFrame=Time.frameCount;
            var mouse=_look.ReadValue<Vector2>();
            if (TutorialControlsLook && mouse.sqrMagnitude>80f*80f) TutorialControlsLook=false;
            Vector2 look=TutorialControlsLook ? Vector2.zero : mouse*tuning.lookSensitivity*LocalLookMultiplier;
            SetCameraGrip(CameraGrip);
            if(cameraGrip!=0)
            {
                SteerCaptiveView(look);
                return;
            }
            _yaw=Mathf.Repeat(_yaw+look.x,360f);
            _pitch=Mathf.Clamp(_pitch-look.y,-85f,85f);
            if(_camera)_camera.transform.SetPositionAndRotation(eyeFollowing ? followedEye : transform.position+Vector3.up*.6f,
                Quaternion.Euler(_pitch,_yaw,0));
        }

        [ServerRpc]
        private void SubmitInput(Vector3 axes, float yaw, float pitch, bool sprint)
        {
            if(IsDead)return;
            if (!Finite(axes.x) || !Finite(axes.y) || !Finite(axes.z) || !Finite(yaw) || !Finite(pitch)) return;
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
            if(!CheatNoclip && UsesIndoorWalking(transform.position))
            {
                // A jump request must not normalize away forward/strafe speed.
                Vector2 planar=Vector2.ClampMagnitude(new Vector2(axes.x,axes.z),1);
                _serverInput=new Vector3(planar.x,Mathf.Clamp(axes.y,-1,1),planar.y);
                bool jump=axes.y>.5f;
                if(jump&&!_serverJumpHeld)_serverJumpQueued=true;
                _serverJumpHeld=jump;
            }
            else
            {
                _serverInput = Vector3.ClampMagnitude(axes, 1f);
                _serverJumpQueued=false;_serverJumpHeld=axes.y>.5f;
            }
            _serverYaw = Mathf.Repeat(yaw, 360f);
            _serverPitch = Mathf.Clamp(pitch, -85f, 85f);
            _serverSprint = sprint;
            _lastInputTime = Time.unscaledTime;
        }

        private void FixedUpdate()
        {
            if (!IsServerInitialized) return;
            DiverState state = _state.Value;
            if(state.Dead){AdvanceDeath(state);return;}
            bool active = !(RaidWorld.Instance?.GoshaKnocked(this)??false) && Time.unscaledTime - _lastInputTime <= Mathf.Max(0.02f, tuning.inputTimeout);
            bool tetheredBait=RaidWorld.Instance?.IsCageBait(this)==true;
            Vector3 axes = active && !IsHelpless && !IsTrapped && !tetheredBait ? _serverInput : Vector3.zero;
            float speedScale = state.FastMovement ? FastMovementScale : 1f;
            float verticalLimit = Mathf.Max(0f, tuning.verticalSpeed) * speedScale;
            var beforeMove = transform.position;
            bool walking=!state.Noclip && UsesIndoorWalking(transform.position);
            if(walking)
            {
                swimVelocity=Vector3.zero;
                var vessel=Nereid.NereidVessel.Active;
                if(!_wasWalking){_indoorVerticalVelocity=0;_serverJumpQueued=false;_serverJumpHeld=_serverInput.y>.5f;}
                bool grounded=_controller.isGrounded;
                if(grounded&&_indoorVerticalVelocity<0)_indoorVerticalVelocity=-2;
                if(_serverJumpQueued&&active&&!IsHelpless&&!IsTrapped&&grounded)
                    _indoorVerticalVelocity=Mathf.Sqrt(2*Mathf.Max(.1f,vessel.indoorGravity)*Mathf.Max(0,vessel.indoorJumpHeight));
                _serverJumpQueued=false;
                _indoorVerticalVelocity-=Mathf.Max(.1f,vessel.indoorGravity)*Time.fixedDeltaTime;
                Vector3 direction=Quaternion.Euler(0,_serverYaw,0)*new Vector3(axes.x,0,axes.z);
                float speed=Mathf.Max(0,vessel.indoorWalkSpeed)*equipmentPace*SpeedMultiplier*speedScale*(_serverSprint?Mathf.Max(1,tuning.sprintMultiplier):1);
                if(skillEquipment?.HandsFull==true)speed*=Mathf.Lerp(.68f,1,Mathf.Clamp(Personal(SkillLine.CargoCarry),0,.65f));
                if(PressureEnabled && state.Stress>=tuning.stressDanger)speed*=.5f;
                var collision=_controller.Move((direction*speed+Vector3.up*_indoorVerticalVelocity)*Time.fixedDeltaTime);
                if((collision&CollisionFlags.Above)!=0&&_indoorVerticalVelocity>0)_indoorVerticalVelocity=0;
                if((collision&CollisionFlags.Below)!=0&&_indoorVerticalVelocity<0)_indoorVerticalVelocity=-2;
            }
            else
            {
                _indoorVerticalVelocity=0;_serverJumpQueued=false;
                Vector3 direction = Quaternion.Euler(_serverPitch, _serverYaw, 0f) * new Vector3(axes.x, 0f, axes.z);
                direction = Vector3.ClampMagnitude(direction + Vector3.up * axes.y, 1f);
                float speed = Mathf.Max(0f,tuning.swimSpeed)*equipmentPace*speedScale*(SpeedMultiplier+Personal(SkillLine.Fins));
                if(skillEquipment?.HandsFull==true)speed*=Mathf.Lerp(.68f,1,Mathf.Clamp(Personal(SkillLine.CargoCarry),0,.65f));
                bool inHatch=Nereid.NereidAirlock.Active?.Contains(transform.position)==true;
                if(inHatch)dashUntil=0;
                else
                {
                    float threshold = Personal(SkillLine.OxygenSurge);
                    if (threshold > 0 && state.Oxygen <= AirCapacity * threshold)
                        speed *= 1 + (RaidWorld.Instance?.progression?.oxygenSurgeBoost ?? 0);
                }
                if(PressureEnabled && state.Stress>=tuning.stressDanger) speed*=.5f;
                Vector3 velocity = direction * speed;
                velocity.y = Mathf.Clamp(velocity.y, -verticalLimit, verticalLimit);
                bool freeSwimming = !state.Noclip && !IsTrapped && !tetheredBait && !IsHelpless;
                if (freeSwimming)
                {
                    var swimTuning = RaidWorld.Instance?.progression;
                    bool stroking = velocity.sqrMagnitude > .0001f;
                    float alignment = Vector3.Dot(swimVelocity.normalized, velocity.normalized);
                    bool accelerating = stroking && alignment >= 0;
                    float acceleration = accelerating
                        ? (swimTuning?.swimStartAcceleration ?? 18f) * (1 + Mathf.Clamp(Personal(SkillLine.SwimStart), 0, .60f))
                        : swimTuning?.swimBrakingAcceleration ?? 18f;
                    if (inHatch) acceleration = Mathf.Max(acceleration, accelerating ? 34f : 46f);
                    float response = acceleration / Mathf.Max(.1f, tuning.swimSpeed);
                    if (stroking && swimVelocity.sqrMagnitude > .0001f)
                    {
                        response *= 1 + .5f * (1 - alignment) * Mathf.Clamp(Personal(SkillLine.SwimmingTurn), 0, .50f);
                    }
                    swimVelocity = Vector3.Lerp(swimVelocity, velocity, 1 - Mathf.Exp(-response * Time.fixedDeltaTime));
                    if (!stroking && swimVelocity.sqrMagnitude < .000004f) swimVelocity = Vector3.zero;
                }
                else swimVelocity=velocity;
                swimVelocity.y=Mathf.Clamp(swimVelocity.y,-verticalLimit,verticalLimit);
                var waterVelocity=swimVelocity;
                var coast=Nereid.ProceduralReef.Active;
                if (freeSwimming && !state.Inside && !inHatch)
                {
                    bool abyss = RaidWorld.Instance && RaidWorld.Instance.CurrentDepth != 1;
                    waterVelocity += AmbientCurrentAt(transform.position, abyss);
                    if (!abyss && coast && coast.Layout != null)
                        waterVelocity = coast.Layout.ApplyBoundaryCurrent(transform.position, waterVelocity);
                }
                resolvingSwimContacts = freeSwimming;
                var collision=MoveSwimmer(waterVelocity*Time.fixedDeltaTime);
                resolvingSwimContacts = false;
                if((swimVelocity.y>0 && (collision&CollisionFlags.Above)!=0) ||
                   (swimVelocity.y<0 && (collision&CollisionFlags.Below)!=0))swimVelocity.y=0;
            }
            TickBlastImpulse(Time.fixedDeltaTime);
            var world = RaidWorld.Instance;
            var chamber = Nereid.NereidAirlock.Active;
            if (world && chamber && chamber.CrossesOutward(beforeMove, transform.position))
            {
                if (world.FirstPractice && !world.CanLeaveTutorial(this))
                {
                    _controller.enabled = false;
                    transform.position = beforeMove;
                    _controller.enabled = !state.Noclip;
                    swimVelocity = Vector3.zero;
                }
                else if (chamber.SeaHalf(beforeMove))
                    world.RecordTutorialSeaExit(this);
            }
            _wasWalking=walking;
            transform.rotation = Quaternion.Euler(0f, _serverYaw, 0f);

            state.Position = transform.position;
            state.Yaw = _serverYaw;
            state.Pitch = _serverPitch;
            state.BodyRotation=transform.rotation;
            state.Sprinting=walking && _serverSprint && active && axes.sqrMagnitude>.04f && (state.Position-_previousPosition).sqrMagnitude>.000001f;
            state.Inside = IsSealedInterior(state.Position);
            state.Trapped = IsTrapped;
            TickExpeditionSkills(state.Inside,Time.fixedDeltaTime);
            var lockRoom = Nereid.NereidAirlock.Active;
            bool wetInLock = !state.Inside && lockRoom != null && world != null && lockRoom.Contains(state.Position);
            float drainSeconds = departureAir.DrainSeconds(Time.fixedDeltaTime, wetInLock,
                wetInLock ? world.Airlock : default, tuning.airlockBreathingWindow);
            float expeditionRecovery=world?.TeamSkillFactor(SkillLine.DeepVessel)??0;
            float recovery=1+(world?.TeamSkillFactor(SkillLine.ShipOxygen)??0)+expeditionRecovery;
            float medicalRecovery=1+(world?.TeamSkillFactor(SkillLine.Medical)??0)+expeditionRecovery;
            state.AirCapacity=Mathf.Max(1f,tuning.oxygenCapacity*OxygenMultiplier);
            state.Oxygen = Mathf.Clamp(state.Oxygen + (state.Inside ? tuning.oxygenRecovery * recovery * Time.fixedDeltaTime : -drainSeconds),
                0f, state.AirCapacity);
            if(PressureEnabled)
            {
                float depthExcess = state.Inside ? 0f : Mathf.Max(0f, DepthOffset - state.Position.y - tuning.safeDepth - SafeDepthBonus);
                float verticalExcess = walking?0:Mathf.Max(0f, Mathf.Abs(state.Position.y - _previousPosition.y) / Time.fixedDeltaTime - verticalLimit - 0.01f);
                float stressChange = state.Inside ? -1f : (depthExcess + verticalExcess)*(1-Mathf.Clamp(Personal(SkillLine.ExpeditionSuit),0,.55f));
                state.Stress = Mathf.Clamp(state.Stress + stressChange * Time.fixedDeltaTime, 0f, 100f);
                if(!state.Inside && state.Stress>=tuning.stressDanger)
                    state.Oxygen=Mathf.Max(0,state.Oxygen-tuning.stressOxygenDrain*drainSeconds*(1-Mathf.Clamp(Personal(SkillLine.Seal),0,.75f)));
            }
            else state.Stress=0;
            _previousPosition = state.Position;
            var vesselHere=Nereid.NereidVessel.Active;
            if(vesselHere!=null)
            {
                if(state.Oxygen<=0 && !ReserveBreath(state.Inside,state.Oxygen,Time.fixedDeltaTime))
                {
                    state.HypoxicSeconds+=Time.fixedDeltaTime;
                    float damage=tuning.suffocationDamagePerSecond*Mathf.Lerp(1,1.55f,Mathf.Clamp01(state.HypoxicSeconds/15));
                    state.Health=Mathf.Max(0,state.Health-damage*Time.fixedDeltaTime);
                }
                else
                {
                    state.HypoxicSeconds=0;
                    if(state.Inside)state.Health=Mathf.Min(100,state.Health+tuning.onboardHealingPerSecond*medicalRecovery*Time.fixedDeltaTime);
                }
                state.ReserveAir=state.Oxygen<=0?reserveSeconds:0;
                state.ReserveSpent=usedReserve;
                state.ReserveCooldown=usedReserve?Mathf.CeilToInt(Mathf.Max(0,reserveReadyAt-Time.time)):0;
                _state.Value=state;
                bool swallowed=vesselHere.InsideJaws(state.Position+Vector3.up*.35f);
                if(swallowed || state.Health<=0f){BeginDeath(swallowed, swallowedByVessel: swallowed);return;}
            }
            else _state.Value=state;
            _trappedTime = Mathf.Max(0f, _trappedTime-Time.fixedDeltaTime);
            _helplessTime = state.Oxygen <= 0f ? _helplessTime+Time.fixedDeltaTime : 0f;
            if (vesselHere==null && _helplessTime >= tuning.helplessWindow)
            {
                Teleport(Nereid.NereidDeckNavigation.CrewSpawn(OwnerId,new Vector3(0,1.2f,1)));
                Rescue();
            }
        }

        public void ApplyExternalMotion(Vector3 displacement)
        {
            if (!IsServerInitialized || IsDead || !Finite(displacement.x) || !Finite(displacement.y) || !Finite(displacement.z)) return;
            MoveSwimmer(Vector3.ClampMagnitude(displacement, 2f));
        }
        public void ApplyTetherMotion(Vector3 displacement)
        {
            if(!IsServerInitialized)return;
            float before=transform.position.y;
            ApplyExternalMotion(displacement);
            // Friendly transport must not create a second rapid-ascent penalty on top
            // of the participant's own swim input. Actual depth pressure still applies.
            _previousPosition.y+=transform.position.y-before;
        }

        public void Teleport(Vector3 position)
        {
            if (!IsServerInitialized || IsDead) return;
            _controller.enabled=false; transform.position=position; _controller.enabled=!CheatNoclip;
            if(CheatNoclip)RememberFlightOrigin(position);
            _previousPosition=position;
            swimVelocity=Vector3.zero;blastVelocity=Vector3.zero;dashUntil=0;
            ResetIndoorMovement();_wasWalking=!CheatNoclip && UsesIndoorWalking(position);
            _serverInput=Vector3.zero;_lastInputTime=float.NegativeInfinity;
            var state=_state.Value; state.Position=position; state.Inside=IsSealedInterior(position); _state.Value=state;
        }

        public void DamageOxygen(float amount)
        {
            if (!IsServerInitialized || IsDead || !Finite(amount)) return;
            var state=_state.Value; state.Oxygen=Mathf.Max(0,state.Oxygen-Mathf.Max(0,amount)); _state.Value=state;
        }

        internal void DamageFromCreature(float amount)
        {
            if(!IsServerInitialized)return;
            DamageOxygen(amount*(1-Mathf.Clamp(Personal(SkillLine.Armor),0,.70f)));
        }

        public void Trap() { if(IsServerInitialized && !IsDead) _trappedTime=tuning.trappedDuration; }
        public void Rescue()
        {
            if (!IsServerInitialized) return;
            if(IsDead)
            {
                if(!CanBeRescued)return;
                ReviveAt(transform.position);
                return;
            }
            ThreatDirector.Instance?.RescueDefenseVictim(this);
            _trappedTime=0; _helplessTime=0;
            var state=_state.Value; state.Oxygen=Mathf.Max(state.Oxygen,tuning.rescueOxygen); _state.Value=state;
        }

        float observedHealth=-1,pendingBlood,nextDamagePlume;
        Vector3 audioPosition;
        float audioTravel;
        bool audioDead, audioInside;

        private void LateUpdate()
        {
            if (!IsClientInitialized) return;
            UpdateRaidHands();
            if (!IsServerInitialized)
            {
                float blend = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.02f, tuning.sendInterval));
                transform.position = Vector3.Lerp(transform.position, _state.Value.Position, blend);
                Quaternion rotation=IsDead?_state.Value.BodyRotation:Quaternion.Euler(0f,_state.Value.Yaw,0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, rotation, blend);
            }
            float health=Health;
            float loss=observedHealth<0?0:Mathf.Max(0,observedHealth-health);
            if (observedHealth >= 0)
            {
                var sounds = RaidWorld.Instance?.Sounds;
                if (IsDead && !audioDead) sounds?.Shot(WorldSound.DiverDeath, transform.position);
                else if (loss > .05f) sounds?.Shot(WorldSound.DiverHurt, transform.position);
                float travel = Vector3.Distance(transform.position, audioPosition);
                if (IsHelpless || audioInside != IsInside || travel > 2.8f) audioTravel = 0;
                else if ((audioTravel += travel) >= (IsInside ? .92f : 2.4f))
                {
                    sounds?.Shot(IsInside ? WorldSound.DeckStep : WorldSound.DiverKick, transform.position);
                    audioTravel = 0;
                }
            }
            audioPosition=transform.position;audioDead=IsDead;audioInside=IsInside;
            observedHealth=health;
            if(IsInside)pendingBlood=0;
            else
            {
                pendingBlood+=loss;
                if(pendingBlood>.15f && Time.time>=nextDamagePlume)
                {
                    var side=transform.right*(IsOwner?.36f:.14f);
                    var source=transform.position+side+transform.forward*.24f+Vector3.up*.32f;
                    UnderwaterParticles.Blood(source,side+transform.forward*.12f,Mathf.Lerp(.37f,.86f,pendingBlood/13f),impact:pendingBlood>2.5f);
                    pendingBlood=0;
                    nextDamagePlume=Time.time+.43f;
                }
            }
            if (IsOwner && _camera != null) UpdateOwnerView();
        }

        private void OnGUI()
        {
            if(UI.UiInputGate.Active) return;
            if (!IsClientInitialized || !IsOwner) return;
            GUI.Box(new Rect(16f, Screen.height - 112f, 420f, 96f), "");
            GUI.Label(new Rect(28f, Screen.height - 104f, 400f, 24f),
                $"Oxygen {Oxygen:F0}/{tuning.oxygenCapacity:F0}   Depth {Depth:F1}m   Stress {PressureStress:F0}%");
            GUI.Label(new Rect(28f, Screen.height - 78f, 400f, 24f),
                Oxygen <= 0f ? "OUT OF OXYGEN — waiting for rescue" : IsTrapped ? "TRAPPED — teammate: hold F nearby" : PressureStress>=tuning.stressDanger ? "PRESSURE DANGER: slowed / oxygen loss — ascend slowly" : PressureStress>=tuning.stressWarning ? "PRESSURE WARNING: return to safe depth" : IsInside ? "SEALED SUBMARINE — oxygen recovering" : "UNDERWATER");
            GUI.Label(new Rect(28f, Screen.height - 52f, 400f, 24f), "WASD / Space / Ctrl / Shift   Esc: cursor   RMB: look");
            GUI.Label(new Rect(Screen.width * 0.5f - 5f, Screen.height * 0.5f - 10f, 20f, 20f), "+");
        }

        internal static bool IsSealedInterior(Vector3 p) => Nereid.NereidVessel.Active!=null
            ? Nereid.NereidVessel.Active.ContainsSealed(p)
            : Mathf.Abs(p.x) < 6f && p.z > -8f && p.z < 8f && p.y > 0f && p.y < 4f;
        private static bool UsesIndoorWalking(Vector3 p) => Nereid.NereidVessel.Active!=null&&Nereid.NereidVessel.Active.ContainsWalkingDeck(p);
        private void ResetIndoorMovement()
        {_indoorVerticalVelocity=0;_serverJumpHeld=false;_serverJumpQueued=false;_localJumpQueued=false;_wasWalking=false;}
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static void SetCursor(bool captured)
        {
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
        }

        private void OnDestroy()
        {
            _actions?.Dispose();
            if (_ownsTuning) Destroy(tuning);
        }
    }
}
