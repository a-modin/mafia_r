using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    public sealed partial class VehicleEffects
    {
        const float ExhaustIntensity = 3f;
        const string PlumeName = "Exhaust plume";
        ParticleSystem plume;
        ArticulatedBus dieselBus;
        IkarusDamage frontSection, rearSection;
        float previousLoad, surge;
        bool exhaustOff;

        void ConfigureExhaust()
        {
            dieselBus = GetComponent<ArticulatedBus>();
            if (dieselBus)
            {
                frontSection = dieselBus.tractor.GetComponent<IkarusDamage>();
                rearSection = dieselBus.trailer.GetComponent<IkarusDamage>();
            }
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
            exhaustOff = false;
            UpdateExhaust(0f);
        }

        void ConfigureLayer(ParticleSystem system, Material material, bool jet)
        {
            var main = system.main;
            // Keep a soft wisp at the mouth even while accelerating or turning.
            // Only the detached cloud needs to travel independently in world space.
            main.simulationSpace = jet ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;
            main.maxParticles = jet ? 48 : 224;
            main.startSpeed = jet ? new ParticleSystem.MinMaxCurve(.10f, .20f) : new ParticleSystem.MinMaxCurve(.14f, .26f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = jet ? -.012f : -.036f;

            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = jet ? .015f : .035f;
            shape.angle = jet ? 26f : 42f;
            if (dieselBus)
            {
                // A low side outlet needs enough outward velocity to clear the skirt.
                shape.radius = jet ? .035f : .048f;
                shape.angle = jet ? 13f : 21f;
                main.startSpeed = jet ? new ParticleSystem.MinMaxCurve(.42f,.72f)
                                      : new ParticleSystem.MinMaxCurve(1.05f,1.78f);
                main.gravityModifier = jet ? -.025f : -.105f;
                if (!jet) system.transform.localRotation = Quaternion.Euler(-9, -18, 0);
            }

            // Match the car at release, then let drag build as the vapour disperses.
            var inherit = system.inheritVelocity;
            inherit.enabled = !jet;
            var velocity = system.velocityOverLifetime;
            velocity.enabled = !jet;
            if (!jet)
            {
                inherit.mode = ParticleSystemInheritVelocityMode.Initial;
                inherit.curve = dieselBus ? new ParticleSystem.MinMaxCurve(.54f, .78f)
                                          : new ParticleSystem.MinMaxCurve(.90f, .98f);
                velocity.speedModifier = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0, 1), new Keyframe(.2f, 1), new Keyframe(1, .52f)));
            }

            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0, .35f, 0, 1.6f), new Keyframe(.5f, .94f, 1.1f, 1.1f), new Keyframe(1, 1.48f)));
            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var density = new Gradient();
            density.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0f, 0), new GradientAlphaKey(jet ? .28f : .23f, .22f),
                        new GradientAlphaKey(jet ? .12f : .11f, .52f), new GradientAlphaKey(0, 1) });
            fade.color = density;

            if (!jet)
            {
                var noise = system.noise;
                noise.enabled = true;
                noise.quality = ParticleSystemNoiseQuality.Medium;
                noise.frequency = .58f;
                noise.scrollSpeed = .12f;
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
            if (exhaustOff && !running) return;
            exhaustOff = !running;
            float load = running ? (dieselBus ? dieselBus.EngineLoad : vehicle.EngineLoad) : 0f;
            float speed = running ? vehicle.SpeedKph : 0f;
            bool moving = speed >= .3f; // Ignore suspension movement at rest.
            float pulse = running ? vehicle.Combustion : 0f;
            float emission = ExhaustIntensity * pulse * (dieselBus ? 1.55f : 1f);
            if (running && dieselBus && vehicle.Fault == EngineFault.None &&
                !(frontSection && frontSection.Damaged) && !(rearSection && rearSection.Damaged))
                emission *= .60f;
            var jet = exhaust.emission;
            jet.rateOverTime = emission * Mathf.Lerp(10f, 21f, load);
            if (!plume) return;

            // A quick press of the pedal adds a short, denser puff.
            surge = running ? Mathf.Clamp01(surge + load - previousLoad - dt * 1.25f) : 0f;
            previousLoad = load;
            var cloud = plume.emission;
            cloud.rateOverTime = emission * (9f + load * 4f + surge * 12f);
            // Limit extra puffs per second so fast cars do not draw a solid line.
            cloud.rateOverDistance = moving ? emission * Mathf.Min(1.5f, 36f / speed) : 0f;
            if (!running) return;

            // Let the wake spread and dilute as the car picks up speed.
            float travel = Mathf.InverseLerp(.3f, 10f, speed);
            float flow = Mathf.InverseLerp(0, 45f, speed);
            // At idle turbulence must not push vapour back through the bumper.
            var turbulence = plume.noise;
            turbulence.strength = Mathf.Lerp(.045f, .26f, flow);
            float width = .7f + .10f * flow + .12f * load + .2f * surge;
            float opacity = (.64f + .16f * load + .2f * surge) * Mathf.Lerp(1f, .62f, travel);

            // Tint only newly emitted particles so a puff keeps its colour when the pedal lifts.
            Color tint = Color.white;
            var soot = new Color(.02f, .02f, .025f);
            if (dieselBus)
            {
                float fuel = Mathf.Clamp01(.82f * load + .7f * surge);
                tint = Color.Lerp(new Color(.255f, .265f, .28f), new Color(.096f, .095f, .093f), fuel);
                opacity *= 1.10f + .35f * fuel;
                width *= 1.48f + .18f * fuel;
                turbulence.strength = Mathf.Lerp(.24f,.45f,flow);
            }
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
            float jetLife = Mathf.Lerp(.42f, .22f, travel);
            main.startLifetime = new ParticleSystem.MinMaxCurve(.65f * jetLife, jetLife);
            main.startSize = new ParticleSystem.MinMaxCurve(width * .29f, width * .43f);
            main.startColor = new Color(tint.r, tint.g, tint.b, tint.a * Mathf.Lerp(.46f, .22f, travel));

            float life = Mathf.Min(Mathf.Lerp(1.65f, .58f, travel), 16f / Mathf.Max(speed, 1f));
            if (dieselBus) life = Mathf.Lerp(2.15f, 1.18f, travel) * Mathf.Lerp(1f, .72f, flow);
            main = plume.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.75f * life, life);
            main.startSize = new ParticleSystem.MinMaxCurve(width * .82f, width * 1.16f);
            main.startColor = tint;
        }
    }
}
