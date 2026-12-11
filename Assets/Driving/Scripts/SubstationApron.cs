using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class SubstationApron : MonoBehaviour
    {
        readonly List<int> cleared = new();
        DeformableSnow snow;
        Matrix4x4 pose;
        BoxCollider slab;

        void LateUpdate()
        {
            var active = DeformableSnow.Active;
            var next = transform.localToWorldMatrix;
            if (snow == active && next == pose) return;
            if (snow && snow != active) snow.UpdateApron(cleared, null);
            snow = active;
            pose = next;
            if (!snow) return;
            if (!slab) slab = GetComponent<BoxCollider>();
            snow.UpdateApron(cleared, slab);
        }

        void OnDisable()
        {
            if (snow && snow == DeformableSnow.Active) snow.UpdateApron(cleared, null);
            cleared.Clear();
            snow = null;
        }
    }
}
