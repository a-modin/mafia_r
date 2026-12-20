using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Streets
{
    internal sealed partial class StreetGround
    {
        // Match the final layout, including manual edits. Reuse emitters during a drag.
        void SyncSteam()
        {
            int count = 0;
            foreach (var part in Iron)
            {
                bool grate = part.anchor.grate;
                if (!grate && !part.anchor.open) continue;
                // The lid slides along the road axis, leaving a crescent on the opposite side.
                var p = grate ? part.centre : part.centre - part.axis * .23f;
                var position = new Vector3(p.x, surface.Sample(p).bed + .012f, p.y);
                var rotation = Quaternion.LookRotation(new Vector3(part.axis.x, 0, part.axis.y));
                if (count == steam.Count) steam.Add(CreateSteam());
                var source = steam[count++];
                source.transform.SetLocalPositionAndRotation(position, rotation);
                var shape = source.shape;
                shape.scale = grate ? new Vector3(.30f, .008f, .48f) : new Vector3(.28f, .008f, .06f);
            }
            while (steam.Count > count)
            {
                int last = steam.Count - 1;
                var plume = steam[last];
                steam.RemoveAt(last);
                plume.gameObject.SetActive(false);
                Release(plume.gameObject);
            }
        }

        ParticleSystem CreateSteam()
        {
            var go = new GameObject("Пар из решётки или люка");
            go.transform.SetParent(owner, false);
            var plume = go.AddComponent<ParticleSystem>();
            plume.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = plume.main;
            main.cullingMode = ParticleSystemCullingMode.Pause;
            main.maxParticles = 14;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.25f, 1.85f);
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(.39f, .63f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var shape = plume.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            var emission = plume.emission;
            emission.rateOverTime = 7;
            // Shared breeze in world space, independent of the road direction.
            var velocity = plume.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(.045f, .16f);
            velocity.y = new ParticleSystem.MinMaxCurve(.28f, .44f);
            velocity.z = new ParticleSystem.MinMaxCurve(-.07f, .05f);
            var size = plume.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .36f, 1, 1.55f));
            var fade = plume.colorOverLifetime;
            fade.enabled = true;
            var density = new Gradient();
            density.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.28f, .28f),
                    new GradientAlphaKey(.12f, .60f), new GradientAlphaKey(0, 1) });
            fade.color = density;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Resources.Load<Material>("ExhaustVapour");
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            plume.Play();
            return plume;
        }
    }
}
