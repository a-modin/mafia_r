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
            internal readonly int sign, index;
            internal Lane(Road road, int sign, int index)
            {
                this.road = road;
                this.sign = sign;
                this.index = index;
            }
            internal float Offset => road.street.LaneOffset(index);
            internal float Length => road.Length;
            float Parameter(float distance) => road.Parameter(sign > 0 ? distance : Length - distance);
            internal Vector2 Direction(float distance) => road.street.Direction(Parameter(distance)) * sign;
            internal Vector2 Point(float distance) => Point(distance, Offset);
            internal Vector2 Point(float distance, float offset)
            {
                var p = road.street.At(Parameter(distance));
                var axis = Direction(distance);
                return p + new Vector2(axis.y, -axis.x) * offset;
            }
        }

        internal readonly List<Lane> lanes = new();
        internal StreetLanes(StreetPlan plan)
        {
            foreach (var street in plan.items)
            {
                if (street.Area || street.kind != Feature.Road || street.width < 3f) continue;
                var road = new Road(street);
                for (int i = 0; i < road.LanesPerDirection; i++)
                {
                    lanes.Add(new Lane(road, 1, i));
                    if (road.TwoWay) lanes.Add(new Lane(road, -1, i));
                }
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
                if (candidate.index != Mathf.Min(current.index, candidate.road.LanesPerDirection - 1)) continue;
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

        internal Vector3[] Route(Lane lane, float start, List<float> widths = null, List<float> offsets = null)
        {
            widths?.Clear();
            offsets?.Clear();
            var points = new List<Vector3>();
            void Add(Vector2 p, float offset)
            {
                var point = new Vector3(p.x, 0, p.y);
                if (points.Count > 0 && (points[^1] - point).sqrMagnitude <= .16f) return;
                points.Add(point);
                widths?.Add(lane.road.street.width);
                offsets?.Add(offset);
            }
            for (int hop = 0; hop < 48 && points.Count < 180; hop++)
            {
                bool joined = Continue(lane, out var next, out float entry);
                float trim = 0;
                float angle = joined ? Vector2.Angle(lane.Direction(lane.Length), next.Direction(entry)) * Mathf.Deg2Rad : 0f;
                if (angle > .32f)
                {
                    // Both directions use the same centreline arc. Leave room for
                    // the inner lane's offset and the car's minimum steering radius.
                    float offset = Mathf.Max(lane.Offset, next.Offset);
                    float tangent = (4.6f + offset) * Mathf.Tan(angle * .5f);
                    trim = Mathf.Min(tangent, Mathf.Min(lane.Length, next.Length - entry) * .45f);
                    // A late spawn must not compress the bend into a hairpin.
                    if (hop == 0 && lane.Length - start < trim + 2f) return System.Array.Empty<Vector3>();
                    trim = Mathf.Min(trim, lane.Length - start);
                }
                float end = lane.Length - trim;
                // Move out of a disappearing lane while the wider pavement is still available.
                float exitOffset = joined && lane.index > next.index ? next.Offset : lane.Offset;
                float merge = Mathf.Max(0, lane.Offset - exitOffset) * 4;
                if (merge > 0 && end - start < merge && hop == 0) return System.Array.Empty<Vector3>();
                merge = Mathf.Min(merge, end - start);
                int steps = Mathf.CeilToInt((end - start) / 3f);
                for (int i = 0; i < steps; i++)
                {
                    float at = Mathf.Lerp(start, end, i / (float)steps);
                    float offset = merge > 0 ? Mathf.SmoothStep(exitOffset, lane.Offset, (end - at) / merge) : lane.Offset;
                    Add(lane.Point(at, offset), offset);
                }
                var a = lane.Point(end, exitOffset);
                Add(a, exitOffset);
                if (!joined) break;
                if (trim > 0)
                {
                    var b = next.Point(entry + trim);
                    // Cubic circular-arc approximation from each lane's own chord.
                    float cos = Mathf.Cos(angle * .25f);
                    float handle = Vector2.Distance(a, b) / (3f * cos * cos);
                    var c = a + lane.Direction(end) * handle;
                    var d = b - next.Direction(entry + trim) * handle;
                    int samples = Mathf.Max(5, Mathf.CeilToInt(angle / .21f));
                    for (int i = 1; i < samples; i++)
                    {
                        float t = (float)i / samples, u = 1 - t;
                        Add(u*u*u*a + 3*u*u*t*c + 3*u*t*t*d + t*t*t*b, exitOffset);
                    }
                }
                lane = next;
                start = entry + trim;
            }
            return points.ToArray();
        }
    }
}
