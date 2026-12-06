using UnityEngine;

namespace Driving
{
    internal static class HoodSmoke
    {
        // World-space particles keep drifting after the car has moved past them.
        internal static ParticleSystem Create(Transform car, Vector3 ventPosition, out Material material)
        {
            var source = new GameObject("Smoke from damaged hood");
            source.transform.SetParent(car, false);
            source.transform.localPosition = ventPosition;
            var system = source.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.1f, 3.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(.22f, .36f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.startSpeed = 0f;
            main.maxParticles = 200;

            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(.64f, .025f, .065f);

            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-.17f, .24f);
            velocity.y = new ParticleSystem.MinMaxCurve(.75f, 1.35f);
            velocity.z = new ParticleSystem.MinMaxCurve(-.15f, .15f);
            var inherit = system.inheritVelocity;
            inherit.enabled = true;
            inherit.mode = ParticleSystemInheritVelocityMode.Initial;
            inherit.curve = .25f;
            var noise = system.noise;
            noise.enabled = true;
            noise.strength = .23f;
            noise.frequency = .65f;
            noise.scrollSpeed = .24f;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, .65f, 1, 4.5f));

            material = new Material(Resources.Load<Shader>("HoodSmoke"));
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            system.Play();
            return system;
        }

        internal static void SetSeverity(ParticleSystem system, bool heavy, bool burning, bool moderate = false)
        {
            var main = system.main;
            main.startSize = heavy ? new ParticleSystem.MinMaxCurve(.23f,.43f) : moderate ? new ParticleSystem.MinMaxCurve(.14f,.24f) : new ParticleSystem.MinMaxCurve(.09f,.16f);
            main.startLifetime = heavy ? new ParticleSystem.MinMaxCurve(2.2f,3.5f) : new ParticleSystem.MinMaxCurve(.9f,1.8f);
            var emission = system.emission;
            emission.rateOverTime = burning ? 38f : heavy ? 32f : moderate ? 13f : 4f;
            var velocity = system.velocityOverLifetime;
            velocity.y = heavy ? new ParticleSystem.MinMaxCurve(.95f,1.7f) : new ParticleSystem.MinMaxCurve(.35f,.75f);
            var gradient = new Gradient();
            gradient.SetKeys(new[] {
                new GradientColorKey(heavy ? new Color(.045f,.042f,.039f) : new Color(.55f,.55f,.54f), 0f),
                new GradientColorKey(heavy ? new Color(.20f,.20f,.20f) : new Color(.72f,.72f,.72f), 1f)
            }, new[] {
                new GradientAlphaKey(burning ? .55f : 0f, 0f), new GradientAlphaKey(heavy ? .89f : .30f, .12f),
                new GradientAlphaKey(heavy ? .56f : .13f, .55f), new GradientAlphaKey(0f, 1f)
            });
            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
            if (burning) system.Emit(6);
        }
    }
}
