using UnityEngine;

namespace Driving
{
    // Both section origins are at the turntable. +Z points towards the driver.
    public sealed class ArticulatedBus : MonoBehaviour
    {
        public Rigidbody tractor, trailer;
        [SerializeField] EngineSoundBank engineBank;
        [SerializeField] AudioClip starter, puff, release;
        AudioSource starterSource;
        EngineLoopMixer mixer;
        AudioClip engineStream;
        float audioRpm = 700f;
        AudioSource motor, valve;
        VehicleController controller;
        float pressure, cooldown;
        public WheelCollider[] wheels; // left/right pairs, front to back
        // Inner tyre centre relative to the driven wheel collider (complete.py).
        internal static float TwinOffset(int index) => index == 2 ? .299f : index == 3 ? -.299f : 0f;
        public const float Wheelbase = 5.4f, Track = 2.12f, Radius = .51f;
        public const float PivotOffset = 1.7f, Drawbar = 6.2f - PivotOffset;
        public const float MaxFold = 46f;
        public float Speed => Vector3.Dot(tractor.linearVelocity, tractor.rotation * Vector3.forward);
        public float Fold
        {
            get
            {
                Vector3 forward = Quaternion.Inverse(trailer.rotation) * tractor.rotation * Vector3.forward;
                return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            }
        }

        // Match the fixed cab in the Ikarus mesh, relative to the tractor pivot.
        internal static readonly Vector3 DriverSeat = new(-.69f, .96f, 8.53f);
        internal static readonly Vector3 SteeringHub = new(-.69f, 1.30f, 8.96f);

        Collider[] boardingColliders;

        internal float BodyDistance(Vector3 point)
        {
            boardingColliders ??= GetComponentsInChildren<Collider>();
            float distance = float.PositiveInfinity;
            foreach (var shape in boardingColliders)
            {
                if (!shape || !shape.enabled || shape.isTrigger || shape is WheelCollider ||
                    (shape.attachedRigidbody != tractor && shape.attachedRigidbody != trailer)) continue;
                distance = Mathf.Min(distance, Vector3.Distance(point, shape.ClosestPoint(point)));
            }
            return distance;
        }

        internal const float GroundOffset = .85f;
        bool tractorKinematic, trailerKinematic;

        internal void SetEditing(bool editing)
        {
            if (editing) Silence();
            if (editing)
            {
                tractorKinematic = tractor.isKinematic;
                trailerKinematic = trailer.isKinematic;
                tractor.isKinematic = trailer.isKinematic = true;
            }
            else
            {
                tractor.isKinematic = tractorKinematic;
                trailer.isKinematic = trailerKinematic;
            }
        }

        internal void SetPose(Vector3 position, Quaternion rotation)
        {
            Silence();
            if (TryGetComponent<TireMarks>(out var marks)) marks.BreakTrails();
            tractor.position = trailer.position = position;
            tractor.rotation = trailer.rotation = rotation;
            tractor.transform.SetPositionAndRotation(position, rotation);
            trailer.transform.SetPositionAndRotation(position, rotation);
            foreach (var body in new[] { tractor, trailer })
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            steer = drive = EngineLoad = 0;
            foreach (var wheel in wheels)
                wheel.steerAngle = wheel.motorTorque = wheel.brakeTorque = 0;
        }

        float steer, drive;
        void OnEnable() => ConfigureSuspension();

        void Awake() => controller = GetComponent<VehicleController>();
        void OnDisable() => Silence();

        void OnDestroy()
        {
            if (engineStream) Destroy(engineStream);
        }

        void Silence()
        {
            StopStarter();
            if (motor) motor.Stop();
            audioRpm = 700f;
            if (valve) valve.Stop();
            pressure = cooldown = 0;
        }

        internal float PlayStarter()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || !starter) return 0f;
            if (!starterSource) starterSource = Source("Ikarus starter", 4f);
            starterSource.clip = starter;
            starterSource.volume = .32f;
            starterSource.PlayOutside();
            // The recorded engine catches just under one second into the clip.
            return 1.05f;
        }

        internal void StopStarter()
        {
            if (starterSource) starterSource.Stop();
        }

        AudioSource Source(string label, float offset)
        {
            var emitter = new GameObject(label);
            emitter.transform.SetParent(tractor.transform, false);
            emitter.transform.localPosition = Vector3.forward * offset;
            var source = emitter.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.dopplerLevel = 0;
            VehicleAudio.SetPerspective(source, null, false);
            GameAudio.Route(source, SoundGroup.Engine);
            return source;
        }

        internal static float Vent(ref float pressure, float brake, float dt)
        {
            if (brake > .05f)
            {
                pressure = Mathf.Max(pressure, Mathf.Min(brake, pressure + dt * 3f));
                return 0;
            }
            float amount = pressure;
            pressure = 0;
            return amount;
        }

        void Sound(float speed, float brake, float load, float dt)
        {
            if (!Application.isPlaying || tractor.isKinematic || !isActiveAndEnabled) return;
            if (controller && !controller.EngineRunning) { if (motor && motor.isPlaying) Silence(); return; }
            if (!motor)
            {
                motor = Source("Ikarus diesel", 4f);
                if (engineBank)
                {
                    mixer = engineBank.CreateMixer();
                    motor.gameObject.AddComponent<EngineAudioOutput>().mixer = mixer;
                    engineStream = EngineAudioOutput.CreateCarrier(AudioSettings.outputSampleRate);
                    motor.clip = engineStream;
                    motor.loop = true;
                }
                valve = Source("Air valve", PivotOffset);
            }
            if (mixer != null)
            {
                float rpm = Mathf.Lerp(700, 2100, Mathf.Repeat(Mathf.Abs(speed) * 3.6f, 13f) / 13f);
                audioRpm = Mathf.MoveTowards(audioRpm, rpm, dt * 3360f);
                mixer.outputRate = AudioSettings.outputSampleRate;
                mixer.SetControls(audioRpm, load);
                if (!motor.isPlaying)
                {
                    motor.volume = 0;
                    motor.PlayOutside();
                }
                motor.volume = Mathf.MoveTowards(motor.volume, .48f, dt * 1.8f);
            }
            cooldown -= dt;
            float air = Vent(ref pressure, brake, dt);
            if (air < .09f || cooldown > 0) return;
            valve.clip = air < .6f ? puff : release;
            valve.volume = .23f + .48f * air;
            valve.pitch = 1.12f - .16f * air;
            if (valve.clip) valve.PlayOutside();
            cooldown = .3f;
        }

        internal void ConfigureSuspension()
        {
            // The one-axle trailer also rests on the hitch. PhysX cannot determine
            // that load from its two collinear suspension points alone.
            float rearLoad = trailer.mass * -trailer.centerOfMass.z / Drawbar;
            float hitchLoad = trailer.mass - rearLoad;
            float frontLoad = (tractor.mass * (tractor.centerOfMass.z - PivotOffset)
                               - hitchLoad * PivotOffset) / Wheelbase;
            float middleLoad = tractor.mass + hitchLoad - frontLoad;
            for (int i = 0; i < wheels.Length; ++i)
            {
                float load = .5f * (i < 2 ? frontLoad : i < 4 ? middleLoad : rearLoad);
                var wheel = wheels[i];
                wheel.sprungMass = load;
                // Tune natural frequency and damping to the axle load.
                wheel.suspensionSpring = new JointSpring
                {
                    spring = load * 109f, damper = load * 13.2f, targetPosition = .25f
                };
                if (i == 0 || i == 4) wheel.ConfigureVehicleSubsteps(5f, 10, 6);
            }
        }

        // Ackermann correction, including opposite lock on the steered trailer.
        static float Steering(float degrees, float length, float x)
        {
            float tangent = Mathf.Tan(degrees * Mathf.Deg2Rad);
            return Mathf.Atan(tangent / (1f - x * tangent / length)) * Mathf.Rad2Deg;
        }

        internal float ServiceBrake { get; private set; }
        internal float EngineLoad { get; private set; }

        internal void Drive(float pedal, float turn, bool parking, float brake, float dt)
        {
            float speed = Speed;
            VehiclePedals.Resolve(pedal, speed, out float demand, out float service);
            service = Mathf.Max(service, brake);
            ServiceBrake = service;
            drive = Mathf.MoveTowards(drive, demand, dt * 2f);
            EngineLoad = parking || service > 0 ? 0 : Mathf.Abs(drive);
            Sound(speed, parking ? 1f : service, EngineLoad, dt);
            float limit = Mathf.Lerp(43f, 7f, Mathf.InverseLerp(4f, 17f, Mathf.Abs(speed)));
            steer = Mathf.MoveTowards(steer, turn * limit, dt * 42f);

            // Approximate mechanical linkage. The axle follows the bend, even after
            // the front wheels have straightened. The drawbar points backwards.
            float tail = -2f * Mathf.Atan((Drawbar - PivotOffset) / (Drawbar + PivotOffset)
                         * Mathf.Tan(Fold * .5f * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
            float cutoff = Mathf.Clamp01(((drive < 0f ? 3.5f : 17.45f) - Mathf.Abs(speed)) / 1.2f);
            for (int i = 0; i < wheels.Length; i++)
            {
                var wheel = wheels[i];
                float x = i % 2 == 0 ? -Track / 2 : Track / 2;
                wheel.steerAngle = i < 2 ? Steering(steer, Wheelbase, x)
                    : i >= 4 ? Steering(tail, Drawbar, -x) : 0f;
                bool driven = i == 2 || i == 3;
                // 141 kW diesel, estimated 85% transmission efficiency, torque per side.
                float rimSpeed = Mathf.Abs(wheel.rpm) * Radius * Mathf.PI / 30f;
                float torque = Mathf.Min(6000f, 60000f * Radius / Mathf.Max(1f, rimSpeed));
                wheel.motorTorque = driven && !parking && service == 0 ? torque * cutoff * drive : 0;
                // Release PhysX low-speed sticky friction on the passive axle.
                // Equal and opposite epsilons give the trailer zero net drive.
                if (i >= 4 && demand != 0 && !parking && service == 0 && Mathf.Abs(speed) < 1f)
                    wheel.motorTorque = i == 4 ? .001f : -.001f;
                float rolling = demand == 0 ? 140f : 0;
                wheel.brakeTorque = parking && i >= 2 ? 11000f :
                    service * (i < 2 ? 7200f : driven ? 6700f : 4600f) + rolling;
            }
            tractor.AddForce(-tractor.linearVelocity * (105f + 3.6f * tractor.linearVelocity.magnitude));
        }
    }
}
