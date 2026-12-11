using System;
using UnityEngine;

namespace Driving
{
    [Serializable]
    internal sealed class StreetLampSettings
    {
        public enum Colour { Automatic, White, Orange }
        public enum Condition { Automatic, Working, Broken, Dim, Cycling, Flicker }
        public Colour colour;
        public Condition condition;

        public StreetLampSettings Copy() => (StreetLampSettings)MemberwiseClone();
    }

    // Explicit per-post choices survive light-array rebuilds and copied lamps.
    [DisallowMultipleComponent]
    internal sealed class StreetLampOverrides : MonoBehaviour
    {
        [SerializeField] internal StreetLampSettings settings = new();
    }
}
