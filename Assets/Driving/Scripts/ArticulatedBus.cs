using UnityEngine;

namespace Driving
{
    // Both section origins are at the turntable. +Z points towards the driver.
    public sealed class ArticulatedBus : MonoBehaviour
    {
        public Rigidbody tractor, trailer;
        public WheelCollider[] wheels; // left/right pairs, front to back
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

        Collider[] boardingColliders;

        internal float BoardingDistance(Vector3 point)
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
            tractor.position = trailer.position = position;
            tractor.rotation = trailer.rotation = rotation;
            tractor.transform.SetPositionAndRotation(position, rotation);
            trailer.transform.SetPositionAndRotation(position, rotation);
            foreach (var body in new[] { tractor, trailer })
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            steer = drive = 0;
            foreach (var wheel in wheels)
                wheel.steerAngle = wheel.motorTorque = wheel.brakeTorque = 0;
        }

        float steer, drive;
        void OnEnable() => ConfigureSuspension();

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

        internal void Drive(float pedal, float turn, bool parking, float brake, float dt)
        {
            float speed = Speed;
            VehiclePedals.Resolve(pedal, speed, out float demand, out float service);
            service = Mathf.Max(service, brake);
            drive = Mathf.MoveTowards(drive, demand, dt * 2f);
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
