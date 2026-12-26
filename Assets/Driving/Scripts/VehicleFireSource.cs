using UnityEngine;

namespace Driving
{
    internal sealed class VehicleFireSource : FireSource
    {
        readonly Transform movingVent;
        readonly VehicleDamage burningCar;
        readonly CarFirePreview preview;
        float roofHalfWidth;
        Vector4 windshield, rearGlass;
        internal VehicleFireSource(Transform vent, CarFirePreview preview)
        {
            movingVent = vent;
            this.preview = preview;
            burningCar = vent.GetComponentInParent<VehicleDamage>();
            ReadCabinProfile(vent.parent);
        }

        internal override Vector3 Source => movingVent.position;
        internal override float Cell => preview ? .125f : .08f;
        internal override bool LocalLight => !preview;
        internal override float LightScale => .75f;
        internal override float LightRange => 8f;
        internal override bool IsHull(Collider col) => burningCar && burningCar.IsEngineHull(col);
        internal override float Smoke => preview ? preview.BlastSmokeProduction : 1f;
        internal override float Dissipation => preview ? 12f : 0f;
        internal override float Strength(float clock) => preview ? Mathf.Clamp01(preview.Level / 10f) : EngineFire.Strength(clock);
        internal override float Level(float clock) => preview ? preview.Level : EngineLevel(clock);
        internal static float EngineLevel(float clock) =>
            Mathf.Min(100f, 10f * EngineFire.Strength(clock) + 5f * Mathf.Max(0f, clock - 8f));

        internal override void Configure(ComputeShader solver)
        {
            solver.SetFloat("DamageFire", preview ? 0f : 1f);
            solver.SetVector("Windshield", windshield);
            solver.SetVector("RearGlass", rearGlass);
            solver.SetFloat("RoofHalfWidth", roofHalfWidth);
            solver.SetInt("WindowCount", windowCount);
            solver.SetVectorArray("WindowCentres", windowCentres);
            solver.SetVectorArray("WindowNormals", windowNormals);
        }

        internal override Vector3 Transport(ComputeShader solver, Vector3 shift, Vector3 size)
        {
            var transportShift = shift;
            if (movingVent)
            {
                var car = movingVent.parent;
                solver.SetMatrix("SourceToCar", car.worldToLocalMatrix * Matrix4x4.Translate(Source));
                solver.SetFloat("EngineHalfLength", burningCar ? burningCar.EngineHalfLength : .35f);
                solver.SetVector("CarUp",car.up);
                solver.SetVector("CarForward",car.forward);
                float forward = Mathf.Max(0f,Vector3.Dot(shift,car.forward));
                // Near the body some air travels with the vehicle. Keep teleports out of this approximation.
                if (forward > 0 && shift.magnitude < size.x*.5f)
                    transportShift -= car.forward * (forward - forward/(1f+forward/(5f*FireVolume.StepTime)));
            }
            return transportShift;
        }

        static Vector4 WithW(Vector3 xyz, float w) => new Vector4(xyz.x, xyz.y, xyz.z, w);

        const int MaxWindows = 12;
        readonly Renderer[] windows = new Renderer[MaxWindows];
        readonly Vector4[] windowCentres = new Vector4[MaxWindows], windowNormals = new Vector4[MaxWindows];
        int windowCount;

        internal override int OpenWindows()
        {
            int mask = 0;
            for (int i = 0; i < windowCount; i++)
                if (!windows[i] || !windows[i].enabled || !windows[i].gameObject.activeInHierarchy)
                    mask |= 1 << i;
            return mask;
        }

        void ReadCabinProfile(Transform car)
        {
            // Read the authored glass even after its renderer was disabled by damage.
            Bounds front = default, rear = default;
            foreach (var mesh in car.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mesh.name.StartsWith("Glass_")) continue;
                if (!mesh.sharedMesh) continue;
                var local = mesh.sharedMesh.bounds;
                var toCar = car.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
                var bounds = new Bounds(toCar.MultiplyPoint3x4(local.center), Vector3.zero);
                for (int i=0; i<8; i++)
                {
                    var sign = new Vector3((i&1)==0 ? -1:1, (i&2)==0 ? -1:1, (i&4)==0 ? -1:1);
                    bounds.Encapsulate(toCar.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,sign)));
                }
                if (mesh.name == "Glass_Windshield") front = bounds;
                else if (mesh.name == "Glass_Rear") rear = bounds;
                if (windowCount >= MaxWindows || !mesh.TryGetComponent<Renderer>(out var pane)) continue;
                bool end = mesh.name == "Glass_Windshield" || mesh.name == "Glass_Rear";
                Vector3 normal = end
                    ? new Vector3(0, bounds.size.z, Mathf.Sign(bounds.center.z) * bounds.size.y).normalized
                    : new Vector3(Mathf.Sign(bounds.center.x), .18f, 0).normalized;
                windows[windowCount] = pane;
                windowCentres[windowCount] = WithW(bounds.center, end ? bounds.extents.x : bounds.extents.z);
                windowNormals[windowCount++] = WithW(normal, bounds.extents.y / Mathf.Max(.3f, new Vector2(normal.x, normal.z).magnitude));
            }
            if (front.size.z <= .02f || rear.size.z <= .02f) return;
            float roof = Mathf.Max(front.max.y,rear.max.y) + .09f;
            windshield = new Vector4(front.max.z+.12f,front.min.z+.05f,front.min.y,roof);
            rearGlass = new Vector4(rear.min.z-.06f,rear.max.z,rear.min.y,roof);
            roofHalfWidth = Mathf.Max(front.extents.x,rear.extents.x)+.065f;
        }

        internal override void Follow(Transform transform, Light glow, Vector3 size, float BurningPercent)
        {
            var horizontalForward = Vector3.ProjectOnPlane(movingVent.forward, Vector3.up);
            var offset = Vector3.up*(size.y*.5f-.25f) - horizontalForward*(preview ? 0f : .85f);
            if (!preview && BurningPercent > 10f)
            {
                var centre = movingVent.parent.TransformPoint(0f, .7f, 0f);
                offset += Vector3.ProjectOnPlane(centre - Source - offset, Vector3.up)
                    * Mathf.InverseLerp(10f, 60f, BurningPercent);
            }
            transform.SetPositionAndRotation(Source + offset, Quaternion.identity);
            if (glow) glow.transform.position = preview
                ? movingVent.TransformPoint(0,.48f,Mathf.Lerp(1.55f,0f,preview.Spread))
                : Source + movingVent.up*.12f;
        }

    }
}
