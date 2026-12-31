using UnityEngine;
namespace Driving
{
    public sealed class VehicleVisuals : MonoBehaviour
    {
        public WheelCollider[] wheels;
        public Transform[] visuals;
        public bool preserveImportedOrientation;
        Quaternion[] rotationOffsets;
        PuncturedTyre[] punctures;

#if UNITY_EDITOR
        void OnEnable()
        {
            // Script reload can deserialize the null array for intact tyres as an empty array.
            if (punctures is { Length: 0 }) punctures = null;
        }
#endif

        internal PuncturedTyre PunctureAt(int index) => punctures?[index];

        internal void StopRimSounds()
        {
            if (punctures == null) return;
            foreach (var tyre in punctures) tyre?.StopScrape();
        }

        internal bool TryPuncture(MeshRenderer part, int slot, Vector3 point)
        {
            if (wheels == null || visuals == null) return false;
            for (int i = 0; i < Mathf.Min(wheels.Length, visuals.Length); i++)
            {
                var pivot = visuals[i];
                var wheel = wheels[i];
                if (!pivot || !wheel || !wheel.enabled ||
                    (part.transform != pivot && !(part.transform.parent == pivot && part.name == "Tire"))) continue;

                float distance = Vector3.ProjectOnPlane(point - pivot.position, pivot.right).magnitude;
                if (punctures?[i] != null) return punctures[i].IsRubber(slot, distance);
                var filter = part.GetComponent<MeshFilter>();
                var lod = GetComponent<VehicleLod>();
                var source = lod ? lod.FullMesh(filter) : filter.sharedMesh;
                var tyre = PuncturedTyre.Create(wheel, pivot, filter, source, slot, distance);
                if (tyre == null) return false;
                punctures ??= new PuncturedTyre[wheels.Length];
                punctures[i] = tyre;
                return true;
            }
            return false;
        }

        void FixedUpdate()
        {
            if (punctures == null || WorldAtmosphere.PhysicsOff) return;
            foreach (var tyre in punctures) tyre?.Advance(Time.fixedDeltaTime);
        }

        internal void UnloadTyre(WheelCollider wheel)
        {
            if (punctures == null) return;
            for (int i = 0; i < wheels.Length; i++)
                if (wheels[i] == wheel) punctures[i]?.Unload();
        }

        internal void RestoreTyres()
        {
            if (punctures == null) return;
            var lod = GetComponent<VehicleLod>();
            foreach (var tyre in punctures) tyre?.Restore(lod);
            punctures = null;
        }

        void OnDestroy() => RestoreTyres();

        void Awake()
        {
            if (!preserveImportedOrientation || wheels == null || visuals == null) return;
            rotationOffsets = new Quaternion[Mathf.Min(wheels.Length, visuals.Length)];
            for (int i = 0; i < rotationOffsets.Length; i++)
                if (wheels[i] && visuals[i])
                    rotationOffsets[i] = Quaternion.Inverse(wheels[i].transform.rotation) * visuals[i].rotation;
        }
        void LateUpdate()
        {
#if UNITY_EDITOR
            using var measureVehicleVisuals = DriveMainTrace.Measure(MainPart.VehicleVisuals);
#endif
            if (wheels == null || visuals == null) return;
            for (int i = 0; i < Mathf.Min(wheels.Length, visuals.Length); i++)
            {
                var wheel = wheels[i];
                if (!wheel || !wheel.enabled || !visuals[i]) continue;
                wheel.GetWorldPose(out Vector3 position, out Quaternion rotation);
                if (rotationOffsets != null && i < rotationOffsets.Length) rotation *= rotationOffsets[i];
                var visual = visuals[i];
                visual.GetPositionAndRotation(out var current, out var orientation);
                if (!position.Equals(current) || !rotation.Equals(orientation))
                    visual.SetPositionAndRotation(position, rotation);
                punctures?[i]?.Deform();
            }
        }
    }
}
