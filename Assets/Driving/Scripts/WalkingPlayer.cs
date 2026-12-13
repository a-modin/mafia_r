using UnityEngine;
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
        [Tooltip("Horizontal offset from spawn to each end of the patrol route, in metres.")]
        public Vector2 patrolOffset;
        [Tooltip("Optional world-space patrol points. Two or more points replace the offset patrol.")]
        public Vector3[] patrolWaypoints = System.Array.Empty<Vector3>();
        int patrolWaypoint;
        bool HasPatrol => patrolOffset != Vector2.zero || patrolWaypoints is { Length: >= 2 };
        bool walkingOutbound;
        float blockedTime;
        public float walkSpeed=3.3f;
        public float runSpeed=4f;
        public float turnSpeed=180f;
        [Tooltip("Minimum speed toward the player required to knock them down (m/s).")]
        [Min(.1f)] public float knockdownSpeed = 2.5f;
        [Tooltip("Minimum vehicle speed into the pedestrian (m/s).")]
        [Min(.1f)] public float vehicleKnockdownSpeed = 4.2f;
        [Tooltip("Hits needed for a boxing knockdown. Zero keeps this boxer standing.")]
        [Min(0)] public int boxingKnockdownHits;
        public bool IsFallen => ragdoll != null;
        internal WalkerRagdoll CurrentRagdoll => ragdoll;
        WalkerRagdoll ragdoll;
        PedestrianGetUp getUp;
        HeroPunch punch;
        AudioSource punchWhooshSource;
        static AudioClip[] punchWhooshes;
        int lastPunchWhoosh = -1;
        internal bool InGuard => punch != null && !punch.RecoveryOnly;
        internal BoxingOpponent Opponent { get; set; }
        Quaternion? keyboardRunHeading;
        internal bool Blocking => InGuard && punch.Blocking;
        internal bool Staggered => punch != null && punch.Staggered;
        internal float ContactAge => punch?.ContactAge ?? 0f;
        internal bool Attacking => punch != null && punch.Attacking;
        internal float WindupRemaining => punch?.WindupRemaining ?? 0f;
        internal Transform ContactBone => punch?.ContactBone;
        internal void AimStrike(Vector3 head, Vector3 chest, bool blocked) => punch?.AimAt(head, chest, blocked);
        internal int HitsTaken { get; private set; }
        WalkingPlayer boxingRival;
        bool recoverOnPlayground;
        float settledTime, nextStandAttempt;
        TopDownCamera fallCamera;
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
        [Min(.1f)] public float runAccelerationTime=1.2f;
        [Min(.05f)] public float runDecelerationTime=.3f;
        float runProgress;
        float falling,phase;
        void ResetRun()
        {
            keyboardRunHeading = null;
            runProgress=0;
            IsRunning=false;
            if(animator) { animator.SetFloat("RunBlend",0); animator.SetBool("Running",false); animator.SetFloat("Speed",0); }
        }
        public bool ControlsLocked {get;private set;}
        public void SetControlsLocked(bool locked)
        {
            if (locked) punch = null;
            ControlsLocked=locked; MovementAmount=0; ResetRun();
        }
        SnowFootprints footprints;
        Vector3 safePosition;
        Transform walkingParent;
        bool seated;
        ParticleSystem breath;

        void Awake()
        {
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
                    animator.Play("Idle", 0, 0f);
                    animator.Update(0f);
                    // Switching directly to a W140 should give the same pose as entering through the door.
                    if (panels.useW140DrivingPose && animator.runtimeAnimatorController)
                    {
                        var motion = animator.GetComponent<MixamoCarEntry>();
                        if (!motion) motion = animator.gameObject.AddComponent<MixamoCarEntry>();
                        float speed = animator.speed;
                        if (motion.Begin(vehicle.transform, panels.panels[0], this, panels.driverSeatOffset))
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
            if (!IsWalking && !seated) SetWalking(stationaryPedestrian || HasPatrol, transform.position);
        }
        public void SetWalking(bool walking,Vector3 position)
        {
            punch = null;
            HitsTaken = 0;
            boxingRival = null;
            if (!walking && bodyFire) bodyFire.Extinguish();
            if(!controller) controller=GetComponent<CharacterController>();
            if (getUp != null)
            {
                getUp.Finish();
                getUp = null;
            }
            if (IsFallen)
            {
                if (fallCamera && fallCamera.target == ragdoll.Pelvis) fallCamera.target = transform;
                ragdoll.Restore();
                ragdoll = null;
                if (animator) animator.enabled = true;
            }
            if (seated)
            {
                transform.SetParent(walkingParent, true);
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                if (animator) { animator.enabled = true; animator.Play("Idle", 0, 0f); }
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
            if(walking) { safePosition=position; walkingOutbound=true; patrolWaypoint=0; blockedTime=0; }
            controller.enabled=walking;
        }
        Vector3 blastVelocity;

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

        internal void TakePunch(WalkingPlayer attacker, Vector3 point)
        {
            if (!IsWalking || ControlsLocked) return;
            HitsTaken++;
            var direction = Vector3.ProjectOnPlane(transform.position - attacker.transform.position, Vector3.up).normalized;
            if (boxingKnockdownHits <= 0 || HitsTaken < boxingKnockdownHits)
            {
                punch ??= new HeroPunch(animator, opening: null);
                punch.Interrupt(direction, point);
                return;
            }
            Fall(direction * 2.1f, point, 0f, true);
            boxingRival = attacker;
            nextStandAttempt = 2.45f;
        }

        void Fall(Vector3 velocity, Vector3 contact, float rollover, bool recover)
        {
            getUp = null;
            boxingRival = null;
            HitsTaken = 0;
            recoverOnPlayground = recover;
            settledTime = 0f;
            SetControlsLocked(true);
            GroundVelocity = Vector3.zero;
            controller.enabled = false;
            if (animator) animator.enabled = false;
            ragdoll = new WalkerRagdoll(this, velocity, contact, rollover);
            fallCamera = Object.FindFirstObjectByType<TopDownCamera>();
            if (fallCamera && fallCamera.target == transform) fallCamera.target = ragdoll.Pelvis;
        }

        internal static Vector2 KeyboardMovement => new Vector2((Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0),(Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0));

        void Update()
        {
            if (SceneModeSwitch.IsPaused) return;
            if (!IsWalking) return;
            if (blastVelocity.sqrMagnitude > .01f && controller.enabled)
            {
                controller.Move(blastVelocity * Time.deltaTime);
                blastVelocity = Vector3.MoveTowards(blastVelocity, Vector3.zero, 5f * Time.deltaTime);
            }
            if (HasPatrol) return;
            if (stationaryPedestrian)
            {
                if (!IsFallen && !controller.isGrounded) Move(Vector2.zero, Time.deltaTime);
                return;
            }
            if (TopDownCamera.FreeCameraActive) { punch?.HoldBlock(false); return; }
            var pad=GamepadControls.Current;
            if(ControlsLocked && !IsFallen) return;
            if(Input.GetKeyDown(KeyCode.R)||pad.ResetPressed) { ReturnToSafeGround(); return; }
            if(IsFallen) return;
            HandleBoxingInput(pad);
            if (Staggered && punch.SteppingBack)
            {
                ApplyMovement(Vector3.zero, Time.deltaTime, false);
                return;
            }
            var input = KeyboardMovement;
            bool shiftHeld=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
            if(input.sqrMagnitude>0) Move(input,Time.deltaTime,shiftHeld);
            else
            {
                var camera = Camera.main;
                // In first person, turning toward a camera-relative stick would also
                // turn the camera, causing continuous rotation when strafing.
                bool strafe = camera && camera.TryGetComponent<TopDownCamera>(out var follow)
                    && follow.EyeView && follow.target == transform;
                keyboardRunHeading = null;
                MoveWithStick(pad.Move, camera ? camera.transform.rotation : Quaternion.identity,
                    Time.deltaTime, pad.RunHeld, strafe);
            }
        }
        internal void HandleBoxingInput(GamepadControls.Frame pad)
        {
            if (!IsWalking || ControlsLocked || !animator || !animator.isHuman || !animator.isActiveAndEnabled) return;
            if (IsRunning && pad.RunHeld && pad.Move.sqrMagnitude > .0001f) return;
            HoldBlock(pad.BlockHeld);
            if (pad.BlockHeld) return;
            if (pad.LeaveGuardPressed) punch?.LeaveGuard();
            else if (pad.KickPressed) Strike(StrikeKind.Kick);
            else if (pad.PunchPressed) Strike();
        }

        internal void HoldBlock(bool held)
        {
            if (held && punch == null) punch = new HeroPunch(animator, opening: null);
            punch?.HoldBlock(held);
        }

        internal void AbsorbPunch(Vector3 direction) => punch?.Absorb(direction);

        internal void Strike(StrikeKind kind = StrikeKind.Punch)
        {
            if (!IsWalking || ControlsLocked || !animator || !animator.isHuman || !animator.isActiveAndEnabled) return;
            if (punch == null) punch = new HeroPunch(animator, kind);
            else punch.Strike(kind);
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
                if (hasWaypoints) patrolWaypoint = (patrolWaypoint + 1) % patrolWaypoints.Length;
                else walkingOutbound = !walkingOutbound;
                blockedTime = 0;
                return;
            }
            var direction = delta.normalized;
            MoveWithStick(new Vector2(direction.x, direction.z), Quaternion.identity, dt, false);
            blockedTime = Vector3.Dot(GroundVelocity, direction) < walkSpeed * .25f ? blockedTime + dt : 0;
        }
        public void Move(Vector2 input,float deltaTime) => Move(input,deltaTime,false);
        internal void Move(Vector2 input,float deltaTime,bool runHeld)
        {
            if(!IsWalking||ControlsLocked||!controller||!controller.enabled) return;
            if(transform.position.y < -8f) { ReturnToSafeGround(); return; }
            // In guard A/D circle the opponent. Keep the initial axes for the
            // whole sprint so holding Shift+A doesn't turn into a spin.
            if (!runHeld || input.sqrMagnitude <= .0001f) keyboardRunHeading = null;
            if (InGuard || keyboardRunHeading.HasValue)
            {
                var heading = keyboardRunHeading ?? transform.rotation;
                MoveWithStick(input, heading, deltaTime, runHeld);
                if (IsRunning) keyboardRunHeading = heading;
                return;
            }
            transform.Rotate(0,Mathf.Clamp(input.x,-1,1)*turnSpeed*deltaTime,0,Space.World);
            var movement=transform.forward*Mathf.Clamp(input.y,-1,1);
            ApplyMovement(movement,deltaTime,runHeld);
        }
        public void MoveWithStick(Vector2 input,Quaternion cameraRotation,float deltaTime)
        {
            MoveWithStick(input,cameraRotation,deltaTime,false);
        }
        public void MoveWithStick(Vector2 input,Quaternion cameraRotation,float deltaTime,bool runHeld)
            => MoveWithStick(input, cameraRotation, deltaTime, runHeld, false);
        internal void MoveWithStick(Vector2 input,Quaternion cameraRotation,float deltaTime,bool runHeld,bool strafe)
        {
            if(!IsWalking||ControlsLocked||!controller||!controller.enabled) return;
            if(transform.position.y < -8f) { ReturnToSafeGround(); return; }
            // Camera yaw defines screen directions; pitch must not change movement speed.
            var yaw=Quaternion.Euler(0,cameraRotation.eulerAngles.y,0);
            var stick=Vector2.ClampMagnitude(input,1f);
            var movement=yaw*new Vector3(stick.x,0,stick.y);
            if(!strafe && (runHeld || !InGuard) && movement.sqrMagnitude>.0001f)
                transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(movement),540f*deltaTime);
            ApplyMovement(movement,deltaTime,runHeld);
        }
        void ApplyMovement(Vector3 movement,float deltaTime,bool runHeld)
        {
            var snow=DeformableSnow.Active;
            var bounds=controller.bounds;
            var feet=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            float waist=bounds.size.y*.55f;
            float radius=Mathf.Min(bounds.extents.x,bounds.extents.z);
            float dt=Mathf.Max(0,deltaTime);
            bool moving=movement.sqrMagnitude>.0001f;
            runProgress=moving ? Mathf.MoveTowards(runProgress,runHeld?1f:0f,
                dt/Mathf.Max(.05f,runHeld?runAccelerationTime:runDecelerationTime)) : 0;
            float speed = Mathf.Lerp(walkSpeed, runSpeed, runProgress);
            if (InGuard && !stationaryPedestrian && !runHeld && moving)
                speed = Mathf.Min(speed, punch.StepSpeed(transform.InverseTransformDirection(movement)));
            var step = movement * (speed * dt);
            float requested=step.magnitude;
            if(snow && requested>0) step=snow.LimitWalkingStep(feet,step,radius,waist);
            if (step.sqrMagnitude > 0f) step = LimitStepAtVehicle(bounds, step);
            MovementAmount=requested>0 ? Mathf.Clamp01(movement.magnitude*step.magnitude/requested) : 0f;
            IsRunning=runHeld && MovementAmount>.01f;
            if (IsRunning && punch != null)
            {
                if (Staggered) punch.RecoveryOnly = true;
                else punch = null;
            }
            if(MovementAmount<=.01f) runProgress=0;
            if(animator)
            {
                animator.SetFloat("Speed",MovementAmount);
                // Hold the light run briefly before blending into the full sprint.
                animator.SetFloat("RunBlend",Mathf.InverseLerp(.3f,1f,runProgress));
                animator.SetBool("Running",runProgress>0 && MovementAmount>.01f);
            }
            falling=controller.isGrounded?-2f:Mathf.Max(falling-22f*deltaTime,-25f);
            var before=transform.position;
            controller.Move(step+Vector3.up*(falling*deltaTime));
            GroundVelocity=deltaTime>0 ? Vector3.ProjectOnPlane(transform.position-before,Vector3.up)/deltaTime : Vector3.zero;
            if(snow && controller.isGrounded && step.sqrMagnitude>0 && (!footprints || !footprints.UsesAnimatedFeet))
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
                float approach = -Vector3.Dot(direction, normal);
                if (approach <= 0f) continue;
                if (hit.collider.isTrigger && (!hit.rigidbody.TryGetComponent<VehicleInteractions>(out var panels) ||
                    !panels.PushDoor(hit.collider,hit.point,direction*length,this))) continue;
                float allowed = Mathf.Max(0f, hit.distance * approach - clearance);
                step += normal * Mathf.Max(0f, -Vector3.Dot(step, normal) - allowed);
            }
            return step;
        }

        internal void FixedUpdate()
        {
            if (IsFallen)
            {
                ragdoll.AdvanceBumperContact(Time.fixedDeltaTime);
                if (boxingRival)
                {
                    // Count from impact. A twitching hand shouldn't keep a grounded boxer down.
                    settledTime += Time.fixedDeltaTime;
                    if (settledTime >= nextStandAttempt && (ragdoll.IsSettled() || settledTime >= 3f))
                    {
                        nextStandAttempt = settledTime + .25f;
                        TryStartGetUp();
                    }
                }
                else if (recoverOnPlayground)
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
                bool vehicle = body.TryGetComponent<VehicleController>(out _);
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
                    var travel = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).normalized;
                    float reach = shape.bounds.size.magnitude + radius;
                    if (!vehicle || !shape.Raycast(new Ray(axis + travel * reach, -travel), out var hit, reach)) continue;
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
                    // Only the controller skin/contact offset counts as touching the bumper.
                    reachAhead = Mathf.Min(reachAhead, controller.skinWidth + shape.contactOffset);
                    if (impactSpeed < velocity.magnitude * .45f) continue;
                }
                if (impactSpeed < threshold || closingSpeed < threshold || distance > radius + reachAhead) continue;
                if (!WalkerRagdoll.HasSkeleton(animator) && !(visual && visual.Find("Torso") && visual.Find("Head")
                    && legs != null && arms != null)) continue;
                bool recover = animator && animator.isHuman &&
                    (GetComponentInParent<PlaygroundPopulation>() || TryGetComponent<BoxingOpponent>(out _));
                // A fast frontal bumper strike catches the legs below the centre of mass.
                float frontal = vehicle ? Mathf.InverseLerp(.45f, .9f, Vector3.Dot(body.rotation * Vector3.forward, normal)) : 0f;
                float strikeSpeed = Mathf.Min(impactSpeed, closingSpeed);
                float rollover = frontal * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 12f, strikeSpeed));
                Fall(velocity, contact, rollover, recover);
                var playground = vehicle ? GetComponentInParent<PlaygroundPopulation>() : null;
                float brakingScale = playground ? playground.BrakingScale : 1f;
                float traceMetres = playground ? playground.TraceMetres : .35f;
                if (vehicle && !body.isKinematic && brakingScale > 0f)
                {
                    // The walker switches to moving bodies before PhysX solves the initial contact.
                    // Return the opposing impulse for that transfer once, at the actual hit point.
                    float reducedMass = body.mass * ragdoll.Mass / (body.mass + ragdoll.Mass);
                    var push = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
                    body.AddForceAtPosition(-push * (brakingScale * reducedMass * Mathf.Min(impactSpeed, closingSpeed)), contact, ForceMode.Impulse);
                }
                if (vehicle && traceMetres > 0f && body.linearVelocity.magnitude > 30f / 3.6f)
                {
                    if (!body.TryGetComponent<VehicleBloodMarks>(out var marks))
                        marks = body.gameObject.AddComponent<VehicleBloodMarks>();
                    marks.AddMark(this, contact, normal, traceMetres);
                }
                return;
            }
            if (getUp == null && HasPatrol) WalkPatrol(Time.fixedDeltaTime);
        }

        void TryStartGetUp()
        {
            var pelvis = ragdoll.Pelvis.position;
            if (!StandingRoom(pelvis, out var ground))
            {
                if (!boxingRival) return;
                // A parked car or the other boxer can block the landing spot.
                bool found = false;
                for (int i = 0; i < 16 && !found; i++)
                {
                    var offset = Quaternion.AngleAxis(45f * (i % 8), Vector3.up) * transform.forward;
                    found = StandingRoom(pelvis + offset * (i < 8 ? .35f : .7f), out ground);
                }
                if (!found) return;
            }

            ragdoll.ApplyPose();
            if (fallCamera && fallCamera.target == ragdoll.Pelvis) fallCamera.target = transform;
            getUp = new PedestrianGetUp(this, ragdoll, ground, boxingRival ? boxingRival.transform : null);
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
            if (punch == null) return;
            var step = punch.Retreat(dt);
            if (step.sqrMagnitude > 0f && controller && controller.enabled)
            {
                var bounds = controller.bounds;
                var snow = DeformableSnow.Active;
                if (snow) step = snow.LimitWalkingStep(bounds.center - Vector3.up * bounds.extents.y,
                    step, bounds.extents.x, bounds.size.y * .55f);
                if (step.sqrMagnitude > 0f) controller.Move(LimitStepAtVehicle(bounds, step));
            }
            var velocity = stationaryPedestrian ? Vector3.zero : transform.InverseTransformDirection(GroundVelocity);
            bool moving = stationaryPedestrian ? MovementAmount > .01f : velocity.sqrMagnitude > .0001f;
            bool finished = punch.Advance(dt, moving, velocity);
            if (punch.StrikeSwing) PlayPunchWhoosh();
            if (finished) punch = null;
        }

        void PlayPunchWhoosh()
        {
            if (!Application.isPlaying) return;
            punchWhooshes ??= Resources.LoadAll<AudioClip>("BoxingHits/Whoosh");
            if (punchWhooshes.Length == 0) return;
            if (!punchWhooshSource)
            {
                punchWhooshSource = gameObject.AddComponent<AudioSource>();
                punchWhooshSource.playOnAwake = false;
                punchWhooshSource.spatialBlend = 1f;
                punchWhooshSource.minDistance = 8f;
                punchWhooshSource.maxDistance = 55f;
                punchWhooshSource.dopplerLevel = 0f;
            }
            lastPunchWhoosh = FootstepAudio.NextTake(punchWhooshes.Length, lastPunchWhoosh);
            punchWhooshSource.PlayOneShot(punchWhooshes[lastPunchWhoosh], .65f);
        }

        internal void LateUpdate()
        {
            AdvancePose(Time.deltaTime);
            if (breath && IsWalking)
            {
                var main = breath.main;
                main.emitterVelocity = GroundVelocity;
            }
        }

        internal void AdvancePose(float dt)
        {
            AdvancePunch(dt);
            ragdoll?.ApplyPose();
            if (getUp == null || !getUp.Advance(boxingRival ? dt * 1.55f : dt)) return;
            getUp.Finish();
            getUp = null;
            SetControlsLocked(false);
            if (boxingRival && boxingRival.IsWalking && (boxingRival.transform.position - transform.position).sqrMagnitude < 16f)
                punch = new HeroPunch(animator, opening: null);
            boxingRival = null;
        }

        public void ReturnToSafeGround() { if(IsWalking) SetWalking(true,safePosition); }
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            var body=hit.rigidbody;
            if(body&&!body.isKinematic&&body.mass<10f&&Mathf.Abs(hit.moveDirection.y)<0.3f)
                body.AddForceAtPosition(new Vector3(hit.moveDirection.x,0,hit.moveDirection.z)*6f,hit.point);
        }
    }
}
