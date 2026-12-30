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

        readonly Streets.StreetWorkshop streets;
        readonly Streets.PedestrianMap pavement;

        BoxCollider chassis;

        internal void AvoidVehicle(VehicleController vehicle)
        {
            Reset();
            chassis = null;
            if (!vehicle) return;
            foreach (var box in vehicle.GetComponents<BoxCollider>())
                if (box.enabled && !box.isTrigger && (!chassis || box.size.z > chassis.size.z)) chassis = box;
        }

        internal WalkingRoute() { }

        internal WalkingRoute(Streets.StreetWorkshop streets, Streets.PedestrianMap pavement)
        {
            this.streets = streets;
            this.pavement = pavement;
        }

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

        Vector3 Feet(CharacterController controller, Transform ignore)
        {
            body = controller;
            target = ignore;
            var bounds = body.bounds;
            radius = Mathf.Min(bounds.extents.x, bounds.extents.z);
            height = bounds.size.y;
            return new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        }

        // A fleeing pedestrian has no fixed destination. Pick a clear corridor
        // immediately instead of waiting for a route through a blocked goal.
        internal Vector3 EscapeHeading(CharacterController controller, Vector3 heading)
        {
            var feet = Feet(controller, null);
            for (float lookAhead = 1.8f; lookAhead > .3f; lookAhead *= .4f)
            {
                for (int i = 0; i < 12; i++)
                {
                    int turn = i % 2 == 0 ? -i / 2 : (i + 1) / 2;
                    var direction = Quaternion.AngleAxis(turn * 30f, Vector3.up) * heading;
                    var step = direction * lookAhead;
                    if (!Clear(feet, step)) continue;
                    // Turn along the edge of the playable ground instead of falling off.
                    if (Physics.Raycast(feet + step + Vector3.up * .5f, Vector3.down, 1.5f,
                        ~0, QueryTriggerInteraction.Ignore)) return direction;
                }
            }
            return heading;
        }

        internal Vector3 Next(CharacterController controller, Vector3 destination, Transform ignore, float dt, float stopShort = 0f)
        {
            var feet = Feet(controller, ignore);
            destination.y = feet.y;
            var direct = destination - feet;
            var ahead = Vector3.ClampMagnitude(direct, Sight);
            if (Clear(feet, ahead))
            {
                Reset();
                return direct;
            }

            // In a crowd the centre of the target may be unreachable even when
            // there is room to step into striking distance on either side.
            if (stopShort > 0f)
            {
                var offset = -direct.normalized * stopShort;
                for (int i = 0; i <= 8; i++)
                {
                    int slot = i % 2 == 0 ? -i / 2 : (i + 1) / 2;
                    var step = direct + Quaternion.AngleAxis(slot * 15f, Vector3.up) * offset;
                    if (!Clear(feet, step)) continue;
                    Reset();
                    return step;
                }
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
            int budget = streets ? 6 : PerTick;
            for (int i = 0; i < budget; i++)
            {
                if (open.Count == 0 || nodes.Count >= (streets ? 240 : MaxVisited))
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
                if (pavement != null && !pavement.Contains(new Vector2(end.x, end.z))) total += .3f;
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
            float width = radius + body.skinWidth + Physics.defaultContactOffset;
            // The body and mirrors can be at different heights on a kerb.
            // Reserve horizontal clearance even when the capsule skims a corner.
            if (chassis && chassis.gameObject.activeInHierarchy)
            {
                var a = chassis.transform.InverseTransformPoint(feet) - chassis.center;
                var travel = chassis.transform.InverseTransformVector(step);
                a.y = travel.y = 0;
                var box = new Bounds(Vector3.zero, chassis.size + Vector3.one * (2f * (width + .16f)));
                if (box.Contains(a))
                {
                    // Already at the bumper: permit an outward or sideways escape.
                    if (box.Contains(a + travel) || Vector3.Dot(a, travel) < -.001f) return false;
                }
                else if (box.IntersectRay(new Ray(a, travel), out float entry) && entry <= travel.magnitude)
                    return false;
            }
            var bottom = feet + Vector3.up * (width + .16f);
            var top = feet + Vector3.up * (height - width);
            var direction = step / length;
            // A sweep may start in contact with an obstacle, especially beside a parked car.
            float back = pavement != null ? .1f : 0;
            int count = Physics.CapsuleCastNonAlloc(bottom - direction * back, top - direction * back,
                width, direction, hits, length + back, ~0, QueryTriggerInteraction.Collide);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var shape = hits[i].collider;
                // Open doors use trigger volumes, but LimitStepAtVehicle still
                // blocks a stride into the leaf. Plan around those triggers only.
                if (shape.isTrigger)
                {
                    var panels = shape.GetComponentInParent<VehicleInteractions>();
                    if (!panels || !panels.IsSwingingDoor(shape)) continue;
                }
                var hit = shape.transform;
                if (hit.IsChildOf(body.transform) || (target && hit.IsChildOf(target))) continue;
                if (hits[i].distance <= back)
                {
                    if (Vector3.Dot(hits[i].normal, direction) >= 0) continue;
                    // At initial overlap the cast reports -direction even for a
                    // sideways step. Use the actual side of the touching obstacle.
                    var centre = (bottom + top) * .5f;
                    var closest = shape is BoxCollider or CapsuleCollider or SphereCollider
                        ? shape.ClosestPoint(centre) : shape.bounds.ClosestPoint(centre);
                    var away = Vector3.ProjectOnPlane(centre-closest, Vector3.up);
                    if (away.sqrMagnitude > .0001f && Vector3.Dot(away, direction) >= 0) continue;
                }
                return false;
            }
            if (!streets)
            {
                var snow = DeformableSnow.Active;
                return !snow || snow.LimitWalkingStep(feet, step, radius, height * .55f) == step;
            }

            // Preview the corridor at walking scale. ApplyMovement still checks every
            // actual stride at full snow resolution, including dynamically pushed banks.
            int samples = Mathf.CeilToInt(length / .25f);
            for (int i = 1; i <= samples; i++)
            {
                var p = feet + step * (i / (float)samples);
                if (!streets.CanDetour(new Vector2(p.x, p.z), height * .55f)) return false;
            }
            return true;
        }
    }
}
