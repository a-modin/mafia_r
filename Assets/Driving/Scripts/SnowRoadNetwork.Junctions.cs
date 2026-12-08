using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal sealed partial class SnowRoadNetwork
    {
        readonly struct RoadSegment
        {
            public readonly Vector2 start, end;
            public readonly float radius;
            public RoadSegment(Vector2 start, Vector2 end, float radius)
            {
                this.start = start;
                this.end = end;
                this.radius = radius;
            }
        }

        readonly List<RoadSegment> roadSegments = new();

        internal RoadJoin FindRoadJoin(Vector2 point, out Vector2 snapped)
        {
            float nearest = float.PositiveInfinity;
            snapped = point;
            RoadJoin join = null;
            foreach (var segment in roadSegments)
            {
                var delta = segment.end - segment.start;
                if (delta.sqrMagnitude <= .01f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(point - segment.start, delta) / delta.sqrMagnitude);
                Vector2 centre = segment.start + t * delta;
                float dist = (point - centre).sqrMagnitude;
                float reach = segment.radius + 1.5f;
                if (dist > reach * reach || dist >= nearest || !OnCarriageway(centre.x, centre.y)) continue;
                nearest = dist;
                snapped = centre;
                join = new RoadJoin { tangent = delta.normalized, radius = segment.radius };
            }
            return join;
        }

        static Vector2 ClosestPointOnTurn(Vector2 point, Vector2 start, Vector2 control, Vector2 end, out Vector2 tangent)
        {
            var linear = 2f * (control - start);
            var quadratic = start - 2f * control + end;
            Vector2 Position(float t) => start + (linear + quadratic * t) * t;
            float closest = float.PositiveInfinity, parameter = 0f;
            for (int step = 0; step <= 6; step++)
            {
                float t = step / 6f;
                float square = (Position(t) - point).sqrMagnitude;
                if (square >= closest) continue;
                closest = square;
                parameter = t;
            }
            for (int step = 0; step < 3; step++)
            {
                var derivative = linear + 2f * quadratic * parameter;
                var offset = Position(parameter) - point;
                float second = derivative.sqrMagnitude + 2f * Vector2.Dot(offset, quadratic);
                if (second <= .001f) break;
                parameter = Mathf.Clamp01(parameter - Vector2.Dot(offset, derivative) / second);
            }
            tangent = (linear + 2f * quadratic * parameter).normalized;
            return Position(parameter);
        }

        static void TurnSegments(Vector2 junction, Vector2 away, float radius, RoadJoin join, float run, List<GroundEdit> turns)
        {
            if (join == null || !(join.radius > .5f && join.radius <= 20f) ||
                !(join.tangent.sqrMagnitude > .95f && join.tangent.sqrMagnitude < 1.05f)) return;

            var approach = away.normalized;
            float inset = Mathf.Clamp(join.radius + 2.4f, 4.5f, 9f);
            float throat = Mathf.Clamp(radius + 2.9f, 5f, 10f);
            for (int side = -1; side <= 1; side += 2)
            {
                var exit = side * join.tangent;
                // A nearly aligned continuation already has straight, continuous tracks.
                if (Mathf.Abs(Vector2.Dot(approach, exit)) > .92f) continue;
                var start = junction + approach * Mathf.Min(inset, Mathf.Max(run, away.magnitude) * .85f);
                var end = junction + exit * throat;
                float turnWidth = Mathf.Clamp(Mathf.Min(radius, join.radius) * .72f, 1.45f, 3.3f);
                turns.Add(new GroundEdit {
                    tool = GroundTool.Road, from = start, to = end, radius = turnWidth,
                    noSideBanks = true, control = junction
                });
            }
        }
    }
}
