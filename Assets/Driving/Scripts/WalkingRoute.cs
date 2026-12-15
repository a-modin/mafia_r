using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Local XZ search for the courtyard. Snow banks change at runtime and have
    // no blocking collider, so probe each edge with the same sweep as walking.
    internal sealed class WalkingRoute
    {
        const float Cell = .55f, Sight = 3f;
        const int PerTick = 24, MaxVisited = 1600;
        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly List<Vector3> route = new(); // Next corner is last.
        readonly Dictionary<Vector2Int, Node> nodes = new();
        readonly List<Vector2Int> open = new();
        Vector3 origin, goal;
        CharacterController body;
        Transform target;
        float radius, height, retry;

        struct Node
        {
            public Vector2Int parent;
            public float cost, score;
            public bool closed;
        }

        internal void Reset()
        {
            route.Clear();
            open.Clear();
            retry = 0;
        }

        internal Vector3 Next(CharacterController controller, Vector3 destination, Transform ignore, float dt)
        {
            body = controller;
            target = ignore;
            var bounds = body.bounds;
            radius = Mathf.Min(bounds.extents.x, bounds.extents.z);
            height = bounds.size.y;
            var feet = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            destination.y = feet.y;
            var direct = destination - feet;
            var ahead = Vector3.ClampMagnitude(direct, Sight);
            if (Clear(feet, ahead))
            {
                Reset();
                return direct;
            }

            retry -= dt;
            goal.y = origin.y = feet.y;
            if (route.Count > 0)
            {
                var corner = Follow(feet);
                if (corner != Vector3.zero) return corner;
                Reset();
            }
            if (retry > 0 && (goal - destination).sqrMagnitude < 1f) return Vector3.zero;
            if (open.Count == 0 || (origin - feet).sqrMagnitude > .04f)
            {
                origin = feet;
                goal = destination;
                nodes.Clear();
                open.Clear();
                nodes.Add(default, default);
                open.Add(default);
            }
            // Spread expensive searches over ticks. Hold the goal fixed during
            // expansion so a running player cannot continually restart A*.
            for (int i = 0; i < PerTick; i++)
            {
                if (open.Count == 0 || nodes.Count >= MaxVisited)
                {
                    Reset();
                    retry = .5f;
                    break;
                }
                var cell = PopBest();
                var point = Position(cell);
                var remaining = goal - point;
                // For distant goals, only plan far enough to clear the local obstruction.
                if (cell != default && (remaining.sqrMagnitude <= Sight * Sight ||
                    remaining.magnitude + Sight <= (goal - origin).magnitude) &&
                    Clear(point, Vector3.ClampMagnitude(remaining, Sight)))
                {
                    for (; cell != default; cell = nodes[cell].parent) route.Add(Position(cell));
                    open.Clear();
                    return Follow(feet);
                }
                Expand(cell, point);
            }
            return Vector3.zero;
        }

        Vector3 Follow(Vector3 feet)
        {
            // Skip intermediate grid points only if the entire shortcut is clear.
            for (int i = Mathf.Max(0, route.Count - 6); i < route.Count; i++)
            {
                var step = route[i] - feet;
                step.y = 0;
                if (step.sqrMagnitude < .0025f || !Clear(feet, step)) continue;
                route.RemoveRange(i + 1, route.Count - i - 1);
                return step;
            }
            return Vector3.zero;
        }

        Vector3 Position(Vector2Int cell) => origin + new Vector3(cell.x * Cell, 0, cell.y * Cell);

        Vector2Int PopBest()
        {
            int best = 0;
            for (int i = 1; i < open.Count; i++)
                if (nodes[open[i]].score < nodes[open[best]].score) best = i;
            var cell = open[best];
            open[best] = open[^1];
            open.RemoveAt(open.Count - 1);
            var node = nodes[cell];
            node.closed = true;
            nodes[cell] = node;
            return cell;
        }

        void Expand(Vector2Int cell, Vector3 point)
        {
            float cost = nodes[cell].cost;
            for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
            {
                var next = cell + new Vector2Int(x, z);
                var end = Position(next);
                float total = cost + (end - point).magnitude;
                bool known = nodes.TryGetValue(next, out var node);
                if (known && (node.closed || node.cost <= total + .0001f)) continue;
                if (!Clear(point, end - point)) continue;
                if (!known) open.Add(next);
                nodes[next] = new Node { parent = cell, cost = total, score = total + (goal - end).magnitude };
            }
        }

        bool Clear(Vector3 feet, Vector3 step)
        {
            float length = step.magnitude;
            if (length < .001f) return true;
            var snow = DeformableSnow.Active;
            if (snow && snow.LimitWalkingStep(feet, step, radius, height * .55f) != step) return false;
            float width = radius + body.skinWidth + Physics.defaultContactOffset;
            var bottom = feet + Vector3.up * (width + .16f);
            var top = feet + Vector3.up * (height - width);
            int count = Physics.CapsuleCastNonAlloc(bottom, top, width, step / length, hits,
                length, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i].collider.transform;
                if (!hit.IsChildOf(body.transform) && (!target || !hit.IsChildOf(target))) return false;
            }
            return count < hits.Length;
        }
    }
}
