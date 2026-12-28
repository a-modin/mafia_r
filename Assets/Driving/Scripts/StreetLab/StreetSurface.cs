using System.Collections.Generic;
using UnityEngine;

namespace Driving.Streets
{
    // One height and material sample for both the rendered surface and the wheels.
    internal struct SurfacePoint
    {
        public float height, asphalt, pavement, kerb, grass;
        public float wear, hole, repair, snow, tracks, trail, bootProfile;
        // Signed centre lines for street-side, garden and free-standing stones.
        public Vector3 lines, widths, crowns, caps;
        public float bed, drive, bank, shoulder, kerbWear, freeWear;
        public bool kerbApproach;
        public float snowDepth, fieldBlend;
        public bool shapedSnow;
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
                if (length == 0) { side = along = 0; return q.sqrMagnitude; }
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
            readonly Rect bounds;
            const int BlockSize = 12;
            readonly Rect[] brushBlocks;

            public Route(Street s)
            {
                street = s;
                // Castings are keyed per tile, independently of the traffic bake.
                stamp = JsonUtility.ToJson(s.manualIron || s.crossings is { Length: > 0 } ? s.CopyProfile() : s);
                if (s.Area || s.kind == Feature.BootTrail)
                {
                    range = s.Reach + (s.kind == Feature.Snow ? 0 : s.kind == Feature.BootTrail ? .32f : 2);
                    var prev = s.Outline ? s.b : s.a;
                    Vector2 lo = prev, hi = prev;
                    foreach (var point in s.stroke)
                    {
                        lo = Vector2.Min(lo, point);
                        hi = Vector2.Max(hi, point);
                        if (prev != point || s.stroke.Length == 1) spans.Add(new Span(prev, point));
                        prev = point;
                    }
                    bounds = Rect.MinMaxRect(lo.x - range, lo.y - range, hi.x + range, hi.y + range);
                    // Cull distant runs of a long stroke before the 10 cm mesh samples.
                    if (!s.Outline && spans.Count > BlockSize)
                    {
                        brushBlocks = new Rect[(spans.Count + BlockSize - 1) / BlockSize];
                        for (int j = 0; j < brushBlocks.Length; j++)
                        {
                            lo = hi = spans[j * BlockSize].origin;
                            for (int i = j * BlockSize; i < Mathf.Min(spans.Count, (j+1) * BlockSize); i++)
                            {
                                var end = spans[i].origin + spans[i].axis * spans[i].length;
                                lo = Vector2.Min(lo, end);
                                hi = Vector2.Max(hi, end);
                            }
                            brushBlocks[j] = Rect.MinMaxRect(lo.x-range, lo.y-range, hi.x+range, hi.y+range);
                        }
                    }
                    return;
                }
                if (s.kind == Feature.Footpath)
                {
                    range = s.Reach + 2.2f + SnowRoadNetwork.Texel * 2;
                    var previous = s.a;
                    foreach (var point in s.stroke)
                    {
                        if (point != previous || s.stroke.Length == 1) spans.Add(new Span(previous, point));
                        previous = point;
                    }
                    return;
                }
                range = s.Reach + 3;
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
                if (street.Contains(centre)) return true;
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
                if ((street.Area || street.kind == Feature.BootTrail) && !bounds.Contains(p)) return false;
                bool inside = street.Contains(p);
                if (inside) best = float.PositiveInfinity;
                for (int i = 0; i < spans.Count; i++)
                {
                    if (brushBlocks != null && i % BlockSize == 0 && !brushBlocks[i / BlockSize].Contains(p))
                    {
                        i += BlockSize - 1;
                        continue;
                    }
                    float d = spans[i].DistanceSquared(p, out float lateral, out _);
                    if (d >= best) continue;
                    index = i;
                    best = d;
                    side = lateral;
                }
                if (index < 0 || (index == 0 && Vector2.Dot(p - street.a, startCut) < 0) ||
                    (index == spans.Count - 1 && endCut != Vector2.zero && Vector2.Dot(p - street.b, endCut) >= 0)) return false;
                tangent = spans[index].axis;
                distance = inside ? -Mathf.Sqrt(best) : Mathf.Sqrt(best);
                return true;
            }
        }

        const float KerbGrade = .21f;
        internal const int SnowCells = 4;
        const float CellSize = StreetMesh.Size / (float)SnowCells;
        const int GridSize = StreetPlan.Limit * 2 * SnowCells / StreetMesh.Size + 1;
        static readonly float[] drifts = BuildDrifts();
        readonly int groundSnowCm, snowReliefCm;
        internal bool HasDrifts => cover != Cover.Dry && snowReliefCm > 0;
        readonly Cover cover;
        internal readonly List<StreetIron> iron = new();
        readonly List<Route> routes = new();
        readonly List<Route> trails = new();
        internal string TrafficKey { get; private set; }
        internal const int PathSize = (int)(2 * StreetPlan.Limit / SnowRoadNetwork.Texel);
        internal Color32[] PathPixels { get; private set; }

        // One compact field for the whole plan. Sampling during meshing and
        // walking costs the same regardless of the number of brush segments.
        void IndexTrail(Route route)
        {
            trails.Add(route);
            PathPixels ??= new Color32[PathSize * PathSize];
            const float texel = SnowRoadNetwork.Texel;
            static int Cell(float x) => Mathf.Clamp(Mathf.FloorToInt((x + StreetPlan.Limit) / texel), 0, PathSize - 1);
            float radius = route.street.Reach;
            float shoulder = Mathf.Min(.10f, radius * .11f);
            float fade = Mathf.Clamp(radius * 1.4f, 1.1f, 2.2f);
            float run = 0, offset = 0;
            if (route.street.a != route.street.b)
                foreach (var span in route.spans) run += span.length;
            float tail = Mathf.Min(fade, run);
            float reach = radius + shoulder;
            for (int i = 0; i < route.spans.Count; i++)
            {
                var span = route.spans[i];
                var start = span.origin - span.axis * (i == 0 ? tail : 0);
                var end = span.origin + span.axis * (span.length + (i == route.spans.Count - 1 ? tail : 0));
                var padding = Vector2.one * reach;
                var lo = Vector2.Min(start, end) - padding;
                var hi = Vector2.Max(start, end) + padding;
                for (int z = Cell(lo.y); z <= Cell(hi.y); z++)
                for (int x = Cell(lo.x); x <= Cell(hi.x); x++)
                {
                    var p = new Vector2((x + .5f) * texel - StreetPlan.Limit, (z + .5f) * texel - StreetPlan.Limit);
                    float along = Vector2.Dot(p - span.origin, span.axis);
                    var centre = span.origin + span.axis * Mathf.Clamp(along, i == 0 ? -tail : 0,
                        span.length + (i == route.spans.Count - 1 ? tail : 0));
                    float distance = Vector2.Distance(p, centre);
                    if (distance >= reach) continue;
                    // Break up the edge once while painting. World coordinates keep
                    // adjoining spans and the shader on the same irregular outline.
                    float scuff = Mathf.PerlinNoise(p.x * 2.7f + 16, p.y * 2.7f + 41);
                    distance += Mathf.Min(distance, shoulder) * (scuff - .5f) * 2.1f;
                    ref var pixel = ref PathPixels[z * PathSize + x];
                    var sample = SnowRoadNetwork.PaintFootpath(p, distance, radius, shoulder, offset + along, run, fade, tail);
                    if (sample.wear <= pixel.r) continue;
                    // Reserve a narrow fringe for the shader's scattered steps.
                    if (pixel.r == 0)
                        for (int v = Mathf.Max(0,z-3); v <= Mathf.Min(PathSize-1,z+3); v++)
                        for (int u = Mathf.Max(0,x-3); u <= Mathf.Min(PathSize-1,x+3); u++)
                            PathPixels[v * PathSize + u].b = 255;
                    pixel.r = sample.wear;
                    pixel.g = sample.profile;
                }
                offset += span.length;
            }
        }

        float TrailAt(Vector2 p, out float ridge)
        {
            ridge = 0;
            if (PathPixels == null) return 0;
            float x = Mathf.Clamp((p.x + StreetPlan.Limit) / SnowRoadNetwork.Texel - .5f, 0, PathSize - 1);
            float z = Mathf.Clamp((p.y + StreetPlan.Limit) / SnowRoadNetwork.Texel - .5f, 0, PathSize - 1);
            int u = Mathf.Min((int)x, PathSize - 2), v = Mathf.Min((int)z, PathSize - 2);
            int k = v * PathSize + u;
            var a = PathPixels[k]; var b = PathPixels[k+1];
            var c = PathPixels[k+PathSize]; var d = PathPixels[k+PathSize+1];
            if ((a.r | b.r | c.r | d.r) == 0) return 0;
            float Blend(float l, float r, float bl, float br) =>
                Mathf.Lerp(Mathf.Lerp(l,r,x-u),Mathf.Lerp(bl,br,x-u),z-v) / 255f;
            float wear = Blend(a.r,b.r,c.r,d.r);
            float profile = Blend(a.g,b.g,c.g,d.g);
            if (profile > 0 && profile < .48f)
                ridge = Fade(profile / .14f) * (1 - Fade((profile - .14f) / .34f)) * wear / profile;
            return wear;
        }

        public StreetSurface(StreetPlan plan) : this(plan.cover, plan.groundSnowCm, plan.snowReliefCm)
        {
            var traffic = new System.Text.StringBuilder();
            foreach (var item in plan.items)
            foreach (var street in item.Runs())
            {
                if (street.kind == Feature.Snow && cover == Cover.Dry) continue;
                var route = new Route(street);
                if (street.kind == Feature.Footpath) { IndexTrail(route); continue; }
                if (street.Area || street.kind == Feature.BootTrail) { routes.Add(route); continue; }
                foreach (var other in plan.items)
                {
                    if (other == street || other.Area || other.kind != street.kind) continue;
                    // Flat cuts at an inline split. Other joins use the rounded union below.
                    if (other.b == street.a && Vector2.Dot(other.Direction(1), street.Direction(0)) > .9999f)
                        route.startCut = street.Direction(0);
                    if (other.a == street.b && Vector2.Dot(other.Direction(0), street.Direction(1)) > .9999f)
                        route.endCut = other.Direction(0);
                }
                if (cover == Cover.Packed && street.kind == Feature.Road) traffic.Append(route.stamp);
                routes.Add(route);
            }
            StreetIron.Layout(plan, this);
            if (traffic.Length > 0) TrafficKey = traffic.ToString();
        }

        StreetSurface(Cover cover, int depth, int relief)
        {
            this.cover = cover;
            groundSnowCm = depth;
            snowReliefCm = relief;
        }

        // Shared world-space knots keep the same drifts when a road is moved
        // and a previously empty tile becomes part of a detailed verge.
        static float[] BuildDrifts()
        {
            var grid = new float[GridSize * GridSize];
            for (int z = 0; z < GridSize; z++)
            for (int x = 0; x < GridSize; x++)
            {
                float broad = Mathf.PerlinNoise(17.3f + x * .39f, 5.1f + z * .39f) - .5f;
                float small = Mathf.PerlinNoise(73.6f + x * .83f, 61.2f + z * .83f) - .5f;
                grid[x + z * GridSize] = Mathf.Clamp(2.75f * broad + 1.15f * small, -1, 1);
            }
            return grid;
        }

        float GroundSnow(Vector2 p)
        {
            if (!HasDrifts) return groundSnowCm * .01f;
            float u = Mathf.Clamp((p.x + StreetPlan.Limit) / CellSize, 0, GridSize - 1);
            float v = Mathf.Clamp((p.y + StreetPlan.Limit) / CellSize, 0, GridSize - 1);
            int x = Mathf.Min((int)u, GridSize - 2), z = Mathf.Min((int)v, GridSize - 2);
            int i = x + z * GridSize;
            u -= x;
            v -= z;
            // Match the diagonal of StreetMesh.Quad so props rest on the triangles.
            float offset = drifts[i] * (1 - Mathf.Max(u, v)) + drifts[i + GridSize + 1] * Mathf.Min(u, v)
                + (u > v ? drifts[i + 1] * (u - v) : drifts[i + GridSize] * (v - u));
            return (groundSnowCm + offset * snowReliefCm) * .01f;
        }

        public StreetSurface Tile(Vector2 centre, float radius, out string key, out bool dense)
        {
            var tile = new StreetSurface(cover, groundSnowCm, snowReliefCm);
            var signature = new System.Text.StringBuilder().Append((int)cover);
            if (cover != Cover.Dry) signature.Append('/').Append(groundSnowCm).Append('/').Append(snowReliefCm);
            foreach (var route in routes)
            {
                if (!route.Near(centre, radius)) continue;
                tile.routes.Add(route);
                signature.Append(route.stamp).Append(route.startCut.ToString("R")).Append(route.endCut.ToString("R"));
            }
            foreach (var trail in trails)
            {
                if (!trail.Near(centre, radius)) continue;
                tile.PathPixels = PathPixels;
                signature.Append(trail.stamp);
            }
            foreach (var part in iron)
            {
                if ((part.centre-centre).sqrMagnitude > (radius+1.2f)*(radius+1.2f)) continue;
                tile.iron.Add(part);
                // A junction on a neighbouring tile may suppress an automatic inlet.
                signature.Append(part.centre.ToString("R")).Append(part.axis.ToString("R")).Append(part.anchor.grate).Append(part.anchor.open);
            }
            dense = tile.routes.Count != 0 || tile.PathPixels != null;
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
            float clearance = 1000, passage = 0;
            float roadArea = 1000, areaWear = 0, walkArea = 1000, foundation = 0;
            float wear = 0, pathWear = 0, tracks = 0;
            float freeApproach = 0, freeLine = 1000, freeWidth = 0, freeHeight = 0, freeWear = 0;
            Vector2 direction = default, nextDirection = default, outward = default;
            bool straightRoad = false;
            float freeLoss = 0;
            float snowChange = 0, bootProfile = 0, bootWidth = 0;
            Verge side = default, nextSide = default;
            foreach (var route in routes)
            {
                if (!route.Project(p, out float distance, out float lateral, out var axis)) continue;
                var s = route.street;
                float half = s.width * .5f;
                if (s.kind == Feature.BootTrail)
                {
                    // A narrow stroke can be smaller than one texel of the legacy trail map.
                    // Project onto the stroke itself and carry the profile on the snow mesh.
                    float fringe = Mathf.Clamp(half * .7f, .10f, .26f);
                    float marginToEdge = half - distance;
                    if (marginToEdge < -fringe - .025f) continue;
                    float scuff = Mathf.PerlinNoise(p.x * 2.7f + 16, p.y * 2.7f + 41) - .5f;
                    float profile = Mathf.Clamp01(.5f + marginToEdge / (2 * fringe) + scuff * .10f);
                    if (profile > bootProfile || (profile == bootProfile && s.width > bootWidth))
                    {
                        bootProfile = profile;
                        bootWidth = s.width;
                    }
                    continue;
                }
                if (s.kind == Feature.Snow)
                {
                    // Project once onto the nearest segment of each stroke. A
                    // loop or a slow drag must not pile up overlapping dabs.
                    float brushWeight = Fade((half - distance) / (half - s.CoreRadius));
                    float amount = Mathf.Abs(s.height);
                    if (s.roughness > 0)
                    {
                        float rolls = Mathf.PerlinNoise(p.x * 1.13f + 32, p.y * 1.13f + 73);
                        float clumps = Mathf.PerlinNoise(p.x * 3.41f + 17, p.y * 3.41f + 49);
                        float variation = Mathf.Clamp(2.6f * (rolls - .5f) + 1.2f * (clumps - .5f), -1, 1);
                        amount = Mathf.Max(0, amount + variation * s.roughness);
                    }
                    snowChange += brushWeight * Mathf.Sign(s.height) * amount;
                    continue;
                }
                if (s.Area)
                {
                    // Negative inside, for either a filled outline or a swept round brush.
                    float boundary = distance - s.Reach;
                    clearance = Mathf.Min(clearance, boundary);
                    if (s.kind == Feature.Road)
                    {
                        if (boundary < roadArea) { roadArea = boundary; areaWear = s.wear; }
                    }
                    else
                    {
                        walkArea = Mathf.Min(walkArea, boundary);
                        passage = Mathf.Max(passage, Fade((.32f - boundary) / .36f));
                        float erosion = boundary > -.27f && boundary < .05f && cover != Cover.Fresh ? Erosion(p, s.wear) : 0;
                        float fill = Fade(.5f - (boundary + erosion) * 10);
                        foundation = Mathf.Max(foundation, s.height * Fade((.35f - boundary) / .35f));
                        if (fill > path) { path = fill; pathWear = s.wear; }
                    }
                    continue;
                }
                if (s.kind != Feature.Road)
                {
                    clearance = Mathf.Min(clearance, distance - half);
                    float mask = Band(distance, half);
                    if (s.kind == Feature.Path)
                    {
                        passage = Mathf.Max(passage, Fade((half + .32f - distance) / .36f));
                        if (mask <= 0) continue;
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
                        bool straight = !s.curved && Vector2.Dot(p - s.a, axis) > 1f && Vector2.Dot(s.b - p, axis) > 1f;
                        float missing = distance < half + 1.5f
                            ? StreetDamage.KerbLoss(p - new Vector2(axis.y, -axis.x) * lateral, s.wear, straight) : 0;
                        freeApproach = Mathf.Max(freeApproach, s.height * (1 - missing) - KerbGrade * Mathf.Max(0, distance - half));
                        if (distance < Mathf.Abs(freeLine) && distance * distance - lateral * lateral < .0025f)
                        {
                            freeLine = lateral;
                            freeWidth = s.width;
                            freeHeight = s.height;
                            freeWear = straight ? .72f * s.wear : s.wear;
                            freeLoss = missing;
                        }
                        if (missing > 0) mask = 0;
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
                // Keep the compressible ploughed ridge separate from the solid ground.
                float vergeWidth = verge.Width;
                if (vergeWidth == 0 && verge.banks) vergeWidth = .65f;
                clearance = Mathf.Min(clearance, d - vergeWidth);
                if (d < edge)
                {
                    second = edge;
                    nextDirection = direction;
                    nextSide = side;
                    edge = d;
                    side = verge;
                    straightRoad = !s.curved && distance <= Mathf.Abs(lateral) + .0001f;
                    direction = axis;
                    outward = new Vector2(axis.y, -axis.x) * Mathf.Sign(lateral);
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
            // Keep the original verge on either side of a parking entrance.
            // Only the road line owns a street profile and tyre lanes.
            float streetEdge = edge;
            if (roadArea < edge) wear = areaWear;
            // Join surfaces that touch opposite faces of the old 20 cm stone.
            if (roadArea < .32f && edge < .32f)
            {
                float bridge = Mathf.Max(roadArea + edge - .26f, Mathf.Max(edge, roadArea) - .32f);
                roadArea = Mathf.Min(roadArea, bridge);
            }
            float outside = Fade(Mathf.Min(edge, roadArea) * 10 + .5f);
            float road = 1 - outside;
            float lip = Mathf.Lerp(side.Lip, nextSide.Lip, weight);
            float strip = Mathf.Lerp(side.grass ? side.strip : 0, nextSide.grass ? nextSide.strip : 0, weight);
            float width = Mathf.Lerp(side.pavement ? side.walk : 0, nextSide.pavement ? nextSide.walk : 0, weight);
            float total = Mathf.Lerp(side.Width, nextSide.Width, weight);
            float across = edge - lip - strip;
            float border = Mathf.Min(across, width - across);
            float lowered = side.kerb && side.lowered ? 1 : ramp;
            float innerLine = edge - lip * .5f, outerLine = edge - total + .1f;
            // Keep the rounded intersection and end caps as weathered as before.
            bool straightKerb = straightRoad && blend == 0;
            float kerbWear = wear * (1 - lowered);
            float innerLoss = lip > 0 && Mathf.Abs(innerLine) < 1.6f
                ? StreetDamage.KerbLoss(p - outward * innerLine, kerbWear, straightKerb) : 0;
            float outerLoss = side.edging && Mathf.Abs(outerLine) < .8f
                ? StreetDamage.KerbLoss(p - outward * outerLine, kerbWear, straightKerb) : 0;
            if (side.edging) outerLoss = Mathf.Max(outerLoss, passage);
            if (roadArea < .3f)
            {
                float cut = Fade((.3f - roadArea) / .3f);
                innerLoss = Mathf.Max(innerLoss, cut);
                outerLoss = Mathf.Max(outerLoss, cut);
            }
            if (Mathf.Min(roadArea, walkArea) < .15f)
            {
                standalone = standaloneHeight = freeWidth = freeApproach = 0;
                freeLine = 1000;
            }
            float loss = 0;
            if (width > 0 && border > -.35f && border < .27f && cover != Cover.Fresh)
            {
                bool protectedEdge = across < width * .5f ? strip == 0 && innerLoss == 0 : side.edging && outerLoss == 0;
                loss = Erosion(p, wear);
                if (protectedEdge) loss = Mathf.Max(0, loss - .085f) * .62f;
            }
            float walk = width > 0 ? Fade((border - loss) * 10 + .5f) : 0;
            float inner = lip > 0 && roadArea >= .3f ? Band(innerLine, lip * .5f) : 0;
            float outer = side.edging && outerLoss == 0 ? Band(outerLine, .1f) : 0;
            float kerb = Mathf.Max(inner, outer);
            float rise = Mathf.Lerp(side.kerb ? side.height : 0, nextSide.kerb ? nextSide.height : 0, weight);
            // Hide the slope of the foundation inside the stone, leaving its front face exposed.
            float support = Fade((edge - lip * .42f) * 10 + .5f);
            if (innerLoss > 0) support = Mathf.Lerp(support, Fade((edge - loss) * 4), innerLoss);
            float retreat = across > width * .5f && !side.edging ? loss * Fade((.27f - border) * 5) : 0;
            float plateau = Fade((total + .35f - edge - retreat) / .35f) * support;
            float level = Mathf.Lerp(rise, Mathf.Min(.015f, rise), lowered);
            float baseLevel = level * plateau;
            // Extend the raised foundation through the junction. A paved spur
            // returns gently to ground level beyond the outer edge of the walk.
            if (path > 0 && side.pavement && edge > 0)
            {
                float approach = Mathf.Max(0, level - .1f * Mathf.Max(0, edge - total));
                baseLevel = Mathf.Max(baseLevel, approach * support * path);
            }
            if (walkArea < .35f)
            {
                // Carry the slab across the external edging. Keep the street-side
                // stone and blend down into lowered crossings and existing walks.
                float join = side.pavement ? Fade((edge - total) / 1.5f) : 1;
                float slab = Mathf.Lerp(level * support, foundation, join);
                baseLevel = Mathf.Max(baseLevel, slab * Fade((.35f - walkArea) / .35f) * outside);
                if (side.pavement && across >= width * .5f)
                {
                    float bridge = Fade((.35f - walkArea) / .13f) * Fade((total + .18f - edge) / .18f);
                    walk = Mathf.Max(walk, bridge);
                }
            }
            float edgingHeight = .04f * (1 - lowered);
            float paved = Mathf.Max(walk, path * outside);
            if (roadArea < .5f)
            {
                baseLevel *= Fade(roadArea / .5f);
                paved *= outside;
            }
            edge = Mathf.Min(edge, roadArea);
            float grass = strip > 0 ? Band(edge - lip - strip * .5f, strip * .5f) * (1 - paved) * outside : 0;
            float openGround = outside * (1 - Mathf.Max(paved, Mathf.Max(kerb, standalone)));
            float paint = TrailAt(p, out float ridge);
            float boots = Fade((bootProfile - .34f) / .60f);
            float trail = Mathf.Max(paint, boots) * (1 - Mathf.Max(road, Mathf.Max(kerb, standalone)));
            float compression = cover == Cover.Dry ? 0 : Fade(paint * 1.16f) * openGround;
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
            const float transition = 1.35f;
            float depth = 0, snow = 0, cap = 0, relief = 1, bank = 0, fieldBlend = 0;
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
                float freeGuard = (1 - freeLoss) * (1 - Fade((Mathf.Abs(freeLine) - freeWidth * .5f - .06f) / .43f));
                float stone = Mathf.Max(Fade(lip / .12f), freeGuard);
                float guard = Mathf.Max(stone * (1 - Fade((edge - lip) / .28f)), freeGuard);
                if (side.edging) guard = Mathf.Max(guard, 1 - Fade((Mathf.Abs(edge - total + .1f) - .1f) / .25f));
                depth = Mathf.Lerp(roadSnow, Mathf.Lerp(.135f, walkSnow, margin), roadside);
                depth = Mathf.Lerp(depth, Mathf.Lerp(roadSnow, walkSnow, outside), guard);
                if (clearance > 0)
                {
                    fieldBlend = Fade(clearance / transition);
                    depth = Mathf.Lerp(depth, GroundSnow(p) - baseLevel, fieldBlend);
                }
                snow = Mathf.Lerp(fresh ? 1 : cleared ? 0 : .91f - tracks * .14f,
                    1 - margin * (cleared ? .65f : 0), outside);

                if (side.banks && streetEdge > -.65f && streetEdge < 2.1f && roadArea > 0)
                {
                    // Leave a little plough debris at the foot of a stone. A full bank
                    // belongs on open ground, away from paths and driveway cuts.
                    float lumps = Mathf.PerlinNoise(p.x * 3.9f + 9, p.y * 3.9f + 7);
                    float fringe = Fade(1 - Mathf.Abs(streetEdge + .045f) / .204f) * Fade(roadArea / .4f);
                    depth += stone * fringe * (.007f + .063f * Fade((lumps - .22f) * 1.7f)) * (1 - lowered);
                    float open = (1 - stone) * (1 - ramp) * (1 - paved) * Fade(roadArea / .6f);
                    if (open > 0)
                    {
                        float layer = SnowRoadNetwork.BankLayer(p.x, p.y, streetEdge + .23f);
                        float pile = .21f * layer;
                        // Keep the foot inside the road irregular but continuous.
                        float toe = .18f * Fade((streetEdge + .55f) / .48f) * Fade((.45f - streetEdge) / .45f);
                        bank = Mathf.Max(0, Mathf.Max(pile, toe) - depth) * open * Fade((1.68f - streetEdge) / .82f);
                    }
                    snow = Mathf.Max(snow, Mathf.Max(fringe * stone, Fade(bank * 9)) * (1 - lowered));
                }
            }
            if (bootProfile > 0 && openGround > 0 && depth > .045f)
            {
                // Keep the loose shoulders low and let the width limit the cut even
                // in deep snow. At crossings only the stronger depression wins.
                float crest = Fade(bootProfile / .24f) * Fade((.5f - bootProfile) / .26f);
                float churn = Mathf.PerlinNoise(p.x * 4.7f + 32, p.y * 4.7f + 17);
                float cut = Mathf.Min(.14f, bootWidth * .14f) * (.8f + .4f * churn);
                float displaced = Mathf.Min(cut, (depth - .042f) * .68f);
                bank += displaced * crest * (.19f + .22f * churn) * openGround;
                compression = Mathf.Max(compression, boots * openGround * displaced / (depth - .042f));
            }
            if (compression > 0)
            {
                fieldBlend = 0;
                bank *= 1 - compression;
                baseLevel += Mathf.Max(0, depth - .15f) * .26f * compression;
                depth = Mathf.Lerp(depth, Mathf.Min(depth, .042f), compression);
                if (ridge > 0) depth += Mathf.Min(depth, .3f) * ridge * openGround *
                    (.025f + .24f * Mathf.PerlinNoise(p.x * 3, p.y * 3));
            }
            if (snowChange != 0)
            {
                // Remove loose bank snow first. Preserve the asphalt underneath,
                // and let the ordinary wheel/foot support logic pack fresh piles.
                float before = depth + bank;
                float after = Mathf.Clamp(before + snowChange, 0, Mathf.Max(.8f, before));
                bank = Mathf.Min(bank, after);
                depth = after - bank;
                if (after > before) snow = Mathf.Lerp(snow, 1, Fade((after - before) / .035f));
                else snow *= Fade(after / Mathf.Max(.001f, Mathf.Min(.04f, before)));
            }
            // Seat castings in sound asphalt. Both the wheel surface and the
            // deformable snow layer follow the same thawed patch.
            if (road > .5f || paved > .5f)
            foreach (var part in iron)
            {
                if (part.anchor.grate ? road <= .5f : paved <= .5f) continue;
                Vector2 delta = p - part.centre;
                float d2 = delta.sqrMagnitude;
                if (d2 > 1.21f) continue;
                float clear;
                if (part.anchor.grate)
                {
                    if (d2 > .49f) continue;
                    float acrossSlot = Mathf.Max(0, Mathf.Abs(Vector2.Dot(delta, part.Right)) - .20f);
                    float alongSlot = Mathf.Max(0, Mathf.Abs(Vector2.Dot(delta, part.axis)) - .31f);
                    float distance = Mathf.Sqrt(acrossSlot * acrossSlot + alongSlot * alongSlot);
                    float noise = Mathf.PerlinNoise(p.x * 6 + 27, p.y * 6 + 2);
                    clear = Fade((.19f + .13f * noise - distance) / .14f);
                }
                else
                {
                    float noise = Mathf.PerlinNoise(p.x * 3 + 8, p.y * 3 + 16);
                    clear = Fade((.85f + .22f * noise - Mathf.Sqrt(d2)) / .33f);
                    if (part.anchor.open)
                        clear = Mathf.Max(clear, Fade((.60f + .06f * noise - Vector2.Distance(p, part.Lid)) / .15f));
                }
                if (clear <= 0) continue;
                uneven *= 1-clear;
                repair *= 1-clear;
                chip *= 1-clear;
                ripple *= 1-clear;
                bank *= 1-clear;
                snow *= 1-clear;
                depth *= 1-clear;
                if (!part.anchor.grate && cover != Cover.Dry)
                    tracks = Mathf.Lerp(tracks, -.4f, clear);
            }
            float freeScale = 1 - ramp * .9f;
            // Keep the original 5 cm shader mask. Deepen the shared render and
            // wheel surface most at the bottom, leaving small chips nearly intact.
            float hole = chip * 20;
            float depression = chip * (1 + .35f * hole);
            float bed = baseLevel + depth + (ripple + uneven) * (1 - snow) - depression * relief + .012f * paved;
            float raised = standaloneHeight * freeScale + edgingHeight * outer;
            float crown = level + .018f * (1 - lowered);
            var caps = new Vector3(cap * (1 - lowered), cap * (1 - lowered), cap * (1 - ramp));
            // WheelCollider samples vertically at the axle. Give it a continuous
            // approach to the stone crown instead of the vertical decorative faces.
            // Wheels and boots rest on the compacted base, even in untouched
            // powder. Keep pavement, potholes and the kerb approach solid.
            float drive = bed - (depth - DeformableSnow.PackedSupport(depth));
            float ground = drive;
            if (lip > 0 && roadArea > 0)
            {
                float distance = Mathf.Max(0, Mathf.Max(-streetEdge, streetEdge - lip));
                drive = Mathf.Max(drive, Mathf.Lerp(crown + caps.x, level, innerLoss) - KerbGrade * distance);
                drive = Mathf.Max(drive, level - KerbGrade * Mathf.Abs(streetEdge - total));
            }
            // A cut through the edging removes its wheel ramp as well as the visible stone.
            if (side.edging && roadArea > 0 && passage == 0)
                drive = Mathf.Max(drive, level + (edgingHeight + caps.y + .012f) * (1 - outerLoss) - KerbGrade * Mathf.Abs(outerLine));
            if (freeApproach > 0)
                drive = Mathf.Max(drive, baseLevel + freeApproach * freeScale + caps.z * (1 - freeLoss));
            if (roadArea < .5f) drive = Mathf.Lerp(ground, drive, Fade(roadArea / .5f));
            bed += bank;
            float height = bed + raised;
            if (inner > 0 && innerLoss == 0) height = Mathf.Max(height, inner * (crown + caps.x));
            if (cap > 0 && (standalone > 0 || outer > 0))
                height = Mathf.Max(bed, baseLevel + raised + standalone * caps.z + outer * (caps.y + .012f));
            return new SurfacePoint
            {
                height = height, drive = drive, bank = bank, kerbApproach = drive > ground,
                snowDepth = depth + bank, shapedSnow = snowChange != 0,
                fieldBlend = bank > 0 ? 0 : fieldBlend,
                bed = bed - inner * Mathf.Min(.055f, level * .4f) * wear * (1 - innerLoss),
                caps = caps,
                kerbWear = straightKerb ? kerbWear * .72f : kerbWear,
                freeWear = freeWear * (1 - ramp),
                lines = new Vector3(innerLine, outerLine, freeLine),
                widths = new Vector3(innerLoss > 0 ? 0 : lip, side.edging && outerLoss == 0 ? .2f : 0,
                    freeLoss > 0 ? 0 : freeWidth),
                crowns = new Vector3(crown, level + edgingHeight + .012f, baseLevel + freeHeight * freeScale),
                shoulder = road * Fade(1 + edge * 2.3f),
                asphalt = road, grass = grass, pavement = paved, kerb = Mathf.Max(standalone, kerb),
                wear = road > 0 ? wear : paved > 0 ? walkWear : 0,
                hole = hole, repair = repair, snow = snow, tracks = tracks, trail = trail, bootProfile = bootProfile
            };
        }
    }
}
