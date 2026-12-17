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

        struct Mark
        {
            public Vector2 centre, axis;
            public float length, width, threshold, depth;
        }

        internal static readonly StreetDamage Potholes = new(false, 391091);
        internal static readonly StreetDamage Repairs = new(true, 71117);

        StreetDamage(bool repairs, int seed)
        {
            var random = new System.Random(seed);
            float Roll() => (float)random.NextDouble();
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
                    length = repairs ? .32f + .63f * size : .19f + .89f * size * size,
                    depth = repairs ? 0 : .013f + .019f * size + .018f * Roll()
                };
                mark.width = mark.length * (.32f + .61f * Roll());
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
                    small.width = small.length * (.45f + .48f * Roll());
                    small.depth *= .52f + .43f * Roll();
                    Add(small);
                }
            }
        }

        static int Index(float x) => Mathf.Clamp(Mathf.FloorToInt((x + Limit) / Cell), 0, Count - 1);

        void Add(Mark mark)
        {
            float radius = mark.length * 1.7f;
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
                float u = Mathf.Abs(Vector2.Dot(d,mark.axis)) / mark.length;
                float v = Mathf.Abs(d.y * mark.axis.x - d.x * mark.axis.y) / mark.width;
                if (u > 1.5f || v > 1.5f) continue;
                float noise = Mathf.Clamp01(Mathf.PerlinNoise(p.x * 4.3f + 16, p.y * 4.3f + 19)) - .5f;
                if (mark.depth == 0)
                {
                    float edge = Mathf.Max(u,v) + .12f * Mathf.Min(u,v) + .32f * noise;
                    result = Mathf.Max(result, Mathf.SmoothStep(0,1,(1.12f - edge) * 3));
                }
                else
                {
                    float r = Mathf.Sqrt(u*u + v*v) + .69f * noise;
                    float pit = .8f * Mathf.SmoothStep(0,1,(.94f - r) / .42f)
                        + .2f * Mathf.SmoothStep(0,1,(1.14f - r) / .91f);
                    result = Mathf.Max(result, mark.depth * pit);
                }
            }
            return result;
        }
    }
}
