using UnityEngine;

namespace Driving
{
    public sealed class EntranceLamp : MonoBehaviour
    {
        [SerializeField] Light spot;
        [SerializeField] MeshRenderer bulb;
        [SerializeField] float brightness, phase, interval, night;
        [SerializeField] bool failing;

        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock properties;

        internal void Configure(Light source, MeshRenderer glass, System.Random random, float darkness)
        {
            spot = source;
            bulb = glass;
            brightness = .8f + .4f * (float)random.NextDouble();
            failing = random.NextDouble() < .15;
            phase = 256f * (float)random.NextDouble();
            interval = 3f + 3f * (float)random.NextDouble();
            SetNight(darkness);
        }

        internal void SetNight(float darkness)
        {
            night = darkness;
            spot.enabled = night > .01f;
            ApplyAtTime(Time.time);
        }

        void OnEnable()
        {
            if (spot && bulb) SetNight(night);
        }

        void Update()
        {
            if (failing && spot.enabled) ApplyAtTime(Time.time);
        }

        internal void ApplyAtTime(float time)
        {
            float output = night * brightness;
            if (failing && output > 0f)
            {
                float period = interval / 3f;
                float cycle = (time + phase) / period;
                float variation = Mathf.PerlinNoise(phase, Mathf.Floor(cycle) * 3.73f);
                float t = Mathf.Repeat(cycle, 1f) * period - variation * .22f;
                // One short sag, occasionally followed by a shallower one as the bulb recovers.
                output *= 1f - (.90f + .08f * variation) * Pulse(t, .22f + .12f * variation);
                if (variation > .48f) output *= 1f - .74f * Pulse(t - .47f, .21f);
            }
            spot.intensity = 2.2f * output;
            properties ??= new MaterialPropertyBlock();
            properties.SetColor(Emission, new Color(1f, .62f, .29f) * (.51f * output));
            bulb.SetPropertyBlock(properties);
        }

        static float Pulse(float t, float duration)
        {
            return Mathf.SmoothStep(0f, 1f, t / .045f) *
                Mathf.SmoothStep(0f, 1f, (duration - t) / .09f);
        }
    }
}
