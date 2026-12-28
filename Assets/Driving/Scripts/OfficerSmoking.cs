using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // Both the courtyard walker and the arena spectator instantiate this visual.
    // Pose after CoatSleeves, leaving impacts and ragdolls in charge on a hit.
    [DefaultExecutionOrder(40), DisallowMultipleComponent, RequireComponent(typeof(Animator))]
    public sealed class OfficerSmoking : MonoBehaviour
    {
        [SerializeField] GameObject cigarettePrefab, buttPrefab;
        const float Finish = 300f;
        static readonly float[] Draws =
        {
            1.2f, 10, 20, 28, 37, 47, 55, 64, 74, 83, 91, 101, 110, 118, 127, 137,
            146, 154, 164, 173, 181, 190, 200, 208, 217, 227, 236, 244, 254, 263, 272, 283, 293
        };
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        Animator rig;
        WalkingPlayer walker;
        ShotReaction reaction;
        HumanoidLimb arm;
        Transform head, hand, index, middle, cigarette, butt;
        ParticleSystem ember, smoke, breath;
        Mesh paper;
        MeshRenderer wrapper;
        Vector3[] vertices;
        float[] originalX;
        MaterialPropertyBlock glow;
        float elapsed, consumed;
        int draw;
        bool released;
        Vector3 velocity;
        float flight;

        void Start()
        {
            rig = GetComponent<Animator>();
            walker = GetComponentInParent<WalkingPlayer>();
            reaction = GetComponentInParent<ShotReaction>();
            head = rig.GetBoneTransform(Head);
            hand = rig.GetBoneTransform(RightHand);
            index = rig.GetBoneTransform(RightIndexIntermediate);
            middle = rig.GetBoneTransform(RightMiddleIntermediate);
            arm = new HumanoidLimb(rig, RightUpperArm, RightLowerArm, RightHand);
            if (walker) breath = ColdBreath.Attach(walker);

            cigarette = Instantiate(cigarettePrefab, hand, true).transform;
            wrapper = cigarette.GetComponent<MeshRenderer>();
            glow = new MaterialPropertyBlock();
            paper = cigarette.GetComponent<MeshFilter>().mesh;
            vertices = paper.vertices;
            originalX = System.Array.ConvertAll(vertices, v => v.x);
            ember = cigarette.GetComponentInChildren<ParticleSystem>();
            ember.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            CreateExhale();
        }

        void CreateExhale()
        {
            var source = new GameObject("Exhale");
            source.transform.SetParent(head, false);
            smoke = source.AddComponent<ParticleSystem>();
            smoke.Stop();
            var main = smoke.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.35f, 2.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.46f, .68f);
            main.startSize = new ParticleSystem.MinMaxCurve(.023f, .042f);
            main.startColor = new Color(.78f, .82f, .88f, .18f);
            main.gravityModifier = -.04f;
            main.maxParticles = 90;
            var shape = smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = .004f;
            shape.angle = 7f;
            var emission = smoke.emission;
            emission.rateOverTime = 0;
            var speed = smoke.velocityOverLifetime;
            speed.enabled = true;
            speed.speedModifier = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, .2f));
            var size = smoke.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .54f, 1, 10));
            var fade = smoke.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(.5f, 0), new GradientAlphaKey(1, .12f),
                    new GradientAlphaKey(.25f, .54f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            smoke.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                ember.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            smoke.Play();
        }

        void Burn(float progress, float inhale)
        {
            // Compress only the white tube between the filter and char rings.
            // Move the entire ash cap and its smoke emitter together.
            float loss = progress * .048f;
            if (loss - consumed > .0001f)
            {
                consumed = loss;
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i].x = originalX[i] + loss * Mathf.InverseLerp(.0214f, .070f, -originalX[i]);
                paper.vertices = vertices;
                paper.RecalculateBounds();
                var tip = ember.transform.localPosition;
                tip.x = -.0755f + loss;
                ember.transform.localPosition = tip;
            }
            glow.SetColor(EmissionColor, Color.Lerp(new Color(.84f, .59f, .4f), new Color(2.6f, 2.15f, 1.5f), inhale));
            wrapper.SetPropertyBlock(glow);
            var emission = ember.emission;
            emission.rateOverTime = Mathf.Lerp(98, 12, inhale);
        }

        // The FsbCoat head bone points diagonally up. This point is on the lip
        // seam in the imported mesh, so the filter follows the face as it nods.
        internal Vector3 Lips => head.TransformPoint(-.0303f, .04535f, -.03073f);
        internal float Elapsed => elapsed;
        internal Transform Held => released ? null : cigarette;
        internal Transform Discarded => butt;
        internal ParticleSystem Exhale => smoke;

        static float Ease(float a, float b, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        void LateUpdate() => Advance(Time.deltaTime);

        internal void Advance(float dt)
        {
            if (dt <= 0f) return;
            if (butt) Fall(dt);
            if (elapsed > Finish + .8f)
            {
                if (!butt || flight >= 3f) enabled = false;
                return;
            }
            if (!rig.isActiveAndEnabled || (reaction && reaction.enabled) ||
                (walker && (walker.IsFallen || walker.HandsBusy || walker.IsDead || walker.HitsTaken > 0)))
            {
                if (!released) Release(false);
                elapsed = Finish + 1;
                return;
            }

            elapsed += dt;
            while (draw + 1 < Draws.Length && elapsed >= Draws[draw + 1]) draw++;
            float t = elapsed - Draws[draw];
            float raise = Ease(0, 1.18f, t) * (1 - Ease(3.05f, 4.65f, t));
            float inhale = Ease(1.16f, 1.62f, t) * (1 - Ease(2.88f, 3.42f, t));
            float blow = Ease(3.88f, 4.18f, t) * (1 - Ease(4.6f, 5.57f, t));
            float flick = elapsed - Finish;
            Pose(raise, inhale, blow, flick);
            if (released) return;
            if (flick >= 0) { Release(true); return; }

            if (!ember.isPlaying) ember.Play();
            Burn(elapsed / Finish, inhale);
            if (breath)
            {
                var mist = breath.emission;
                mist.enabled = t < .45f || t > 6.4f;
            }
            var emission = smoke.emission;
            emission.rateOverTime = 62f * blow;
            smoke.transform.SetPositionAndRotation(Lips, Quaternion.LookRotation(
                head.TransformDirection(-.48f, .74f, -.48f) + transform.up * .16f));
        }

        void Pose(float raise, float inhale, float blow, float flick)
        {
            float weight = 1 - Ease(.16f, .8f, flick);
            var right = transform.right;
            var up = transform.up;
            var forward = transform.forward;
            float toss = Ease(-.92f, -.25f, flick) * (1 - Ease(.08f, .78f, flick));
            float snap = Ease(-.24f, .08f, flick) * (1 - Ease(.08f, .78f, flick));
            head.Rotate(right, 7f * raise - 6f * blow + 9f * toss, Space.World);
            head.Rotate(up, 5f * raise - 14f * blow, Space.World);
            rig.GetBoneTransform(UpperChest).Rotate(right, -1.6f * inhale, Space.World);

            // Use the animated index and middle fingers to define the grip,
            // rather than attaching the filter to the centre of the palm.
            var pinch = Vector3.Cross(index.position - middle.position, middle.position - hand.position).normalized;
            float close = weight * (1f - snap) * 3f;
            index.parent.Rotate(pinch, close, Space.World);
            middle.parent.Rotate(pinch, -close, Space.World);
            var grip = (index.position + middle.position) * .5f + (index.up + middle.up) * .0125f;
            var palm = Quaternion.LookRotation(grip - hand.position, index.position - middle.position);
            var gripOffset = Quaternion.Inverse(palm) * (grip - hand.position);
            var original = hand.rotation;
            var wrist = Quaternion.Inverse(palm) * original;
            var rest = palm * Quaternion.Euler(0, -13f, -8f);
            var pose = Quaternion.Slerp(rest, transform.rotation * Quaternion.LookRotation(
                new Vector3(-.79f, .52f, -.255f), new Vector3(.6f, .8f, 0)), raise);
            pose = Quaternion.Slerp(pose, transform.rotation * Quaternion.LookRotation(
                new Vector3(.1f, -.58f, .8f), Vector3.up), toss);
            pose = Quaternion.AngleAxis(44f * snap, right) * pose;

            var axis = Vector3.Slerp(pose * new Vector3(.88f, 0, .475f),
                (forward - right * .33f - up * .23f).normalized, raise);
            var target = hand.position + forward * (.083f + .012f * Mathf.Sin(elapsed * .83f)) + up * .036f;
            // Wrist sweeps in front of the lapel instead of cutting through it.
            target = Vector3.Lerp(target, Lips + axis * .020f - pose * gripOffset, raise);
            target += (forward * .17f + right * .055f) * (4 * raise * (1 - raise));
            target += (up * .21f + forward * .085f) * toss + (forward * .22f - up * .10f) * snap;
            arm.Reach(target, right * .48f - up - forward * .26f, weight);
            hand.rotation = Quaternion.Slerp(original, pose * wrist, weight);
            var hinge = -(pose * Vector3.up);
            float curl = weight * (.46f + .54f * raise - .45f * snap);
            void Curl(HumanBodyBones joint, float angle) =>
                rig.GetBoneTransform(joint).Rotate(hinge, angle * curl, Space.World);
            Curl(RightRingProximal, 32);
            Curl(RightRingIntermediate, 43);
            Curl(RightRingDistal, 21);
            Curl(RightLittleProximal, 37);
            Curl(RightLittleIntermediate, 48);
            Curl(RightLittleDistal, 24);
            Curl(RightIndexDistal, -12);
            Curl(RightMiddleDistal, -13);
            if (released) return;
            var hold = hand.position + pose * gripOffset;
            cigarette.SetPositionAndRotation(hold - axis * .020f,
                Quaternion.FromToRotation(Vector3.left, axis));
        }

        void Release(bool thrown)
        {
            released = true;
            if (breath)
            {
                var mist = breath.emission;
                mist.enabled = true;
            }
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            butt = Instantiate(buttPrefab, cigarette.position, cigarette.rotation, transform.parent.parent).transform;
            velocity = thrown ? transform.forward * 1.54f + transform.right * .66f + Vector3.up * .38f
                : transform.right * .32f;
            cigarette.gameObject.SetActive(false);
        }

        void Fall(float dt)
        {
            if (flight >= 3f) return;
            flight += dt;
            // The filter is only 8 mm across. Sweep its path to avoid tunnelling.
            var step = (velocity + Physics.gravity * (.5f * dt)) * dt;
            velocity += Physics.gravity * dt;
            var point = butt.position + step;
            var normal = Vector3.up;
            bool hit = Physics.Raycast(butt.position, step, out var contact, step.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (hit) { point = contact.point; normal = contact.normal; }
            var snow = DeformableSnow.FireSurface(gameObject);
            if (snow && snow.WithinSnowBounds(point.x, point.z))
            {
                float y = snow.SnowSurfaceY(new Vector2(point.x, point.z));
                if (point.y <= y) { point.y = y; hit = true; normal = Vector3.up; }
            }
            butt.Rotate(transform.right, 980f * dt, Space.World);
            if (!hit) { butt.position = point; return; }
            butt.position = point + normal * .004f;
            velocity = Vector3.Reflect(velocity, normal) * .21f;
            if (normal.y < .65f || velocity.sqrMagnitude > 1.35f) return;
            butt.rotation = Quaternion.LookRotation(Vector3.Cross(normal, transform.forward), normal);
            flight = 3f;
        }

        void OnDestroy()
        {
            if (paper) Destroy(paper);
            if (butt) Destroy(butt.gameObject);
        }
    }
}
