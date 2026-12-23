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
    }
}
