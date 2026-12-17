using System.Collections.Generic;
using UnityEngine;

namespace Driving.Streets
{
    // One height and material sample for both the rendered surface and the wheels.
    internal struct SurfacePoint
    {
        public float height, asphalt, pavement, kerb, grass;
        public float wear, hole, repair, snow, tracks;
        // Signed centre lines for street-side, garden and free-standing stones.
        public Vector3 lines, widths, crowns, caps;
        public float bed, shoulder, kerbWear, freeWear;
    }

    internal sealed class StreetSurface
    {
        readonly struct Span
        {
            public readonly Vector2 origin, axis;
            public readonly float length;
            public Span(Vector2 a, Vector2 b)
            {
                origin = a;
                length = (b - a).magnitude;
                axis = (b - a) / Mathf.Max(.00001f, length);
            }
            public float DistanceSquared(Vector2 p, out float side, out float along)
            {
                var q = p - origin;
                side = q.x * axis.y - q.y * axis.x;
                along = Vector2.Dot(q, axis);
                float over = along - Mathf.Clamp(along, 0, length);
                return side * side + over * over;
            }
        }

        sealed class Route
        {
            internal readonly Street street;
            internal readonly List<Span> spans = new();
            internal readonly float range;
            internal readonly string stamp;
            internal Vector2 startCut, endCut;

            public Route(Street s)
            {
                street = s;
                range = s.Reach + 3;
                stamp = JsonUtility.ToJson(s);
                int steps = s.curved ? Mathf.Clamp(Mathf.CeilToInt(((s.control - s.a).magnitude +
                    (s.b - s.control).magnitude) / 1.5f), 8, 160) : 1;
                var a = s.a;
                for (int i = 1; i <= steps; i++)
                {
                    var b = s.At((float)i / steps);
                    if ((b - a).sqrMagnitude > .000001f) spans.Add(new Span(a, b));
                    a = b;
                }
            }

            internal bool Near(Vector2 centre, float padding)
            {
                float radius = range + padding;
                foreach (var span in spans)
                    if (span.DistanceSquared(centre, out _, out _) <= radius * radius) return true;
                return false;
            }

            internal bool Project(Vector2 p, out float distance, out float side, out Vector2 tangent)
            {
                float best = range * range;
                int index = -1;

                side = distance = 0;
                tangent = default;
                for (int i = 0; i < spans.Count; i++)
                {
                    float d = spans[i].DistanceSquared(p, out float lateral, out _);
                    if (d >= best) continue;
                    index = i;
                    best = d;
                    side = lateral;
                }
                if (index < 0 || (index == 0 && Vector2.Dot(p - street.a, startCut) < 0) ||
                    (index == spans.Count - 1 && endCut != Vector2.zero && Vector2.Dot(p - street.b, endCut) >= 0)) return false;
                tangent = spans[index].axis;
                distance = Mathf.Sqrt(best);
                return true;
            }
        }

        readonly Cover cover;
        readonly List<Route> routes = new();
        public StreetSurface(StreetPlan plan)
        {
            cover = plan.cover;
            foreach (var street in plan.items)
            {
                var route = new Route(street);
                foreach (var other in plan.items)
                {
                    if (other == street || other.kind != street.kind) continue;
                    // Flat cuts at an inline split. Other joins use the rounded union below.
                    if (other.b == street.a && Vector2.Dot(other.Direction(1), street.Direction(0)) > .9999f)
                        route.startCut = street.Direction(0);
                    if (other.a == street.b && Vector2.Dot(other.Direction(0), street.Direction(1)) > .9999f)
                        route.endCut = other.Direction(0);
                }
                routes.Add(route);
            }
        }

        StreetSurface(Cover cover) => this.cover = cover;
        public StreetSurface Tile(Vector2 centre, float radius, out string key, out bool dense)
        {
            var tile = new StreetSurface(cover);
            var signature = new System.Text.StringBuilder().Append((int)cover);
            foreach (var route in routes)
            {
                if (!route.Near(centre, radius)) continue;
                tile.routes.Add(route);
                signature.Append(route.stamp).Append(route.startCut.ToString("R")).Append(route.endCut.ToString("R"));
            }
            dense = tile.routes.Count != 0;
            key = signature.ToString();
            return tile;
        }

        static float Fade(float x) => Mathf.SmoothStep(0, 1, x);
        static float Band(float d, float width) => Fade((width - Mathf.Abs(d)) * 10 + .5f);

        // Prefer isolated bites over a uniformly wavy outline. A kerb protects
        // the inside edge. A free edge can crumble further back into the path.
        static float Erosion(Vector2 p, float wear)
        {
            float loss = Mathf.PerlinNoise(3.1f * p.x + 41, 3.1f * p.y + 28);
            float broken = Mathf.PerlinNoise(.94f * p.x + 37, .94f * p.y + 57);
            return wear * (.21f * Fade((broken + loss * .31f - .63f) * 3.3f));
        }

        public SurfacePoint Sample(Vector2 p)
        {
            float edge = 1000, second = 1000, ramp = 0, path = 0, standalone = 0, standaloneHeight = 0;
            float wear = 0, pathWear = 0, tracks = 0;
            float freeLine = 1000, freeWidth = 0, freeHeight = 0, freeWear = 0;
            Vector2 direction = default, nextDirection = default;
            Verge side = default, nextSide = default;
            foreach (var route in routes)
            {
                if (!route.Project(p, out float distance, out float lateral, out var axis)) continue;
                var s = route.street;
                float half = s.width * .5f;
                if (s.kind != Feature.Road)
                {
                    float mask = Band(distance, half);
                    if (s.kind == Feature.Path && mask > 0)
                    {
                        if (distance > half - .27f && cover != Cover.Fresh)
                            mask = Band(distance + Erosion(p, s.wear), half);
                        if (mask > path)
                        {
                            path = mask;
                            pathWear = s.wear;
                        }
                    }
                    if (s.kind == Feature.Ramp) ramp = Mathf.Max(ramp, Fade((half + .7f - distance) / .7f));
                    if (s.kind == Feature.Kerb)
                    {
                        if (distance < Mathf.Abs(freeLine) && distance * distance - lateral * lateral < .0025f)
                        {
                            freeLine = lateral;
                            freeWidth = s.width;
                            freeHeight = s.height;
                            freeWear = s.wear;
                        }
                        standalone = Mathf.Max(standalone, mask);
                        standaloneHeight = Mathf.Max(standaloneHeight, s.height * mask);
                    }
                    continue;
                }

                float d = distance - half;
                if (d < 0 && cover == Cover.Packed)
                {
                    // A shallow, broad compressed bed. Individual passing tyres are
                    // drawn into the traffic map without subdividing the mesh per tread.
                    float lane = half >= 2.8f ? half * .5f : 0;
                    float packed = Fade((1.55f - Mathf.Abs(distance - lane)) / .8f);
                    tracks = Mathf.Max(tracks, packed * Fade(-d / .42f));
                }
                var verge = lateral < 0 ? s.left : s.Right;
                if (d < edge)
                {
                    second = edge;
                    nextDirection = direction;
                    nextSide = side;
                    edge = d;
                    side = verge;
                    direction = axis;
                    wear = s.wear;
                }
                else if (d < second)
                {
                    second = d;
                    nextSide = verge;
                    nextDirection = axis;
                }
            }

            // Blend widths as well as road edges so different sidewalks meet around corners.
            float radius = 2.4f * (1 - Mathf.Abs(Vector2.Dot(direction, nextDirection)));
            float blend = radius > .001f ? Mathf.Clamp01(1 - (second - edge) / radius) : 0;
            edge -= radius * blend * blend * .25f;
            float weight = blend * .5f;
            float outside = Fade(edge * 10 + .5f);
            float road = 1 - outside;
            float lip = Mathf.Lerp(side.Lip, nextSide.Lip, weight);
            float strip = Mathf.Lerp(side.grass ? side.strip : 0, nextSide.grass ? nextSide.strip : 0, weight);
            float width = Mathf.Lerp(side.pavement ? side.walk : 0, nextSide.pavement ? nextSide.walk : 0, weight);
            float total = Mathf.Lerp(side.Width, nextSide.Width, weight);
            float across = edge - lip - strip;
            float border = Mathf.Min(across, width - across);
            float loss = 0;
            if (width > 0 && border > -.35f && border < .27f && cover != Cover.Fresh)
            {
                bool protectedEdge = across < width * .5f ? strip == 0 : side.edging;
                loss = Erosion(p, wear);
                if (protectedEdge) loss = Mathf.Max(0, loss - .085f) * .62f;
            }
            float walk = width > 0 ? Fade((border - loss) * 10 + .5f) : 0;
            float inner = lip > 0 ? Band(edge - lip * .5f, lip * .5f) : 0;
            float outer = side.edging ? Band(edge - total + .1f, .1f) : 0;
            float kerb = Mathf.Max(inner, outer);
            float lowered = side.kerb && side.lowered ? 1 : ramp;
            float rise = Mathf.Lerp(side.kerb ? side.height : 0, nextSide.kerb ? nextSide.height : 0, weight);
            // Hide the slope of the foundation inside the stone, leaving its front face exposed.
            float support = Fade((edge - lip * .42f) * 10 + .5f);
            float retreat = across > width * .5f && !side.edging ? loss * Fade((.27f - border) * 5) : 0;
            float plateau = Fade((total + .35f - edge - retreat) / .35f) * support;
            float level = Mathf.Lerp(rise, Mathf.Min(.015f, rise), lowered);
            float baseLevel = level * plateau;
            float edgingHeight = .04f * (1 - lowered);
            float paved = Mathf.Max(walk, path * outside);
            float grass = strip > 0 ? Band(edge - lip - strip * .5f, strip * .5f) : 0;
            float chip = edge < 0
                ? StreetDamage.Potholes.Sample(p, wear) * Fade(-edge * 4) : 0;
            float walkWear = path * outside > walk ? pathWear : wear;
            float repair = 0, uneven = 0;
            if (paved > 0 && walkWear > 0 && cover != Cover.Fresh)
            {
                repair = StreetDamage.Repairs.Sample(p, walkWear) * paved;
                float sag = Mathf.PerlinNoise(p.x * .74f + 51, p.y * .74f + 14) - .5f;
                uneven = (sag * .021f * walkWear * paved - .009f * repair
                    - .018f * walkWear * paved * (1 - paved)) * (1 - lowered);
            }
            float ripple = road > 0 && wear > 0
                ? (Mathf.PerlinNoise(p.x * .48f + 42, p.y * .48f + 42) - .5f) * .01f * wear * road : 0;
            float depth = 0, snow = 0, cap = 0, relief = 1;
            if (cover != Cover.Dry)
            {
                bool fresh = cover == Cover.Fresh, cleared = cover == Cover.Cleared;
                float roadSnow = fresh ? .045f : cleared ? 0 : .033f - tracks * .014f;
                float walkSnow = fresh ? .048f : cleared ? .008f : .038f;
                cap = fresh ? .042f : cleared ? .014f : .032f;
                // Cover controls albedo. Even a continuous layer follows the depression.
                relief = fresh ? .64f : cleared ? 1 : .79f + .13f * tracks;
                // Powder bridges the crumbled edge of the footway. Fade into the
                // deeper ground snow without projecting each chip up into a spike.
                float blanket = width > 0 ? Fade((border + .33f) / .36f) : 0;
                float margin = Mathf.Max(blanket, Mathf.Max(paved, kerb));
                float roadside = Fade((edge + .13f) / .55f);
                float freeGuard = 1 - Fade((Mathf.Abs(freeLine) - freeWidth * .5f - .06f) / .43f);
                float stone = Mathf.Max(Fade(lip / .12f), freeGuard);
                float guard = Mathf.Max(stone * (1 - Fade((edge - lip) / .28f)), freeGuard);
                if (side.edging) guard = Mathf.Max(guard, 1 - Fade((Mathf.Abs(edge - total + .1f) - .1f) / .25f));
                depth = Mathf.Lerp(roadSnow, Mathf.Lerp(.135f, walkSnow, margin), roadside);
                depth = Mathf.Lerp(depth, Mathf.Lerp(roadSnow, walkSnow, outside), guard);
                snow = Mathf.Lerp(fresh ? 1 : cleared ? 0 : .91f - tracks * .14f,
                    1 - margin * (cleared ? .65f : 0), outside);

                if (side.banks && Mathf.Abs(edge + .09f) < .54f)
                {
                    // The plough leaves a high bank on an open verge and only a small
                    // ragged ridge beside stone. Keep driveway cuts passable.
                    float lumps = Mathf.PerlinNoise(p.x * 3.9f + 9, p.y * 3.9f + 7);
                    float ridge = Fade(1 - Mathf.Abs(edge + .03f + .12f * (lumps - .5f)) / .47f);
                    float baseHeight = fresh ? .178f : cleared ? .26f : .205f;
                    float pile = baseHeight * (.42f + .69f * Mathf.PerlinNoise(p.x * .6f, p.y * .6f) + .51f * lumps);
                    float crumbs = .007f + .063f * Fade((lumps - .22f) * 1.7f);
                    float fringe = Fade(1 - Mathf.Abs(edge + .045f) / .204f);
                    depth += Mathf.Lerp(ridge * pile, fringe * crumbs, stone) * (1 - lowered);
                    snow = Mathf.Max(snow, Mathf.Lerp(ridge, fringe, stone) * (1 - lowered));
                }
            }
            float freeScale = 1 - ramp * .9f;
            float bed = baseLevel + depth + (ripple + uneven) * (1 - snow) - chip * relief + .012f * paved;
            float raised = standaloneHeight * freeScale + edgingHeight * outer;
            float crown = level + .018f * (1 - lowered);
            var caps = new Vector3(cap * (1 - lowered), cap * (1 - lowered), cap * (1 - ramp));
            float height = bed + raised;
            if (inner > 0) height = Mathf.Max(height, inner * (crown + caps.x));
            if (cap > 0 && (standalone > 0 || outer > 0))
                height = Mathf.Max(bed, baseLevel + raised + standalone * caps.z + outer * (caps.y + .012f));
            return new SurfacePoint
            {
                height = height,
                bed = bed - inner * Mathf.Min(.055f, level * .4f) * wear,
                caps = caps,
                kerbWear = wear * (1 - lowered),
                freeWear = freeWear * (1 - ramp),
                lines = new Vector3(edge - lip * .5f, edge - total + .1f, freeLine),
                widths = new Vector3(lip, side.edging ? .2f : 0, freeWidth),
                crowns = new Vector3(crown, level + edgingHeight + .012f, baseLevel + freeHeight * freeScale),
                shoulder = road * Fade(1 + edge * 2.3f),
                asphalt = road, grass = grass, pavement = paved, kerb = Mathf.Max(standalone, kerb),
                wear = road > 0 ? wear : paved > 0 ? walkWear : 0,
                hole = chip * 20, repair = repair, snow = snow, tracks = tracks
            };
        }
    }
}
