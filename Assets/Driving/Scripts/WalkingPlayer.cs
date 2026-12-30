using UnityEngine;
using Key = UnityEngine.InputSystem.Key;
namespace Driving
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class WalkingPlayer : MonoBehaviour
    {
        public CharacterController controller;
        public Transform visual;
        public Animator animator;
        public Transform[] legs,arms;
        public bool stationaryPedestrian;
        [SerializeField] AudioClip gunfireCry;
        GunfireCry cry;
        Vector3 escapeDirection;
        internal bool Fleeing { get; private set; }
        [Tooltip("Horizontal offset from spawn to each end of the patrol route, in metres.")]
        public Vector2 patrolOffset;
        [Tooltip("Optional world-space patrol points. Two or more points replace the offset patrol.")]
        public Vector3[] patrolWaypoints = System.Array.Empty<Vector3>();
        int patrolWaypoint;
        internal PedestrianPopulation.Walker passer;
        bool HasPatrol => passer != null || patrolOffset != Vector2.zero || patrolWaypoints is { Length: >= 2 };
        bool walkingOutbound;
        float blockedTime;
        WalkingRoute route;
        internal Vector3 RouteStep(Vector3 destination, Transform target, float dt, float stopShort = 0f) =>
            (route ??= new WalkingRoute()).Next(controller, destination, target, dt, stopShort);
        public float walkSpeed=3.3f;
        public float runSpeed=4f;
        public float turnSpeed=180f;
        [Tooltip("Maximum facing speed for camera-relative player movement, in degrees per second.")]
        [Min(1f)] public float playerTurnSpeed = 330f;
        const float TurnRampTime = .08f;
        float angularSpeed;
        [Tooltip("Minimum speed toward the player required to knock them down (m/s).")]
        [Min(.1f)] public float knockdownSpeed = 2.5f;
        [Tooltip("Minimum vehicle speed into the pedestrian (m/s).")]
        [Min(.1f)] public float vehicleKnockdownSpeed = 4.2f;
        const float SevereVehicleStrikeSpeed = 30f / 3.6f;
        [Tooltip("HP before a knockdown. Zero uses the default health pool.")]
        [Min(0)] public int boxingKnockdownHits;
        public bool IsDead { get; private set; }
        public bool IsFallen => ragdoll != null;
        internal WalkerRagdoll CurrentRagdoll => ragdoll;
        WalkerRagdoll ragdoll;
        PedestrianGetUp getUp;
        HeroPunch punch, finishingPose;

        internal void ExitGuard()
        {
            PointerGuard = false;
            if (!InGuard) return;
            // Release guard movement and queued attacks now, keeping the current rival during a sprint.
            punch.BeginFinish(IsRunning);
            finishingPose = punch;
            ApproachTarget = null;
            PracticeTarget = null;
            punch = null;
        }

        readonly HeroPunch.StrikeHistory strikeHistory = new();
        internal int PlayerKickPercent = FightSettings.DefaultKickPercent;
        internal static int MaxStamina => FightSettings.StaminaCapacity;
        const float StaminaRefillSeconds = 3f;
        // Keep the fill ratio when the player changes the number of segments mid-fight.
        double staminaFraction = 1d;
        internal float Stamina => (float)(staminaFraction * MaxStamina);
        float restDelay;

        void SpendStamina(int strikes)
        {
            staminaFraction = Mathf.Max(0f, Stamina - strikes) / (double)MaxStamina;
            restDelay = .35f;
        }

        void RecoverStamina(float dt)
        {
            if (Stamina >= MaxStamina || Attacking || dt <= 0f) return;
            float wait = Mathf.Min(restDelay, dt);
            restDelay -= wait;
            staminaFraction = System.Math.Min(1d, staminaFraction + (dt - wait) / StaminaRefillSeconds);
        }

        internal void QueueRight() => punch.QueueRight();
        RelaxedHands relaxedHands;
        Animator handRig;
        RuntimeAnimatorController handController;
        AudioSource punchWhooshSource;
        static AudioClip[] punchWhooshes;
        int lastPunchWhoosh = -1;
        internal SparringArena Arena { get; set; }
        internal PistolController Gun { get; set; }
        internal bool InGuard => punch != null && !punch.RecoveryOnly;
        internal bool HandsBusy => punch != null || finishingPose != null || FacingOpponent || (Gun && Gun.HoldingPistol);
        internal BoxingOpponent Opponent { get; set; }
        internal BoxingOpponent ApproachTarget { get; private set; }
        internal ShotReaction PracticeTarget { get; private set; }
        float approachStride;
        internal bool PointerGuard { get; private set; }
        internal bool FacingOpponent => !(Gun && Gun.HoldingPistol) && Opponent && Opponent.Fighting(this);

        void FaceOpponent(float dt = 0f)
        {
            var direction = Vector3.ProjectOnPlane(Opponent.transform.position - transform.position, Vector3.up);
            if (direction.sqrMagnitude <= .000001f) return;
            var facing = Quaternion.LookRotation(direction);
            transform.rotation = dt > 0f && Opponent.Group != null && !Blocking
                ? Quaternion.RotateTowards(transform.rotation, facing, (Attacking ? 1440f : 540f) * dt) : facing;
        }

        const float DodgeDuration = .2f;
        float dodgeTime, dodgeCooldown;
        Vector3 dodgeDirection;
        bool triggerHeld;
        float blockRetryDelay;
        internal bool BlockingAt(float contactAge) => InGuard && punch.BlockingAt(contactAge);
        internal bool Blocking => InGuard && punch.Blocking;
        internal bool Staggered => punch != null && punch.Staggered;
        internal float ContactAge => punch?.ContactAge ?? 0f;
        internal float AttackRemaining => punch?.AttackRemaining ?? 0f;
        internal bool Attacking => punch != null && punch.Attacking;
        internal bool HasQueuedStrike => punch != null && punch.QueuedPlayerStrikes > 0;
        internal bool DrawingStrike => punch != null && punch.DrawingStrike;
        internal float WindupRemaining => punch?.WindupRemaining ?? 0f;
        internal Transform ContactBone => punch?.ContactBone;
        internal bool IsKicking => punch != null && punch.IsKick;
        internal int StrikeDamage => IsKicking ? 2 : 1;
        internal void AimStrike(Vector3 head, Vector3 chest, bool blocked) => punch?.AimAt(head, chest, blocked);
        internal int HitsTaken { get; private set; }
        internal const int DefaultHealth = 10;
        internal int MaxHealth => boxingKnockdownHits > 0 ? boxingKnockdownHits : DefaultHealth;
        internal float HealthFraction => IsFallen || getUp != null ? 0f : Mathf.Clamp01(1f - (float)HitsTaken / MaxHealth);
        bool recoverOnPlayground, playerFall;
        float settledTime;
        TopDownCamera fallCamera;
        SceneModeSwitch defeatModes;
        Collider[] impactCandidates = new Collider[32];
        RaycastHit[] walkingObstacles = new RaycastHit[8];
        public bool IsWalking {get;private set;}
        Burnable bodyFire;
        internal bool IsBurning => bodyFire && bodyFire.IsBurning;

        internal void ToggleFire()
        {
            if (IsBurning) { bodyFire.Extinguish(); return; }
            if (!IsWalking) return;
            if (!TryGetComponent(out bodyFire))
            {
                bodyFire = gameObject.AddComponent<Burnable>();
                bodyFire.size = new Vector3(.95f, .85f, .9f);
                bodyFire.collideWithOwner = true;
                bodyFire.surfaceLightOffset = .68f;
                bodyFire.intensity = .65f;
                bodyFire.smoke = .55f;
                bodyFire.anchor = animator && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
                bodyFire.localOffset = bodyFire.anchor ? Vector3.zero : Vector3.up * .9f;
            }
            bodyFire.Ignite();
        }
        public float MovementAmount {get;private set;}
        internal Vector3 GroundVelocity {get;private set;}
        public bool IsRunning {get;private set;}
        // Sprint input starts the restriction immediately. Ground speed covers the last braking stride.
        internal bool RunningWithPistol => IsRunning || GroundVelocity.magnitude > walkSpeed + .02f;
        [Min(.1f)] public float runAccelerationTime=1.2f;
        [Min(.05f)] public float runDecelerationTime=.3f;
        float runProgress;
        internal float RunBlend => Mathf.Min(runProgress, GroundVelocity.magnitude / Mathf.Max(.1f, runSpeed));
        WalkStopPose walkStop;
        Vector3 lastStride;
        float stopTime, strideRun;
        float falling,phase;
        float snowEffort, snowHold, leftArmLift, rightArmLift;
        void ResetRun()
        {
            angularSpeed = 0f;
            stopTime = snowEffort = snowHold = leftArmLift = rightArmLift = 0f;
            walkStop?.Cancel();
            dodgeTime = dodgeCooldown = 0f;
            runProgress=0;
            IsRunning=false;
            if(animator) { animator.SetFloat("RunBlend",0); animator.SetBool("Running",false); animator.SetFloat("Speed",0); }
        }
        public bool ControlsLocked {get;private set;}
        public void SetControlsLocked(bool locked)
        {
            if (locked) punch = finishingPose = null;
            ControlsLocked=locked; MovementAmount=0; ResetRun();
        }
        SnowFootprints footprints;
        Vector3 safePosition;
        Transform walkingParent;
        bool seated;
        ParticleSystem breath;

        static readonly System.Collections.Generic.List<WalkingPlayer> activeWalkers = new();
        internal static System.Collections.Generic.IReadOnlyList<WalkingPlayer> ActiveWalkers => activeWalkers;

        void OnEnable()
        {
            activeWalkers.Add(this);
            if (!controller) controller = GetComponent<CharacterController>();
            VehicleController.PedestrianContact(controller, true, true);
            ragdoll?.RegisterContacts(true);
        }

        void OnDisable()
        {
            passer?.LeaveBench();
            activeWalkers.Remove(this);
            VehicleController.PedestrianContact(controller, false, true);
            ragdoll?.RegisterContacts(false);
        }

        void Awake()
        {
            if (!TryGetComponent<FootstepAudio>(out _)) gameObject.AddComponent<FootstepAudio>();
            breath = ColdBreath.Attach(this);
            if (breath) breath.gameObject.SetActive(!seated);
        }

        internal void SitIn(VehicleController vehicle, SedanEntryMotion entry, MixamoCarEntry importedEntry = null)
        {
            punch = null;
            if (bodyFire) bodyFire.Extinguish();
            if (!seated) walkingParent = transform.parent;
            if (!controller) controller = GetComponent<CharacterController>();
            controller.enabled = false;
            IsWalking = false;
            seated = true;
            if (breath) breath.gameObject.SetActive(false);
            GroundVelocity = Vector3.zero;
            if (visual) visual.gameObject.SetActive(true);
            transform.SetParent(vehicle.transform, true);
            if (vehicle.TryGetComponent<ArticulatedBus>(out _))
            {
                transform.SetLocalPositionAndRotation(ArticulatedBus.DriverSeat, Quaternion.identity);
                if (animator && animator.isHuman && animator.runtimeAnimatorController)
                {
                    if (Gun) Gun.Pistol?.ReleasePose();
                    TrafficOccupant.Pose(vehicle.transform, transform, animator);
                }
                return;
            }
            if (importedEntry)
            {
                importedEntry.HoldDrivingPose();
                return;
            }
            if (animator && animator.isHuman && animator.GetBoneTransform(HumanBodyBones.Hips)
                && vehicle.TryGetComponent<VehicleInteractions>(out var panels)
                && panels.panels.Length > 0 && panels.panels[0])
            {
                if (!entry)
                {
                    animator.enabled = true;
                    if (Gun) Gun.Pistol?.ReleasePose();
                    animator.Play("Idle", 0, 0f);
                    animator.Update(0f);
                    // Switching directly to a car should give the same pose as entering through the door.
                    if (panels.useSedanEntryMotion && animator.runtimeAnimatorController)
                    {
                        var motion = animator.GetComponent<MixamoCarEntry>();
                        if (!motion) motion = animator.gameObject.AddComponent<MixamoCarEntry>();
                        float speed = animator.speed;
                        if (motion.Begin(vehicle.transform, panels.panels[0], this, panels.driverSeatOffset, panels.useZhiguliDrivingPose))
                        {
                            motion.HoldDrivingPose();
                            animator.speed = speed;
                            return;
                        }
                    }
                    entry = animator.GetComponent<SedanEntryMotion>();
                    if (!entry) entry = animator.gameObject.AddComponent<SedanEntryMotion>();
                    entry.Begin(vehicle.transform, panels.panels[0], this, panels.driverSeatOffset);
                }
                entry.HoldDrivingPose();
                animator.enabled = false;
            }
            else
            {
                transform.localRotation = Quaternion.identity;
                transform.localPosition = new Vector3(-.4f, -.32f, .05f);
            }
        }

        void Start()
        {
            var model = visual ? visual.gameObject : gameObject;
            if (stationaryPedestrian || HasPatrol || TryGetComponent<BoxingOpponent>(out _))
                CharacterMeshes.RegisterNpc(model);
            else CharacterMeshes.OnSpawn(model);
            if (!IsWalking && !seated) SetWalking(stationaryPedestrian || HasPatrol, transform.position);
        }
        public void SetWalking(bool walking,Vector3 position)
        {
            StopEscape();
            passer?.LeaveBench();
            if (TryGetComponent<ShotReaction>(out var reaction)) reaction.ResetPose();
            punch = finishingPose = null;
            strikeHistory.Reset();
            HitsTaken = 0;
            if (!walking && bodyFire) bodyFire.Extinguish();
            if(!controller) controller=GetComponent<CharacterController>();
            if (getUp != null)
            {
                getUp.Finish();
                getUp = null;
            }
            if (IsFallen)
            {
                if (IsDead)
                {
                    IsDead = false;
                    if (TryGetComponent<OpponentPistol>(out var pistol)) pistol.Attach();
                    if (breath) breath.gameObject.SetActive(true);
                }
                if (defeatModes) defeatModes.CancelDefeat();
                defeatModes = null;
                if (fallCamera && fallCamera.target == ragdoll.Pelvis) fallCamera.target = transform;
                ragdoll.Restore();
                ragdoll = null;
                if (animator) animator.enabled = true;
            }
            if (seated)
            {
                transform.SetParent(walkingParent, true);
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                if (walking && visual) visual.gameObject.SetActive(true);
                if (animator)
                {
                    animator.enabled = true;
                    if (animator.isActiveAndEnabled) animator.Play("Idle", 0, 0f);
                }
                seated = false;
                if (breath) breath.gameObject.SetActive(true);
            }
            footprints=GetComponent<SnowFootprints>(); if(footprints) footprints.ResetStride();
            controller.enabled=false; transform.position=position; falling=0; IsWalking=walking;
            GroundVelocity=Vector3.zero;
            blastVelocity=Vector3.zero;
            MovementAmount=0;
            ResetRun();
            ControlsLocked=false;
            if(visual) visual.gameObject.SetActive(walking);
            if(animator && walking) { animator.SetFloat("Speed",0); animator.SetBool("Running",false); }
            route?.Reset();
            if(walking) { safePosition=position; walkingOutbound=true; patrolWaypoint=0; blockedTime=0; }
            controller.enabled=walking;
        }
        Vector3 blastVelocity;

        internal void RunOver()
        {
            if (!IsFallen || IsDead || playerFall) return;
            MarkDead();
        }

        void MarkDead()
        {
            StopEscape();
            IsDead = true;
            if (TryGetComponent<OpponentPistol>(out var pistol)) pistol.Drop();
            if (breath)
            {
                breath.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                breath.gameObject.SetActive(false);
            }
        }

        internal void EjectFrom(VehicleController car, Vector3 velocity)
        {
            // Keep the seated bone pose until physics takes over.
            transform.SetParent(walkingParent, true);
            seated = false;
            IsWalking = true;
            if (breath) breath.gameObject.SetActive(true);
            Fall(Vector3.zero, transform.position, 0f, recover: true);
            ragdoll.LaunchThroughWindshield(car, velocity);
        }

        internal void ApplyBlast(Vector3 velocity)
        {
            if (!IsWalking) return;
            if (IsFallen)
            {
                ragdoll.Pelvis.GetComponent<Rigidbody>().AddForce(velocity, ForceMode.VelocityChange);
                return;
            }
            if (WalkerRagdoll.HasSkeleton(animator))
            {
                Fall(velocity, controller.bounds.center, .25f, animator.isHuman);
                return;
            }
            blastVelocity += velocity;
        }

        internal void TakePunch(WalkingPlayer attacker, Vector3 point, bool jab = false)
        {
            if (!IsWalking || ControlsLocked) return;
            HitsTaken += attacker.StrikeDamage;
            var direction = Vector3.ProjectOnPlane(transform.position - attacker.transform.position, Vector3.up).normalized;
            if (HitsTaken < MaxHealth)
            {
                if (animator && animator.TryGetComponent<LooseHat>(out var hat) &&
                    HeroPunch.IsHeadHit(animator.GetBoneTransform(HumanBodyBones.Head).position, point))
                    hat.Drop(direction);
                // The AI pauses steering during hit recovery. Turn before sampling that pose.
                bool isOpponent = TryGetComponent<BoxingOpponent>(out _);
                if (direction != Vector3.zero && isOpponent)
                    transform.rotation = Quaternion.LookRotation(-direction);
                punch ??= new HeroPunch(animator, null, strikeHistory);
                punch.Interrupt(direction, point, jab, kicked: isOpponent && attacker.IsKicking);
                if (Gun && (Gun.Selected || Gun.SwitchingWeapon)) punch.RecoveryOnly = true;
                return;
            }
            Fall(direction * 2.1f, point, 0f, recover: false);
            if (TryGetComponent<BoxingOpponent>(out var npc)) npc.Defeated(attacker);
        }

        internal void TakeShot(WalkingPlayer shooter, int damage, Vector3 point, Vector3 direction)
        {
            if (IsDead || !IsWalking) return;
            HitsTaken = Mathf.Min(MaxHealth, HitsTaken + damage);
            if (HitsTaken < MaxHealth && !IsFallen)
            {
                ReactToGunfire(direction);
                return;
            }
            if (!IsFallen)
                Fall(GroundVelocity + direction * .65f, point, 0f, recover: false, cause: FallCause.Shot);
            if (!IsDead) MarkDead();
            HitsTaken = MaxHealth;
            ragdoll.ShotImpulse(point, direction);
            if (TryGetComponent<BoxingOpponent>(out var opponent))
            {
                if (shooter && shooter.Opponent == opponent) opponent.Defeated(shooter);
                else opponent.Retaliating = false;
            }
        }

        internal void FallFromShot(Vector3 direction)
        {
            Fall(direction * 2f, controller.bounds.center, 0f, recover: false, cause: FallCause.PlayerShot);
        }

        enum FallCause { Other, Shot, PlayerShot }

        void Fall(Vector3 velocity, Vector3 contact, float rollover, bool recover, FallCause cause = FallCause.Other, bool severeStrike = false)
        {
            passer?.LeaveBench();
            getUp = null;
            HitsTaken = 0;
            recoverOnPlayground = recover;
            settledTime = 0f;
            SetControlsLocked(true);
            GroundVelocity = Vector3.zero;
            controller.enabled = false;
            if (animator) animator.enabled = false;
            playerFall = cause == FallCause.PlayerShot || FindFirstObjectByType<VehicleInput>()?.walker == this;
            ragdoll = new WalkerRagdoll(this, animator, velocity, contact, rollover, severeStrike && !playerFall,
                supportFeet: cause == FallCause.Shot || cause == FallCause.PlayerShot);
            fallCamera = Object.FindFirstObjectByType<TopDownCamera>();
            if (fallCamera && fallCamera.target == transform) fallCamera.target = ragdoll.Pelvis;
            // Only a player defeat triggers the camera effect.
            if (!recover && playerFall)
            {
                MarkDead();
                defeatModes = FindFirstObjectByType<SceneModeSwitch>();
                defeatModes?.BeginDefeat(this);
            }
        }

        internal static Vector2 KeyboardMovement => new Vector2((DesktopInput.Held(Key.D)?1:0)-(DesktopInput.Held(Key.A)?1:0),(DesktopInput.Held(Key.W)?1:0)-(DesktopInput.Held(Key.S)?1:0));
        internal Vector2 WalkInput => Arena ? KeyboardMovement + new Vector2(
            (DesktopInput.Held(Key.RightArrow) ? 1 : 0) - (DesktopInput.Held(Key.LeftArrow) ? 1 : 0),
            (DesktopInput.Held(Key.UpArrow) ? 1 : 0) - (DesktopInput.Held(Key.DownArrow) ? 1 : 0)) : KeyboardMovement;

        void Update()
        {
            if (SceneModeSwitch.IsPaused) return;
            if (!IsWalking) return;
            if (blastVelocity.sqrMagnitude > .01f && controller.enabled)
            {
                controller.Move(blastVelocity * Time.deltaTime);
                blastVelocity = Vector3.MoveTowards(blastVelocity, Vector3.zero, 5f * Time.deltaTime);
            }
            if (Fleeing || HasPatrol) return;
            if (stationaryPedestrian)
            {
                if (!IsFallen && !controller.isGrounded) Move(Vector2.zero, Time.deltaTime);
                return;
            }
            if (TopDownCamera.FreeCameraActive) { punch?.HoldBlock(false); return; }
            dodgeCooldown = Mathf.Max(0f, dodgeCooldown - Time.deltaTime);
            var pad=GamepadControls.Current;
            if(ControlsLocked && !IsFallen) return;
            if (pad.ResetPressed || (DesktopInput.Pressed(Key.R) && !(Gun && Gun.HoldingPistol)))
            {
                ReturnToSafeGround();
                return;
            }
            if(IsFallen) return;
            var camera = Camera.main;
            var follow = camera ? camera.GetComponent<TopDownCamera>() : null;
            var input = WalkInput;
            bool keyboard = input.sqrMagnitude > 0f;
            if (keyboard)
            {
                pad.RunHeld = DesktopInput.Held(Key.LeftShift) || DesktopInput.Held(Key.RightShift);
                // Walking with WASD must not replace the stick used to aim a gamepad attack.
                if (pad.RunHeld) pad.Move = input;
            }
            if (Gun && Gun.HoldingPistol)
            {
                bool aimStrafe = (Gun.AimRequested(pad) || (!Gun.Selected && Gun.CanAimPistol)) && !pad.RunHeld;
                MoveWithStick(keyboard ? input : pad.Move, camera.transform.rotation, Time.deltaTime,
                    pad.RunHeld, aimStrafe || (follow && follow.EyeView && follow.target == transform));
                return;
            }
            bool gameplay = follow && follow.GameplayMouse;
            bool punchClick = gameplay && DesktopInput.LeftPressed;
            bool blockClick = gameplay && DesktopInput.RightPressed;
            bool usePointer = (punchClick || blockClick) && follow.OverheadView;
            HandleBoxingInput(pad, blockClick, usePointer ? (Vector2?)DesktopInput.Position : null, punchClick);
            if (Arena && gameplay)
            {
                Arena.MoveAim(DesktopInput.LookDelta);
                Arena.ApplyAim(input);
            }
            if (Staggered && punch.SteppingBack)
            {
                dodgeTime = 0f;
                ApplyMovement(Vector3.zero, Time.deltaTime, false);
                return;
            }
            bool strafe = follow && follow.EyeView && follow.target == transform;
            var rotation = camera ? camera.transform.rotation : transform.rotation;
            bool dodge = gameplay && DesktopInput.Pressed(Key.Space) && InGuard;
            if (keyboard || dodgeTime > 0f || dodge)
                MoveKeyboard(input, rotation, Time.deltaTime, keyboard && pad.RunHeld, strafe, dodge);
            else
                MoveWithStick(pad.Move, rotation, Time.deltaTime, pad.RunHeld, strafe);
        }

        internal void MoveKeyboard(Vector2 input, Quaternion cameraRotation, float dt, bool run,
            bool strafe, bool dodge)
        {
            if (!InGuard || run || Staggered) dodgeTime = 0f;
            else if (dodge && dodgeCooldown <= 0f && !Attacking)
            {
                if (input == Vector2.zero) input = Vector2.down;
                dodgeDirection = CameraRelative(input.normalized, cameraRotation);
                dodgeTime = DodgeDuration;
                dodgeCooldown = .65f;
            }
            if (dodgeTime > 0f)
            {
                ApplyMovement(dodgeDirection, dt, false);
                dodgeTime = Mathf.Max(0f, dodgeTime - dt);
                return;
            }
            MoveWithStick(input, cameraRotation, dt, run, strafe);
        }

        internal void HandleBoxingInput(GamepadControls.Frame pad, bool mouseBlockPressed = false,
            Vector2? pointer = null, bool mouseAttackPressed = false)
        {
            if (!IsWalking || ControlsLocked || !animator || !animator.isHuman || !animator.isActiveAndEnabled) return;
            bool pressed = mouseBlockPressed || (pad.BlockHeld && !triggerHeld);
            triggerHeld = pad.BlockHeld;
            if (IsRunning && pad.RunHeld && pad.Move.sqrMagnitude > .0001f) return;
            if (pressed && !Blocking)
            {
                HoldBlock(true, timed: true);
                if (Blocking && (Arena || FacingOpponent))
                {
                    var attacker = Arena ? Arena.RivalForAction(true, pointer) : Opponent.Group?.Lead;
                    if (attacker) Opponent = attacker;
                }
                if (Blocking && FacingOpponent) FaceOpponent();
                if (Blocking && ActionFacing(pointer) is Quaternion facing)
                {
                    PointerGuard = true;
                    transform.rotation = facing;
                }
            }
            if (Blocking) return;
            if (pad.LeaveGuardPressed) punch?.LeaveGuard();
            else if (pad.AttackPressed || mouseAttackPressed)
            {
                var kind = UnityEngine.Random.Range(0, 100) < PlayerKickPercent ? StrikeKind.Kick : StrikeKind.Punch;
                var facing = ActionFacing(pointer);
                BoxingOpponent target = null;
                if (!mouseAttackPressed && !pointer.HasValue)
                    target = AimWithStick(pad.Move, out facing);
                else if (Arena) target = Arena.RivalForAction(false, pointer);
                else if (FacingOpponent && Opponent.Group is { } group && pointer.HasValue && Camera.main is { } view)
                {
                    var aim = SparringArena.Aim(view, transform.position + Vector3.up, pointer.Value, transform.rotation);
                    target = group.PickTarget(view, pointer.Value, aim * Vector3.forward);
                }
                if (target && target != Opponent)
                {
                    bool paid = Attacking && ContactAge < 0f;
                    if (!paid && Stamina < 1f) return;
                    if (punch != null)
                    {
                        if (!punch.Redirect(kind)) return;
                        if (!paid) SpendStamina(1);
                        Opponent = target;
                        SelectStrikeTarget();
                        return;
                    }
                    Opponent = target;
                }
                if (FacingOpponent) FaceOpponent();
                Strike(kind, facing: facing);
            }
        }

        BoxingOpponent AimWithStick(Vector2 stick, out Quaternion? facing)
        {
            facing = null;
            if (stick.sqrMagnitude <= .0001f)
            {
                if (!FacingOpponent) facing = transform.rotation;
                return null;
            }
            var camera = Camera.main;
            var direction = CameraRelative(stick, camera ? camera.transform.rotation : Quaternion.identity);
            var rival = BoxingOpponent.RivalInDirection(this, direction.normalized);
            if (!rival) facing = Quaternion.LookRotation(direction);
            return rival;
        }

        Quaternion? ActionFacing(Vector2? pointer)
        {
            if (!pointer.HasValue || FacingOpponent) return null;
            if (Arena) return Arena.ActionDirection(pointer.Value);
            var view = Camera.main;
            if (!view) return null;
            return SparringArena.Aim(view, transform.position + Vector3.up, pointer.Value, transform.rotation);
        }

        void StartGuard(StrikeKind? opening)
        {
            punch = new HeroPunch(animator, opening, strikeHistory);
            if (finishingPose == null) return;
            // A fresh click during the victory transition starts from the visible pose.
            punch.BlendInFromCurrentPose();
            finishingPose = null;
        }

        internal void MaintainGuard()
        {
            if (punch == null) StartGuard(null);
            punch.MaintainGuard();
        }

        internal void HoldBlock(bool held, bool timed = false)
        {
            // Keep this timer across guard changes so sprinting cannot reset a failed block.
            if (held && timed)
            {
                if (blockRetryDelay > 1e-6f || Blocking || (punch != null && punch.RecoveryOnly)) return;
                blockRetryDelay = FightSettings.BlockWindow + FightSettings.MissRecovery;
            }
            if (held && punch == null)
            {
                PointerGuard = false;
                StartGuard(null);
            }
            punch?.HoldBlock(held, timed);
        }

        internal void AbsorbPunch(Vector3 direction)
        {
            blockRetryDelay = 0f;
            punch?.Absorb(direction);
        }

        internal bool RecoilingFromBlock => punch != null && punch.RecoilingFromBlock;
        internal Vector3 GuardPoint => punch.GuardPoint;
        internal void RecoilFromBlock(Vector3 point) => punch?.RecoilFromBlock(point);

        void SelectStrikeTarget()
        {
            ApproachTarget = BoxingOpponent.StrikeTarget(this, out approachStride, out var practice);
            PracticeTarget = practice;
        }

        internal void Strike(StrikeKind kind = StrikeKind.Punch, bool opponentAttack = false, Quaternion? facing = null)
        {
            if (!IsWalking || ControlsLocked || !animator || !animator.isHuman || !animator.isActiveAndEnabled) return;
            // Reserve one unit for each queued strike. Cancellation costs nothing.
            if (!opponentAttack && Stamina < 1 + (punch?.QueuedPlayerStrikes ?? 0)) return;
            PointerGuard = facing.HasValue;
            if (punch == null)
            {
                if (facing.HasValue) transform.rotation = facing.Value;
                StartGuard(kind);
                if (!opponentAttack)
                {
                    SpendStamina(1);
                    SelectStrikeTarget();
                }
            }
            else if (!opponentAttack) punch.Strike(kind, facing);
            if (opponentAttack) punch.PrepareOpponentStrike(kind);
        }

        internal void ReactToGunfire(Vector3 direction)
        {
            if (!gunfireCry || !IsWalking || IsFallen || IsDead || ControlsLocked) return;
            var away = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            escapeDirection = away == Vector3.zero ? transform.forward : away;
            if (Fleeing) return;
            Fleeing = true;
            passer?.InterruptRoute();

            route?.Reset();
            if (TryGetComponent<BoxingOpponent>(out var opponent)) opponent.Retaliating = false;
            cry ??= new GunfireCry(transform, gunfireCry);
            cry.Play();
        }

        void StopEscape()
        {
            Fleeing = false;
            cry?.Stop();
        }

        void RunFromGunfire(float dt)
        {
            route ??= new WalkingRoute();
            escapeDirection = route.EscapeHeading(controller, escapeDirection);
            var heading = new Vector2(escapeDirection.x, escapeDirection.z);
            MoveWithStick(heading, Quaternion.identity, dt, true);
        }

        void WalkPatrol(float dt)
        {
            var offset = new Vector3(patrolOffset.x, 0, patrolOffset.y);
            bool hasWaypoints = patrolWaypoints is { Length: >= 2 };
            var target = hasWaypoints ? patrolWaypoints[patrolWaypoint] : safePosition + (walkingOutbound ? offset : -offset);
            var delta = target - transform.position;
            delta.y = 0;
            if (delta.magnitude < .15f || blockedTime > .6f)
            {
                route?.Reset();
                if (hasWaypoints) patrolWaypoint = (patrolWaypoint + 1) % patrolWaypoints.Length;
                else walkingOutbound = !walkingOutbound;
                blockedTime = 0;
                return;
            }
            var step = RouteStep(target, null, dt);
            var direction = step.normalized * Mathf.Clamp01(step.magnitude / (walkSpeed * dt));
            MoveWithStick(new Vector2(direction.x, direction.z), Quaternion.identity, dt, false);
            blockedTime = Vector3.Dot(GroundVelocity, direction) < walkSpeed * .25f ? blockedTime + dt : 0;
        }
        // Scripted movement uses the actor’s own heading. Player input uses the camera.
        public void Move(Vector2 input,float deltaTime) => Move(input,deltaTime,false);
        internal void Move(Vector2 input,float deltaTime,bool runHeld)
        {
            if(!IsWalking||ControlsLocked||!controller||!controller.enabled) return;
            if(transform.position.y < -8f) { ReturnToSafeGround(); return; }
            if (InGuard)
            {
                MoveKeyboard(input, transform.rotation, deltaTime, runHeld, false, false);
                return;
            }
            transform.Rotate(0,Mathf.Clamp(input.x,-1,1)*turnSpeed*deltaTime,0,Space.World);
            var movement=transform.forward*Mathf.Clamp(input.y,-1,1);
            ApplyMovement(movement,deltaTime,runHeld, finishStep: input.x == 0f);
        }
        static Vector3 CameraRelative(Vector2 input, Quaternion cameraRotation)
        {
            // Screen right stays horizontal even when looking straight down and Euler yaw is ambiguous.
            var right = Vector3.ProjectOnPlane(cameraRotation * Vector3.right, Vector3.up).normalized;
            return right * input.x + Vector3.Cross(right, Vector3.up) * input.y;
        }

        public void MoveWithStick(Vector2 input,Quaternion cameraRotation,float deltaTime)
        {
            MoveWithStick(input,cameraRotation,deltaTime,false);
        }
        public void MoveWithStick(Vector2 input,Quaternion cameraRotation,float deltaTime,bool runHeld)
            => MoveWithStick(input, cameraRotation, deltaTime, runHeld, false);
        internal void MoveWithStick(Vector2 input,Quaternion cameraRotation,float deltaTime,bool runHeld,bool strafe, float? sprintSpeed = null)
        {
            if(!IsWalking||ControlsLocked||!controller||!controller.enabled) return;
            if(transform.position.y < -8f) { ReturnToSafeGround(); return; }
            var movement = CameraRelative(Vector2.ClampMagnitude(input, 1f), cameraRotation);
            if (strafe && Gun && Gun.CanAimPistol && !Gun.Selected)
            {
                // Start facing the unarmed target while the hands put the pistol away.
                // Use input, not velocity, so a wall or a braking step cannot steer the turn.
                var heading = Opponent && Opponent.Fighting(this)
                    ? Vector3.ProjectOnPlane(Opponent.transform.position - transform.position, Vector3.up)
                    : movement;
                if (heading.sqrMagnitude > .0001f) TurnForWeapon(heading, deltaTime);
                else angularSpeed = 0f;
            }
            else if (strafe || (!runHeld && (FacingOpponent || InGuard)) || movement.sqrMagnitude <= .0001f)
            {
                // The sight advances the same turn in LateUpdate after the camera moves.
                if (!(Gun && Gun.WantsAim && Gun.Pistol.TurningToAim)) angularSpeed = 0f;
            }
            else if (stationaryPedestrian || HasPatrol)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(movement), 540f * deltaTime);
            else
            {
                float remaining = TurnToward(movement, deltaTime, playerTurnSpeed);
                // Keep input aligned with the screen, shortening the stride during a reversal.
                movement *= Mathf.SmoothStep(1f, .15f, Mathf.InverseLerp(45f, 145f, remaining));
            }
            ApplyMovement(movement,deltaTime,runHeld, finishStep: true, sprintSpeed: sprintSpeed);
        }

        // A half-turn including acceleration and braking fits inside the shorter .42 s holster.
        internal float TurnForWeapon(Vector3 direction, float dt) => TurnToward(direction, dt, 560f);

        float TurnToward(Vector3 movement, float dt, float maxSpeed)
        {
            float yaw = transform.eulerAngles.y;
            float targetYaw = Mathf.Atan2(movement.x, movement.z) * Mathf.Rad2Deg;
            float delta = Mathf.DeltaAngle(yaw, targetYaw);
            float angle = Mathf.Abs(delta);
            float acceleration = maxSpeed / TurnRampTime;
            // Brake within the remaining angle, and never carry momentum into an opposite turn.
            if (angularSpeed * delta < 0f) angularSpeed = 0f;
            float limit = Mathf.Min(maxSpeed, Mathf.Sqrt(2f * acceleration * angle));
            angularSpeed = Mathf.MoveTowards(angularSpeed, Mathf.Sign(delta) * limit, acceleration * dt);
            float step = Mathf.Min(angle, Mathf.Abs(angularSpeed) * dt);
            transform.rotation = Quaternion.Euler(0f, yaw + Mathf.Sign(delta) * step, 0f);
            if (step >= angle) angularSpeed = 0f;

            return angle - step;
        }
        Vector3 FinishStep(float dt)
        {
            // Integrate the decelerating stride, including a frame that spans the stop.
            if (dt <= 0f) return lastStride;
            float elapsed = Mathf.Min(dt, stopTime);
            var next = lastStride * (1f - elapsed / stopTime);
            var average = (lastStride + next) * (.5f * elapsed / dt);
            lastStride = next;
            stopTime -= elapsed;
            return average;
        }

        // VehicleInput owns the direction while manual controls are locked.
        internal void WalkToBus(Vector3 movement, float dt) => ApplyMovement(movement, dt, false);

        void ApplyMovement(Vector3 movement,float deltaTime,bool runHeld, bool finishStep = false, float? sprintSpeed = null)
        {
#if UNITY_EDITOR
            using var measureWalkerMovement = DriveMainTrace.Measure(MainPart.WalkerMovement);
#endif
            var snow = footprints ? footprints.Ground : DeformableSnow.Active;
            var bounds=controller.bounds;
            var feet=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            float waist=bounds.size.y*.55f;
            float radius=Mathf.Min(bounds.extents.x,bounds.extents.z);
            float dt=Mathf.Max(0,deltaTime);
            bool moving=movement.sqrMagnitude>.0001f;
            runProgress=moving ? Mathf.MoveTowards(runProgress,runHeld?1f:0f,
                dt/Mathf.Max(.05f,runHeld?runAccelerationTime:runDecelerationTime)) : 0;
            bool freeStride = finishStep && !stationaryPedestrian && !HasPatrol && punch == null && !FacingOpponent;
            if (!freeStride) stopTime = 0f;
            bool braking = !moving && stopTime > 0f;
            float gait = braking ? strideRun : runProgress;
            float speed = Mathf.Lerp(passer?.Pace ?? walkSpeed, sprintSpeed ?? runSpeed, gait);
            if (!freeStride || (Gun && Gun.AimingPistol)) walkStop?.Cancel();
            else if (moving) walkStop?.Resume();
            else if (braking && stopTime >= .14f && walkStop?.Active != true &&
                     animator && animator.isActiveAndEnabled && animator.isInitialized && animator.isHuman)
            {
                var state = animator.GetCurrentAnimatorStateInfo(0);
                if (state.IsName("Walk") || state.IsName("Run"))
                {
                    if (walkStop == null || walkStop.Rig != animator) walkStop = new WalkStopPose(animator);
                    walkStop.Begin(lastStride * speed, stopTime, gait);
                }
            }
            if (braking) movement = FinishStep(dt);
            if (dodgeTime > 0f)
                speed = 4.5f * Mathf.Min(1f, dodgeTime / Mathf.Max(dt, .0001f));
            else if (InGuard && !stationaryPedestrian && !runHeld && moving)
                speed = Mathf.Min(speed, punch.StepSpeed(transform.InverseTransformDirection(movement)));
            var step = movement * (speed * dt);
            float requested=step.magnitude;
            float frontDepth = 0f;
            if(snow && requested>0) step=snow.LimitWalkingStep(feet,step,radius,waist,out frontDepth);
            if (step.sqrMagnitude > 0f) step = LimitStepAtVehicle(bounds, step);
            falling=controller.isGrounded?-2f:Mathf.Max(falling-22f*deltaTime,-25f);
            var before=transform.position;
#if UNITY_EDITOR
            using (DriveMainTrace.Measure(MainPart.ControllerMove))
#endif
                controller.Move(step+Vector3.up*(falling*deltaTime));
            GroundVelocity=deltaTime>0 ? Vector3.ProjectOnPlane(transform.position-before,Vector3.up)/deltaTime : Vector3.zero;
            MovementAmount=requested>0 ? Mathf.Clamp01(movement.magnitude*step.magnitude/requested) : 0f;
            if (!stationaryPedestrian && !HasPatrol && !Fleeing)
            {
                // Use a standing knee height so each raised knee cannot switch the gait off.
                float knee = bounds.size.y * .28f;
                float effort = moving && controller.isGrounded && GroundVelocity.sqrMagnitude > .01f
                    ? Mathf.InverseLerp(knee, knee + bounds.size.y * .15f, frontDepth) : 0f;
                // Bridge brief dips from a boot cutting into the sample ahead of the capsule.
                if (effort >= snowEffort) snowHold = .1f;
                else snowHold -= dt;
                if (!moving || effort >= snowEffort || snowHold <= 0f)
                    snowEffort = Mathf.MoveTowards(snowEffort, effort, dt / (moving ? .22f : .14f));
            }
            if (braking && speed > 0f)
                MovementAmount = dt > 0f ? Mathf.Min(MovementAmount, GroundVelocity.magnitude / speed) : movement.magnitude;
            IsRunning=moving && runHeld && MovementAmount>.01f;
            if (IsRunning && punch != null)
            {
                if (Staggered) punch.RecoveryOnly = true;
                else if (!stationaryPedestrian && !HasPatrol) ExitGuard();
                else punch = null;
            }
            if(MovementAmount<=.01f) runProgress=0;
            if(animator)
            {
                // Supply the resting pose underneath the procedural last step.
                float cadence = passer != null && !InGuard && !runHeld ? passer.Pace / (passer.Elderly ? 1.04f : 1.65f) : 1f;
                animator.SetFloat("Speed", walkStop?.Stopping == true ? 0f : MovementAmount * cadence);
                // Keep the last stride pose while fading to idle. Resetting the blend here
                // would swap a planted sprint foot for the jog pose on the release frame.
                if (MovementAmount > .01f)
                    animator.SetFloat("RunBlend",Mathf.InverseLerp(.3f,1f,gait));
                animator.SetBool("Running", gait > 0f && MovementAmount > .01f && walkStop?.Stopping != true);
            }
            if (freeStride && moving && dt > 0f && speed > 0f)
            {
                // Let the braking distance grow with pace, capped at 1.1 m at full sprint.
                // A brief tap only builds a fraction of the stopping time.
                lastStride = Vector3.ClampMagnitude(GroundVelocity / speed, 1f);
                strideRun = gait;
                float brakeDuration = Mathf.Min(.36f + .08f * gait, (1.2f + gait) / speed);
                stopTime = Mathf.Min(brakeDuration, stopTime + dt * 1.6f);
            }
            if (dt > 0f && GroundVelocity.sqrMagnitude < .0001f) stopTime = 0f;
            if(snow && !WorldAtmosphere.SnowTracksOff && passer?.Detailed != false &&
                controller.isGrounded && step.sqrMagnitude>0 && (!footprints || !footprints.UsesAnimatedFeet))
                snow.PressWalkingPath(feet,feet+transform.position-before,radius,waist);
            if(MovementAmount>.1f)
            {
                phase+=deltaTime*9f;
            }
            float swing=MovementAmount*Mathf.Sin(phase)*28f;
            if(legs!=null) for(int i=0;i<legs.Length;i++) if(legs[i]) legs[i].localRotation=Quaternion.Euler(i%2==0?swing:-swing,0,0);
            if(arms!=null) for(int i=0;i<arms.Length;i++) if(arms[i]) arms[i].localRotation=Quaternion.Euler(i%2==0?-swing:swing,0,i%2==0?5:-5);
        }
        Vector3 LimitStepAtVehicle(Bounds bounds, Vector3 step)
        {
            float radius = bounds.extents.x;
            var halfAxis = Vector3.up * Mathf.Max(0f, bounds.extents.y - radius);
            float length = step.magnitude;
            var direction = step / length;
            float clearance = controller.skinWidth + Physics.defaultContactOffset;
            int count;
            while ((count = Physics.CapsuleCastNonAlloc(bounds.center - halfAxis, bounds.center + halfAxis,
                radius, direction, walkingObstacles, length + clearance, ~0, QueryTriggerInteraction.Collide)) == walkingObstacles.Length)
                System.Array.Resize(ref walkingObstacles, walkingObstacles.Length * 2);

            // Stop the inward part of the stride before the character capsule pushes the chassis.
            for (int i = 0; i < count; i++)
            {
                var hit = walkingObstacles[i];
                if (!hit.rigidbody || hit.collider is WheelCollider || !hit.rigidbody.TryGetComponent<VehicleController>(out _)) continue;
                var normal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
                // At initial overlap PhysX reports -direction even for a step away
                // from the car. Use the actual side of the chassis for sliding.
                if (hit.distance == 0f && !hit.collider.isTrigger && hit.collider is BoxCollider box)
                {
                    var away = Vector3.ProjectOnPlane(bounds.center - box.ClosestPoint(bounds.center), Vector3.up);
                    if (away.sqrMagnitude > .0001f) normal = away.normalized;
                }
                float approach = -Vector3.Dot(direction, normal);
                if (approach <= 0f) continue;
                if (hit.collider.isTrigger)
                {
                    if (!hit.rigidbody.TryGetComponent<VehicleInteractions>(out var panels)) continue;
                    // An initial overlap reports the world origin as the hit point.
                    // Keep the hinge lever arm on the door even when the capsule starts against it.
                    var point = hit.distance > 0f ? hit.point : hit.collider.ClosestPoint(bounds.center);
                    if (!panels.PushDoor(hit.collider, point, direction * length, this)) continue;
                }
                float allowed = Mathf.Max(0f, hit.distance * approach - clearance);
                step += normal * Mathf.Max(0f, -Vector3.Dot(step, normal) - allowed);
            }
            return step;
        }

        internal void FixedUpdate()
        {
#if UNITY_EDITOR
            using var measureWalkerFixed = DriveMainTrace.Measure(MainPart.WalkerFixed);
#endif
            if (WorldAtmosphere.PhysicsOff) return;
            if (IsFallen)
            {
                ragdoll.AdvanceBumperContact(Time.fixedDeltaTime);
                if (!playerFall) ragdoll.UpdateProne(Time.fixedDeltaTime);
                if (IsDead) return;
                if (recoverOnPlayground)
                {
                    settledTime = ragdoll.IsSettled() ? settledTime + Time.fixedDeltaTime : 0f;
                    if (settledTime >= 1.2f)
                    {
                        settledTime = .9f;
                        TryStartGetUp();
                    }
                }
                return;
            }
            if (!IsWalking || (ControlsLocked && getUp == null) || !controller || !controller.enabled) return;
            var bounds = controller.bounds;
            // Look ahead one physics step before the controller blocks an approaching body.
            var extents = bounds.extents + Vector3.one * (45f * Time.fixedDeltaTime);
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(bounds.center, extents, impactCandidates,
                Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) == impactCandidates.Length)
                System.Array.Resize(ref impactCandidates, impactCandidates.Length * 2);

            for (int i = 0; i < count; i++)
            {
                var shape = impactCandidates[i];
                var body = shape.attachedRigidbody;
                if (!body || shape is WheelCollider) continue;
                bool vehicle = body.TryGetComponent<VehicleController>(out var car);
                if (!vehicle)
                {
                    var other = body.GetComponentInParent<WalkingPlayer>();
                    if (!other || other == this || !other.IsFallen) continue;
                }
                var axis = bounds.center;
                float radius = bounds.extents.x;
                axis.y = Mathf.Clamp(shape.bounds.center.y, bounds.min.y + radius, bounds.max.y - radius);
                var contact = shape.ClosestPoint(axis);
                var offset = axis - contact;
                float distance = offset.magnitude;
                Vector3 normal;
                if (distance > .0001f) normal = offset / distance;
                else
                {
                    // A fast bumper can cross the capsule axis between two physics ticks.
                    if (!vehicle) continue;
                    var travel = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).normalized;
                    // An overlapping parked car has no approach direction to raycast along.
                    if (travel == Vector3.zero) continue;
                    float reach = shape.bounds.size.magnitude + radius;
                    if (!shape.Raycast(new Ray(axis + travel * reach, -travel), out var hit, reach)) continue;
                    contact = hit.point;
                    normal = hit.normal;
                }
                var velocity = body.GetPointVelocity(contact);
                if (vehicle) velocity.y = 0;
                float impactSpeed = Vector3.Dot(velocity, normal);
                float closingSpeed = Vector3.Dot(velocity - GroundVelocity, normal);
                float threshold = vehicle ? vehicleKnockdownSpeed : knockdownSpeed;
                float reachAhead = closingSpeed * Time.fixedDeltaTime;
                if (vehicle)
                {
                    if (impactSpeed <= 0 || closingSpeed <= 0 ||
                        distance > radius + reachAhead + shape.contactOffset) continue;
                    if (impactSpeed < threshold || closingSpeed < threshold || impactSpeed < velocity.magnitude * .45f)
                    {
                        var outward = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
                        var right = body.rotation * Vector3.right;
                        right.y = 0;
                        float sign = Mathf.Sign(Vector3.Dot(axis - body.worldCenterOfMass, right));
                        float step = Mathf.Clamp(radius + reachAhead + shape.contactOffset - distance, 0, .18f);
                        float sidestep = Mathf.Min(1.6f, impactSpeed) * Time.fixedDeltaTime;
                        controller.Move(outward * step + right.normalized * (sign * sidestep));
                        return;
                    }
                }
                if (impactSpeed < threshold || closingSpeed < threshold || distance > radius + reachAhead) continue;
                if (!WalkerRagdoll.HasSkeleton(animator) && !(visual && visual.Find("Torso") && visual.Find("Head")
                    && legs != null && arms != null)) continue;
                // A glancing hit only transfers the velocity along the contact normal.
                float strikeSpeed = Mathf.Min(impactSpeed, closingSpeed);
                bool severe = vehicle && strikeSpeed >= SevereVehicleStrikeSpeed;
                bool recover = !severe && animator && animator.isHuman &&
                    (GetComponentInParent<PlaygroundPopulation>() || TryGetComponent<BoxingOpponent>(out _));
                // A fast frontal bumper strike catches the legs below the centre of mass.
                float frontal = vehicle ? Mathf.InverseLerp(.45f, .9f, Vector3.Dot(body.rotation * Vector3.forward, normal)) : 0f;
                float rollover = frontal * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 12f, strikeSpeed));
                Fall(velocity, contact, rollover, recover, severeStrike: severe);
                if (severe) RunOver();
                var playground = vehicle ? GetComponentInParent<PlaygroundPopulation>() : null;
                float brakingScale = playground ? playground.BrakingScale : 1f;
                float traceMetres = playground ? playground.TraceMetres : .35f;
                if (vehicle) car.PedestrianImpulse(body, ragdoll.Mass, strikeSpeed, brakingScale);
                if (vehicle && FightSettings.ShowBlood)
                {
                    if (!body.TryGetComponent<VehicleBloodMarks>(out var marks))
                        marks = body.gameObject.AddComponent<VehicleBloodMarks>();
                    marks.TrySplash(this, contact, normal);
                    if (traceMetres > 0f && body.linearVelocity.magnitude > 30f / 3.6f)
                        marks.AddMark(this, contact, normal, traceMetres);
                }
                return;
            }
            if (getUp != null) return;
            if (Fleeing) RunFromGunfire(Time.fixedDeltaTime);
            else if (passer != null) passer.Tick(Time.fixedDeltaTime);
            else if (HasPatrol) WalkPatrol(Time.fixedDeltaTime);
        }

        void TryStartGetUp()
        {
            var pelvis = ragdoll.Pelvis.position;
            if (!StandingRoom(pelvis, out var ground)) return;

            ragdoll.ApplyPose();
            if (fallCamera && fallCamera.target == ragdoll.Pelvis) fallCamera.target = transform;
            getUp = new PedestrianGetUp(this, ragdoll, ground);
            ragdoll = null;
            falling = 0f;
            blockedTime = 0f;
            controller.enabled = true;
        }

        bool StandingRoom(Vector3 pelvis, out Vector3 ground)
        {
            ground = default;
            RaycastHit support = default;
            foreach (var hit in Physics.RaycastAll(pelvis + Vector3.up * .15f, Vector3.down, 1f,
                         ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform)) continue;
                if (!support.collider || hit.distance < support.distance) support = hit;
            }
            if (!support.collider || support.rigidbody || support.normal.y < .8f) return false;
            ground = support.point + Vector3.up * .012f;
            var radius = controller.radius;
            int count = Physics.OverlapCapsuleNonAlloc(ground + Vector3.up * radius,
                ground + Vector3.up * (controller.height - radius), radius, impactCandidates,
                ~0, QueryTriggerInteraction.Ignore);
            if (count == impactCandidates.Length) return false;
            for (int i = 0; i < count; i++)
                if (impactCandidates[i] != support.collider && !impactCandidates[i].transform.IsChildOf(transform))
                    return false;
            return true;
        }

        internal void AdvancePunch(float dt)
        {
            RecoverStamina(dt);
            blockRetryDelay = Mathf.Max(0f, blockRetryDelay - dt);
            // Sample after both controllers have moved, including sidesteps and recoil.
            // Keep the target selected, but let the sprint own the heading until it ends.
            bool tracking = !IsRunning && FacingOpponent;
            var step = punch?.Retreat(dt) ?? Vector3.zero;
            if (step.sqrMagnitude > 0f)
            {
                var before = transform.position;
                MoveBoxingStep(step);
                // Use actual movement so both vehicle clearance and solid colliders stop the backstep.
                if (controller && step.magnitude > controller.minMoveDistance &&
                    Vector3.Dot(transform.position - before, step) < step.sqrMagnitude * .8f)
                    punch.StopKickRetreat();
            }
            if (tracking) FaceOpponent(dt);
            if (punch == null) return;
            if (!stationaryPedestrian && !HasPatrol && !FacingOpponent && punch.GuardExpiresAfterStrike(dt))
            {
                ExitGuard();
                return;
            }
            var velocity = stationaryPedestrian ? Vector3.zero : transform.InverseTransformDirection(GroundVelocity);
            bool moving = stationaryPedestrian ? MovementAmount > .01f : velocity.sqrMagnitude > .0001f;
            if (punch.QueuedPlayerStrikes > Stamina) punch.LimitQueuedStrikes(Mathf.FloorToInt(Stamina));
            int queued = punch.QueuedPlayerStrikes;
            bool finished = punch.Advance(dt, moving, velocity);
            int started = queued - punch.QueuedPlayerStrikes;
            if (started > 0) SpendStamina(started);
            if (!tracking && punch.FollowUpFacing.HasValue) transform.rotation = punch.FollowUpFacing.Value;
            if (started > 0) SelectStrikeTarget();
            if ((!tracking || Opponent == ApproachTarget) && punch.ApproachFraction > 0f && dodgeTime <= 0f && !punch.SteppingBack &&
                !TopDownCamera.FreeCameraActive && !IsFallen && !ControlsLocked)
            {
                if (ApproachTarget)
                    MoveBoxingStep(ApproachTarget.PlayerApproach(this, punch.ApproachFraction, approachStride));
                else if (PracticeTarget && !PracticeTarget.Dead && PracticeTarget.gameObject.activeInHierarchy)
                    MoveBoxingStep(BoxingOpponent.Approach(this, PracticeTarget.transform, punch.ApproachFraction, approachStride));
            }
            if (!stationaryPedestrian && !tracking && !ApproachTarget && !ControlsLocked)
            {
                if (PracticeTarget && Arena) Arena.TryStrikeTarget(PracticeTarget);
                else punch.AimAtVehicle(transform);
            }
            if (punch.StrikeSwing) PlayPunchWhoosh();
            if (finished) punch = null;
        }

        internal void StepIn(Vector3 advance, Vector3 stride, float phase)
        {
            MoveBoxingStep(advance);
            punch?.SetStepIn(stride, phase);
        }

        void MoveBoxingStep(Vector3 step)
        {
            if (step.sqrMagnitude <= 0f || !controller || !controller.enabled) return;
            var bounds = controller.bounds;
            var snow = footprints ? footprints.Ground : DeformableSnow.Active;
            if (snow) step = snow.LimitWalkingStep(bounds.center - Vector3.up * bounds.extents.y,
                step, bounds.extents.x, bounds.size.y * .55f);
            if (step.sqrMagnitude > 0f) controller.Move(LimitStepAtVehicle(bounds, step));
        }

        void PlayPunchWhoosh()
        {
            if (!Application.isPlaying) return;
            punchWhooshes ??= Resources.LoadAll<AudioClip>("BoxingHits/Whoosh");
            if (punchWhooshes.Length == 0) return;
            if (!punchWhooshSource)
                punchWhooshSource = CreateStrikeSource("Strike swing", .2f);
            lastPunchWhoosh = FootstepAudio.NextTake(punchWhooshes.Length, lastPunchWhoosh);
            punchWhooshSource.PlayOneShotOutside(punchWhooshes[lastPunchWhoosh]);
        }

        internal AudioSource CreateStrikeSource(string label, float volume)
        {
            var emitter = new GameObject(label);
            emitter.transform.SetParent(transform, false);
            emitter.transform.localPosition = Vector3.up * 1.2f;
            var source = emitter.AddComponent<AudioSource>();
            GameAudio.Route(source, SoundGroup.Combat);
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.volume = volume;
            // Keep strikes audible from the overhead camera (~32 m), silent beyond 50 m.
            source.minDistance = 2f;
            source.maxDistance = 50f;
            source.rolloffMode = AudioRolloffMode.Linear;
            return source;
        }

        internal void LateUpdate()
        {
#if UNITY_EDITOR
            using var measureWalkerLate = DriveMainTrace.Measure(MainPart.WalkerLate);
#endif
            cry?.Update();
            AdvancePose(Time.deltaTime);
            if (breath && IsWalking && !IsDead)
            {
                var main = breath.main;
                main.emitterVelocity = GroundVelocity;
            }
        }

        // Applied after the humanoid clip so the head stays up over a rounded back.
        internal void ApplyElderlyGait()
        {
            Vector3 axis = transform.right;
            void Bend(HumanBodyBones joint, float degrees)
            {
                var bone = animator.GetBoneTransform(joint);
                bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
            }
            Bend(HumanBodyBones.Spine, 9f);
            Bend(HumanBodyBones.Chest, 13f);
            Bend(HumanBodyBones.Head, -15f);
            Bend(HumanBodyBones.LeftUpperArm, -18f);
            Bend(HumanBodyBones.RightUpperArm, -18f);

            // Match the shorter step to the walk state's faster cadence.
            void Shorten(HumanBodyBones hip, HumanBodyBones ankle)
            {
                var foot = animator.GetBoneTransform(ankle);
                var rotation = foot.rotation;
                var leg = foot.position - animator.GetBoneTransform(hip).position;
                float swing = Mathf.Atan2(Vector3.Dot(leg, transform.forward), -leg.y);
                Bend(hip, swing * Mathf.Rad2Deg * .33f * MovementAmount);
                foot.rotation = rotation;
            }
            Shorten(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftFoot);
            Shorten(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightFoot);
        }

        void ApplySnowStride()
        {
            var axis = transform.right;
            void Bend(HumanBodyBones joint, float angle)
            {
                var bone = animator.GetBoneTransform(joint);
                if (bone) bone.rotation = Quaternion.AngleAxis(angle * snowEffort, axis) * bone.rotation;
            }

            // Follow the clip's swing phase, leaving the supporting leg and root untouched.
            var left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            var right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            float difference = left.position.y - right.position.y;
            float swing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.025f, .14f, Mathf.Abs(difference)));
            float lift = swing * Mathf.Lerp(1f, .55f, RunBlend);
            bool raiseLeft = difference > 0f;
            Bend(raiseLeft ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg, -22f * lift);
            Bend(raiseLeft ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, 34f * lift);
            Bend(raiseLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot, -12f * lift);
            Bend(HumanBodyBones.Spine, 10f);
            Bend(HumanBodyBones.Chest, 6f);
            Bend(HumanBodyBones.Head, -10f);
        }

        void RaiseArmAboveSnow(DeformableSnow snow, bool left, float dt, ref float lift)
        {
            var outward = transform.right * (left ? -1f : 1f);
            // Sample beside the body, outside the boot tracks. A swinging wrist would
            // otherwise repeatedly cross the edge of the same drift.
            var bounds = controller.bounds;
            var point = bounds.center + outward * bounds.extents.x;
            float depth = snow && snow.WithinSnowBounds(point.x, point.z)
                ? snow.SnowSurfaceY(new Vector2(point.x, point.z)) - bounds.min.y : 0f;
            // Blend from fingertip clearance to wrist height in the relaxed pose.
            float target = Mathf.InverseLerp(.36f, .46f, depth / bounds.size.y);
            lift = Mathf.MoveTowards(lift, target, dt / (target > lift ? .24f : .38f));
            if (lift <= 0f) return;

            var shoulder = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var elbow = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var wrist = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var upper = elbow.position - shoulder.position;
            var lower = wrist.position - elbow.position;
            // Keep some of the original arm swing, with elbows out and forearms forward.
            var upperAim = Vector3.down + outward * .48f + upper.normalized * .45f;
            var lowerAim = transform.forward + Vector3.up * .32f + lower.normalized * .24f;
            shoulder.rotation = Quaternion.Slerp(Quaternion.identity,
                Quaternion.FromToRotation(upper, upperAim), lift) * shoulder.rotation;
            elbow.rotation = Quaternion.Slerp(Quaternion.identity,
                Quaternion.FromToRotation(wrist.position - elbow.position, lowerAim), lift) * elbow.rotation;
        }

        internal void AdvancePose(float dt)
        {
            AdvancePunch(dt);
            if (passer?.Detailed != false && IsWalking && !ControlsLocked && !IsFallen && punch == null && !(Gun && Gun.HoldingPistol) && animator &&
                animator.isActiveAndEnabled && animator.isHuman)
            {
                if (snowEffort > 0f && animator.isInitialized && walkStop?.Stopping != true)
                    ApplySnowStride();
                if (passer?.Elderly == true && dt > 0f && !InGuard && !passer.fighter.Retaliating)
                {
                    ApplyElderlyGait();
                    passer.Visit?.Animate();
                }
                if (handRig != animator || handController != animator.runtimeAnimatorController)
                {
                    handRig = animator;
                    handController = animator.runtimeAnimatorController;
                    relaxedHands = handController && handController.name == "Hero" &&
                        animator.avatar.name is "HeroAvatar" or "GopnikAvatar"
                        ? new RelaxedHands(animator) : null;
                }
                if (relaxedHands != null)
                {
                    var state = animator.GetCurrentAnimatorStateInfo(0);
                    float idle = state.IsName("Idle") ? 1f : 0f;
                    float walk = state.IsName("Walk") ? 1f : 0f;
                    if (animator.IsInTransition(0))
                    {
                        var next = animator.GetNextAnimatorStateInfo(0);
                        float blend = animator.GetAnimatorTransitionInfo(0).normalizedTime;
                        idle = Mathf.Lerp(idle, next.IsName("Idle") ? 1f : 0f, blend);
                        walk = Mathf.Lerp(walk, next.IsName("Walk") ? 1f : 0f, blend);
                    }
                    relaxedHands.Apply(idle, walk);
                }
                if (!stationaryPedestrian && !HasPatrol && !Fleeing && controller && controller.enabled &&
                    animator.isInitialized)
                {
                    var snow = footprints ? footprints.Ground : DeformableSnow.Active;
                    RaiseArmAboveSnow(snow, true, dt, ref leftArmLift);
                    RaiseArmAboveSnow(snow, false, dt, ref rightArmLift);
                }
            }
            if (walkStop?.Active == true)
            {
                if (punch != null || !IsWalking || ControlsLocked || !animator || !animator.isActiveAndEnabled)
                    walkStop.Cancel();
                else
                {
                    float speed = Mathf.Lerp(walkSpeed, runSpeed, strideRun);
                    walkStop.Apply(dt, lastStride * (.5f * speed * stopTime));
                }
            }
            if (finishingPose != null && (punch != null || !IsWalking || ControlsLocked ||
                !animator || !animator.isActiveAndEnabled || finishingPose.AdvanceFinish(dt, MovementAmount > .01f)))
                finishingPose = null;
            ragdoll?.ApplyPose();
            if (getUp == null || !getUp.Advance(dt)) return;
            getUp.Finish();
            getUp = null;
            SetControlsLocked(false);
        }

        public void ReturnToSafeGround() { if(IsWalking) SetWalking(true,safePosition); }
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (WorldAtmosphere.PhysicsOff) return;
            var body=hit.rigidbody;
            if(body&&!body.isKinematic&&body.mass<10f&&Mathf.Abs(hit.moveDirection.y)<0.3f)
                body.AddForceAtPosition(new Vector3(hit.moveDirection.x,0,hit.moveDirection.z)*6f,hit.point);
        }
    }
}
