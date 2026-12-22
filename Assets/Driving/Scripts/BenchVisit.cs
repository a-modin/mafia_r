using Driving.Streets;
using UnityEngine;

namespace Driving
{
    internal sealed class BenchVisit
    {
        enum Phase { Approach, Turn, Sit, Rest, Rise, Return }
        readonly WalkingPlayer actor;
        readonly Vector2 departure;
        readonly Vector3 origin, front;
        readonly Quaternion facing;
        readonly BenchMetalWear bench;
        Phase phase;
        float progress, remaining, travelLimit;
        BenchRestPose pose;

        BenchVisit(WalkingPlayer actor, BenchMetalWear seat)
        {
            this.actor = actor;
            bench = seat;
            bench.visitor = actor;
            departure = Flat(actor.transform.position);
            origin = seat.transform.position;
            facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(seat.transform.forward, Vector3.up));
            front = origin + facing * Vector3.forward * .84f;
            travelLimit = 12f;
        }

        static Vector2 Flat(Vector3 v) => new(v.x, v.z);

        static bool Usable(BenchMetalWear seat)
        {
            if (!seat || !seat.isActiveAndEnabled || seat.BrokenBoardCount > 0) return false;
            int boards = 0;
            foreach (var board in seat.Boards)
            {
                if (!BenchMetalWear.IsSeatBoard(board)) continue;
                if (!board.enabled || !board.gameObject.activeInHierarchy) return false;
                boards++;
            }
            return boards > 0;
        }

        // A short, unobstructed spur off the pavement. Never cross a road to reach a bench.
        internal static BenchVisit Find(WalkingPlayer actor, StreetWorkshop streets, Collider[] nearby)
        {
            Vector3 from = actor.transform.position;
            int count = Physics.OverlapSphereNonAlloc(from, 5f, nearby, ~0, QueryTriggerInteraction.Ignore);
            BenchMetalWear best = null;
            float nearest = 4.5f;
            for (int i = 0; i < count; i++)
            {
                if (!nearby[i].TryGetComponent<BenchMetalWear>(out var seat) || seat.visitor ||
                    seat.GetComponentInParent<SeatedGrandmother>() || !Usable(seat)) continue;
                var t = seat.transform;
                if (t.up.y < .99f || Mathf.Abs(t.position.y - from.y) > .3f) continue;
                Vector3 goal = t.position + t.forward * .84f;
                var offset = Vector3.ProjectOnPlane(goal - from, Vector3.up);
                float distance = offset.magnitude;
                if (distance >= nearest || Vector3.Dot(from - t.position, t.forward) < .67f) continue;
                if (streets && !ClearGround(streets, Flat(from), Flat(goal))) continue;
                if (Physics.CapsuleCast(from + Vector3.up * .39f, from + Vector3.up * 1.28f, .27f,
                    offset.normalized, distance, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (Occupied(t, actor)) continue;
                best = seat;
                nearest = distance;
            }
            return best ? new BenchVisit(actor, best) : null;
        }

        static bool ClearGround(StreetWorkshop streets, Vector2 from, Vector2 to)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / .25f));
            for (int i = 0; i <= steps; i++)
                if (!streets.CanDetour(Vector2.Lerp(from, to, i / (float)steps), .55f)) return false;
            return true;
        }

        static bool Occupied(Transform seat, WalkingPlayer actor)
        {
            var people = WalkingPlayer.ActiveWalkers;
            for (int i = 0; i < people.Count; i++)
            {
                var other = people[i];
                if (other == actor || !other || !other.IsWalking) continue;
                var local = seat.InverseTransformPoint(other.transform.position);
                if (Mathf.Abs(local.y) < 1 && Mathf.Abs(local.x) < .64f && local.z > -.2f && local.z < 1.36f)
                    return true;
            }
            return false;
        }

        internal void Cancel()
        {
            if (bench && bench.visitor == actor) bench.visitor = null;
            pose?.Reset();
        }

        internal void Animate()
        {
            if (progress <= 0) return;
            pose ??= new BenchRestPose(actor);
            pose.Apply(progress, origin, Time.time);
        }

        internal bool Tick(float dt)
        {
            if (phase != Phase.Return && (!Usable(bench) || (bench.transform.position - origin).sqrMagnitude > .01f ||
                Quaternion.Angle(bench.transform.rotation, facing) > 9f)) return false;

            var body = actor.transform;
            if (phase == Phase.Approach || phase == Phase.Return)
            {
                var delta = (phase == Phase.Return ? departure : Flat(front)) - Flat(body.position);
                if (delta.sqrMagnitude > .06f * .06f)
                {
                    travelLimit -= dt;
                    if (travelLimit <= 0) return false;
                    actor.MoveWithStick(delta.normalized, Quaternion.identity, dt);
                    return true;
                }
                if (phase == Phase.Return) return false;
                phase = Phase.Turn;
            }

            actor.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
            if ((Flat(front) - Flat(body.position)).sqrMagnitude > .3f * .3f) return false;
            switch (phase)
            {
                case Phase.Turn:
                    if (Occupied(bench.transform, actor)) return false;
                    body.rotation = Quaternion.RotateTowards(body.rotation, facing, 145f * dt);
                    if (Quaternion.Angle(body.rotation, facing) < .1f) phase = Phase.Sit;
                    break;
                case Phase.Sit:
                    progress = Mathf.MoveTowards(progress, 1, dt / 1.55f);
                    if (progress >= 1)
                    {
                        remaining = Random.Range(9f, 19f);
                        phase = Phase.Rest;
                    }
                    break;
                case Phase.Rest:
                    remaining -= dt;
                    if (remaining <= 0) phase = Phase.Rise;
                    break;
                case Phase.Rise:
                    progress = Mathf.MoveTowards(progress, 0, dt / 1.85f);
                    if (progress <= 0)
                    {
                        Cancel();
                        phase = Phase.Return;
                        travelLimit = 12f;
                    }
                    break;
            }
            return true;
        }
    }
}
