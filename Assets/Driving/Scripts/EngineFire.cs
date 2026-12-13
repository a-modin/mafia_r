using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal sealed class EngineFire : MonoBehaviour
    {
        Light glow;
        Material flameMaterial;
        float phase, ignitedAt;
        float lightScale;
        ParticleSystem growingFlames;

        internal const float GrowthSeconds = 4f;
        internal static float Strength(float age) => Mathf.SmoothStep(.25f, 1f, age / GrowthSeconds);

        internal static bool TryIgniteEngine(Transform vent, CarFirePreview preview = null) =>
            FireVolume.TryCreate(vent, new VehicleFireSource(vent, preview), "Engine bay flames");

        internal const float WheelBurnSeconds = 7f;
        internal static void IgniteWheel(Rigidbody wheel)
        {
            Vector3 centre = wheel.transform.InverseTransformPoint(wheel.worldCenterOfMass);
            if (!FireVolume.TryCreate(wheel.transform, new WheelFireSource(wheel), "Огонь колеса", WheelBurnSeconds))
            {
                var flames = EngineFire.Create(wheel.transform, centre, "Огонь колеса");
                var flameMain = flames.main;
                flameMain.simulationSpace = ParticleSystemSimulationSpace.World;
                flameMain.startSize = new ParticleSystem.MinMaxCurve(.24f, .42f);
                Destroy(flames.gameObject, WheelBurnSeconds);
            }
            var smoke = HoodSmoke.Create(wheel.transform, centre, out var material);
            smoke.name = "Дым колеса";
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
            Destroy(material, main.duration + main.startLifetime.constantMax + 1f);
        }

        internal static void Ignite(ParticleSystem hoodSmoke)
        {
            hoodSmoke.gameObject.AddComponent<GroundAsh>().strength = .5f;
            if (!TryIgniteEngine(hoodSmoke.transform))
                Create(hoodSmoke.transform, Vector3.zero, "Engine bay flames", onVehicle: true);
        }

        internal static ParticleSystem Create(Transform parent, Vector3 localPosition, string name, bool onVehicle = false)
        {
            var source = new GameObject(name);
            source.transform.SetParent(parent, false);
            source.transform.localPosition = localPosition;
            return source.AddComponent<EngineFire>().Build(onVehicle);
        }

        ParticleSystem Build(bool onVehicle)
        {
            var fire = gameObject.AddComponent<ParticleSystem>();
            float scale = onVehicle ? .69f : 1f;
            fire.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = fire.main;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.42f, .74f);
            main.startSize = new ParticleSystem.MinMaxCurve(.72f * scale, 1.16f * scale);
            main.startSpeed = 0f;
            main.maxParticles = 24;
            var shape = fire.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(.68f, .045f, .28f) * scale;
            var emission = fire.emission;
            emission.rateOverTime = 6.5f;
            var velocity = fire.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.y = new ParticleSystem.MinMaxCurve(.32f * scale, .65f * scale);
            velocity.x = velocity.z = new ParticleSystem.MinMaxCurve(-.12f * scale, .12f * scale);
            var color = fire.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0,0), new GradientAlphaKey(.96f,.18f), new GradientAlphaKey(.86f,.62f), new GradientAlphaKey(0,1) });
            color.color = fade;
            var renderer = fire.GetComponent<ParticleSystemRenderer>();
            renderer.pivot = new Vector3(0f, .38f, 0f);
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream> {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV, ParticleSystemVertexStream.StableRandomX });
            flameMaterial = new Material(Resources.Load<Shader>("EngineFlame"));
            flameMaterial.mainTexture = Resources.Load<Texture2D>("EngineFlameAtlas");
            renderer.sharedMaterial = flameMaterial;
            glow = gameObject.AddComponent<Light>();
            glow.color = new Color(1f, .46f, .14f);
            lightScale = onVehicle ? .75f : .5f;
            glow.range = onVehicle ? 7f : 4.6f;
            phase = Random.Range(0f, 100f);
            if (onVehicle)
            {
                ignitedAt = Time.time;
                growingFlames = fire;
                LateUpdate();
            }
            fire.Play();
            if (onVehicle) fire.Emit(1);
            return fire;
        }

        void LateUpdate()
        {
            float strength = 1f;
            if (growingFlames)
            {
                strength = Strength(Time.time - ignitedAt);
                var emission = growingFlames.emission;
                emission.rateOverTime = 6.5f * strength;
                var main = growingFlames.main;
                float scale = .69f * Mathf.Lerp(.45f, 1f, strength);
                main.startSize = new ParticleSystem.MinMaxCurve(.72f * scale, 1.16f * scale);
                if (strength >= 1f) growingFlames = null;
            }
            glow.intensity = lightScale * strength * (1.35f + 1.8f * Mathf.PerlinNoise(phase, Time.time * 7f));
        }

        void OnDestroy() { if (flameMaterial) Destroy(flameMaterial); }
    }
}
