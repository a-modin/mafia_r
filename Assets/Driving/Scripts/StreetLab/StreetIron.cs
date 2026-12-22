using System;
using UnityEngine;

namespace Driving.Streets
{
    // Coordinates relative to a road survive bending, resizing and undo.
    [Serializable]
    internal struct IronAnchor
    {
        public bool grate, open;
        public float t, side;
        public bool Valid => !(grate && open) && t >= 0 && t <= 1 && Mathf.Abs(side) <= 1;
        public IronAnchor(bool grate, float t, float side, bool open = false)
        {
            this.grate = grate;
            this.open = open;
            this.t = t;
            this.side = side;
        }
    }

    internal readonly struct StreetIron
    {
        public readonly Street road;
        public readonly IronAnchor anchor;
        public readonly Vector2 centre, axis;
        public Vector2 Lid => centre + axis * .15f;
        public Vector2 Right => new(axis.y, -axis.x);
        public StreetIron(Street road, IronAnchor anchor)
        {
            this.road = road;
            this.anchor = anchor;
            axis = road.Direction(anchor.t);
            var right = new Vector2(axis.y, -axis.x);
            // Old saves used a signed lateral road coordinate. Keep the
            // preferred side and longitudinal position, never the road offset.
            float sign = Mathf.Sign(anchor.side);
            if (!anchor.grate && !HasWalk(road, sign) && HasWalk(road, -sign)) sign = -sign;
            var verge = sign < 0 ? road.left : road.Right;
            float inset = anchor.grate ? -.32f :
                verge.Lip + (verge.grass ? verge.strip : 0) + verge.walk * .5f;
            float offset = sign * (road.width * .5f + inset);
            centre = road.At(anchor.t) + right * offset;
        }

        static bool HasWalk(Street road, float side)
        {
            var verge = side < 0 ? road.left : road.Right;
            return verge.pavement && verge.walk >= 1.1f;
        }

        public static StreetIron AtPointer(Street road, Vector2 p, bool grate)
        {
            road.Closest(p, out float t);
            Vector2 d = road.Direction(t);
            float offset = Vector2.Dot(p - road.At(t), new Vector2(d.y, -d.x));
            return new StreetIron(road, new IronAnchor(grate, t, Mathf.Sign(offset)));
        }

        public bool Fits(StreetSurface surface, int ignore = -1, bool automatic = false)
        {
            if (axis.sqrMagnitude < .9f || !StreetPlan.Inside(centre)) return false;
            var existing = surface.iron;
            for (int i = 0; i < existing.Count; i++)
            {
                if (i == ignore) continue;
                float spacing = automatic && !anchor.grate && !existing[i].anchor.grate ? 30 : 1.1f;
                if ((centre - existing[i].centre).sqrMagnitude < spacing * spacing) return false;
            }
            if (anchor.grate) return true;
            if (!HasWalk(road, -1) && !HasWalk(road, 1)) return false;
            return OnWalk(surface, centre);
        }

        static bool OnWalk(StreetSurface surface, Vector2 centre)
        {
            // Cross streets, parking entrances and erosion can cut away the walk.
            if (surface.Sample(centre).pavement < .95f) return false;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4;
                var p = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * .41f;
                if (surface.Sample(p).pavement < .95f) return false;
            }
            return true;
        }

        internal bool RoomForLid(StreetSurface surface) =>
            StreetPlan.Inside(Lid) && OnWalk(surface, Lid);

        public static void Layout(StreetPlan plan, StreetSurface surface)
        {
            var result = surface.iron;
            // Manual edits take priority over automatic positions on adjoining roads.
            foreach (var s in plan.items)
                if (s.kind == Feature.Road && !s.Area && s.manualIron)
                    foreach (var anchor in s.iron)
                    {
                        var part = new StreetIron(s, anchor);
                        if (part.Fits(surface)) result.Add(part);
                    }

            foreach (var s in plan.items)
            {
                if (s.kind != Feature.Road || s.Area || s.manualIron || s.width < 2) continue;
                int steps = s.curved ? 48 : 1;
                float length = 0;
                for (int i = 1; i <= steps; i++)
                    length += Vector2.Distance(s.At((i-1f)/steps), s.At((float)i/steps));
                if (length < 6) continue;
                int covers = length < 18 ? 0 : Mathf.Max(1, Mathf.RoundToInt(length / 55));
                for (int i = 0; i < covers; i++)
                {
                    float distance = length * (i + .45f) / covers;
                    float side = i % 2 == 0 ? -1 : 1;
                    if (!Place(distance, false, side)) Place(distance, false, -side);
                }
                int pairs = Mathf.CeilToInt((length - 5) / 52);
                for (int i = 0; i < pairs; i++)
                {
                    if (s.left.kerb) Place(length * (i + .23f) / pairs, true, -1);
                    if (s.Right.kerb) Place(length * (i + .74f) / pairs, true, 1);
                }

                bool Place(float distance, bool grate, float side)
                {
                    if (!grate && !HasWalk(s, side)) return false;
                    for (int j = 0; j < steps; j++)
                    {
                        float span = Vector2.Distance(s.At((float)j/steps), s.At((j+1f)/steps));
                        if (distance > span) { distance -= span; continue; }
                        var part = new StreetIron(s, new IronAnchor(grate, (j + distance / span) / steps, side));
                        if (!part.Fits(surface, automatic: true)) return false;
                        foreach (var other in plan.items)
                        {
                            if (other == s || (other.kind != Feature.Road && other.kind != Feature.Ramp)) continue;
                            if (other.Closest(part.centre, out _) < (other.Outline ? 0 : other.width * .5f) + 1) return false;
                        }
                        result.Add(part);
                        return true;
                    }
                    return false;
                }
            }

            // Decide after placement so a shifted lid never displaces another fitting.
            for (int i = 0; i < result.Count; i++)
            {
                var part = result[i];
                var anchor = part.anchor;
                if (anchor.grate) continue;
                if (!part.road.manualIron)
                {
                    // Stable per position, independent of road ordering and Unity's random state.
                    int x = Mathf.RoundToInt(part.centre.x * 100);
                    int z = Mathf.RoundToInt(part.centre.y * 100);
                    uint hash = unchecked((uint)(x * 73856093 ^ z * 19349663));
                    anchor.open = ((hash ^ (hash >> 16)) & 7) == 0;
                }
                if (anchor.open && !part.RoomForLid(surface)) anchor.open = false;
                if (anchor.open != part.anchor.open) result[i] = new StreetIron(part.road, anchor);
            }
        }
    }
}
