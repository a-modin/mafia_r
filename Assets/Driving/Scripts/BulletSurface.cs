using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    public sealed class BulletSurface : MonoBehaviour
    {
        public enum Kind { Solid, Glass, Metal, Snow, Person }
        [Tooltip("Overrides automatic detection for this collider and its children.")]
        public Kind surface;
    }
}
