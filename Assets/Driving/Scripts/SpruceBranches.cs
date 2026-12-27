using UnityEngine;
using static UnityEngine.Mathf;

namespace Driving
{
    // One mesh for all primary limbs. Each limb runs directly from the trunk to a single tip.
    internal static class SpruceBranches
    {
        internal const int Sides = 14, Segments = 20;
        internal const int Stride = Sides + 1;
        internal const int VerticesPerBranch = (Segments + 1) * Stride + 1;
        const int IndicesPerBranch = Sides * (Segments * 6 + 3);

        internal static Vector3[] Generate(Mesh mesh, float height, float diameter, int seed, int tiers, float spread)
        {
            var random = new System.Random(seed);
            float Range(float min, float max) => Lerp(min, max, (float)random.NextDouble());
            var counts = new int[tiers];
            int count = 0;
            for (int i = 0; i < tiers; i++)
            {
                counts[i] = random.Next(4, 7);
                count += counts[i];
            }

            var centers = new Vector3[count * (Segments + 1)];
            var vertices = new Vector3[count * VerticesPerBranch];
            var uv = new Vector2[vertices.Length];
            bool sameTopology = mesh.vertexCount == vertices.Length;
            var triangles = sameTopology ? null : new int[count * IndicesPerBranch];
            int branch = 0, index = 0;
            float rotation = Range(0, 2 * PI);
            float spacing = .83f / (tiers - 1);
            for (int tier = 0; tier < tiers; tier++)
            {
                float level = tier / (tiers - 1f);
                float t = .14f + level * .83f + spacing * Range(-.12f, .12f);
                rotation += Range(1.9f, 2.8f);
                float reach = height * spread * (.018f + .225f * Pow(1 - level, .8f)) * Range(.93f, 1.07f);
                for (int limb = 0; limb < counts[tier]; limb++)
                {
                    float angle = rotation + 2 * PI * (limb + Range(-.18f, .18f)) / counts[tier];
                    float attachment = t + spacing * Range(-.18f, .18f);
                    float trunkRadius = diameter * .5f * SpruceTrunk.Taper(attachment);
                    Vector3 outward = new Vector3(Cos(angle), 0, Sin(angle));
                    Vector3 side = Vector3.Cross(Vector3.up, outward);
                    Vector3 origin = SpruceTrunk.Axis(height, diameter, seed, attachment) + outward * (.67f * trunkRadius);
                    float length = reach * Range(.78f, 1.14f) + .4f * trunkRadius;
                    float radius = Min(length * .019f, trunkRadius * .25f) * Range(.82f, 1.14f);
                    float dip = Range(.27f, .55f) * (1 - .76f * level);
                    float rise = Range(-.105f, .15f) + .37f * level * level;
                    float hook = Range(.09f, .25f);
                    float clearance = Clamp01((origin.y - .068f * height) / (.30f * length));
                    float bend = Range(-.09f, .09f);
                    float offset = Range(0, 1);
                    int start = branch * VerticesPerBranch;
                    float v = offset;
                    Vector3 previous = origin;
                    for (int row = 0; row <= Segments; row++)
                    {
                        float s = row / (float)Segments;
                        // Older limbs sag, then curve up more steeply near the tip.
                        float y = rise * s - dip * s * (1 - s) + hook * (Pow(s, 5) - s * s);
                        float slope = rise - dip * (1 - 2 * s) + hook * (5 * Pow(s, 4) - 2 * s);
                        // Small changes of growth direction break up otherwise identical arcs.
                        float wave = 11 * s + angle;
                        y += .005f * (Sin(wave) - Sin(angle));
                        slope += .055f * Cos(wave);
                        y *= clearance;
                        slope *= clearance;
                        float lateral = bend * Sin(PI * s) + .008f * (Cos(wave) - Cos(angle));
                        float lateralSlope = PI * bend * Cos(PI * s) - .088f * Sin(wave);
                        Vector3 center = origin + length * (outward * s + Vector3.up * y + side * lateral);
                        Vector3 tangent = (outward + Vector3.up * slope + side * lateralSlope).normalized;
                        Vector3 up = Vector3.Cross(tangent, side).normalized;
                        Vector3 across = Vector3.Cross(tangent, up);
                        float r = radius * (1 - .82f * s + .42f * Exp(-15 * s));
                        v += Vector3.Distance(previous, center) / (2 * PI * radius);
                        centers[branch * (Segments + 1) + row] = center;
                        previous = center;
                        for (int col = 0; col <= Sides; col++)
                        {
                            float a = 2 * PI * (col % Sides) / Sides;
                            int i = start + row * Stride + col;
                            float roughness = 1 + .038f * Sin(3 * a + 8 * s + angle) + .025f * Cos(5 * a - 13 * s);
                            vertices[i] = center + (up * Cos(a) + across * Sin(a)) * (r * roughness);
                            uv[i] = new Vector2(offset + col / (float)Sides, v);
                            if (sameTopology || row == 0 || col == Sides) continue;
                            triangles[index++] = i - Stride;
                            triangles[index++] = i + 1 - Stride;
                            triangles[index++] = i;
                            triangles[index++] = i;
                            triangles[index++] = i + 1 - Stride;
                            triangles[index++] = i + 1;
                        }
                        if (row == Segments)
                            vertices[start + VerticesPerBranch - 1] = center + tangent * (.22f * radius);
                    }

                    branch++;
                    // The root ring is buried in the trunk. Close the exposed tip.
                    int tip = start + VerticesPerBranch - 1;
                    uv[tip] = new Vector2(offset + .5f, v + .04f);
                    if (sameTopology) continue;
                    for (int i = tip - Stride; i < tip - 1; i++)
                    {
                        triangles[index++] = i;
                        triangles[index++] = i + 1;
                        triangles[index++] = tip;
                    }
                }
            }

            if (!sameTopology) mesh.Clear();
            mesh.vertices = vertices;
            mesh.uv = uv;
            if (!sameTopology) mesh.triangles = triangles;
            else mesh.RecalculateBounds();
            SpruceTrunk.SmoothSeams(mesh, count, VerticesPerBranch, Segments + 1, Sides);
            // The wire viewer rebuilds its index buffer automatically when vertex count changes.
            if (sameTopology) SceneMeshView.RefreshVertices(mesh, vertices);
            return centers;
        }
    }
}
