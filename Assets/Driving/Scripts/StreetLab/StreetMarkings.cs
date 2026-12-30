using System;
using System.Collections.Generic;
using UnityEngine;
using Road = Driving.Streets.StreetTraffic.Road;

namespace Driving.Streets
{
    internal static class StreetMarkings
    {
        internal const float HalfWidth = .075f;
        const float Dash = 2f, Pitch = 6f, DoubleOffset = .15f;

        public static void Draw(StreetPlan plan, Action<Vector2, Vector2> line)
        {
            var roads = new List<Road>();
            foreach (var s in plan.items)
                if (s.kind == Feature.Road && !s.Area && s.Lanes > 0) roads.Add(new Road(s));

            var gaps = new List<(float start, float end)>();
            foreach (var road in roads)
            {
                var street = road.street;
                gaps.Clear();
                if (street.crossings != null)
                    foreach (var crossing in street.crossings)
                    {
                        float at = road.DistanceAt(crossing.t);
                        float margin = crossing.width * .5f + .5f;
                        gaps.Add((at - margin, at + margin));
                    }

                foreach (var other in roads)
                {
                    if (road == other) continue;
                    foreach (var (at, _, sine, _) in StreetTraffic.Intersections(road, other))
                    {
                        // Allow the outermost divider to clear an oblique junction too.
                        float side = street.width * .5f - Street.LaneWidth;
                        float margin = (other.street.width * .5f + side * Mathf.Sqrt(Mathf.Max(0, 1 - sine * sine))) / sine + .35f;
                        gaps.Add((at - margin, at + margin));
                    }
                }

                gaps.Sort();
                float start = 0;
                foreach (var gap in gaps)
                {
                    if (gap.start > start) Paint(road, start, Mathf.Min(gap.start, road.Length), line);
                    start = Mathf.Max(start, gap.end);
                    if (start >= road.Length) break;
                }
                if (start < road.Length) Paint(road, start, road.Length, line);
            }
        }

        static void Paint(Road road, float start, float end, Action<Vector2, Vector2> line)
        {
            var street = road.street;
            if (street.Lanes > 2)
            {
                Stripe(-DoubleOffset, start, end);
                Stripe(DoubleOffset, start, end);
            }

            // Keep the cadence through gaps and across a split, even on a bend.
            float first = start - Mathf.Repeat(start + street.DashOffset, Pitch);
            for (float d = first; d < end; d += Pitch)
            {
                float a = Mathf.Max(start, d), b = Mathf.Min(end, d + Dash);
                if (a >= b) continue;
                if (street.Lanes == 2) Stripe(0, a, b);
                for (int i = 1; i < street.Lanes / 2; i++)
                {
                    Stripe(-i * Street.LaneWidth, a, b);
                    Stripe(i * Street.LaneWidth, a, b);
                }
            }

            Vector2 Point(float distance, float offset)
            {
                float t = road.Parameter(distance);
                Vector2 dir = street.Direction(t);
                return street.At(t) + new Vector2(dir.y, -dir.x) * offset;
            }

            void Stripe(float offset, float from, float to)
            {
                // Short spans bound the raster work on diagonals and follow the offset curve.
                int count = Mathf.CeilToInt((to - from) / (street.curved ? .5f : 2f));
                var prev = Point(from, offset);
                for (int i = 1; i <= count; i++)
                {
                    var next = Point(Mathf.Lerp(from, to, (float)i / count), offset);
                    line(prev, next);
                    prev = next;
                }
            }
        }
    }
}
