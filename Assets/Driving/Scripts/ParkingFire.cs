using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    public sealed class ParkingFire : MonoBehaviour
    {
        Material smokeMaterial;

        void Start()
        {
            if (FireVolume.TryCreate(GetComponent<BoxCollider>())) return;
            var flames = EngineFire.Create(transform, new Vector3(-.12f, .88f, -.60f), "Cube flames");
            var fireShape = flames.shape;
            fireShape.position = new Vector3(.12f, -.32f, .54f);
            fireShape.scale = new Vector3(.78f, .05f, .48f);
            // Keep the flame bases on the wood; the atlas supplies the rising tongues.
            var drift = flames.velocityOverLifetime;
            drift.y = new ParticleSystem.MinMaxCurve(.015f, .075f);
            var glow = flames.GetComponent<Light>();
            glow.renderMode = LightRenderMode.ForcePixel;
            glow.shadows = LightShadows.Soft;

            var smoke = HoodSmoke.Create(transform, new Vector3(0f, .98f, -.16f), out smokeMaterial);
            smoke.name = "Cube smoke";
            var smokeMain = smoke.main;
            smokeMain.simulationSpace = ParticleSystemSimulationSpace.Local;
            HoodSmoke.SetSeverity(smoke, true, false);
            var emission = smoke.emission;
            emission.rateOverTime = 15f;
            // The player arrives while the cube is already burning.
            flames.Simulate(.75f);
            smoke.Simulate(1.6f);
            flames.Play();
            smoke.Play();
        }

        void OnDestroy() { if (smokeMaterial) Destroy(smokeMaterial); }
    }
}
