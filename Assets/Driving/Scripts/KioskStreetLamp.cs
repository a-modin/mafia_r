using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class KioskStreetLamp : MonoBehaviour
    {
        WorldAtmosphere weather;
        Light lamp;

        void OnEnable()
        {
            weather = FindFirstObjectByType<WorldAtmosphere>();
            lamp = GetComponentInChildren<Light>();
            if (weather && lamp) weather.RegisterCopiedLamp(gameObject);
        }

        void OnDisable()
        {
            if (weather && lamp) weather.UnregisterStreetLamp(lamp);
        }
    }
}
