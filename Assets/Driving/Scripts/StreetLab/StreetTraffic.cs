using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Driving.Streets
{
    // Previous traffic is baked once per plan change. Player wheel contacts
    // continue to stamp the separate live texture in StreetGround.
    internal static class StreetTraffic
    {
        // Distances along the centreline let us cut back the last few metres
        // even on a quadratic street whose parameter is not uniform in distance.
        internal sealed class Road
        {
            public readonly Street street;
            public readonly Vector2[] points;
            public readonly float[] metres;
            public float Length => metres[^1];
            public float start, end;
            public bool TwoWay => street.TrafficLanes > 1;
            public int LanesPerDirection => Mathf.Max(1, street.TrafficLanes / 2);

            public Road(Street street)
            {
                this.street = street;
                int n = street.curved ? 64 : 1;
                points = new Vector2[n + 1];
                metres = new float[n + 1];
                points[0] = street.a;
                for (int i = 1; i <= n; i++)
                {
                    points[i] = street.At((float)i / n);
                    metres[i] = metres[i-1] + Vector2.Distance(points[i-1], points[i]);
                }
                end = Length;
            }

            public float DistanceAt(float t)
            {
                float u = Mathf.Clamp01(t) * (metres.Length - 1);
                int i = Mathf.Min((int)u, metres.Length - 2);
                return Mathf.Lerp(metres[i], metres[i + 1], u - i);
            }

            public float Parameter(float distance)
            {
                if (!street.curved) return Mathf.Clamp01(distance / Length);
                int i = System.Array.BinarySearch(metres, distance);
                if (i >= 0) return (float)i / (metres.Length - 1);
                i = Mathf.Clamp(~i, 1, metres.Length - 1);
                return (i - 1 + Mathf.InverseLerp(metres[i-1], metres[i], distance)) / (metres.Length - 1);
            }
        }

        readonly struct Arm
        {
            public readonly Road road;
            public readonly float distance;
            public readonly int outward;

            public bool Through => outward > 0 ? road.start == 0 : road.end == road.Length;

            public Arm(Road road, float distance, int outward)
            {
                this.road = road;
                this.distance = distance;
                this.outward = outward;
            }
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        static Vector2 Right(Vector2 v) => new(v.y, -v.x);

        // A road ending at the edge of the crossing still meets the other
        // centreline. Extend only the first/last segment, never an interior bend.
        internal static IEnumerable<(float da, float db, float sine, float gap)> Intersections(Road a, Road b)
        {
            for (int i = 1; i < a.points.Length; i++)
            for (int j = 1; j < b.points.Length; j++)
            {
                Vector2 p = a.points[i-1], q = b.points[j-1];
                Vector2 u = a.points[i] - p, v = b.points[j] - q;
                float det = Cross(u, v);
                if (Mathf.Abs(det) < .00001f) continue;
                float s = Cross(q-p, v) / det, t = Cross(q-p, u) / det;
                if ((i > 1 && s < 0) || (i < a.points.Length-1 && s >= 1) ||
                    (j > 1 && t < 0) || (j < b.points.Length-1 && t >= 1)) continue;
                float da = a.metres[i-1] + s * u.magnitude, db = b.metres[j-1] + t * v.magnitude;
                // StreetSurface gives each end a round cap. Two centre lines
                // can stop short of the crossing while their asphalt overlaps.
                float sine = Mathf.Abs(det) / (u.magnitude * v.magnitude);
                if (sine < .25f) continue;
                float gapA = Mathf.Max(-da, da - a.Length);
                float gapB = Mathf.Max(-db, db - b.Length);
                if (gapA > 0 || gapB > 0)
                {
                    // Reserve a tyre pair's clearance. Do not bridge separated
                    // roads or a sliver of contact between the two verges.
                    float reach = (a.street.width + b.street.width) * .5f - 1f;
                    if (Mathf.Max(gapA, gapB) * sine > reach) continue;
                    // The projection onto an almost parallel continuation can
                    // lie far outside the intersection even when its gap is small.
                    if (Mathf.Max(gapA, gapB) > a.street.width + b.street.width) continue;
                    if (gapA > 0 && gapB > 0)
                    {
                        var tipA = da < 0 ? a.street.a : a.street.b;
                        var tipB = db < 0 ? b.street.a : b.street.b;
                        if ((tipA - tipB).sqrMagnitude > reach * reach) continue;
                    }
                }

                yield return (da, db, sine, Mathf.Max(gapA, gapB));
            }
        }

        static void Connect(Road a, Road b, List<(Arm, Arm)> turns)
        {
            foreach (var (da, db, _, gap) in Intersections(a, b))
            {
                float radius = Mathf.Clamp((a.street.width + b.street.width) * .48f, 4.5f, 9);
                if (a.street.Lanes > 2 || b.street.Lanes > 2)
                    radius = Mathf.Max(radius, Mathf.Max(a.street.width, b.street.width) * .5f + 3);
                radius = Mathf.Max(radius, gap + 1.5f);
                var armsA = Approaches(a, da, b.street.width * .5f, radius);
                var armsB = Approaches(b, db, a.street.width * .5f, radius);
                foreach (var from in armsA)
                foreach (var to in armsB)
                    turns.Add((from, to));
            }
        }

        static List<Arm> Approaches(Road road, float at, float halfWidth, float radius)
        {
            var arms = new List<Arm>(2);
            bool start = at <= halfWidth && at <= road.Length - at;
            bool end = !start && road.Length - at <= halfWidth;
            if (!start)
            {
                float cut = Mathf.Max(at - radius, end ? road.Length * .55f : 0);
                if (end) road.end = Mathf.Min(road.end, cut);
                arms.Add(new Arm(road, cut, -1));
            }
            if (!end)
            {
                float cut = Mathf.Min(at + radius, start ? road.Length * .45f : road.Length);
                if (start) road.start = Mathf.Max(road.start, cut);
                arms.Add(new Arm(road, cut, 1));
            }
            return arms;
        }

        // A split through road can be drawn as two opposite arms of a T.
        static bool Continues(Street s, bool start, List<Road> roads)
        {
            Vector2 p = start ? s.a : s.b;
            Vector2 incoming = start ? -s.Direction(0) : s.Direction(1);
            foreach (var road in roads)
            {
                var other = road.street;
                if (s == other) continue;
                if ((p-other.a).sqrMagnitude < .09f && Vector2.Dot(incoming, other.Direction(0)) > .97f ||
                    (p-other.b).sqrMagnitude < .09f && Vector2.Dot(incoming, -other.Direction(1)) > .97f)
                    return true;
            }
            return false;
        }

        // Use exactly the same wandering wheel pairs at both ends of a turn
        // as on the straight. A single-lane road shares its tracks both ways.
        readonly struct Pass
        {
            public readonly Vector2 centre, direction;
            public readonly float gauge, strength;

            public Pass(Road road, float t, int travel, int laneIndex, int index)
            {
                Vector2 p = road.street.At(t);
                direction = road.street.Direction(t) * travel;
                int laneSign = road.TwoWay ? travel : 1;
                if (travel != laneSign) index = 5 - index;
                float lane = road.street.LaneOffset(laneIndex);
                int seed = (laneSign > 0 ? 21 : 45) + laneIndex * 17;
                float phase = seed + index * 31;
                gauge = .64f + .025f * ((seed + index * 3) % 7);
                float room = Mathf.Max(0, road.street.width * .5f / road.street.TrafficLanes - gauge - .16f);
                float drift = (index - 2.5f) * .38f + SnowRoadNetwork.TrafficWander(p, phase);
                centre = p + Right(direction) * (travel * laneSign * (lane + Mathf.Clamp(drift, -room, room)));
                strength = (.99f - .085f * ((index * 5) % 6))
                    * (.31f + .85f * Mathf.PerlinNoise(p.x * .53f + phase, p.y * .53f + 9));
            }
        }

        public static Texture2D Bake(StreetPlan plan, bool keepReadable = false)
            => Bake(plan, out _, keepReadable);

        public static Texture2D Bake(StreetPlan plan, out float coverage, bool keepReadable = false)
        {
            var bake = Rasterize(plan.items, SystemInfo.maxTextureSize);
            coverage = bake.span;
            return bake.Upload(keepReadable);
        }

        // A wide map can be mostly empty. Keep only touched blocks on the worker
        // and create the Unity texture on the main thread once the roads are ready.
        internal sealed class Tracks
        {
            const int Side = 128;
            readonly int size, columns;
            readonly byte[][] blocks;
            internal readonly float span;

            internal Tracks(int size, float span)
            {
                this.size = size;
                this.span = span;
                columns = (size + Side - 1) / Side;
                blocks = new byte[columns * columns][];
            }

            internal ref byte Pixel(int x, int y)
            {
                var block = blocks[y / Side * columns + x / Side] ??= new byte[Side * Side];
                return ref block[y % Side * Side + x % Side];
            }

            // A 10 m tile spans at most 171 pixels. Align both edges to the
            // same filtering grid, leaving at least 16 guard pixels for mip 3
            // and the offset samples used to reconstruct the tyre shoulder.
            internal const int PageSize = 224;
            internal Texture2D Page(Vector2 origin, out Vector4 mapping, bool keepReadable = false)
            {
                float density = size / span;
                int Start(float v) => 16 * (Mathf.FloorToInt((v * density + size * .5f) / 16) - 1);
                int left = Start(origin.x), bottom = Start(origin.y);
                mapping = new Vector4((left - size * .5f) / density, (bottom - size * .5f) / density,
                    density / PageSize, 0);
                int x0 = Mathf.Max(0, left), y0 = Mathf.Max(0, bottom);
                int x1 = Mathf.Min(size, left + PageSize), y1 = Mathf.Min(size, bottom + PageSize);
                if (x1 <= x0 || y1 <= y0) return null;
                Texture2D page = null;
                System.Span<byte> pixels = default;
                for (int by = y0 / Side; by * Side < y1; by++)
                for (int bx = x0 / Side; bx * Side < x1; bx++)
                {
                    var src = blocks[by * columns + bx];
                    if (src == null) continue;
                    if (!page)
                    {
                        page = new Texture2D(PageSize, PageSize, TextureFormat.R8, true, true)
                            { name = "Packed traffic tile", wrapMode = TextureWrapMode.Clamp };
                        pixels = page.GetPixelData<byte>(0).AsSpan();
                        pixels.Clear();
                    }
                    int x = Mathf.Max(x0, bx * Side);
                    int width = Mathf.Min(x1, (bx + 1) * Side) - x;
                    int end = Mathf.Min(y1, (by + 1) * Side);
                    for (int y = Mathf.Max(y0, by * Side); y < end; y++)
                        new System.ReadOnlySpan<byte>(src, y % Side * Side + x % Side, width)
                            .CopyTo(pixels.Slice((y - bottom) * PageSize + x - left, width));
                }
                if (page) page.Apply(true, !keepReadable);
                return page;
            }

            internal Texture2D Upload(bool keepReadable = false)
            {
                var map = new Texture2D(size, size, TextureFormat.R8, true, true)
                    { name = "Packed traffic", wrapMode = TextureWrapMode.Clamp };
                var pixels = map.GetRawTextureData<byte>().AsSpan().Slice(0, size * size);
                pixels.Clear();
                for (int i = 0; i < blocks.Length; i++)
                {
                    if (blocks[i] == null) continue;
                    int x = i % columns * Side, y = i / columns * Side;
                    int width = Mathf.Min(Side, size - x);
                    for (int row = 0; row < Side && y + row < size; row++)
                        new System.ReadOnlySpan<byte>(blocks[i], row * Side, width).CopyTo(pixels.Slice((y + row) * size + x));
                }
                map.Apply(true, !keepReadable);
                return map;
            }
        }

        internal static Task<Tracks> PrepareAsync(StreetPlan plan, bool tiled = false)
        {
            int limit = tiled ? int.MaxValue : SystemInfo.maxTextureSize;
            var roads = new List<Street>();
            foreach (var street in plan.items)
                if (!street.Area && street.kind == Feature.Road) roads.Add(street.CopyProfile());
            return Task.Run(() => Rasterize(roads, limit));
        }

        static Tracks Rasterize(List<Street> items, int limit)
        {
            // Keep the original 120 m courtyard sampling density as roads expand.
            // Leave a blank margin for turns, wheel offsets and filtered samples.
            var roads = new List<Road>();
            var turns = new List<(Arm, Arm)>();
            float radius = 60f;
            foreach (var street in items)
            {
                if (street.Area || street.kind != Feature.Road) continue;
                var road = new Road(street);
                roads.Add(road);
                float margin = street.width * .5f + 6f;
                foreach (var point in road.points)
                    radius = Mathf.Max(radius, Mathf.Max(Mathf.Abs(point.x), Mathf.Abs(point.y)) + margin);
            }
            float span = Mathf.Min(2f * StreetPlan.Limit, 15f * Mathf.Ceil(2f * radius / 15f));
            int size = Mathf.Min(limit, Mathf.CeilToInt(span * 2048f / 120f));
            var tracks = new Tracks(size, span);
            float scale = size / span;
            for (int i = 0; i < roads.Count; i++)
            for (int j = 0; j < i; j++)
                Connect(roads[i], roads[j], turns);

            foreach (var road in roads)
            {
                if (road.start > 0 && Continues(road.street, true, roads)) road.start = 0;
                if (road.end < road.Length && Continues(road.street, false, roads)) road.end = road.Length;
                int steps = Mathf.Max(1, Mathf.CeilToInt((road.end - road.start) * 16));
                for (int k = 0; k <= steps; k++)
                {
                    float along = Mathf.Lerp(road.start, road.end, (float)k / steps);
                    float t = road.Parameter(along);
                    for (int lane = 0; lane < road.LanesPerDirection; lane++)
                    for (int pass = 0; pass < 6; pass++)
                    {
                        Pair(new Pass(road, t, 1, lane, pass), pass == 5 ? along : -1);
                        if (road.TwoWay) Pair(new Pass(road, t, -1, lane, pass), pass == 5 ? road.Length - along : -1);
                    }
                }
            }
            foreach (var (a, b) in turns)
            {
                Turn(a, b);
                if (a.road.TwoWay || b.road.TwoWay) Turn(b, a);
            }
            return tracks;

            void Pair(Pass pass, float along)
            {
                var offset = Right(pass.direction) * pass.gauge;
                Stamp(pass.centre - offset, pass.strength, pass.direction, along);
                Stamp(pass.centre + offset, pass.strength, pass.direction, along);
            }

            void Turn(Arm from, Arm to)
            {
                float start = from.road.Parameter(Mathf.Clamp(from.distance, from.road.start, from.road.end));
                float end = to.road.Parameter(Mathf.Clamp(to.distance, to.road.start, to.road.end));
                bool crossing = from.Through && to.Through;
                bool fork = from.Through != to.Through;
                bool rightTurn = Cross(-from.outward * from.road.street.Direction(start),
                    to.outward * to.road.street.Direction(end)) < 0;
                for (int pass = 0; pass < 6; pass++)
                {
                    // Divide the cars between exits rather than stamping a
                    // full lane of traffic onto every possible turn.
                    if (crossing && pass != 1 && pass != 4) continue;
                    // Enter right turns close to the kerb, left turns close to the middle.
                    if (fork && (pass >= 3) != rightTurn) continue;
                    var a = new Pass(from.road, start, -from.outward, rightTurn ? from.road.LanesPerDirection - 1 : 0, pass);
                    var b = new Pass(to.road, end, to.outward, rightTurn ? to.road.LanesPerDirection - 1 : 0, pass);
                    // Cubic handles follow the approach tangents. A different
                    // radius for each driver avoids six concentric rail lines.
                    float span = Vector2.Distance(a.centre, b.centre);
                    float reach = span * (.35f + .025f * ((pass * 5) % 6));
                    var p = a.centre + a.direction * reach;
                    var q = b.centre - b.direction * reach;
                    int steps = Mathf.Max(8, Mathf.CeilToInt(span * 24));
                    for (int i = 0; i <= steps; i++)
                    {
                        float t = (float)i / steps;
                        var middle = Vector2.Lerp(p, q, t);
                        var left = Vector2.Lerp(Vector2.Lerp(a.centre, p, t), middle, t);
                        var right = Vector2.Lerp(middle, Vector2.Lerp(q, b.centre, t), t);
                        var centre = Vector2.Lerp(left, right, t);
                        var offset = Right((right-left).normalized) * Mathf.Lerp(a.gauge, b.gauge, t);
                        float strength = Mathf.Lerp(a.strength, b.strength, t);
                        if (crossing) strength *= .88f;
                        Stamp(centre - offset, strength);
                        Stamp(centre + offset, strength);
                    }
                }
            }

            void Stamp(Vector2 position, float strength, Vector2 axis = default, float along = -1)
            {
                Vector2 uv = position * scale + Vector2.one * (size * .5f - .5f);
                int x = Mathf.RoundToInt(uv.x), y = Mathf.RoundToInt(uv.y);
                for (int j = Mathf.Max(0,y-3); j <= Mathf.Min(size-1,y+3); j++)
                for (int i = Mathf.Max(0,x-3); i <= Mathf.Min(size-1,x+3); i++)
                {
                    ref byte pixel = ref tracks.Pixel(i, j);
                    if (pixel >= strength * 255) continue;
                    var delta = (new Vector2(i,j) - uv) / scale;
                    float r2 = delta.sqrMagnitude;
                    if (r2 >= .18f * .18f) continue;
                    float value = strength * Mathf.SmoothStep(1,0,(Mathf.Sqrt(r2) - .065f) / .115f);
                    // The most recent pair still shows worn tread. Bake its
                    // broken ribs into the single-channel map once per edit.
                    if (along >= 0)
                    {
                        float phase = (along + Vector2.Dot(delta,axis) - .67f * Mathf.Abs(Cross(delta,axis))) / .18f;
                        float slot = Mathf.Abs(phase - Mathf.Floor(phase + .5f));
                        value *= .64f + .36f * Mathf.Clamp01(slot * 3.8f);
                    }
                    pixel = (byte)Mathf.Max(pixel, Mathf.RoundToInt(value * 255));
                }
            }
        }
    }
}
