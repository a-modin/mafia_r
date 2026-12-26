using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.HumanBodyBones;
using Key = UnityEngine.InputSystem.Key;

namespace Driving
{
    // Pose after the locomotion clip and RelaxedHands, before the camera renders.
    [DefaultExecutionOrder(80)]
    internal sealed class HolidayOutfit : MonoBehaviour
    {
        WalkingPlayer hero;
        GameObject hat;
        HumanoidLimb arm;
        Transform shoulder, wrist, stick;
        readonly Transform[] fingers = new Transform[12];
        Material wire, coating, glow, sparks;
        Light tip;
        ParticleSystem spray;
        bool selected = true;
        float elapsed, nextBurst, flash, swing;
        readonly System.Random random = new();
        readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[192];

        void Awake()
        {
            hero = GetComponent<WalkingPlayer>();
            // The first-person camera caches head renderers, including inactive ones.
            hat = Instantiate(Resources.Load<GameObject>("SantaHat"), hero.animator.GetBoneTransform(Head), false);
            hat.SetActive(false);
        }

        AnimatorCullingMode previousCulling;

        void OnEnable()
        {
            previousCulling = hero.animator.cullingMode;
            hero.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            selected = true;
        }

        void Start()
        {
            var rig = hero.animator;
            arm = new HumanoidLimb(rig, RightUpperArm, RightLowerArm, RightHand);
            shoulder = rig.GetBoneTransform(RightUpperArm);
            wrist = rig.GetBoneTransform(RightHand);
            for (int i = 0; i < fingers.Length; i++)
                fingers[i] = rig.GetBoneTransform(RightIndexProximal + i);

            stick = new GameObject("Бенгальский огонь").transform;
            stick.SetParent(transform, false);
            stick.gameObject.SetActive(false);
            wire = new Material(Shader.Find("Standard")) { color = new Color(.56f, .52f, .48f) };
            coating = new Material(wire) { color = new Color(.23f, .20f, .17f) };
            Part("Проволока", "Cylinder.fbx", wire, .012f, new Vector3(.003f, .091f, .003f));
            Part("Состав", "Cylinder.fbx", coating, .207f, new Vector3(.007f, .107f, .007f));
            glow = new Material(Resources.Load<Shader>("SparklerCore"));
            var source = Part("Искры", "Quad.fbx", glow, .314f, Vector3.one);
            tip = source.AddComponent<Light>();
            tip.type = LightType.Point;
            tip.renderMode = LightRenderMode.ForcePixel;
            tip.range = 3.4f;
            tip.color = new Color(1f, .71f, .37f);
            tip.shadows = LightShadows.None;
            CreateSpray();
        }

        GameObject Part(string label, string mesh, Material material, float height, Vector3 size)
        {
            var part = new GameObject(label);
            part.transform.SetParent(stick, false);
            part.transform.localPosition = Vector3.up * height;
            part.transform.localScale = size;
            part.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>(mesh);
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return part;
        }

        void CreateSpray()
        {
            var emitter = new GameObject("Разлёт искр");
            emitter.transform.SetParent(tip.transform, false);
            spray = emitter.AddComponent<ParticleSystem>();
            var main = spray.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = particles.Length;
            main.startSpeed = new ParticleSystem.MinMaxCurve(.65f, 3.5f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(.06f, .23f);
            main.startSize = new ParticleSystem.MinMaxCurve(.0022f, .0052f);
            main.gravityModifier = 1f;
            var shape = spray.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .004f;
            var drag = spray.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 10f;
            drag.drag = 3.5f;
            var cooling = spray.colorOverLifetime;
            cooling.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] {
                new GradientColorKey(new Color(1f,.96f,.75f), 0f),
                new GradientColorKey(new Color(1f,.63f,.19f), .38f),
                new GradientColorKey(new Color(1f,.18f,.015f), 1f)
            }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.72f, .5f), new GradientAlphaKey(0f, 1f) });
            cooling.color = gradient;
            var renderer = emitter.GetComponent<ParticleSystemRenderer>();
            sparks = new Material(Resources.Load<Shader>("LampSpark"));
            renderer.sharedMaterial = sparks;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = .021f;
            renderer.lengthScale = 1.1f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        void Hold()
        {
            var forward = transform.forward;
            var right = transform.right;
            if (!SceneModeSwitch.IsPaused)
                swing = Vector3.Dot(wrist.position - shoulder.position, forward) * hero.MovementAmount;
            var target = shoulder.position + right * .15f + forward * (.38f + .11f * swing)
                - Vector3.up * (.16f - .15f * swing);
            arm.Reach(target, Vector3.down + right * .32f - forward * .4f, 1f);

            var palm = Quaternion.LookRotation(fingers[3].position - wrist.position,
                fingers[0].position - fingers[9].position);
            var grip = transform.rotation * Quaternion.Euler(16f - 10f * swing, 8f, -12f);
            wrist.rotation = grip * Quaternion.Inverse(palm) * wrist.rotation;
            var hinge = wrist.InverseTransformDirection(grip * Vector3.down);
            for (int i = 0; i < fingers.Length; i++)
                fingers[i].localRotation = Quaternion.AngleAxis(i % 3 == 1 ? 93f : 71f, hinge);

            stick.SetPositionAndRotation(wrist.position + grip * new Vector3(-.028f, 0, .087f), grip);
        }

        // A hot grain occasionally splits in flight into a small, short-lived star.
        void SplitGrain()
        {
            int count = spray.GetParticles(particles);
            if (count == 0) return;
            var grain = particles[random.Next(count)];
            if (grain.startLifetime < .08f || grain.startLifetime - grain.remainingLifetime < .035f) return;
            int fragments = random.Next(4, 9);
            for (int i = 0; i < fragments; i++)
            {
                float y = (float)random.NextDouble() * 2f - 1f;
                float r = Mathf.Sqrt(1f - y * y);
                float a = (float)random.NextDouble() * Mathf.PI * 2f;
                spray.Emit(new ParticleSystem.EmitParams {
                    position = grain.position,
                    velocity = grain.velocity * .35f + new Vector3(r * Mathf.Cos(a), y, r * Mathf.Sin(a)) * 1.4f,
                    startSize = .0028f, startLifetime = .065f
                }, 1);
            }
        }

        void LateUpdate()
        {
            // Keep the tall crown clear of the car roof during boarding and driving.
            bool onFoot = hero.IsWalking && (!hero.ControlsLocked || hero.IsFallen);
            if (hat.activeSelf != onFoot) hat.SetActive(onFoot);
            bool free = onFoot && !hero.IsFallen && !hero.HandsBusy && hero.animator.isActiveAndEnabled;
            if (free && !SceneModeSwitch.IsPaused && !TopDownCamera.FreeCameraActive && DesktopInput.Pressed(Key.J))
                selected = !selected;
            bool visible = selected && free;
            if (visible != stick.gameObject.activeSelf)
            {
                stick.gameObject.SetActive(visible);
                if (visible) spray.Play();
                else spray.Clear();
            }
            if (!visible) return;
            Hold();
            if (SceneModeSwitch.IsPaused) return;

            elapsed += Time.deltaTime;
            flash *= Mathf.Exp(-Time.deltaTime * 32f);
            if (elapsed >= nextBurst)
            {
                nextBurst = elapsed + .04f + .12f * (float)random.NextDouble();
                flash = .4f + .6f * (float)random.NextDouble();
                SplitGrain();
                spray.Emit(random.Next(6, 18));
            }
            float heat = .68f + .45f * Mathf.PerlinNoise(elapsed * 12f, .35f) + .32f * flash;
            var emission = spray.emission;
            emission.rateOverTime = 385f * heat;
            tip.intensity = 1.55f * heat;
            glow.SetFloat("_Heat", heat);
        }

        void OnDisable()
        {
            if (hero && hero.animator) hero.animator.cullingMode = previousCulling;
            if (hat) hat.SetActive(false);
            if (spray) spray.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (stick) stick.gameObject.SetActive(false);
            elapsed = nextBurst = flash = swing = 0f;
        }

        void OnDestroy()
        {
            if (hat) Destroy(hat);
            if (stick) Destroy(stick.gameObject);
            Destroy(wire);
            Destroy(coating);
            Destroy(glow);
            Destroy(sparks);
        }
    }
}
