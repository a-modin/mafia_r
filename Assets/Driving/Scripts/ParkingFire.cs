using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    public sealed class ParkingFire : MonoBehaviour
    {
        void Start()
        {
            var cube = GetComponent<BoxCollider>();
            if (!cube) return;
            FireVolume.TryCreate(cube);
            var ash = gameObject.AddComponent<GroundAsh>();
            ash.localSource = cube.center;
            ash.strength = .75f;
        }
    }
}
