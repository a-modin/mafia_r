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
        public bool IsFallen => ragdoll != null;
        internal WalkerRagdoll CurrentRagdoll => ragdoll;
        WalkerRagdoll ragdoll;
        PedestrianGetUp getUp;
        bool recoverOnPlayground;
        float settledTime;
        TopDownCamera fallCamera;
        Collider[] impactCandidates = new Collider[32];
        RaycastHit[] walkingObstacles = new RaycastHit[8];
        public bool IsWalking {get;private set;}
        public float MovementAmount {get;private set;}
        internal Vector3 GroundVelocity {get;private set;}
        public bool IsRunning {get;private set;}
        [Min(.1f)] public float runAccelerationTime=1.2f;
        [Min(.05f)] public float runDecelerationTime=.3f;
        float runProgress;
        float falling,phase;
        void ResetRun()
        {
            runProgress=0;
            IsRunning=false;
            if(animator) { animator.SetFloat("RunBlend",0); animator.SetBool("Running",false); animator.SetFloat("Speed",0); }
        }
        public bool ControlsLocked {get;private set;}
        public void SetControlsLocked(bool locked) { ControlsLocked=locked; MovementAmount=0; ResetRun(); }
        SnowFootprints footprints;
        Vector3 safePosition;
        Transform walkingParent;
        bool seated;

        internal void SitIn(VehicleController vehicle, SedanEntryMotion entry, MixamoCarEntry importedEntry = null)
        {
            if (!seated) walkingParent = transform.parent;
            if (!controller) controller = GetComponent<CharacterController>();
            controller.enabled = false;
            IsWalking = false;
            seated = true;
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
                getUp = null;
                recoverOnPlayground = animator.isHuman;
                settledTime = 0f;
                SetControlsLocked(true);
                GroundVelocity = Vector3.zero;
                var contact = controller.bounds.center;
                controller.enabled = false;
                animator.enabled = false;
                ragdoll = new WalkerRagdoll(this, velocity, contact, .25f);
                fallCamera = Object.FindFirstObjectByType<TopDownCamera>();
                if (fallCamera && fallCamera.target == transform) fallCamera.target = ragdoll.Pelvis;
                return;
            }
            blastVelocity += velocity;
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
            if (TopDownCamera.FreeCameraActive) return;
            var pad=GamepadControls.Current;
            if(ControlsLocked && !IsFallen) return;
            if(Input.GetKeyDown(KeyCode.R)||pad.ResetPressed) { ReturnToSafeGround(); return; }
            if(IsFallen) return;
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
                MoveWithStick(pad.Move, camera ? camera.transform.rotation : Quaternion.identity,
                    Time.deltaTime, pad.RunHeld, strafe);
            }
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
            if(!strafe && movement.sqrMagnitude>.0001f)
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
            var step=movement*(Mathf.Lerp(walkSpeed,runSpeed,runProgress)*dt);
            float requested=step.magnitude;
            if(snow && requested>0) step=snow.LimitWalkingStep(feet,step,radius,waist);
            if (step.sqrMagnitude > 0f) step = LimitStepAtVehicle(bounds, step);
            MovementAmount=requested>0 ? Mathf.Clamp01(movement.magnitude*step.magnitude/requested) : 0f;
            IsRunning=runHeld && MovementAmount>.01f;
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
                getUp = null;
                recoverOnPlayground = animator && animator.isHuman && GetComponentInParent<PlaygroundPopulation>();
                settledTime = 0f;
                SetControlsLocked(true);
                GroundVelocity = Vector3.zero;
                controller.enabled = false;
                if (animator) animator.enabled = false;
                // A fast frontal bumper strike catches the legs below the centre of mass.
                float frontal = vehicle ? Mathf.InverseLerp(.45f, .9f, Vector3.Dot(body.rotation * Vector3.forward, normal)) : 0f;
                float strikeSpeed = Mathf.Min(impactSpeed, closingSpeed);
                float rollover = frontal * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 12f, strikeSpeed));
                ragdoll = new WalkerRagdoll(this, velocity, contact, rollover);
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
                fallCamera = Object.FindFirstObjectByType<TopDownCamera>();
                if (fallCamera && fallCamera.target == transform) fallCamera.target = ragdoll.Pelvis;
                return;
            }
            if (getUp == null && HasPatrol) WalkPatrol(Time.fixedDeltaTime);
        }

        void TryStartGetUp()
        {
            var pelvis = ragdoll.Pelvis.position;
            RaycastHit support = default;
            foreach (var hit in Physics.RaycastAll(pelvis + Vector3.up * .15f, Vector3.down, 1f,
                         ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform)) continue;
                if (!support.collider || hit.distance < support.distance) support = hit;
            }
            if (!support.collider || support.rigidbody || support.normal.y < .8f) return;
            var ground = support.point + Vector3.up * .012f;
            var radius = controller.radius;
            int count = Physics.OverlapCapsuleNonAlloc(ground + Vector3.up * radius,
                ground + Vector3.up * (controller.height - radius), radius, impactCandidates,
                ~0, QueryTriggerInteraction.Ignore);
            if (count == impactCandidates.Length) return;
            for (int i = 0; i < count; i++)
                if (impactCandidates[i] != support.collider && !impactCandidates[i].transform.IsChildOf(transform))
                    return;

            ragdoll.ApplyPose();
            if (fallCamera && fallCamera.target == ragdoll.Pelvis) fallCamera.target = transform;
            getUp = new PedestrianGetUp(this, ragdoll, ground);
            ragdoll = null;
            falling = 0f;
            blockedTime = 0f;
            controller.enabled = true;
        }

        internal void LateUpdate()
        {
            ragdoll?.ApplyPose();
            if (getUp == null || !getUp.Advance(Time.deltaTime)) return;
            getUp.Finish();
            getUp = null;
            SetControlsLocked(false);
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
