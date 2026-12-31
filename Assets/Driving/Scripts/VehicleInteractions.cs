using UnityEngine;
namespace Driving
{
    [DisallowMultipleComponent,RequireComponent(typeof(VehicleController))]
    public sealed class VehicleInteractions : MonoBehaviour
    {
        // FL, FR, RL, RR, hood, trunk. The imported pivots are the actual hinges.
        public bool useSedanEntryMotion;
        [Tooltip("Use the low roof rail and forward footwell of the VAZ-2107.")]
        public bool useZhiguliDrivingPose;
        [Tooltip("Match the deeper seat and sloped backrest in the W140 FiveSpoke cabin.")]
        public bool useW140DrivingPose;
        [Tooltip("UAZ-31512 raised footwell, upright seat and inclined steering rim.")]
        public bool useUazDrivingPose;
        [Tooltip("Driver seat adjustment in vehicle-local metres")] public Vector3 driverSeatOffset;
        [Tooltip("Optional wheel hub for matching the Blender driving pose to the rim.")]
        public Transform driverWheel;
        [Tooltip("Final adjustment at the cushion after clearing the door frame, in vehicle-local metres.")]
        public Vector3 seatedHipAdjustment;
        [Tooltip("Right wrist relative to the wheel hub, in vehicle axes. Mirrored for the left hand. Zero keeps the clip targets.")]
        public Vector3 wheelWristOffset;
        // Slots 4/5 always refer to the front/rear lid, even on a rear-engined car.
        public bool rearEngine;
        internal int PanelLabelIndex(int i) => rearEngine && i is 4 or 5 ? 9 - i : i;
        public float hoodOpenAngle=62f;
        public float trunkOpenAngle=65f;
        [Tooltip("Signed angle around local up for a side-hinged rear door. Zero retains the transverse trunk hinge.")]
        public float rearSwingAngle;
        [Tooltip("Optional drop gate below a liftgate. Both halves share the trunk command and save bit.")]
        public Transform lowerTailgate;
        Quaternion closedTailgate;
        public float windowDrop = .34f;
        public float windowOutset;
        [Tooltip("Degrees that each side window straightens as it enters the door.")]
        public float windowTilt;
        public Transform[] panels=new Transform[0];
        public Transform[] windows=new Transform[0];
        public Transform[] vents=new Transform[0];
        public Renderer[] indicatorLenses=new Renderer[0];
        public Light[] indicatorLights=new Light[0];
        public IkarusEquipment ikarus;
        [SerializeField] Transform wiperRig;
        [SerializeField] AnimationClip wiperSweep;
        [SerializeField] bool wipersEnabled = true;
        VehicleDamage wiperDamage;
        bool WindshieldBroken => wiperDamage && wiperDamage.WindshieldBroken;
        bool WiperPower => EngineRunning && !WindshieldBroken;
        public bool WipersEnabled => wipersEnabled && WiperPower;
        const float WiperStrokeSeconds = 1.1f;
        const float WiperPauseSeconds = 2f;
        const float WiperStartDelay = 1f;
        float startDelayRemaining = WiperStartDelay;
        float wiperClock, lastWiperPose;
        VehicleSnowCover wiperSnow;
        IkarusWipers coachWipers;

        [SerializeField] bool startEngineOff;
        [SerializeField] bool startDriverDoorOpen;
        int wipePass;

        void Awake()
        {
            if (startDriverDoorOpen) RestoreParkedPanels(1);
            wiperDamage = GetComponent<VehicleDamage>();
            if (ikarus) coachWipers = new IkarusWipers(transform);
            bool snowy = TryGetComponent(out wiperSnow) && wiperSnow.StartsWithSnow;
            Car.SetEngineRunning(!startEngineOff && !snowy);
            Headlights = Car.EngineRunning ? HeadlightMode.On : HeadlightMode.Off;
        }

        public void SetWipersEnabled(bool value)
        {
            if (wipersEnabled == value || (value && !WiperPower)) return;
            wipersEnabled = value;
            if (wiperClock >= WiperStrokeSeconds) { wipePass = Mathf.Min(2, wipePass + 1); wiperClock = 0f; }
        }

        void AdvanceWipers(float dt)
        {
            if (!WiperPower)
            {
                startDelayRemaining = WiperStartDelay;
                return;
            }
            float waiting = Mathf.Min(startDelayRemaining, dt);
            startDelayRemaining -= waiting;
            dt -= waiting;
            if (dt <= 0 || (coachWipers == null && (!wiperRig || !wiperSweep)) || (!wipersEnabled && wiperClock == 0f)) return;
            float apex = WiperStrokeSeconds * .5f;
            float period = WiperStrokeSeconds + WiperPauseSeconds;
            float start = wiperClock;
            float end = start + dt;
            int cycles = wipersEnabled ? Mathf.FloorToInt(end / period) : 0;
            if (wiperSnow && wiperSnow.isActiveAndEnabled)
            {
                if (end >= apex) wiperSnow.WipeWindshield(wipePass, 1f);
                for (int i = 1; i <= Mathf.Min(cycles, 3); i++)
                    if (end >= i * period + apex) wiperSnow.WipeWindshield(Mathf.Min(2, wipePass+i), 1f);
            }
            wipePass = Mathf.Min(2, wipePass + cycles);
            wiperClock = end;
            if (wipersEnabled)
                wiperClock = Mathf.Repeat(wiperClock, period);
            else if (wiperClock >= WiperStrokeSeconds)
            {
                wipePass = Mathf.Min(2, wipePass + 1);
                wiperClock = 0f;
            }

            // The clip contains the outward arc. Retrace it on the return stroke.
            float pose = wiperClock >= WiperStrokeSeconds ? 0f :
                .5f * (1f - Mathf.Cos(2f * Mathf.PI * wiperClock / WiperStrokeSeconds));
            if (wiperSnow && wiperSnow.isActiveAndEnabled && wiperClock > 0f && wiperClock < apex)
                wiperSnow.WipeWindshield(wipePass, pose);
            if (wiperSnow && wiperSnow.isActiveAndEnabled)
            {
                // Include the tip or park position if this frame crossed a reversal.
                float low = Mathf.Min(lastWiperPose, pose), high = Mathf.Max(lastWiperPose, pose);
                if ((start < apex && end >= apex) || (cycles > 0 && end >= period + apex)) high = 1f;
                if (cycles > 0 || (start < WiperStrokeSeconds && end >= WiperStrokeSeconds)) low = 0f;
                if (high > low) wiperSnow.ClearGlassFlecks(low, high);
            }
            if (pose == lastWiperPose) return;
            if (coachWipers != null) coachWipers.Pose(pose);
            else wiperSweep.SampleAnimation(wiperRig.gameObject, pose * wiperSweep.length);
            lastWiperPose = pose;
        }

        public enum HeadlightMode { Auto, On, Off }
        HeadlightMode selectedHeadlights;
        bool clearDay, manualLights;
        // Keep the original switch position for dusk, unless the driver changes it.
        public HeadlightMode Headlights
        {
            get => clearDay && !manualLights && selectedHeadlights == HeadlightMode.On
                ? HeadlightMode.Auto : selectedHeadlights;
            private set => selectedHeadlights = value;
        }

        internal void SetClearDay(bool value)
        {
            if (clearDay == value) return;
            clearDay = value;
            manualLights = false;
        }
        bool parkedLights;
        public bool WindowsOpen {get;private set;}
        public bool VentsOpen {get;private set;}
        public bool HazardsEnabled {get;private set;}
        public bool HazardLit=>!Car.EquipmentDisabled && HazardsEnabled && signalTime%1f<.5f;
        public bool EngineRunning=>Car.EngineRunning;
        public bool EngineStarting=>Car.EngineStarting;
        VehicleController car;
        VehicleController Car {get { if(!car) car=GetComponent<VehicleController>(); return car; } }
        Quaternion[] closedPanels,closedVents,closedWindows;
        Vector3[] panelAxes,windowPositions,windowTravel,ventAxes;
        bool[] open;
        float[] progress;
        bool[] controlledPanels;
        readonly AudioSource[] doorAudio = new AudioSource[4];
        public AudioClip doorOpenClip, doorCloseClip;
        const float DoorAudioRange = 75f;
        // Unity's distance curves use a fraction of the maximum source distance.
        static readonly AnimationCurve DoorGain = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(3f / DoorAudioRange, 1f),
            new Keyframe(12f / DoorAudioRange, .65f, -2.65f, -2.65f),
            new Keyframe(30f / DoorAudioRange, .24f, -1.1f, -1.1f),
            new Keyframe(60f / DoorAudioRange, .025f, -.25f, -.25f), new Keyframe(1f, 0f));
        static readonly AnimationCurve DoorCutoff = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(3f / DoorAudioRange, 1f),
            new Keyframe(12f / DoorAudioRange, (11000f - 10f) / 21990f, -1.75f, -1.75f),
            new Keyframe(30f / DoorAudioRange, (5500f - 10f) / 21990f, -.6f, -.6f),
            new Keyframe(1f, (2000f - 10f) / 21990f));
        SwingingDoor[] swingingDoors;
        [SerializeField, Min(.1f)] float doorBreakSpeed = 8f;
        Collider[] doorHits = new Collider[32];
        Collider[] doorOverlaps = new Collider[16];
        RaycastHit[] doorSweeps = new RaycastHit[16];
        const float OpenAngle = 58f;

        [System.Serializable]
        sealed class SwingingDoor
        {
            public BoxCollider contact;
            public float angle, speed;
            public bool rebound;
            public Vector3 previousVelocity;
            public WalkingPlayer departingWalker;
            public GameObject debris;
        }

        void StopSwing(int i)
        {
            if (i < swingingDoors.Length && swingingDoors[i]?.contact is BoxCollider contact && contact)
                contact.enabled = false;
        }

        internal void StartSwing(int i)
        {
            if (!Car.body || Car.body.isKinematic || !Car.body.detectCollisions) return;
            var door = panels[i];
            if (!door) return;
            var swing = swingingDoors[i] ??= new SwingingDoor();
            if (swing.debris) return;
            EnsureDoorCollider(door,swing);
            if (!swing.contact) return;
            swing.angle = Quaternion.Angle(closedPanels[i],door.localRotation);
            swing.speed = 0;
            swing.rebound = false;
            swing.previousVelocity = Car.body.GetPointVelocity(door.position);
            swing.contact.enabled = true;
        }

        internal void BlastDoor(int index, bool detach)
        {
            Initialize();
            if (index >= swingingDoors.Length || !panels[index] || IsDoorDetached(index)) return;
            controlledPanels[index] = false;
            StartSwing(index);
            var swing = swingingDoors[index];
            if (swing == null || !swing.contact) return;
            float side = index % 2 == 0 ? -1f : 1f;
            if (detach)
                DetachDoor(index, swing, panels[index].position, transform.right * (side * 6f) + Vector3.up,
                    transform.up * -side, 3f);
            else
            {
                open[index] = true;
                swing.speed = 300f;
                swing.rebound = true;
            }
        }

        static void EnsureDoorCollider(Transform door, SwingingDoor swing)
        {
            if (!swing.contact)
            {
                // Enclose the metal leaf in its own local coordinates, including child meshes.
                var bounds = new Bounds(Vector3.zero,Vector3.zero);
                foreach (var mesh in door.GetComponentsInChildren<MeshFilter>())
                {
                    if (!mesh.sharedMesh) continue;
                    var local = mesh.sharedMesh.bounds;
                    var toDoor = door.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
                    for (int corner=0; corner<8; corner++)
                    {
                        var signs = new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1);
                        bounds.Encapsulate(toDoor.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,signs)));
                    }
                }
                if (bounds.size.sqrMagnitude < .001f) return;
                foreach (var existing in door.GetComponents<BoxCollider>())
                {
                    if (!existing.isTrigger || (existing.center - bounds.center).sqrMagnitude > .0001f ||
                        (existing.size - Vector3.Max(bounds.size,Vector3.one*.04f)).sqrMagnitude > .0001f) continue;
                    swing.contact = existing;
                    return;
                }
                swing.contact = door.gameObject.AddComponent<BoxCollider>();
                swing.contact.enabled = false;
                swing.contact.isTrigger = true;
                swing.contact.center = bounds.center;
                swing.contact.size = Vector3.Max(bounds.size,Vector3.one*.04f);
            }
        }

        internal void LeaveDoorOpen(int index, WalkingPlayer walker)
        {
            Initialize();
            ReleasePanel(index);
            if (index < 0 || index >= swingingDoors.Length || !panels[index] || IsDoorDetached(index)) return;
            SetPanelOpen(index, true);
            // Clips write an angle directly. Invert ApplyPanel's SmoothStep so a
            // half-open door continues from that exact angle when the hand lets go.
            float fraction = Mathf.Clamp01(Quaternion.Angle(closedPanels[index], panels[index].localRotation) / OpenAngle);
            progress[index] = .5f - Mathf.Sin(Mathf.Asin(1f - 2f * fraction) / 3f);
            (swingingDoors[index] ??= new SwingingDoor()).departingWalker = walker;
        }

        internal bool IsSwingingDoor(Collider shape)
        {
            if (swingingDoors == null || !shape.enabled) return false;
            foreach (var swing in swingingDoors)
                if (swing?.contact == shape) return true;
            return false;
        }

        internal void NudgeDoor(Transform surface, Vector3 point, Vector3 direction)
        {
            if (swingingDoors == null) return;
            for (int i = 0; i < swingingDoors.Length; i++)
            {
                var swing = swingingDoors[i];
                if (swing == null || !swing.contact || !swing.contact.enabled ||
                    swing.angle <= 1.5f || !surface.IsChildOf(panels[i])) continue;
                // Only the component tangential to the hinge moves the leaf.
                var axis = transform.up * (i % 2 == 0 ? 1f : -1f);
                float lever = Vector3.Dot(axis, Vector3.Cross(point - panels[i].position, direction));
                swing.speed += Mathf.Clamp(lever * 54f, -38f, 38f);
                return;
            }
        }

        internal bool PushDoor(Collider shape, Vector3 point, Vector3 step, WalkingPlayer walker)
        {
            if (swingingDoors == null) return false;
            for (int i=0;i<swingingDoors.Length;i++)
            {
                var swing = swingingDoors[i];
                if (swing == null || swing.contact != shape || !shape.enabled) continue;
                if (swing.departingWalker == walker) return false;
                var axis = transform.up * (i%2==0 ? 1f : -1f);
                var arm = Vector3.ProjectOnPlane(point-panels[i].position,axis);
                // Capsule casts starting in contact can report a normal opposite the stride,
                // even when the walker is leaving. A hand/body can push, never pull the leaf.
                var leafNormal = Vector3.Cross(axis, shape.bounds.center - panels[i].position).normalized;
                var walkerCenter = walker.controller ? walker.controller.bounds.center : walker.transform.position;
                if (Vector3.Dot(walkerCenter - shape.bounds.center, leafNormal) * Vector3.Dot(step, leafNormal) >= 0f)
                    return false;
                swing.speed += Mathf.Rad2Deg * Vector3.Dot(axis,Vector3.Cross(arm,step)) * 30f;
                return true;
            }
            return false;
        }

        void FixedUpdate()
        {
            if (!WorldAtmosphere.PhysicsOff) StepDoorPhysics(Time.fixedDeltaTime);
        }

        internal void StepDoorPhysics(float dt)
        {
            if (swingingDoors == null || dt<=0f) return;
            for (int i=0;i<swingingDoors.Length;i++)
            {
                var door = panels[i];
                if (!door || !door.gameObject.activeSelf || !Car.body || !Car.body.detectCollisions) continue;
                float angle = Quaternion.Angle(closedPanels[i],door.localRotation);
                if (angle > 3f && !controlledPanels[i])
                {
                    var sensor = swingingDoors[i] ??= new SwingingDoor();
                    EnsureDoorCollider(door,sensor);
                    if (sensor.contact && HitByVehicle(i, sensor, angle, dt)) continue;
                }
                var swing = swingingDoors[i];
                if (swing == null || !swing.contact || !swing.contact.enabled) continue;
                var departing = swing.departingWalker;
                if (departing && departing.controller)
                {
                    var center = departing.controller.bounds.center;
                    float radius = departing.controller.bounds.extents.x + departing.controller.skinWidth + .12f;
                    if (!departing.IsWalking || Vector3.Distance(center,swing.contact.ClosestPoint(center)) > radius)
                        swing.departingWalker = null;
                }
                var axis = transform.up * (i%2==0 ? 1f : -1f);
                var arm = Vector3.ProjectOnPlane(door.TransformPoint(swing.contact.center)-door.position,axis);
                var velocity = Car.body.GetPointVelocity(door.position);
                var acceleration = Vector3.ClampMagnitude((velocity-swing.previousVelocity)/dt,35f);
                swing.previousVelocity = velocity;
                // A plate about its front edge has I/m = 4r²/3, where r is the distance to its centre.
                var tangent = Vector3.Cross(axis,arm);
                float airSpeed = Vector3.Dot(velocity,tangent.normalized);
                var force = Physics.gravity - acceleration - tangent.normalized*(.035f*airSpeed*Mathf.Abs(airSpeed));
                float torque = Vector3.Dot(tangent,force) / Mathf.Max(.08f,4f/3f*arm.sqrMagnitude);
                // Dry friction at the hinge (angular acceleration in rad/s²).
                // A curb should not start a swing, and a slight nudge should settle again.
                const float staticFriction = 2.4f, slidingFriction = 1.65f;
                if (Mathf.Abs(swing.speed) < .1f && Mathf.Abs(torque) <= staticFriction) { swing.speed = 0; continue; }
                float speed = Mathf.MoveTowards(swing.speed + torque*Mathf.Rad2Deg*dt, 0f, slidingFriction*Mathf.Rad2Deg*dt);
                swing.speed = Mathf.Clamp(speed*Mathf.Exp(-2f*dt),-320f,320f);
                swing.angle += swing.speed*dt;
                if (swing.angle <= 1.5f && swing.speed < 0)
                {
                    StopSwing(i);
                    open[i] = false;
                    ApplyPanel(i,0);
                    continue;
                }
                if (swing.angle >= 74f)
                {
                    swing.angle = 74f;
                    swing.speed = swing.rebound ? -.48f * Mathf.Abs(swing.speed) : 0f;
                    swing.rebound = false;
                }
                float signedAngle = i%2==0 ? swing.angle : -swing.angle;
                door.localRotation = closedPanels[i]*Quaternion.AngleAxis(signedAngle,panelAxes[i]);
                RecordPanelProgress(i,Mathf.Clamp01(swing.angle/OpenAngle));
            }
        }
        bool HitByVehicle(int index, SwingingDoor swing, float angle, float dt)
        {
            var shape = swing.contact;
            var door = panels[index];
            var center = door.TransformPoint(shape.center);
            var halfSize = Vector3.Scale(shape.size * .5f, door.lossyScale);
            halfSize.Set(Mathf.Abs(halfSize.x), Mathf.Abs(halfSize.y), Mathf.Abs(halfSize.z));
            // Include approaching bodies within one physics step at highway closing speed.
            // The broad query only supplies candidates; a swept box confirms actual contact.
            float reach = (60f + Car.body.linearVelocity.magnitude) * dt;
            int count;
            while ((count = Physics.OverlapSphereNonAlloc(center, halfSize.magnitude + reach, doorHits,
                       ~0, QueryTriggerInteraction.Ignore)) == doorHits.Length)
                System.Array.Resize(ref doorHits, doorHits.Length * 2);
            var axis = transform.up * (index % 2 == 0 ? 1f : -1f);
            if (count == 0) return false;
            int overlaps;
            while ((overlaps = Physics.OverlapBoxNonAlloc(center, halfSize, doorOverlaps, door.rotation,
                       ~0, QueryTriggerInteraction.Ignore)) == doorOverlaps.Length)
                System.Array.Resize(ref doorOverlaps, doorOverlaps.Length * 2);
            float strongest = 0f;
            Rigidbody pushingBody = null;
            Vector3 pushPoint = default, pushNormal = default;
            for (int j = 0; j < count; j++)
            {
                var hit = doorHits[j];
                var other = hit.attachedRigidbody;
                if (!other || other == Car.body || !other.GetComponent<VehicleController>() || hit is WheelCollider) continue;
                var point = hit.ClosestPoint(center);
                var relative = other.GetPointVelocity(point) - Car.body.GetPointVelocity(point);
                if (relative.sqrMagnitude < .01f) continue;
                if (System.Array.IndexOf(doorOverlaps, hit, 0, overlaps) < 0)
                {
                    var direction = -relative.normalized;
                    int hits;
                    while ((hits = Physics.BoxCastNonAlloc(center, halfSize, direction, doorSweeps, door.rotation,
                               relative.magnitude * dt, ~0, QueryTriggerInteraction.Ignore)) == doorSweeps.Length)
                        System.Array.Resize(ref doorSweeps, doorSweeps.Length * 2);
                    int match = 0;
                    while (match < hits && doorSweeps[match].collider != hit) match++;
                    if (match == hits) continue;
                    point = doorSweeps[match].point - direction * doorSweeps[match].distance;
                }
                // The tangential component opens or closes the hinge. A glancing hit
                // next to the hinge has less leverage than the same hit at the latch.
                var arm = Vector3.ProjectOnPlane(point - door.position, axis);
                var tangent = Vector3.Cross(axis, arm);
                float radius = Mathf.Max(.18f, Vector3.Distance(center, door.position));
                float drive = Vector3.Dot(relative, tangent) / radius;
                if (Mathf.Abs(drive) < .12f) continue;
                if (drive >= doorBreakSpeed && Vector3.Dot(relative, transform.forward) > 0f)
                {
                    DetachDoor(index, swing, point, relative, axis, drive / radius);
                    return true;
                }
                if (Mathf.Abs(drive) > Mathf.Abs(strongest))
                {
                    strongest = drive;
                    pushingBody = other;
                    pushPoint = point;
                    pushNormal = tangent.normalized;
                }
            }
            if (strongest != 0f)
            {
                float radius = Mathf.Max(.18f, Vector3.Distance(center, door.position));
                if (!shape.enabled)
                {
                    swing.angle = angle;
                    swing.speed = 0f;
                    swing.previousVelocity = Car.body.GetPointVelocity(door.position);
                    shape.enabled = true;
                }
                if (strongest > 0 && angle >= 73f)
                {
                    // At the mechanical stop a surviving hinge transfers load to both cars.
                    float inverseMass = (pushingBody.isKinematic ? 0f : 1f / pushingBody.mass)
                                      + (Car.body.isKinematic ? 0f : 1f / Car.body.mass);
                    if (inverseMass > 0f)
                    {
                        float approach = Vector3.Dot(pushingBody.GetPointVelocity(pushPoint) -
                            Car.body.GetPointVelocity(pushPoint), pushNormal);
                        var impulse = pushNormal * (Mathf.Max(0f, approach) * .5f / inverseMass);
                        if (!pushingBody.isKinematic) pushingBody.AddForceAtPosition(-impulse, pushPoint, ForceMode.Impulse);
                        if (!Car.body.isKinematic) Car.body.AddForceAtPosition(impulse, pushPoint, ForceMode.Impulse);
                    }
                }
                float target = Mathf.Clamp(strongest / radius * Mathf.Rad2Deg, -320f, 320f);
                swing.speed = target < 0f ? Mathf.Min(swing.speed, target) : Mathf.Max(swing.speed, target);
            }
            return false;
        }

        void DetachDoor(int index, SwingingDoor swing, Vector3 point, Vector3 relative, Vector3 axis, float spin)
        {
            var door = panels[index];
            // Retain the original hierarchy so a repair restores windows and their references.
            GetComponent<VehicleLod>()?.SetBodyDamaged(true);
            var loose = Instantiate(door.gameObject, door.position, door.rotation);
            loose.transform.localScale = door.lossyScale;
            if (TryGetComponent<VehicleGrime>(out var finish) && finish.isActiveAndEnabled)
            {
                finish.BindPhysicalPanel(door, loose.transform);
                finish.UnbindPhysicalPanel(loose.transform);
            }
            if (TryGetComponent<VehicleSnowCover>(out var snow)) snow.BindPhysicalSnow(door, loose.transform);
            var shape = loose.GetComponent<BoxCollider>();
            shape.isTrigger = false;
            shape.enabled = true;
            var debris = loose.AddComponent<Rigidbody>();
            debris.mass = 24f;
            debris.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            debris.interpolation = RigidbodyInterpolation.Interpolate;
            debris.linearVelocity = Car.body.GetPointVelocity(point) + relative * .45f;
            debris.angularVelocity = Car.body.angularVelocity + axis * Mathf.Min(spin, 9f);
            swing.debris = loose;
            StopSwing(index);
            door.gameObject.SetActive(false);
            open[index] = controlledPanels[index] = false;
            progress[index] = 0f;
        }

        internal void RestoreDetachedDoors()
        {
            if (swingingDoors == null) return;
            for (int i=0; i<swingingDoors.Length; i++)
            {
                var swing = swingingDoors[i];
                if (swing == null || !swing.debris) continue;
                swing.debris.SetActive(false);
                if (Application.isPlaying) Destroy(swing.debris); else DestroyImmediate(swing.debris);
                swing.debris = null;
                panels[i].localRotation = closedPanels[i];
                panels[i].gameObject.SetActive(true);
                open[i] = controlledPanels[i] = false;
                progress[i] = swing.speed = 0f;
            }
        }

        void OnDestroy()
        {
            coachWipers?.Release();
            if (swingingDoors == null) return;
            foreach (var swing in swingingDoors)
                if (swing != null && swing.debris)
                {
                    if (Application.isPlaying) Destroy(swing.debris); else DestroyImmediate(swing.debris);
                }
        }
        float windowProgress,ventProgress,signalTime;
        MaterialPropertyBlock signalBlock;
        void Update()=>Advance(Time.deltaTime);
        void Initialize()
        {
            // Unity restores the panel arrays after a script reload, but not this native object.
            signalBlock ??= new MaterialPropertyBlock();
            int doorCount = Mathf.Min(4, panels.Length);
            if (swingingDoors == null || swingingDoors.Length != doorCount)
                System.Array.Resize(ref swingingDoors, doorCount);
            if(closedPanels!=null && closedPanels.Length==panels.Length && windowPositions.Length==windows.Length && closedVents.Length==vents.Length) return;
            wiperSnow = GetComponent<VehicleSnowCover>();
            closedPanels=new Quaternion[panels.Length]; panelAxes=new Vector3[panels.Length]; open=new bool[panels.Length]; progress=new float[panels.Length]; controlledPanels=new bool[panels.Length];
            for(int i=0;i<panels.Length;i++) if(panels[i])
            {
                closedPanels[i]=panels[i].localRotation;
                bool vertical = i < 4 || (i == 5 && rearSwingAngle != 0f);
                panelAxes[i]=panels[i].InverseTransformDirection(vertical?transform.up:transform.right).normalized;
            }
            if (lowerTailgate) closedTailgate = lowerTailgate.localRotation;
            windowPositions=new Vector3[windows.Length]; windowTravel=new Vector3[windows.Length];
            if (windowTilt != 0) closedWindows = new Quaternion[windows.Length];
            for(int i=0;i<windows.Length;i++) if(windows[i])
            {
                windowPositions[i]=windows[i].localPosition;
                if (windowTilt != 0) closedWindows[i] = windows[i].localRotation;
                // Follow the rake of the 968M door glass down into the panel.
                var travel = -transform.up*windowDrop + transform.right*((i%2==0 ? -1 : 1)*windowOutset);
                if (rearEngine) travel += transform.right*(i==0 ? -.08f : .08f);
                windowTravel[i]=windows[i].parent.InverseTransformVector(travel);
            }
            closedVents=new Quaternion[vents.Length]; ventAxes=new Vector3[vents.Length];
            for(int i=0;i<vents.Length;i++) if(vents[i]) { closedVents[i]=vents[i].localRotation; ventAxes[i]=vents[i].InverseTransformDirection(transform.up).normalized; }
        }
        internal bool ClosedForBatch(int included)
        {
            if (progress == null || progress.Length != panels.Length) return false;
            for (int i = 0; i < panels.Length; i++)
            {
                if ((included & (1 << i)) == 0) continue;
                if (progress[i] > 0 || open[i] || !panels[i] || !panels[i].gameObject.activeSelf ||
                    panels[i].localRotation != closedPanels[i]) return false;
            }
            return true;
        }

        internal Quaternion ClosedPanelRotation(int index) => closedPanels[index];
        public bool IsPanelOpen(int index)
        {
            if (ikarus) return ikarus.IsOpen(index);
            Initialize();
            return index>=0 && index<open.Length && open[index];
        }
        public void SetPanelOpen(int index,bool value)
        {
            if (ikarus) { ikarus.SetDoor(index, value); return; }
            Initialize();
            if(index>=0 && index<open.Length && panels[index] && !IsDoorDetached(index)) { StopSwing(index); open[index]=value; }
        }
        public void SetPanelProgress(int index,float value)
        {
            Initialize(); if(index<0||index>=progress.Length||!panels[index]||IsDoorDetached(index)) return;
            StopSwing(index);
            controlledPanels[index]=true; open[index]=value>0;
            ApplyPanel(index,Mathf.Clamp01(value));
        }
        public void ReleasePanel(int index) { Initialize(); if(index>=0&&index<controlledPanels.Length) controlledPanels[index]=false; }
        // Placement restores the pose immediately, without playing door sounds
        // or knocking snow off a parked car as a layout loads.
        internal void RestoreParkedPanels(int mask)
        {
            if (ikarus) { ikarus.Restore(mask); return; }
            Initialize();
            for (int i = 0; i < panels.Length && i < 6; i++)
            {
                if (!panels[i] || !panels[i].gameObject.activeSelf) continue;
                SetPanelOpen(i, (mask & (1 << i)) != 0);
                ReleasePanel(i);
                ApplyPanel(i, open[i] ? 1 : 0, true);
            }
        }

        void ApplyPanel(int i,float next, bool silent = false)
        {

            float angle=i<4?(i%2==0?58:-58):i==4?hoodOpenAngle:i==5 && rearSwingAngle!=0f?rearSwingAngle:trunkOpenAngle;
            if (i == 5 && lowerTailgate)
            {
                // Release the top overlap before folding down the lower leaf.
                angle = 88f;
                lowerTailgate.localRotation = closedTailgate * Quaternion.AngleAxis(-90f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.2f, 1, next)), Vector3.right);
            }
            panels[i].localRotation=closedPanels[i]*Quaternion.AngleAxis(angle*Mathf.SmoothStep(0,1,next),panelAxes[i]);
            if (silent) progress[i] = next;
            else RecordPanelProgress(i,next);
        }

        internal void TrackAnimatedPanel(int i, float next)
        {
            if (IsDoorDetached(i)) return;
            StopSwing(i);
            controlledPanels[i]=true;
            open[i]=next>0;
            RecordPanelProgress(i,next);
        }

        void RecordPanelProgress(int i,float next)
        {
            bool opening=i<4 && progress[i]==0 && next>0;
            bool latched=i<4 && progress[i]>0 && next==0;
            progress[i]=next;
            if(opening || latched) PlayDoorSound(i,opening);
            if(latched && TryGetComponent<VehicleSnowCover>(out var snow) && snow.isActiveAndEnabled)
                snow.OnDoorLatched(panels[i]);
        }

        internal bool OwnsDoorAudio(AudioSource source) => source && System.Array.IndexOf(doorAudio, source) >= 0;

        internal void StopDoorSounds()
        {
            foreach (var source in doorAudio)
                if (source) source.Stop();
        }

        internal static AudioSource CreateSpatialAudio(Transform parent, string label)
        {
            var sound=new GameObject(label);
            sound.transform.SetParent(parent,false);
            var source=sound.AddComponent<AudioSource>();
            GameAudio.Route(source, SoundGroup.Doors);
            source.playOnAwake=false;
            source.spatialBlend=1f;
            source.minDistance=3f;
            source.maxDistance=DoorAudioRange;
            source.rolloffMode=AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, DoorGain);
            source.dopplerLevel=0f;
            sound.AddComponent<AudioLowPassFilter>().customCutoffCurve=DoorCutoff;
            return source;
        }

        internal void PlayDoorSound(int index,bool opening)
        {
            if(!Application.isPlaying) return;
            if (TryGetComponent<VehicleDamage>(out var damage) && damage.HasExploded) return;
            if (useZhiguliDrivingPose)
            {
                if(!doorOpenClip) doorOpenClip=Resources.Load<AudioClip>("VAZ2107DoorOpen");
                if(!doorCloseClip) doorCloseClip=Resources.Load<AudioClip>("VAZ2107DoorClose");
            }
            var clip=opening?doorOpenClip:doorCloseClip;
            if(!clip) return;
            if(!doorAudio[index])
            {
                var hinge = ikarus ? ikarus.jambLeaves[index*2] : panels[index];
                doorAudio[index] = CreateSpatialAudio(hinge, "Door audio");
            }
            var source = doorAudio[index];
            if (ikarus)
            {
                // A reversed stroke cuts off the old latch. Vary pitch slightly
                // so the four pneumatic drives do not play in phase.
                source.Stop();
                source.pitch = 1f + index * .009f;
            }
            source.PlayOneShotOutside(clip, ikarus ? .45f : .35f);
        }
        // Detaching hides the mounted leaf. Its loose physics copy can disappear independently.
        public bool IsDoorDetached(int index) =>
            index >= 0 && index < 4 && index < panels.Length && panels[index] && !panels[index].gameObject.activeSelf;

        public int AccessDoor(Vector3 position)=>ikarus || transform.InverseTransformPoint(position).x<=0?0:1;
        public void SetWindowsOpen(bool value) { Initialize(); WindowsOpen=value; }
        public void SetVentsOpen(bool value) { Initialize(); VentsOpen=value; }
        public void CloseAll()
        {
            if (ikarus) ikarus.SetAll(false);
            Initialize(); for(int i=0;i<open.Length;i++) SetPanelOpen(i,false);
            WindowsOpen=false; VentsOpen=false;
        }
        // A parked scene can start with just the lights on. Normal driver
        // controls take over on the next light switch or ignition sequence.
        internal void SetParkedHeadlights(bool on)
        {
            manualLights = false;
            parkedLights = on;
            Headlights = on ? HeadlightMode.On : HeadlightMode.Off;
        }

        public void CycleHeadlights()
        {
            if (Car.EquipmentDisabled) return;
            parkedLights = false;
            Headlights = (HeadlightMode)(((int)Headlights + 1) % 3);
            manualLights = true;
        }
        public bool ResolveHeadlights(bool automatic)=>!Car.EquipmentDisabled &&
            (!useZhiguliDrivingPose || Car.EngineRunning || parkedLights) &&
            (Headlights==HeadlightMode.Auto?automatic:Headlights==HeadlightMode.On);
        public void SetHazards(bool value) { HazardsEnabled=value; signalTime=0; }
        public void StartEngineWithHeadlights()
        {
            if (Car.EquipmentDisabled) return;
            parkedLights = false;
            Car.BeginIgnition();
            manualLights = false;
            Headlights = HeadlightMode.On;
        }
        public void ToggleEngine()
        {
            if (Car.EngineRunning || Car.EngineStarting) Car.SetEngineRunning(false);
            else if (useZhiguliDrivingPose || ikarus) StartEngineWithHeadlights();
            else Car.BeginIgnition();
        }
        public void Advance(float deltaTime)
        {
            Initialize();
            if (ikarus)
            {
                ikarus.Advance(deltaTime);
                ikarus.ApplyLights(ResolveHeadlights(ikarus.effects.nightAmount > .5f));
            }
            for(int i=0;i<panels.Length;i++) if(panels[i])
            {
                if(controlledPanels[i] || !panels[i].gameObject.activeSelf) continue;
                if (i<swingingDoors.Length && swingingDoors[i]?.contact is BoxCollider contact && contact && contact.enabled) continue;
                // Reassigning an unchanged transform dirties its entire hierarchy,
                // including closed doors on every parked car and traffic vehicle.
                float target = open[i] ? 1f : 0f;
                if (progress[i] != target || (target == 0f && panels[i].localRotation != closedPanels[i]))
                    ApplyPanel(i, Mathf.MoveTowards(progress[i], target, deltaTime/.35f));
                if (Application.isPlaying && i<swingingDoors.Length && open[i] && progress[i]>=1f) StartSwing(i);
            }
            float windowTarget = WindowsOpen ? 1f : 0f;
            if (windowProgress != windowTarget)
            {
                windowProgress = Mathf.MoveTowards(windowProgress, windowTarget, deltaTime/.6f);
                float travel = Mathf.SmoothStep(0, 1, windowProgress);
                for (int i = 0; i < windows.Length; i++) if (windows[i])
                {
                    windows[i].localPosition = windowPositions[i] + windowTravel[i] * travel;
                    if (windowTilt != 0)
                        windows[i].localRotation = closedWindows[i] * Quaternion.AngleAxis(
                            (i % 2 == 0 ? 1 : -1) * windowTilt * travel, Vector3.forward);
                }
            }
            float ventTarget = VentsOpen ? 1f : 0f;
            if (ventProgress != ventTarget)
            {
                ventProgress = Mathf.MoveTowards(ventProgress, ventTarget, deltaTime/.35f);
                float angle = 45f * Mathf.SmoothStep(0, 1, ventProgress);
                for (int i = 0; i < vents.Length; i++) if (vents[i])
                    vents[i].localRotation = closedVents[i] * Quaternion.AngleAxis(i%2==0 ? angle : -angle, ventAxes[i]);
            }
            AdvanceWipers(deltaTime);
            if(HazardsEnabled) signalTime=Mathf.Repeat(signalTime+deltaTime,1f);
            bool showHazard=HazardLit;
            signalBlock.SetColor("_EmissionColor",showHazard?new Color(5f,1.2f,.015f):Color.black);
            foreach(var lens in indicatorLenses) if(lens && lens.enabled) lens.SetPropertyBlock(signalBlock);
            foreach(var light in indicatorLights) if(light) light.intensity=showHazard && light.enabled?1.1f:0;
        }
    }
}
