using UnityEngine;

namespace Driving
{
    internal static class FireGraphicsQuality
    {
        internal const int Default = 3;
        internal static int Fire { get; private set; } = Default;
        internal static int Smoke { get; private set; } = Default;
        internal static int Explosion { get; private set; } = Default;
        static readonly float[] Reduction = { 5f, 2f, 1f, 0f, -.85f };
        static readonly float[] DebrisScale = { .12f, .33f, .65f, 1f, 1.65f };
        internal static float ExplosionDebrisScale => DebrisScale[Explosion];
        internal static float ExplosionReduction => Reduction[Explosion];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Load()
        {
            Apply(Read("Fire"), Read("Smoke"), Read("Explosion"));
        }

        static int Read(string effect)
        {
            // The original three presets occupy the middle three positions.
            int previous = PlayerPrefs.GetInt("Graphics." + effect + "Quality", 2);
            return PlayerPrefs.GetInt("Graphics." + effect + "Detail", previous + 1);
        }

        internal static void Set(int fire, int smoke, int explosion)
        {
            Apply(fire, smoke, explosion);
            PlayerPrefs.SetInt("Graphics.FireDetail", Fire);
            PlayerPrefs.SetInt("Graphics.SmokeDetail", Smoke);
            PlayerPrefs.SetInt("Graphics.ExplosionDetail", Explosion);
            PlayerPrefs.Save();
        }

        internal static void Apply(int fire, int smoke, int explosion)
        {
            Fire = Mathf.Clamp(fire, 0, 4);
            Smoke = Mathf.Clamp(smoke, 0, 4);
            Explosion = Mathf.Clamp(explosion, 0, 4);
            Shader.SetGlobalFloat("_DrivingFireReduction", Reduction[Fire]);
            Shader.SetGlobalFloat("_DrivingSmokeReduction", Reduction[Smoke]);
        }
    }
}
