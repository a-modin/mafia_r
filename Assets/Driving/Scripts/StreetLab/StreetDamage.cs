using System.Collections.Generic;
using UnityEngine;

namespace Driving.Streets
{
    // Immutable after construction. The grid only accelerates lookup: a bucket can
    // contain any number of marks, and a single mark can straddle multiple tiles.
    internal sealed class StreetDamage
    {
        const int Limit = StreetPlan.Limit, Cell = 3, Count = 2 * Limit / Cell;
        readonly List<Mark>[] buckets = new List<Mark>[Count * Count];

        enum Shape { Repair, Bowl, Slab, Seam }

        struct Mark
        {
            public Vector2 centre, axis;
            public float length, width, threshold, depth, skew;
            public Shape shape;
        }

        internal static readonly StreetDamage Potholes = new(false, 391091);
        internal static readonly StreetDamage Repairs = new(true, 71117);

        // Missing runs are intersections of the kerb centreline with scattered
        // damage zones. Keep each zone within its rotated cell so adjoining
        // tiles agree and a lookup needs only one hash. Fade the tyre support
        // over the last half metre at either end of a break.
        internal static float KerbLoss(Vector2 centre, float wear, bool straight)
        {
            if (wear <= .22f) return 0;
            const float cell = 2.6f;
            float u = (.8f * centre.x + .6f * centre.y) / cell;
            float v = (.8f * centre.y - .6f * centre.x) / cell;
            int x = Mathf.FloorToInt(u), z = Mathf.FloorToInt(v);
            uint h = unchecked((uint)(x * 73856093 ^ z * 19349663 ^ 2527));
            h ^= h >> 16;
            h *= 0x7feb352d;
            h ^= h >> 15;
            h *= 0x846ca68b;
            h ^= h >> 16;
            // Retain the same damage sites on bends, with occasional gaps on straight runs.
            float threshold = (wear - .22f) * (342 - 70 * wear);
            if (straight) threshold *= .35f;
            if ((h & 255) >= threshold) return 0;
            float radius = .78f + ((h >> 8) & 255) * .0015f;
            float shift = cell * .5f - radius;
            u = (u - x - .5f) * cell - (((h >> 16) & 255) / 127.5f - 1) * shift;
            v = (v - z - .5f) * cell - ((h >> 24) / 127.5f - 1) * shift;
            return Mathf.Clamp01((radius - Mathf.Sqrt(u*u + v*v)) * 2);
        }

        StreetDamage(bool repairs, int seed)
        {
            var random = new System.Random(seed);
            // Vary the outline without moving the existing centres or changing wear thresholds.
            var shapes = new System.Random(seed ^ 9173);
            float Roll() => (float)random.NextDouble();
            float Detail() => (float)shapes.NextDouble();
            int count = 4 * Limit * Limit / (repairs ? 7 : 24);
            for (int i = 0; i < count; i++)
            {
                float angle = Mathf.PI * Roll();
                if (repairs && Roll() < .64f) angle = Mathf.Round(angle * 2 / Mathf.PI) * Mathf.PI * .5f;
                Vector2 axis = new(Mathf.Cos(angle), Mathf.Sin(angle));
                float size = Roll();
                var mark = new Mark
                {
                    centre = new Vector2(2 * Roll() - 1, 2 * Roll() - 1) * Limit,
                    axis = axis, threshold = Roll(),
                    length = repairs ? .32f + .63f * size : .22f + 1.12f * size * size,
                    depth = repairs ? 0 : .022f + .015f * size + .013f * Roll()
                };
                mark.width = mark.length * (.32f + .61f * Roll());
                if (!repairs)
                {
                    float kind = Detail();
                    mark.skew = Detail() * 2 - 1;
                    mark.shape = kind < .32f ? Shape.Seam : kind < .65f ? Shape.Slab : Shape.Bowl;
                    if (mark.shape == Shape.Seam)
                    {
                        mark.length *= 1.45f;
                        mark.width = .14f + size * .19f;
                    }
                    else
                    {
                        mark.width = Mathf.Max(.17f, mark.width);
                        // Two adjacent collapses can eat into one another, leaving
                        // an offset second floor and an intact tongue of asphalt.
                        if (Detail() < .48f)
                        {
                            var lobe = mark;
                            lobe.centre += axis * (mark.length * .73f) +
                                new Vector2(-axis.y, axis.x) * (mark.width * mark.skew);
                            lobe.axis = new Vector2(-axis.y, axis.x);
                            lobe.length = mark.width * (1 + Detail() * .45f);
                            lobe.width = mark.length * .49f;
                            lobe.depth *= .58f + .32f * Detail();
                            lobe.shape = Shape.Bowl;
                            Add(lobe);
                        }
                    }
                }
                Add(mark);
                if (repairs || Roll() > .45f) continue;

                // Sometimes a broken seam connects several holes, sometimes small
                // satellites are separated by intact asphalt. Keep the deepest floor.
                int extras = random.Next(1, 5);
                for (int j = 0; j < extras; j++)
                {
                    var small = mark;
                    small.centre += axis * (mark.length * .55f + .55f * Roll() + .38f * j)
                        + new Vector2(-axis.y, axis.x) * (Roll() - .5f) * .84f;
                    small.length = .16f + .31f * Roll();
                    small.width = Mathf.Max(.13f, small.length * (.45f + .48f * Roll()));
                    small.shape = Detail() < .5f ? Shape.Slab : Shape.Bowl;
                    small.depth *= .52f + .43f * Roll();
                    Add(small);
                }
            }
        }

        static int Index(float x) => Mathf.Clamp(Mathf.FloorToInt((x + Limit) / Cell), 0, Count - 1);

        void Add(Mark mark)
        {
            float radius = Mathf.Max(mark.length, mark.width) * 1.7f;
            for (int z = Index(mark.centre.y - radius); z <= Index(mark.centre.y + radius); z++)
            for (int x = Index(mark.centre.x - radius); x <= Index(mark.centre.x + radius); x++)
                (buckets[z * Count + x] ??= new List<Mark>()).Add(mark);
        }

        // Returns metres for potholes, or a coverage mask for asphalt repairs.
        internal float Sample(Vector2 p, float wear)
        {
            var marks = buckets[Index(p.y) * Count + Index(p.x)];
            if (wear <= 0 || marks == null) return 0;
            float result = 0;
            foreach (var mark in marks)
            {
                if (wear < mark.threshold) continue;
                var d = p - mark.centre;
                float x = Vector2.Dot(d,mark.axis) / mark.length;
                float y = (d.y * mark.axis.x - d.x * mark.axis.y) / mark.width;
                float u = Mathf.Abs(x), v = Mathf.Abs(y);
                if (u > 1.5f || v > 1.5f) continue;
                float noise = Mathf.Clamp01(Mathf.PerlinNoise(p.x * 4.3f + 16, p.y * 4.3f + 19)) - .5f;
                if (mark.shape == Shape.Repair)
                {
                    float edge = Mathf.Max(u,v) + .12f * Mathf.Min(u,v) + .32f * noise;
                    result = Mathf.Max(result, Mathf.SmoothStep(0,1,(1.12f - edge) * 3));
                }
                else
                {
                    // A kink in a longitudinal seam, clipped corners on a
                    // delaminated slab, or an asymmetric faceted collapse.
                    float r = mark.shape switch
                    {
                        Shape.Seam => Mathf.Max(u, Mathf.Abs(y + mark.skew * (u - .37f) + noise * .62f)) + .19f * u,
                        Shape.Slab => Mathf.Max(u, v) + .28f * Mathf.Min(u, v) + mark.skew * x * y * .26f,
                        _ => Mathf.Max(Mathf.Max(u,v), .745f * (u+v)) + mark.skew * y * x * x * .43f
                    };
                    // A narrow, chipped break instead of a smooth rolled shoulder.
                    // A second, offset facet leaves a hard step down to the floor.
                    float edge = r + .34f * noise + .15f * Mathf.Abs(x + mark.skew * y) - .07f;
                    float wall = Mathf.Clamp01((.97f - edge) * 10);
                    float floor = Mathf.Clamp01((.79f - r - .23f * x * mark.skew) * 7);
                    float pit = wall * (.81f + .19f * floor - .17f * Mathf.Abs(noise));
                    result = Mathf.Max(result, mark.depth * pit);
                }
            }
            return result;
        }
    }
}
