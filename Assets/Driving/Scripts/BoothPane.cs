using UnityEngine;

namespace Driving
{
    // The pane is shared by all levels of detail. A hinge can move between
    // impact and release, so keep the point and impulse in the pane's frame.
    [RequireComponent(typeof(MeshRenderer), typeof(BoxCollider))]
    public sealed class BoothPane : MonoBehaviour
    {
        int hits;
        float remaining;
        PaneFracture fracture;
        Vector3 localPoint, localImpulse;

        internal VehicleDamage.GlassHit Strike(Renderer pane, Vector3 point, Vector3 direction)
        {
            if (!pane.enabled || fracture != null) return VehicleDamage.GlassHit.Miss;
            if (++hits < VehicleDamage.DefaultTemperedHits) return VehicleDamage.GlassHit.Decal;
            fracture = new PaneFracture(pane);
            fracture.Craze(point, VehicleDamage.DefaultTemperedCellSize);
            localPoint = transform.InverseTransformPoint(point);
            localImpulse = transform.InverseTransformDirection(direction * .84f);
            remaining = VehicleDamage.DefaultCrumbleDelay;
            enabled = true;
            return VehicleDamage.GlassHit.Fractured;
        }

        void Update() => Advance(Time.deltaTime);

        internal void Advance(float dt)
        {
            if (fracture == null || (remaining -= dt) > 0) return;
            fracture.Release();
            fracture = null;
            var pane = GetComponent<MeshRenderer>();
            pane.enabled = false;
            GetComponent<BoxCollider>().enabled = false;
            enabled = false;
            if (Application.isPlaying)
                GetComponentInParent<PhoneBooth>().Scatter(pane, transform.TransformPoint(localPoint),
                    transform.TransformDirection(localImpulse));
        }

        void OnDestroy() => fracture?.Release();
    }
}
