using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    public sealed partial class VehicleEffects
    {
        const string PlumeName = "Exhaust plume";
        ParticleSystem plume;
        float previousLoad, surge;

        void ConfigureExhaust()
        {
            // Traffic cars can be cloned from a running vehicle. Reuse its second layer.
            var child = exhaust.transform.Find(PlumeName);
            if (!child)
            {
                child = new GameObject(PlumeName).transform;
                child.SetParent(exhaust.transform, false);
            }
            if (!child.TryGetComponent(out plume)) plume = child.gameObject.AddComponent<ParticleSystem>();

            var material = Resources.Load<Material>("ExhaustVapour");
            ConfigureLayer(exhaust, material, true);
            ConfigureLayer(plume, material, false);
            UpdateExhaust(0f);
        }

        static void ConfigureLayer(ParticleSystem system, Material material, bool jet)
        {
            var main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;
            main.maxParticles = jet ? 48 : 224;
            main.startSpeed = jet ? new ParticleSystem.MinMaxCurve(.42f, .7f) : new ParticleSystem.MinMaxCurve(.27f, .53f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = jet ? -.015f : -.05f;

            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = jet ? .015f : .035f;
            shape.angle = jet ? 10f : 17f;

            // Gas initially travels with the pipe. Drag leaves the expanding cloud behind.
            var inherit = system.inheritVelocity;
            inherit.enabled = true;
            inherit.mode = ParticleSystemInheritVelocityMode.Initial;
            inherit.curve = jet ? new ParticleSystem.MinMaxCurve(.92f) : new ParticleSystem.MinMaxCurve(.47f, .6f);
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.speedModifier = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1, 1, jet ? .68f : .24f));

            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0, .19f, 0, 2.8f), new Keyframe(.38f, .92f, 1.05f, 1.05f), new Keyframe(1, 1.48f)));
            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var density = new Gradient();
            density.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(jet ? .62f : 0f, 0), new GradientAlphaKey(jet ? .5f : .34f, .14f),
                        new GradientAlphaKey(jet ? .17f : .15f, .5f), new GradientAlphaKey(0, 1) });
            fade.color = density;

            if (!jet)
            {
                var noise = system.noise;
                noise.enabled = true;
                noise.quality = ParticleSystemNoiseQuality.Medium;
                noise.frequency = .58f;
                noise.scrollSpeed = .23f;
                noise.rotationAmount = .65f;
            }

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        void UpdateExhaust(float dt)
        {
            bool running = vehicle && vehicle.EngineRunning;
            float load = running ? vehicle.EngineLoad : 0f;
            float speed = running ? vehicle.SpeedKph : 0f;
            bool moving = speed >= .3f; // Ignore suspension movement at rest.
            float pulse = running ? vehicle.Combustion : 0f;
            var jet = exhaust.emission;
            jet.rateOverTime = pulse * Mathf.Lerp(10f, 21f, load) * (moving ? 3f : 1f);
            if (!plume) return;

            // A quick press of the pedal adds a short, denser puff.
            surge = running ? Mathf.Clamp01(surge + load - previousLoad - dt * 1.25f) : 0f;
            previousLoad = load;
            var cloud = plume.emission;
            cloud.rateOverTime = pulse * (9f + load * 4f + surge * 22f);
            cloud.rateOverDistance = moving ? pulse * (6f + load * 2f) : 0f;
            if (!running) return;

            // Preserve the slow rise at a stop, then quickly narrow the moving wake.
            float travel = Mathf.InverseLerp(.3f, 10f, speed);
            float flow = Mathf.InverseLerp(0, 45f, speed);
            // At idle turbulence must not push vapour back through the bumper.
            var turbulence = plume.noise;
            turbulence.strength = Mathf.Lerp(.045f, .16f, flow);
            float width = (.7f + .35f * flow + .2f * load + .3f * surge) * Mathf.Lerp(1f, .65f, travel);
            float opacity = (.78f + .18f * load + .25f * surge) * Mathf.Lerp(1f, .49f, travel);

            // Tint only newly emitted particles so a puff keeps its colour when the pedal lifts.
            Color tint = Color.white;
            var soot = new Color(.02f, .02f, .025f);
            switch (vehicle.Fault)
            {
                case EngineFault.Worn:
                    tint = Color.Lerp(new Color(.53f, .68f, .86f), soot, surge * 1.5f);
                    opacity *= 1.12f + surge;
                    break;
                case EngineFault.RichMixture:
                    tint = Color.Lerp(new Color(.29f, .29f, .3f), soot, load + surge);
                    opacity *= 1.35f + load + surge;
                    width *= 1f + .18f * load;
                    break;
                case EngineFault.CoolantLeak:
                    opacity *= 2f;
                    width *= 1.25f;
                    cloud.rateOverTimeMultiplier *= 1.6f;
                    break;
                case EngineFault.Critical:
                    tint = Color.Lerp(Color.gray, soot, pulse);
                    opacity *= 2f;
                    width *= 1f + .32f * pulse;
                    break;
            }
            tint.a = Mathf.Clamp01(opacity);
            var main = exhaust.main;
            float jetLife = Mathf.Lerp(.46f, .16f, travel);
            main.startLifetime = new ParticleSystem.MinMaxCurve(.65f * jetLife, jetLife);
            main.startSize = new ParticleSystem.MinMaxCurve(width * .29f, width * .43f);
            main.startColor = new Color(tint.r, tint.g, tint.b, tint.a * Mathf.Lerp(1f, .75f, travel));

            // Limit the length and particle budget of the wake at motorway speeds.
            const float maxTravelMetres = 5f;
            float life = Mathf.Min(Mathf.Lerp(1.85f, .62f, travel), maxTravelMetres * 3.6f / Mathf.Max(speed, 1f));
            main = plume.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.75f * life, life);
            main.startSize = new ParticleSystem.MinMaxCurve(width * .82f, width * 1.16f);
            main.startColor = tint;
        }
    }
}
