using System;
using UnityEngine;

namespace Driving
{
    public sealed partial class MarketCrate
    {
        // CourtyardPropSnow supplies the shared snow material, rim, depth and weather.
        // Build only the exposed footprints, in the crate's local XZ plane.
        internal void BuildSnow(Func<Vector3, float, int> vertex, Action<int, int, int> triangle)
        {
            if (PileSnow && !IsPallet)
            {
                BuildPileSnow(vertex, triangle);
                return;
            }
            void Drift(Vector3 center, float width, float length, float thickness)
            {
                if (width <= .003f || length <= .003f) return;
                int nx = Mathf.Max(4, Mathf.CeilToInt(width / .019f));
                int nz = Mathf.Max(4, Mathf.CeilToInt(length / .019f));
                var strip = new int[nx + 1];
                for (int j = 0; j <= nz; j++)
                {
                    float v = j * 2f / nz - 1f;
                    int previous = 0;
                    for (int i = 0; i <= nx; i++)
                    {
                        float u = i * 2f / nx - 1f;
                        var p = center + new Vector3(u * width * .5f, 0, v * length * .5f);
                        float rim = (1 - .63f * Mathf.Pow(u, 4)) * (1 - .63f * Mathf.Pow(v, 4));
                        float noise = Mathf.PerlinNoise(13 + p.x * 17, 7 + p.z * 17);
                        int top = vertex(transform.TransformVector(p), thickness * rim * (.8f + .35f * noise));
                        int above = strip[i];
                        if (j > 0 && i > 0)
                        {
                            triangle(previous, strip[i - 1], top);
                            triangle(previous, top, above);
                        }
                        previous = above;
                        strip[i] = top;
                    }
                }
            }

            if (IsPallet)
            {
                for (int i = 0; i < 5; i++)
                {
                    var board = boards[i];
                    if (!board.gameObject.activeSelf) continue;
                    var b = board.sharedMesh.bounds;
                    var size = Vector3.Scale(b.size, board.transform.localScale);
                    var center = board.transform.localPosition + Vector3.Scale(b.center, board.transform.localScale);
                    center.y = PalletHeight;
                    Drift(center, size.x - .006f, size.z - .006f, 1f);
                }
                return;
            }

            foreach (var (post, _) in posts)
                Drift(post.localPosition + Vector3.up * post.localPosition.y, .032f, .032f, .26f);
            foreach (Transform child in transform)
                if (child.name.StartsWith("Доска дна"))
                    Drift(child.localPosition + Vector3.up * .009f, .555f, .073f, 1f);

            // A fragment is always attached at one end. As we descend each wall,
            // the part still open to the sky is therefore a single interval.
            for (int face = 0; face < 4; face++)
            {
                bool side = face >= 2;
                float right = side ? .19f : .30f;
                float left = -right;
                for (int row = Rows - 1; row >= 0 && left < right; row--)
                {
                    int slot = face * 5 + row;
                    var rail = rails[slot];
                    if (!rail.gameObject.activeSelf) continue;
                    float from = left, to = right;
                    if (rail.sharedMesh == intact[slot]) left = right;
                    else
                    {
                        int axis = side ? 1 : 0;
                        var bounds = rail.sharedMesh.bounds;
                        bool atStart = bounds.center[axis] < 0;
                        // The splinter tips at mid-height extend beyond the upper edge.
                        float tip = bounds.center[axis];
                        foreach (var point in rail.sharedMesh.vertices)
                            if (point.z > bounds.max.z - .00001f)
                                tip = atStart ? Mathf.Max(tip, point[axis]) : Mathf.Min(tip, point[axis]);
                        float end = Mathf.Clamp(tip * 100f, left, right);
                        if (atStart) to = left = end;
                        else from = right = end;
                    }
                    var center = rail.transform.localPosition + Vector3.up * .028f;
                    float span = to - from - .004f;
                    center += (side ? Vector3.back : Vector3.right) * ((from + to) * .5f);
                    Drift(center, side ? .013f : span, side ? span : .013f, .15f);
                }
            }
        }
    }
}
