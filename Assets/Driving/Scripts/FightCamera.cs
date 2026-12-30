using UnityEngine;

namespace Driving
{
    // Shared by the courtyard and sparring cameras. Distances are measured along the view ray.
    internal sealed class FightCamera
    {
        const float HeightReduction = .10f;
        BoxingOpponent rival;
        float nextCheck, desiredYaw, turnVelocity, manualTime;
        readonly RaycastHit[] hits = new RaycastHit[16];

        internal bool Active => rival;
        internal float Distance;
        internal Vector3 Offset { get; private set; }

        internal void ManualLook() => manualTime = 2.5f;

        internal void Step(WalkingPlayer hero, float pitch, float lift, float normalDistance,
            bool manual, float dt, ref float yaw)
        {
            var next = FightSettings.AutoCamera && hero && hero.FacingOpponent ? hero.Opponent : null;
            // A pursuer can still be active well beyond the camera's framing range.
            if (next && (next.transform.position - hero.transform.position).sqrMagnitude >= 7f * 7f)
                next = null;
            if (next != rival)
            {
                rival = next;
                nextCheck = turnVelocity = 0f;
                // Include the pivot height above the floor in the percentage change.
                float vertical = Mathf.Sin(pitch * Mathf.Deg2Rad);
                float height = normalDistance * vertical + lift;
                Distance = normalDistance - HeightReduction * height / vertical;
            }
            var gap = rival ? rival.transform.position - hero.transform.position : Vector3.zero;
            gap.y = 0f;
            bool framePair = rival && !hero.IsRunning;
            Offset = Vector3.Lerp(Offset, framePair ? gap * .5f : Vector3.zero, 1f - Mathf.Exp(-6f * dt));
            manualTime = Mathf.Max(0f, manualTime - dt);
            if (!framePair || manual || manualTime > 0f || gap.sqrMagnitude < .01f)
            {
                nextCheck = turnVelocity = 0f;
                return;
            }

            nextCheck -= dt;
            if (nextCheck <= 0f)
            {
                nextCheck = .12f;
                var pivot = hero.transform.position + gap * .5f + Vector3.up * lift;
                float side = Mathf.Atan2(gap.x, gap.z) * Mathf.Rad2Deg + 90f;
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, side)) > 90f) side += 180f;
                desiredYaw = yaw;
                // Prefer either true profile, then try progressively more oblique views.
                for (int i = 0; i < 10; i++)
                {
                    float offset = (i / 2) switch
                    {
                        1 => 25f, 2 => -25f, 3 => 50f, 4 => -50f, _ => 0f
                    };
                    float candidate = side + (i % 2) * 180f + offset;
                    var eye = pivot - Quaternion.Euler(pitch, candidate, 0f) * Vector3.forward * Distance;
                    if (!Visible(hero.transform, eye, hero.transform, rival.transform) ||
                        !Visible(rival.transform, eye, hero.transform, rival.transform)) continue;
                    desiredYaw = candidate;
                    break;
                }
            }
            if (dt > 0f)
                yaw = Mathf.SmoothDampAngle(yaw, desiredYaw, ref turnVelocity, .32f, 100f, dt);
        }

        bool Visible(Transform subject, Vector3 eye, Transform hero, Transform opponent)
        {
            var from = subject.position + Vector3.up;
            var ray = eye - from;
            int count = Physics.SphereCastNonAlloc(from, .2f, ray.normalized, hits, ray.magnitude,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var t = hits[i].collider.transform;
                if (!t.IsChildOf(hero) && !t.IsChildOf(opponent)) return false;
            }
            return count < hits.Length;
        }
    }
}
