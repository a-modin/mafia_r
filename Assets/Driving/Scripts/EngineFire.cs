using UnityEngine;

namespace Driving
{
    internal static class EngineFire
    {
        internal const float GrowthSeconds = 4f;
        internal static float Strength(float age) => Mathf.SmoothStep(.25f, 1f, age / GrowthSeconds);

        internal static bool TryIgniteEngine(Transform vent, CarFirePreview preview = null) =>
            FireVolume.TryCreate(vent, new VehicleFireSource(vent, preview), "Engine bay flames");

        internal const float WheelBurnSeconds = 7f;
        internal static void IgniteWheel(Rigidbody wheel)
        {
            Vector3 centre = wheel.transform.InverseTransformPoint(wheel.worldCenterOfMass);
            FireVolume.TryCreate(wheel.transform, new WheelFireSource(wheel), "Огонь колеса", WheelBurnSeconds);
            var smoke = HoodSmoke.Create(wheel.transform, centre, out var material);
            smoke.name = "Дым колеса";
            var ash = smoke.gameObject.AddComponent<GroundAsh>();
            ash.strength = .5f;
            Object.Destroy(ash, WheelBurnSeconds);
            smoke.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            HoodSmoke.SetSeverity(smoke, true, false);
            var main = smoke.main;
            main.loop = false;
            main.duration = WheelBurnSeconds + 2f;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var shape = smoke.shape;
            shape.scale = Vector3.one * .15f;
            var emission = smoke.emission;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(15f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            smoke.Play();
            Object.Destroy(material, main.duration + main.startLifetime.constantMax + 1f);
        }

        internal static void Ignite(ParticleSystem hoodSmoke)
        {
            hoodSmoke.gameObject.AddComponent<GroundAsh>().strength = .5f;
            TryIgniteEngine(hoodSmoke.transform);
        }
    }
}
