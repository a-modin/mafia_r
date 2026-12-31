using System.Collections.Generic;
using UnityEngine;
namespace Driving
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed partial class VehicleController : MonoBehaviour
    {
        internal ShotReaction DriverTarget { get; set; }
        internal bool DriverDown => DriverTarget && DriverTarget.Dead;

        [Header("References · FL, FR, RL, RR")]
        public Rigidbody body;
        public WheelCollider[] wheels = new WheelCollider[4];
        [Header("Engine & brakes")]
        public bool frontWheelDrive;
        [Tooltip("Drive both axles equally. First-gear torque is specified per driven wheel.")]
        public bool allWheelDrive;
        [Min(0)] public float rearWheelTorque = 1250f;
        [SerializeField, Min(1)] float idleRpm = DefaultIdleRpm;
        [Min(1)] public float maxSpeedKph = 120f;
        [Min(1)] public float reverseMaxKph = 25f;
        [Min(0)] public float brakeTorque = 2800f;
        [Min(0)] public float handbrakeTorque = 4000f;
        [Header("Steering")]
        [Range(5,45)] public float lowSpeedSteer = 33f;
        [Range(3,20)] public float highSpeedSteer = 9f;
        [Min(0.1f)] public float steeringResponse = 3.2f;
        [Header("Chassis")]
        public Vector3 centerOfMass = new Vector3(0,-0.22f,0.05f);
        [Min(0)] public float antiRoll = 4200f;
        [Min(0)] public float aerodynamicDrag = 0.42f;
        [Range(0.3f,3f)] public float frontGrip = 1.9f;
        [Range(0.3f,3f)] public float rearGrip = 1.75f;
        [Range(0.1f,1.5f)] public float handbrakeGrip = 0.65f;
        [Range(0,3)] public float yawDamping = 0.35f;
        [Range(0, 12)] public float driftStability;
        [Tooltip("Longitudinal grip of the rear tires with the handbrake applied.")]
        [Range(0.1f, 1f)] public float lockedWheelGrip = 1f;
        public float SpeedKph => body ? body.linearVelocity.magnitude * 3.6f : 0f;
        public float DrivenWheelSpeedKph { get; private set; }
        static readonly float[] StandardRatios = { 4.05f, 2.55f, 1.75f, 1.28f, 1f };
        const float DefaultIdleRpm = 900f;
        [SerializeField] float[] forwardGears;
        [SerializeField] float finalDrive = 4.1f, reverseRatio = 3.65f;
        [SerializeField] float downshiftRpm = 2100f;
        [SerializeField] float upshiftRpm = 4600f, limiterStart = 5100f, limiterEnd = 5800f;
        [SerializeField, Range(.75f, 1f)] float speedFadeStart = .82f;
        [SerializeField] AnimationCurve relativeTorque;
        float[] ForwardRatios => forwardGears is { Length: > 0 } ? forwardGears : StandardRatios;
        const float ShiftDuration = .22f;
        float shiftTime;
        public int Gear { get; private set; } = 1;
        public float EngineRpm { get; private set; } = DefaultIdleRpm;
        public float ClutchEngagement => 1f - Mathf.SmoothStep(0f, 1f, shiftTime / ShiftDuration);
        public bool HandbrakeApplied => handbrake;
        internal bool BrakeBurnout { get; private set; }
        public float BrakeAmount { get; private set; }
        bool engineRunning = true;
        float ignitionRemaining;
        public bool EquipmentDisabled { get; internal set; }
        public bool EngineRunning => engineRunning && !EquipmentDisabled;
        public bool EngineStarting => ignitionRemaining > 0f && !EquipmentDisabled;
        public float EngineLoad => EngineRunning ? Mathf.Abs(throttle) : 0f;
        internal void BeginIgnition()
        {
            if (EngineRunning || EngineStarting || EquipmentDisabled) return;
            float delay = articulatedBus ? articulatedBus.PlayStarter() :
                TryGetComponent<VehicleAudio>(out var audio) ? audio.PlayEngineStart() : 0f;
            ignitionRemaining = delay;
            if (delay <= 0f) SetEngineRunning(true);
        }
        public void SetEngineRunning(bool running) => SetEngineState(running, playIgnition: true);
        internal void SpawnWithRunningEngine()
        {
            SetEngineState(true, playIgnition: false);
            if (TryGetComponent<VehicleAudio>(out var audio)) audio.FadeInTraffic();
        }
        void SetEngineState(bool running, bool playIgnition)
        {
            if (EquipmentDisabled || (engineRunning == running && !EngineStarting)) return;
            bool wasStarting = EngineStarting;
            ignitionRemaining = 0f;
            engineRunning = running;
            if (!running)
            {
                throttle = 0f;
                if (articulatedBus) articulatedBus.StopStarter();
                // A restart can begin before the next physics step. Never carry
                // the previous gear's torque into the starter interval.
                else if (wheels != null)
                    foreach (var wheel in wheels)
                        if (wheel && wheel.enabled) wheel.motorTorque = 0f;
            }
            ResetMisfire();
            ResetTransmission();
            if (TryGetComponent<VehicleAudio>(out var audio))
            {
                if (running && !wasStarting && playIgnition) audio.PlayEngineStart();
                if (!running) audio.StopEngineStart();
            }
        }
        internal void AdvanceIgnition(float deltaTime)
        {
            if (EquipmentDisabled)
            {
                if (articulatedBus && ignitionRemaining > 0f) articulatedBus.StopStarter();
                ignitionRemaining = 0f;
                return;
            }
            if (!EngineStarting) return;
            if (ignitionRemaining > deltaTime) ignitionRemaining -= deltaTime;
            else SetEngineRunning(true);
        }
        void ResetTransmission()
        {
            Gear = EngineRunning ? 1 : 0;
            EngineRpm = EngineRunning ? idleRpm : 0f;
            shiftTime = 0f;
        }

        internal float TopGearRatio { get; set; } = 1f;
        float CurrentRatio => Gear < 0 ? reverseRatio :
            Gear == ForwardRatios.Length ? TopGearRatio * ForwardRatios[^1] : ForwardRatios[Gear - 1];

        // A rolling spawn already has road speed before the wheel colliders report RPM.
        internal void MatchRollingGear(float speed)
        {
            float shaftRpm = speed * 60f * finalDrive / (2f * Mathf.PI * wheels[frontWheelDrive ? 0 : 2].radius);
            while (Gear < ForwardRatios.Length && shaftRpm * CurrentRatio > upshiftRpm) Gear++;
            shiftTime = Time.fixedDeltaTime * 2f; // Ignore the first zero-RPM wheel sample.
        }

        float TransmissionTorque(float drive, float dt)
        {
            int first = allWheelDrive || frontWheelDrive ? 0 : 2;
            int end = allWheelDrive ? 4 : first + 2;
            float rpmSum = 0, speedSum = 0;
            int count = 0;
            for (int i = first; i < end; i++)
            {
                var wheel = wheels[i];
                if (!wheel.enabled) continue;
                float rpm = Mathf.Abs(wheel.rpm);
                rpmSum += rpm;
                speedSum += rpm * wheel.radius;
                count++;
            }
            float wheelRpm = rpmSum / Mathf.Max(1, count);
            DrivenWheelSpeedKph = speedSum * Mathf.PI * .12f / Mathf.Max(1, count);
            if (!EngineRunning) return 0f;

            if (drive < 0f) Gear = -1;
            else if (drive > 0f && Gear < 1) Gear = 1;

            shiftTime = Mathf.Max(0f, shiftTime - dt);
            float ratio = CurrentRatio;
            float shaftRpm = wheelRpm * finalDrive;
            if (Gear > 0 && shiftTime == 0f && !handbrake)
            {
                int next = Gear;
                if (Gear < ForwardRatios.Length && shaftRpm * ratio > upshiftRpm) next++;
                else if (Gear > 1 && shaftRpm * ratio < downshiftRpm) next--;
                if (next != Gear)
                {
                    Gear = next;
                    ratio = CurrentRatio;
                    shiftTime = ShiftDuration;
                }
            }
            float coupledRpm = Mathf.Clamp(shaftRpm * ratio, idleRpm, Mathf.Max(6000f, limiterEnd));
            EngineRpm = Mathf.Lerp(EngineRpm, coupledRpm, 1f - Mathf.Exp(-10f * dt));
            float torqueCurve = relativeTorque is { length: > 1 } ? relativeTorque.Evaluate(EngineRpm)
                : Mathf.Lerp(.82f, 1f, Mathf.InverseLerp(DefaultIdleRpm, 2600f, EngineRpm));
            float revLimiter = 1f - Mathf.InverseLerp(limiterStart, limiterEnd, shaftRpm * ratio);
            // The tuning slider specifies peak wheel torque in first gear.
            return drive * rearWheelTorque * (ratio / ForwardRatios[0]) * torqueCurve * revLimiter * ClutchEngagement;
        }
        public float ForwardSpeed => body ? Vector3.Dot(body.linearVelocity,transform.forward) : 0f;
        float serviceBrakeDemand;
        float throttleDemand, steeringDemand, throttle, steering, rearGripBlend;
        bool handbrake, holdSteering, keyboardSteering;
        float impactRecovery;
        float nextRearLiftAt;
        float[] forwardGrip=new float[4];
        readonly float?[] suspensionTravel = new float?[4];
        const float EngineStallImpactSpeed = 15f;
        public float ImpactRecovery => impactRecovery;
        public void ReactToImpact(float normalSpeed, Vector3 point, Vector3 normal,
            float normalSpeedChange = float.PositiveInfinity)
        {
            if(normalSpeed<3f) return;
            if (Mathf.Min(normalSpeed, normalSpeedChange) >= EngineStallImpactSpeed)
                SetEngineRunning(false);
            // Contact impulses belong to the physics solver. Adding an outward impulse here
            // launches even a car already stopped by a wall and can add unwanted spin.
            impactRecovery=Mathf.Max(impactRecovery,Mathf.Clamp(normalSpeed*.07f,.35f,1.1f));
            if(!body) return;
            body.WakeUp();
            if(body.isKinematic || normalSpeed<4.5f || Time.time<nextRearLiftAt ||
                transform.InverseTransformPoint(point).z<.35f ||
                Vector3.Dot(Vector3.ProjectOnPlane(normal,Vector3.up).normalized,transform.forward)>.25f) return;
            // A frontal impact briefly pitches the rear upward while the front stays at contact.
            float angularKick=Mathf.Lerp(1.3f,2.6f,Mathf.InverseLerp(4.5f,15f,normalSpeed));
            body.AddTorque(transform.right*angularKick,ForceMode.VelocityChange);
            nextRearLiftAt=Time.time+.7f;
        }
        // Contact modification runs on PhysX workers. Publish a read-only snapshot
        // when cars enter or leave the scene, never query components from a worker.
        // The contact callback runs on PhysX worker threads, so keep Unity objects out of it.
        static readonly System.Collections.Concurrent.ConcurrentDictionary<int, bool> pedestrianShapes = new();
        internal static void PedestrianContact(Collider shape, bool active, bool standing)
        {
            if (!shape) return;
            if (active) pedestrianShapes[shape.GetInstanceID()] = standing;
            else pedestrianShapes.TryRemove(shape.GetInstanceID(), out _);
        }

        static volatile HashSet<int> chassisIds = new();
        int contactBodyId;
        Vector3 barrierNormal;
        float reboundWindow;
        Rigidbody frontalContact;
        Vector3 frontalContactNormal;
        float frontalClearance;
        Vector3 velocityBeforePhysics;
        float velocitySampleTime = float.NegativeInfinity;
        const float ParkedImpactSpeedRetention = .6f;

        void PreventSecondaryRebound()
        {
            if (reboundWindow <= 0f || !body) return;
            // An intentional pedal input away from the barrier ends impact recovery.
            if (Vector3.Dot(transform.forward * throttleDemand, barrierNormal) > .05f)
            {
                reboundWindow = 0f;
                return;
            }
            float outward = Vector3.Dot(body.linearVelocity, barrierNormal);
            if (outward > 0f) body.linearVelocity -= barrierNormal * outward;
        }
        float scrapeSlip;
        static void PushGarage(Collision collision)
        {
            if (collision.rigidbody || collision.collider is not BoxCollider ||
                collision.collider.GetComponentInParent<MetalGarage>() is not MetalGarage garage) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var hit = collision.GetContact(i);
                float load = Mathf.Abs(Vector3.Dot(hit.impulse, hit.normal));
                garage.Push(hit.otherCollider.transform, hit.point, -hit.normal * load);
            }
        }

        void OnCollisionStay(Collision collision)
        {
            var other = collision.rigidbody;
            var car = other ? other.GetComponent<VehicleController>() : null;
            // At parking speeds the tyres can hold the nose wedged against
            // a door even after the panels start sliding. Let the leading
            // axle scrub sideways while the driver pushes into an oblique contact.
            if (car && body && !body.isKinematic && !handbrake && Mathf.Abs(throttleDemand) > .05f)
            {
                var travel = transform.forward * Mathf.Sign(throttleDemand);
                for (int i = 0; i < collision.contactCount; i++)
                {
                    var hit = collision.GetContact(i);
                    if (Mathf.Abs(hit.normal.y) > .45f) continue;
                    float into = -Vector3.Dot(travel, hit.normal);
                    float leading = Vector3.Dot(hit.point - body.position, travel);
                    if (leading < .65f || into <= .12f || into >= .85f) continue;
                    scrapeSlip = Mathf.Max(scrapeSlip, Mathf.InverseLerp(.12f,.55f,into) * Mathf.InverseLerp(.85f,.72f,into));
                }
            }
            PushGarage(collision);
            SampleScrape(collision, car);
            PreventSecondaryRebound();
        }
        void OnCollisionExit(Collision _) => PreventSecondaryRebound();

        void OnEnable()
        {
            if (initialized) ConfigureWheelSubsteps();
            var chassis = GetComponent<Rigidbody>();
            contactBodyId = chassis.GetInstanceID();
            foreach (var shape in GetComponentsInChildren<Collider>(true))
                if (shape.attachedRigidbody == chassis && !(shape is WheelCollider) && !shape.isTrigger)
                    shape.hasModifiableContacts = true;
            chassisIds = new HashSet<int>(chassisIds) { contactBodyId };
            if (chassisIds.Count != 1) return;
            Physics.ContactModifyEvent += ModifyChassisContacts;
            Physics.ContactModifyEventCCD += ModifyChassisContacts;
        }

        void OnDisable()
        {
            settledTime = 0f;
            parkedAsleep = false;
            if (wheelViews) wheelViews.StopRimSounds();
            var remaining = new HashSet<int>(chassisIds);
            remaining.Remove(contactBodyId);
            chassisIds = remaining;
            if (remaining.Count != 0) return;
            Physics.ContactModifyEvent -= ModifyChassisContacts;
            Physics.ContactModifyEventCCD -= ModifyChassisContacts;
        }

        static void ModifyChassisContacts(PhysicsScene scene, Unity.Collections.NativeArray<ModifiableContactPair> pairs)
        {
            var ids = chassisIds;
            foreach (var pair in pairs)
            {
                bool first = ids.Contains(pair.bodyInstanceID);
                bool second = ids.Contains(pair.otherBodyInstanceID);
                if (!first && !second) continue;
                if (first != second) MetalGarage.LimitContact(pair, first);
                if (first != second && pedestrianShapes.TryGetValue(
                    first ? pair.otherColliderInstanceID : pair.colliderInstanceID, out bool standing))
                {
                    if (standing)
                    {
                        // WalkingPlayer resolves the capsule sweep, including a pedestrian pinned to a wall.
                        for (int i = 0; i < pair.contactCount; i++) pair.IgnoreContact(i);
                        continue;
                    }
                    // Let the bumper carry the ragdoll without the limbs braking or steering the car.
                    var contact = pair;
                    var mass = contact.massProperties;
                    if (first) mass.inverseMassScale = mass.inverseInertiaScale = 0;
                    else mass.otherInverseMassScale = mass.otherInverseInertiaScale = 0;
                    contact.massProperties = mass;
                }
                for (int i = 0; i < pair.contactCount; i++)
                {
                    pair.SetBounciness(i, 0f);
                    // Only sheet metal against sheet metal. Keep the normal impulse,
                    // wheel traction, ground contacts and fixed obstacles intact.
                    if (!first || !second || Mathf.Abs(pair.GetNormal(i).y) > .65f) continue;
                    pair.SetStaticFriction(i, .09f);
                    pair.SetDynamicFriction(i, .06f);
                }
            }
        }

        internal static bool ShouldEjectDriver(Vector3 localVelocity, float frontContactZ,
            float frontalAlignment, float closingSpeed, float forwardSpeedLoss)
        {
            return localVelocity.z >= 15f && Mathf.Abs(localVelocity.x) < localVelocity.z * .6f &&
                frontContactZ > .65f && frontalAlignment >= .8f && closingSpeed >= 15f && forwardSpeedLoss >= 11f;
        }

        // Remove solver restitution along the obstacle normal after a chassis impact.
        // For two dynamic bodies the equal and opposite correction conserves momentum.
        void OnCollisionEnter(Collision impact)
        {
            if (!body || body.isKinematic) return;
            PushGarage(impact);
            Vector3 normal = Vector3.zero;
            Vector3 contactPoint = default;
            float strongest = .5f;
            for (int i = 0; i < impact.contactCount; i++)
            {
                var contact = impact.GetContact(i);
                var n = contact.normal;
                if (Mathf.Abs(n.y) > .65f) continue;
                var horizontal = Vector3.ProjectOnPlane(n, Vector3.up).normalized;
                float speed = Mathf.Abs(Vector3.Dot(impact.relativeVelocity, horizontal));
                if (speed > strongest)
                {
                    strongest = speed;
                    normal = horizontal;
                    contactPoint = contact.point;
                }
            }
            PreventSecondaryRebound();
            if (normal == Vector3.zero) return;
            // Use the change in chassis velocity so a light prop cannot dislodge the cap.
            if (DriverTarget && DriverTarget.gameObject.activeInHierarchy &&
                Mathf.Abs(Vector3.Dot(impact.impulse, normal)) / body.mass >= 6f &&
                DriverTarget.Rig.TryGetComponent<LooseHat>(out var hat))
                hat.Drop(-normal * strongest);
            // Use this contact's impulse so a light object or a fast passing car cannot eject the driver.
            if (velocitySampleTime == Time.fixedTime && ShouldEjectDriver(
                transform.InverseTransformDirection(velocityBeforePhysics), transform.InverseTransformPoint(contactPoint).z,
                -Vector3.Dot(transform.forward, normal), strongest,
                Mathf.Abs(Vector3.Dot(impact.impulse, transform.forward)) / body.mass))
            {
                foreach (var driver in FindObjectsByType<VehicleInput>(FindObjectsSortMode.None))
                    if (driver.vehicle == this && driver.isActiveAndEnabled)
                        driver.EjectDriver(velocityBeforePhysics);
            }
            if (!impact.rigidbody && strongest >= 2f && !MetalGarage.CanYield(impact.collider.GetInstanceID(), -normal))
            {
                // A bent hood, loose parts and suspension can push back on the next solver steps.
                barrierNormal = normal;
                reboundWindow = .4f;
            }
            var other = impact.rigidbody;
            if (strongest >= 4f && other && !other.isKinematic &&
                other.TryGetComponent<VehicleController>(out var otherVehicle))
            {
                bool parkedContact = IsParkedForImpact || otherVehicle.IsParkedForImpact;
                float alignment = Vector3.Dot(transform.forward, normal);
                float otherAlignment = Vector3.Dot(other.transform.forward, normal);
                bool noseToNose = Vector3.Dot(transform.forward, other.transform.forward) < -.7f &&
                    transform.InverseTransformPoint(contactPoint).z > .65f &&
                    other.transform.InverseTransformPoint(contactPoint).z > .65f;
                var frontalNormal = Vector3.ProjectOnPlane(other.transform.forward - transform.forward, Vector3.up).normalized;
                float closingSpeed = Mathf.Abs(Vector3.Dot(impact.relativeVelocity, frontalNormal));
                bool headOn = noseToNose && closingSpeed >= 4f;
                if (headOn || (parkedContact && Mathf.Max(Mathf.Abs(alignment), Mathf.Abs(otherAlignment)) > .75f))
                {
                    if (headOn)
                    {
                        ResolveCarImpact(otherVehicle, frontalNormal, closingSpeed,
                            parkedContact ? ParkedImpactSpeedRetention : 1f);
                        HoldFrontalDrive(other, frontalNormal);
                        otherVehicle.HoldFrontalDrive(body, -frontalNormal);
                    }
                    else ResolveCarImpact(otherVehicle, normal, strongest, ParkedImpactSpeedRetention);
                    return;
                }
            }
            Vector3 obstacleVelocity = other ? other.linearVelocity : Vector3.zero;
            float separating = Vector3.Dot(body.linearVelocity - obstacleVelocity, normal);
            if (separating <= 0f) return;
            if (!other || other.isKinematic)
            {
                body.linearVelocity -= normal * separating;
                return;
            }
            EqualizeNormalVelocity(other, normal);
        }

        void EqualizeNormalVelocity(Rigidbody other, Vector3 normal)
        {
            float relativeSpeed = Vector3.Dot(body.linearVelocity - other.linearVelocity, normal);
            float share = other.mass / (body.mass + other.mass);
            body.linearVelocity -= normal * (relativeSpeed * share);
            other.linearVelocity += normal * (relativeSpeed * (1f - share));
        }

        void ResolveCarImpact(VehicleController other, Vector3 normal, float contactSpeed, float speedRetention)
        {
            float initialA = Vector3.Dot(velocityBeforePhysics, normal);
            float initialB = Vector3.Dot(other.velocityBeforePhysics, normal);
            if (velocitySampleTime != Time.fixedTime || other.velocitySampleTime != Time.fixedTime ||
                initialB - initialA < contactSpeed * .5f)
            {
                EqualizeNormalVelocity(other.body, normal);
                return;
            }

            // Keep some of the approach momentum for a parked impact. The locked tires
            // dissipate the rest and keep braking as the car slides along the ground.
            float speed = speedRetention * (initialA * body.mass + initialB * other.body.mass) /
                (body.mass + other.body.mass);
            body.linearVelocity += normal * (speed - Vector3.Dot(body.linearVelocity, normal));
            other.body.linearVelocity += normal * (speed - Vector3.Dot(other.body.linearVelocity, normal));
        }

        void HoldFrontalDrive(Rigidbody other, Vector3 normal)
        {
            if (frontalContact == other) return;
            frontalContact = other;
            frontalContactNormal = normal;
            frontalClearance = Vector3.Dot(body.position - other.position, normal) + 1.25f;
        }

        bool HoldingFrontalContact()
        {
            if (!frontalContact) return false;
            var offset = body.position - frontalContact.position;
            float clearance = Vector3.Dot(offset, frontalContactNormal);
            var lateral = Vector3.ProjectOnPlane(offset - clearance * frontalContactNormal, Vector3.up);
            // The noses can briefly separate as the suspension settles.
            if (clearance < frontalClearance && lateral.sqrMagnitude < 6.25f) return true;
            frontalContact = null;
            return false;
        }

        Vector3 spawnPosition;
        Quaternion spawnRotation;
        bool initialized;

        SnowWheelTracks snowTracks;
        VehicleVisuals wheelViews;
        internal bool OnRim(int wheel) => wheelViews && wheelViews.PunctureAt(wheel)?.OnRim == true;
        const float FlatTyreDeceleration = 1.85f; // m/s² per fully deflated tyre at road speed
        void Awake() { snowTracks = GetComponent<SnowWheelTracks>(); Initialize(); InstallPlates(); }
        void Start()
        {
            Initialize();
            CaptureSpawnPose();
            VehicleAntenna.Install(this);
            if (!GetComponent<VehicleLod>()) gameObject.AddComponent<VehicleLod>();
        }
        ArticulatedBus articulatedBus;
        // The regular controller exposes the tractor's four wheels for driving.
        // Ground effects also need the independently steered trailer axle.
        internal const int MaxTrackWheels = 6;
        internal WheelCollider[] TrackWheels => articulatedBus ? articulatedBus.wheels : wheels;
        internal float TwinOffset(int index) => articulatedBus ? ArticulatedBus.TwinOffset(index) : 0f;
        void Initialize()
        {
            if (!body) body = GetComponent<Rigidbody>();
            wheelViews = GetComponent<VehicleVisuals>();
            articulatedBus = GetComponent<ArticulatedBus>();
            // Suspension raycasts treat light debris as road support and can
            // launch it with the full wheel load. Keep physical chassis contacts.
            var axles = TrackWheels;
            if (axles != null)
                foreach (var wheel in axles)
                    if (wheel) wheel.excludeLayers |= CrateImpact.CrateMask;
            if (articulatedBus) { initialized = true; return; }
            body.excludeLayers |= WalkerRagdoll.ProneMask;
            body.centerOfMass = centerOfMass;
            body.maxAngularVelocity = 7f;
            ConfigureWheelSubsteps();
            for(int i=0;i<4;i++) if(wheels!=null && i<wheels.Length && wheels[i])
            {
                wheels[i].excludeLayers |= WalkerRagdoll.ProneMask;
                forwardGrip[i]=wheels[i].forwardFriction.stiffness;
            }
            initialized = true;
        }
        // Unity recreates the native vehicle when wheels leave or rejoin the body.
        // Substeps belong to that vehicle, so one remaining wheel configures all of them.
        internal void ConfigureWheelSubsteps()
        {
            if (articulatedBus || wheels == null) return;
            foreach (var wheel in wheels)
            {
                if (!wheel || !wheel.enabled || !wheel.gameObject.activeInHierarchy) continue;
                wheel.ConfigureVehicleSubsteps(5f, 12, 15);
                break;
            }
        }

        public void CaptureSpawnPose()
        {
            settledTime = 0f;
            parkedAsleep = false;
            if (!body) body=GetComponent<Rigidbody>();
            spawnPosition=body.position; spawnRotation=body.rotation;
            if (snowTracks) snowTracks.ResetParking();
        }
        float blastBrakeRelease;
        bool IsParkedForImpact => handbrake && Mathf.Abs(throttleDemand) <= .01f;

        internal void ReceiveBlastWave()
        {
            blastBrakeRelease = Mathf.Max(blastBrakeRelease, 1f);
            body.WakeUp();
        }

        public void SetInput(float demand, float turn, bool parkBrake, bool digitalSteering = false, float serviceBrake = 0f)
        {
            serviceBrakeDemand = Mathf.Clamp01(serviceBrake);
            keyboardSteering = digitalSteering;
            holdSteering=false;
            throttleDemand=Mathf.Clamp(demand,-1,1);
            steeringDemand=Mathf.Clamp(turn,-1,1); handbrake=parkBrake;
        }
        public void ParkWithCurrentSteering()
        {
            throttleDemand=0;
            serviceBrakeDemand=0;
            steeringDemand=steering;
            handbrake=true;
            holdSteering=true;
        }
        public static void ResolvePedals(float demand,float forwardSpeed,out float drive,out float brake)
            => VehiclePedals.Resolve(demand,forwardSpeed,out drive,out brake);

        double lastShrubDrag = double.NegativeInfinity;
        internal void ApplyShrubDrag(Vector3 travel)
        {
            // A compound chassis or a dense hedge should still feel like one brush per step.
            if (lastShrubDrag == Time.fixedTimeAsDouble) return;
            lastShrubDrag = Time.fixedTimeAsDouble;
            // Lose about 1% per metre, with a cap at road speed. Leave suspension travel alone.
            body.AddForce(Vector3.ClampMagnitude(-travel * (.011f * travel.magnitude), 3f), ForceMode.Acceleration);
        }

        double lastPedestrianImpact = double.NegativeInfinity;
        internal void PedestrianImpulse(Rigidbody chassis, float mass, float speed, float scale)
        {
            // A crowd hit in one physics step still takes at most 4% of the speed.
            if (chassis.isKinematic || scale <= 0 || lastPedestrianImpact == Time.fixedTimeAsDouble) return;
            lastPedestrianImpact = Time.fixedTimeAsDouble;
            var travel = Vector3.ProjectOnPlane(chassis.linearVelocity, Vector3.up);
            float loss = Mathf.Min(.04f, scale * mass / (chassis.mass + mass));
            chassis.AddForce(-travel.normalized * (loss * Mathf.Min(travel.magnitude, speed)), ForceMode.VelocityChange);
        }

        static Collider[] proneContacts = new Collider[16];

        void PassOverPedestrians()
        {
            var travel = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            if (travel.sqrMagnitude < .01f || transform.up.y < .65f) return;
            // Span the space between the tyres too. Keep the top below the bonnet.
            var front = wheels[0].transform.position;
            var rear = wheels[3].transform.position;
            var span = front - rear;
            var half = new Vector3(Mathf.Abs(Vector3.Dot(span, transform.right)) * .5f + .11f,
                .25f, Mathf.Abs(Vector3.Dot(span, transform.forward)) * .5f + wheels[0].radius);
            var centre = (front + rear) * .5f - transform.up * (wheels[0].radius - .08f);
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(centre, half, proneContacts, transform.rotation,
                WalkerRagdoll.ProneMask, QueryTriggerInteraction.Ignore)) == proneContacts.Length)
                System.Array.Resize(ref proneContacts, count * 2);

            bool bump = false;
            for (int i = 0; i < count; i++)
            {
                var npc = proneContacts[i].GetComponentInParent<WalkingPlayer>();
                if (!npc || npc.CurrentRagdoll == null) continue;
                npc.RunOver();
                bump |= npc.CurrentRagdoll.BeginPass(travel);
            }
            // One small suspension kick per crossing, independent of limb count.
            if (bump && !body.isKinematic)
                body.AddForce(Vector3.up * Mathf.Min(.36f, travel.magnitude * .12f), ForceMode.VelocityChange);
        }

        // Even tiny anti-roll forces keep PhysX awake. Only release the suspension
        // to sleep after it has settled on four stationary, level wheel contacts.
        // Keep the dynamic body and all colliders so impulses still wake the car.
        const float SettleSeconds = .5f;
        float settledTime;
        bool parkedAsleep;
        bool CanRest()
        {
            if (!handbrake || EngineStarting || EquipmentDisabled || body.isKinematic ||
                throttleDemand != 0 || serviceBrakeDemand != 0 || steeringDemand != steering ||
                rearGripBlend < 1f || blastBrakeRelease > 0 || impactRecovery > 0 || reboundWindow > 0 ||
                frontalContact || body.linearVelocity.sqrMagnitude > .0004f || body.angularVelocity.sqrMagnitude > .0001f)
                return false;
            // Ignition and misfires still advance every step. Wait for neutral
            // pedal pressure, completed shifts and idle RPM before skipping drive.
            if (EngineRunning && (throttle != 0f || shiftTime > 0f || Mathf.Abs(EngineRpm - idleRpm) > .01f))
                return false;
            for (int i = 0; i < 4; i++)
                if (!wheels[i].enabled || (wheelViews && wheelViews.PunctureAt(i) != null)) return false;
            return true;
        }

        void FixedUpdate()
        {
            if (WorldAtmosphere.PhysicsOff)
            {
                if (wheelViews) wheelViews.StopRimSounds();
                return;
            }
            AdvanceIgnition(Time.fixedDeltaTime);
            AdvanceMisfire(Time.fixedDeltaTime);
            if (!initialized) Initialize();
            if (articulatedBus)
            {
                articulatedBus.Drive(EngineRunning ? throttleDemand : 0, steeringDemand,
                    handbrake, serviceBrakeDemand, Time.fixedDeltaTime);
                Gear = throttleDemand < 0 ? -1 : Mathf.Clamp(1 + (int)(SpeedKph / 13), 1, 5);
                EngineRpm = EngineRunning ? Mathf.Lerp(700, 2100, Mathf.Repeat(SpeedKph, 13) / 13) : 0;
                BrakeAmount = articulatedBus.ServiceBrake;
                return;
            }
            if (wheels == null || wheels.Length != 4 || !body) return;
            for(int i=0;i<4;i++) if(!wheels[i]) return;
            velocityBeforePhysics = body.linearVelocity;
            velocitySampleTime = Time.fixedTime;
            float dt=Time.fixedDeltaTime;
            bool settling = CanRest();
            if (parkedAsleep)
            {
                if (settling && body.IsSleeping()) return;
                if (!body.isKinematic) body.WakeUp();
                parkedAsleep = false;
                settledTime = 0f;
            }
            PassOverPedestrians();
            bool coastingAfterBlast = blastBrakeRelease > 0f;
            bool parkBrakeEngaged = handbrake && !coastingAfterBlast;
            blastBrakeRelease = Mathf.Max(0f, blastBrakeRelease - dt);
            bool holdingFrontalContact = HoldingFrontalContact();
            float pedalDirection = Vector3.Dot(transform.forward * throttleDemand, frontalContactNormal);
            PreventSecondaryRebound();
            reboundWindow = Mathf.Max(0f, reboundWindow - dt);
            impactRecovery=Mathf.Max(0,impactRecovery-dt);
            float collisionGrip=Mathf.Lerp(1f,.65f,Mathf.Clamp01(impactRecovery/.35f));
            float steerRate = steeringResponse;
            if (keyboardSteering)
            {
                // Build lock progressively at road speed. Unwind faster when the driver lifts or reverses.
                bool unwinding = steeringDemand == 0f || steering * steeringDemand < 0f;
                float speedBlend = Mathf.InverseLerp(12f, 85f, SpeedKph);
                steerRate *= unwinding ? 1.5f : Mathf.Lerp(1f, .56f, speedBlend);
            }
            steering=Mathf.MoveTowards(steering,steeringDemand,steerRate*dt);
            throttle=Mathf.MoveTowards(throttle,throttleDemand,4f*dt);
            rearGripBlend=Mathf.MoveTowards(rearGripBlend,parkBrakeEngaged ? 1f : 0f,5f*dt);
            float speed=ForwardSpeed;
            ResolvePedals(throttle,speed,out float drive,out float brake);
            // The brake responds immediately even while the throttle is smoothing through zero.
            ResolvePedals(throttleDemand,speed,out float requestedDrive,out float immediateBrake);
            if (immediateBrake>0) { drive=0; brake=immediateBrake; }
            // A new pedal direction must never reuse the previous smoothed torque.
            if (drive * throttleDemand < 0f || Mathf.Abs(throttleDemand)<0.01f) drive=0f;
            if (holdingFrontalContact && pedalDirection <= .05f)
            {
                drive = 0f;
                if (SpeedKph < 4.5f) brake = Mathf.Max(brake, .4f);
            }
            brake = Mathf.Max(brake, serviceBrakeDemand);
            BrakeBurnout = !allWheelDrive && !frontWheelDrive && drive > .01f && serviceBrakeDemand > .5f
                && !parkBrakeEngaged && SpeedKph < 5f;
            BrakeAmount=brake;
            float limit=drive>=0 ? maxSpeedKph : reverseMaxKph;
            float powerFade=1f-Mathf.InverseLerp(limit*speedFadeStart,limit,Mathf.Abs(speed)*3.6f);
            float torque = TransmissionTorque(drive, dt) * powerFade * EnginePower;
            float steeringLimit = Mathf.Lerp(lowSpeedSteer, highSpeedSteer, Mathf.InverseLerp(0, 90, SpeedKph));
            float slidingRearGrip = Mathf.Lerp(1f, lockedWheelGrip, rearGripBlend);
            var snow = snowTracks && snowTracks.streetBanks ? snowTracks.streetBanks : DeformableSnow.Active;
            bool climbing = snow && snow.IsStreetGround && !parkBrakeEngaged && brake == 0 &&
                torque != 0 && Mathf.Abs(speed) < 5f;
            var travel = climbing ? Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized * Mathf.Sign(torque) : Vector3.zero;
            float scrub = !parkBrakeEngaged && brake == 0 && torque != 0
                ? scrapeSlip * Mathf.InverseLerp(3f, .6f, Mathf.Abs(speed)) : 0f;
            scrapeSlip = 0f;
            float kerbResistance = 0;
            float tyrePull = 0f;
            int grounded=0;
            for(int i=0;i<4;i++)
            {
                var wheel=wheels[i];
                var flat = wheelViews ? wheelViews.PunctureAt(i) : null;
                if (!wheel.enabled)
                {
                    flat?.StopScrape();
                    continue;
                }
                bool rear=i>=2;
                if (!holdSteering && rear) wheel.steerAngle = 0f;
                bool driven = allWheelDrive || (frontWheelDrive ? !rear : rear);
                if (driven)
                {
                    float treadSpeed = Mathf.Abs(wheel.rpm) * (2f * Mathf.PI / 60f) * wheel.radius * 3.6f;
                    float overspeed = treadSpeed - Mathf.Abs(speed) * 3.6f;
                    float spinFade = Mathf.InverseLerp(12f, 38f, overspeed);
                    // A smaller rolling radius must not increase drive force on the flat side.
                    float wheelTorque = torque * (BrakeBurnout ? 1f : 1f - spinFade);
                    wheel.motorTorque = handbrake ? 0f : wheelTorque * (flat?.RadiusRatio ?? 1f);
                }
                else wheel.motorTorque = 0f;
                float coast=Mathf.Abs(throttleDemand)<0.01f ? (Mathf.Abs(speed)<0.5f ? 180f : 55f) : 0f;
                wheel.brakeTorque=coastingAfterBlast ? 0f :
                    ((BrakeBurnout && rear ? 0f : brake)*brakeTorque+coast+(rear && parkBrakeEngaged ? handbrakeTorque : 0f))*collisionGrip;
                bool inContact = wheel.GetGroundHit(out var contact);
                // Anti-roll uses the same suspension sample as the tyre forces.
                suspensionTravel[i] = inContact
                    ? (-wheel.transform.InverseTransformPoint(contact.point).y - wheel.radius) / wheel.suspensionDistance
                    : null;
                if (settling && (!inContact || contact.normal.y < .999f || contact.collider.attachedRigidbody ||
                    Mathf.Abs(wheel.rpm) > 1f)) settling = false;
                if (inContact && flat != null && !body.isKinematic && !body.IsSleeping())
                {
                    // Drag at the contact patch also turns the car towards the flat.
                    // Fade through zero so the wheel can't start or reverse a parked car.
                    var roadVelocity = Vector3.ProjectOnPlane(body.GetPointVelocity(contact.point), contact.normal);
                    float rolling = Vector3.Dot(roadVelocity, contact.forwardDir);
                    float side = i % 2 == 0 ? -1f : 1f;
                    if (flat.Contact(contact, roadVelocity, dt))
                        EmitScrapeSpark(contact.point, contact.normal, roadVelocity, contact.sidewaysDir * side);
                    float drag = body.mass * FlatTyreDeceleration * flat.Deflation * Mathf.Clamp(rolling / 2f, -1f, 1f);
                    body.AddForceAtPosition(-contact.forwardDir * drag, contact.point);
                    // A collapsing sidewall pulls the steering off centre. Opposite
                    // sides cancel and the driver can still apply full countersteer.
                    tyrePull += side * (rear ? 1.8f : 2.8f) * flat.Deflation * Mathf.Clamp01(Mathf.Abs(rolling) / 3f);
                }
                else flat?.StopScrape();
                // A wheel can roll over a fallen pedestrian long after a gentle bumper hit.
                if (inContact && contact.collider.attachedRigidbody is Rigidbody hitBody &&
                    hitBody.GetComponentInParent<WalkingPlayer>() is WalkingPlayer pedestrian)
                    pedestrian.RunOver();
                if (inContact && climbing)
                {
                    // Cancel only the uphill reaction from the artificial kerb
                    // ramp. Leave braking, potholes and snow bank resistance alone.
                    float uphill = -Vector3.Dot(contact.normal, travel);
                    if (uphill > .03f && snow.OnKerbApproach(contact))
                        kerbResistance += Mathf.Min(uphill, .24f) * Mathf.Min(contact.force, body.mass * 4.5f);
                }
                float grip = collisionGrip;
                if (inContact && snow && snow.isActiveAndEnabled &&
                    (snow.IsStreetGround ? snow.StreetContact(contact) : DeformableSnow.Covers(contact.point)))
                    grip *= snow.TireGripAt(contact.point);
                var friction=wheel.sidewaysFriction;
                friction.stiffness=(rear ? Mathf.Lerp(rearGrip,handbrakeGrip,rearGripBlend) : frontGrip)*grip;
                if (flat != null) friction.stiffness *= flat.OnRim ? .22f : 1f - .60f * flat.Deflation;
                if (rear == (torque < 0)) friction.stiffness *= 1f - .76f * scrub;
                wheel.sidewaysFriction=friction;
                var forwardFriction=wheel.forwardFriction;
                if(forwardGrip[i]<=0) forwardGrip[i]=forwardFriction.stiffness;
                forwardFriction.stiffness=forwardGrip[i]*grip;
                if (flat != null) forwardFriction.stiffness *= flat.OnRim ? .48f : 1f - .25f * flat.Deflation;
                if (rear) forwardFriction.stiffness *= slidingRearGrip;
                if (BrakeBurnout && rear) forwardFriction.stiffness *= .18f;
                wheel.forwardFriction=forwardFriction;
                if(inContact) grounded++;
            }
            if (!holdSteering)
            {
                // Reduce the extra lock at high speed along with the player's steering.
                float pull = tyrePull * (1f - Mathf.Abs(steering)) * Mathf.Min(1f, steeringLimit / 22f);
                float steerAngle = steering * steeringLimit + pull;
                for (int i = 0; i < 2; i++)
                    if (wheels[i].enabled) wheels[i].steerAngle = steerAngle;
            }
            if (kerbResistance > 0)
            {
                float assist = Mathf.InverseLerp(.01f, .09f, Mathf.Abs(drive)) * Mathf.InverseLerp(5f, 2f, Mathf.Abs(speed));
                body.AddForce(travel * (kerbResistance * assist));
            }
            settledTime = settling ? settledTime + dt : 0f;
            // Never swallow forces queued by another component earlier in this step.
            if (settledTime >= SettleSeconds && body.GetAccumulatedForce(dt).sqrMagnitude == 0f &&
                body.GetAccumulatedTorque(dt).sqrMagnitude == 0f)
            {
                body.Sleep();
                DrivenWheelSpeedKph = 0f;
                if (EngineRunning) EngineRpm = idleRpm;
                parkedAsleep = true;
                return;
            }
            ApplyAntiRoll(0);
            ApplyAntiRoll(2);
            if (grounded >= 2)
            {
                float yawRate = Vector3.Dot(body.angularVelocity, transform.up);
                float yawAcceleration = -yawRate * yawDamping * slidingRearGrip;
                if (driftStability > 0 && speed > 2f)
                {
                    var localVelocity = transform.InverseTransformDirection(body.linearVelocity);
                    float slip = Mathf.Atan2(localVelocity.x, localVelocity.z);
                    // Give the driver room to deepen the slide while steering into the turn.
                    float turningIntoSlide = Mathf.Clamp01(-steering * Mathf.Sign(slip));
                    float allowedSlip = Mathf.Lerp(12f, 38f, turningIntoSlide) * Mathf.Deg2Rad;
                    float excess = Mathf.Max(0f, Mathf.Abs(slip) - allowedSlip);
                    float assist = Mathf.Clamp01(excess / (12f * Mathf.Deg2Rad));
                    yawAcceleration += (1f - rearGripBlend) * driftStability * (Mathf.Sign(slip) * excess - 0.4f * assist * yawRate);
                }
                body.AddTorque(transform.up * yawAcceleration, ForceMode.Acceleration);
            }
            var velocity=body.linearVelocity;
            body.AddForce(-velocity*velocity.magnitude*aerodynamicDrag);
        }
        void ApplyAntiRoll(int axle)
        {
            var left = wheels[axle];
            var right = wheels[axle + 1];
            if (!left.enabled || !right.enabled) return;
            var a = suspensionTravel[axle];
            var b = suspensionTravel[axle + 1];
            float force = Mathf.Clamp((a ?? 1f) - (b ?? 1f), -1f, 1f) * antiRoll;
            if (a.HasValue) body.AddForceAtPosition(left.transform.up * -force, left.transform.position);
            if (b.HasValue) body.AddForceAtPosition(right.transform.up * force, right.transform.position);
        }
        public void ResetVehicle()
        {
            if(!body) return;
            parkedAsleep = false;
            settledTime = 0f;
            reboundWindow = 0f;
            blastBrakeRelease = 0f;
            frontalContact = null;
            velocitySampleTime = float.NegativeInfinity;
            if (articulatedBus) articulatedBus.SetPose(spawnPosition, spawnRotation);
            body.position=spawnPosition; body.rotation=spawnRotation;
            body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero;
            serviceBrakeDemand=0f;
            scrapeSlip = 0f;
            throttleDemand=steeringDemand=throttle=steering=rearGripBlend=0f; handbrake=false; holdSteering=false;
            DrivenWheelSpeedKph = 0f;
            BrakeBurnout=false; BrakeAmount=0f; impactRecovery=0;
            var effects=GetComponent<VehicleEffects>(); if(effects) effects.ClearExhaust();
            if (TryGetComponent<VehicleDamage>(out var damage)) damage.Restore();
            else RepairEngine();
            if (articulatedBus)
                foreach (var section in GetComponentsInChildren<IkarusDamage>(true)) section.Restore();
            // Include reattached wheels. Stale RPM would upshift on the first tick at rest.
            foreach (var wheel in TrackWheels)
            {
                if (!wheel || !wheel.enabled) continue;
                wheel.motorTorque = wheel.brakeTorque = wheel.steerAngle = 0f;
                wheel.rotationSpeed = 0f;
            }
            // Restore clears EquipmentDisabled, which determines the starting gear.
            ResetTransmission();
            GetComponentInChildren<VehicleAntenna>()?.ResetMotion();
            var marks=GetComponent<TireMarks>(); if(marks) marks.BreakTrails();
            if (TryGetComponent<VehicleBloodMarks>(out var blood)) blood.Clear();
            body.WakeUp();
        }
    }
}
