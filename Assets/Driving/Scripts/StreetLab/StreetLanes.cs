using System.Collections.Generic;
using UnityEngine;
using Road = Driving.Streets.StreetTraffic.Road;

namespace Driving.Streets
{
    // Geometry is shared with the tyre tracks baked by StreetTraffic.
    internal sealed class StreetLanes
    {
        internal readonly struct Lane
        {
            internal readonly Road road;
            internal readonly int sign;
            internal Lane(Road road, int sign) { this.road = road; this.sign = sign; }
            internal float Length => road.Length;
            float Parameter(float distance) => road.Parameter(sign > 0 ? distance : Length - distance);
            internal Vector2 Direction(float distance) => road.street.Direction(Parameter(distance)) * sign;
            internal Vector2 Point(float distance)
            {
                var p = road.street.At(Parameter(distance));
                var axis = Direction(distance);
                return road.TwoLanes ? p + new Vector2(axis.y, -axis.x) * (road.street.width * .25f) : p;
            }
        }

        internal readonly List<Lane> lanes = new();
        internal StreetLanes(StreetPlan plan)
        {
            foreach (var street in plan.items)
            {
                if (street.Area || street.kind != Feature.Road || street.width < 3f) continue;
                var road = new Road(street);
                lanes.Add(new Lane(road, 1));
                // Single-file roads have one direction, following the drawing order.
                if (road.TwoLanes) lanes.Add(new Lane(road, -1));
            }
        }

        bool Continue(Lane current, out Lane next, out float start)
        {
            var end = current.sign > 0 ? current.road.street.b : current.road.street.a;
            var forward = current.Direction(current.Length);
            float best = -.45f;
            next = default;
            start = 0;
            foreach (var candidate in lanes)
            {
                if (candidate.road == current.road) continue;
                float gap = candidate.road.street.Closest(end, out float t);
                if (gap > candidate.road.street.width * .5f) continue;
                var metres = candidate.road.metres;
                float u = t * (metres.Length - 1);
                int i = Mathf.Min(Mathf.FloorToInt(u), metres.Length - 2);
                float at = Mathf.Lerp(metres[i], metres[i+1], u-i);
                if (candidate.sign < 0) at = candidate.Length - at;
                if (candidate.Length - at < .45f) continue;
                float score = Vector2.Dot(forward, candidate.Direction(at)) - gap * .1f;
                if (score <= best) continue;
                best = score;
                next = candidate;
                start = at;
            }
            return next.road != null;
        }

        internal Vector3[] Route(Lane lane, float start)
        {
            var points = new List<Vector3>();
            void Add(Vector2 p)
            {
                var point = new Vector3(p.x, 0, p.y);
                if (points.Count == 0 || (points[^1] - point).sqrMagnitude > .16f) points.Add(point);
            }
            for (int hop = 0; hop < 48 && points.Count < 180; hop++)
            {
                bool joined = Continue(lane, out var next, out float entry);
                float trim = 0;
                if (joined && Vector2.Dot(lane.Direction(lane.Length), next.Direction(entry)) < .95f)
                    trim = Mathf.Min(5f, Mathf.Min(lane.Length - start, next.Length - entry) * .45f);
                float end = lane.Length - trim;
                int steps = Mathf.CeilToInt((end - start) / 3f);
                for (int i = 0; i < steps; i++) Add(lane.Point(Mathf.Lerp(start, end, i / (float)steps)));
                Add(lane.Point(end));
                if (!joined) break;
                if (trim > 0)
                {
                    var a = lane.Point(end);
                    var b = next.Point(entry + trim);
                    var c = a + lane.Direction(end) * trim * .55f;
                    var d = b - next.Direction(entry + trim) * trim * .55f;
                    for (int i = 1; i < 5; i++)
                    {
                        float t = i * .2f, u = 1 - t;
                        Add(u*u*u*a + 3*u*u*t*c + 3*u*t*t*d + t*t*t*b);
                    }
                }
                lane = next;
                start = entry + trim;
            }
            return points.ToArray();
        }
    }
}
