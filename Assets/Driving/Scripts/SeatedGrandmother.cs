using UnityEngine;

namespace Driving
{
    public sealed class SeatedGrandmother : MonoBehaviour
    {
        [SerializeField] Transform spine, neck, head;
        [SerializeField] Transform[] upper, forearm, hand;

        const float Reach = 6f;
        const float RubDuration = 3.6f;
        const float BreathRate = 1.59f;
        WalkingPlayer watching;
        float age, nextScan, rubStart, phase, yaw, pitch, yawVelocity, pitchVelocity;
        Quaternion spineRest, neckRest, headRest;
        readonly Quaternion[] shoulderRest = new Quaternion[2], elbowRest = new Quaternion[2], wristRest = new Quaternion[2];

        void Start() => CharacterMeshes.RegisterNpc(gameObject);

        void Awake()
        {
            spineRest = spine.localRotation;
            neckRest = neck.localRotation;
            headRest = head.localRotation;
            for (int i = 0; i < 2; i++)
            {
                shoulderRest[i] = upper[i].localRotation;
                elbowRest[i] = forearm[i].localRotation;
                wristRest[i] = hand[i].localRotation;
            }
            phase = Random.Range(0f, 6.28f);
            rubStart = Random.Range(4f, 10f);
            // Exhale as the torso starts to lean forward.
            float period = 2f * Mathf.PI / BreathRate;
            ColdBreath.Attach(head, head.lossyScale.y, period, Mathf.Repeat(-period * .25f - phase, period));
        }

        bool InSight(WalkingPlayer person, out Vector3 delta)
        {
            delta = default;
            if (!person || !person.isActiveAndEnabled || !person.IsWalking || person.IsFallen) return false;
            delta = transform.InverseTransformPoint(person.transform.position);
            if (Mathf.Abs(delta.y) > 1.4f || delta.sqrMagnitude > Reach * Reach || delta.z < .1f) return false;
            var eyes = head.position + transform.forward * .12f;
            return !Physics.Linecast(eyes, person.transform.position + Vector3.up * 1.48f,
                out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                || hit.transform.IsChildOf(person.transform);
        }

        void FindPasserby()
        {
            float best = float.PositiveInfinity;
            WalkingPlayer closest = null;
            var people = WalkingPlayer.ActiveWalkers;
            for (int i = 0; i < people.Count; i++)
            {
                var person = people[i];
                if (!InSight(person, out var delta)) continue;
                // Keep following the current person when two people pass close together.
                float score = delta.sqrMagnitude * (person == watching ? .65f : 1f);
                if (score >= best) continue;
                closest = person;
                best = score;
            }
            watching = closest;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            age += dt;
            if (age >= nextScan)
            {
                FindPasserby();
                nextScan = age + .22f;
            }
            if (age > rubStart + RubDuration) rubStart = age + Random.Range(12f, 26f);
            float t = age + phase;
            float look = 6f * Mathf.Sin(t * .69f) + 3f * Mathf.Sin(t * 1.12f);
            float tilt = 2f * Mathf.Sin(t * .88f);
            if (watching)
            {
                var d = transform.InverseTransformDirection(watching.transform.position + Vector3.up * 1.58f - head.position);
                look = Mathf.Clamp(Mathf.Atan2(d.x, Mathf.Max(.05f, d.z)) * Mathf.Rad2Deg, -58f, 58f);
                tilt = -Mathf.Clamp(Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -9f, 16f);
            }
            yaw = Mathf.SmoothDamp(yaw, look, ref yawVelocity, .32f, 95f, dt);
            pitch = Mathf.SmoothDamp(pitch, tilt, ref pitchVelocity, .38f, 40f, dt);
            Pose(t, yaw, pitch, age - rubStart);
        }

        // All offsets are relative to the original seated pose, in the bench's axes.
        void Rotate(Transform bone, Quaternion rest, Quaternion offset)
        {
            bone.localRotation = rest;
            bone.rotation = transform.rotation * offset * Quaternion.Inverse(transform.rotation) * bone.rotation;
        }

        internal void Pose(float time, float look, float tilt, float gesture)
        {
            float breath = Mathf.Sin(BreathRate * time) * .85f;
            float sway = Mathf.Sin(.71f * time) * .65f;
            float lift = Mathf.SmoothStep(0, 1, Mathf.Min(gesture, RubDuration - gesture) / .77f);
            float stroke = Mathf.Sin(gesture * 14f) * Mathf.SmoothStep(0, 1, (lift - .75f) * 4f);
            Rotate(spine, spineRest, Quaternion.Euler(breath - 1.5f * lift, 0, sway));
            Rotate(neck, neckRest, Quaternion.Euler(tilt * .35f, look * .32f, 0));
            // The authored head faces twelve degrees to her left.
            Rotate(head, headRest, Quaternion.Euler(tilt * .65f + 4f * lift, look * .68f + 12f, -sway));

            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1 : 1;
                float slide = stroke * side;
                Rotate(upper[i], shoulderRest[i], Quaternion.Euler((-9f - 6f * slide) * lift, 0, -side * 6f * lift));
                Rotate(forearm[i], elbowRest[i], Quaternion.identity);
                Rotate(hand[i], wristRest[i], Quaternion.identity);
                var wristRotation = hand[i].rotation;
                var from = hand[i].position - forearm[i].position;
                var to = transform.TransformDirection(new Vector3(-side * .62f, .22f + .07f * slide, .76f));
                forearm[i].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(from, to), lift) * forearm[i].rotation;
                hand[i].rotation = transform.rotation * Quaternion.Euler(-14f * lift, side * 37f * lift, 0)
                    * Quaternion.Inverse(transform.rotation) * wristRotation;
            }
        }
    }
}
