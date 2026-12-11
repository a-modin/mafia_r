using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class KioskSnowWear : MonoBehaviour
    {
        DeformableSnow ground;
        Vector3 lastCenter;
        Vector3 lastRight;

        void LateUpdate()
        {
            var active = DeformableSnow.Active;
            if (active != ground)
            {
                if (ground) ground.RemoveCounterWear(this);
                ground = active;
                lastRight = Vector3.zero;
            }
            if (!ground) return;
            var center = transform.TransformPoint(new Vector3(0, 0, 1.96f));
            var right = transform.right;
            if ((center - lastCenter).sqrMagnitude < .0004f && Vector3.Dot(right, lastRight) > .9999f) return;
            ground.SetCounterWear(this, center, right);
            lastCenter = center;
            lastRight = right;
        }

        void OnDisable()
        {
            if (ground) ground.RemoveCounterWear(this);
            ground = null;
            lastRight = Vector3.zero;
        }

        internal float ShapeRoof(ref Vector3 point)
        {
            var p = transform.InverseTransformPoint(point);
            float across = Mathf.InverseLerp(-1.585f, 1.585f, p.x);
            float grain = Mathf.PerlinNoise(p.x * 2.8f + 7f, p.z * 3.4f + 12f);
            float corner = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.6f, 1.3f, p.z));
            // Pull in the windward boundary, tapering to a wider bare patch at the front corner.
            p.x += (.025f + corner * (.19f + .085f * grain)) * Mathf.Pow(1f - across, 5f);
            point = transform.TransformPoint(p);
            float ridge = (across - .88f - .04f * Mathf.Sin(2.7f * p.z)) / .19f;
            float drift = Mathf.Exp(-ridge * ridge) * (.66f + .28f * Mathf.Cos(1.8f * p.z));
            return Mathf.SmoothStep(.06f, .78f, Mathf.Clamp01(across * 5f)) + drift + .18f * grain;
        }
    }
}
