using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    internal static class ColdBreath
    {
        const string SourceName = "Cold breath";

        internal static ParticleSystem Attach(WalkingPlayer walker)
        {
            if (!walker.visual) return null;
            var head = walker.animator && walker.animator.isHuman
                ? walker.animator.GetBoneTransform(HumanBodyBones.Head)
                : System.Array.Find(walker.visual.GetComponentsInChildren<Transform>(true), t => t.name == "Head");
            return Attach(head, walker.visual.lossyScale.y);
        }

        internal static ParticleSystem Attach(Transform head, float visualScale, float period = 3.1f, float? delay = null)
        {
            if (!head) return null;

            // Playground crowds can be cloned from a walker that already woke up.
            var existing = head.Find(SourceName);
            if (existing) return existing.GetComponent<ParticleSystem>();

            var mouth = new GameObject(SourceName);
            mouth.transform.SetParent(head, false);
            var left = head.Find("Left_Eye");
            var right = head.Find("Right_Eye");
            if (left && right)
            {
                // Both imported rigs point the head bone diagonally up to the eyes.
                // Use the eye line so a tilted starting pose still puts mist at the lips.
                var eyes = (left.position + right.position) * .5f;
                var across = (right.position - left.position).normalized;
                var forward = Quaternion.AngleAxis(43f, across) * (eyes - head.position).normalized;
                var up = Vector3.Cross(forward, across);
                var lips = eyes + (.029f * forward - .04f * up) * visualScale;
                mouth.transform.SetPositionAndRotation(lips, Quaternion.LookRotation(forward + .04f * up, up));
            }
            else
            {
                // The simple sphere head has no facial bones.
                mouth.transform.SetPositionAndRotation(head.position + head.forward * .15f - head.up * .05f, head.rotation);
            }

            var mist = mouth.AddComponent<ParticleSystem>();
            mist.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = mist.main;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 20;
            main.duration = period;
            main.startDelay = delay.HasValue ? new ParticleSystem.MinMaxCurve(delay.Value)
                : new ParticleSystem.MinMaxCurve(0f, 2.6f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(.7f, 1.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.55f, .85f);
            main.startSize = new ParticleSystem.MinMaxCurve(.126f, .196f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, 2 * Mathf.PI);
            main.startColor = new Color(.86f, .92f, 1f);
            main.gravityModifier = -.045f;

            // Inherit travel, without launching the cloud on every nod or animation cut.
            main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Custom;
            var inherit = mist.inheritVelocity;
            inherit.enabled = true;
            inherit.mode = ParticleSystemInheritVelocityMode.Initial;
            inherit.curve = 1f;
            var velocity = mist.velocityOverLifetime;
            velocity.enabled = true;
            velocity.speedModifier = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1, 1, .22f));

            var shape = mist.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = .009f;
            var emission = mist.emission;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(24f, new AnimationCurve(
                new Keyframe(0, 0), new Keyframe(.08f, 1), new Keyframe(.29f, 0), new Keyframe(1, 0)));
            var size = mist.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, .16f, 1, 1.65f));
            var fade = mist.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.23f, .14f),
                        new GradientAlphaKey(.1f, .52f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;

            var renderer = mist.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Resources.Load<Material>("ColdBreath");
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            mist.Play();
            return mist;
        }
    }
}
