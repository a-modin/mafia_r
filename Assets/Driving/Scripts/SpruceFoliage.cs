using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Driving
{
    // Bend thin wooden shoots away from the limb, then fan out transparent needle sprays.
    internal sealed class SpruceFoliage
    {
        const int Rows = SpruceBranches.Segments + 1;
        internal const int TwigSides = 4;
        internal const int TwigSteps = 4;
        System.Random random;
        readonly Surface twigs = new();
        readonly Surface needles = new();
        readonly List<Color32> colors = new();
        readonly Vector3[] spine = new Vector3[TwigSteps + 1];
        internal readonly SpruceSnowCaps Snow = new();

        float Range(float min, float max) => Lerp(min, max, (float)random.NextDouble());

        internal void Generate(Vector3[] limbs, float height, float diameter, int seed, float density, Mesh shoots, Mesh foliage)
        {
            twigs.Clear();
            needles.Clear();
            colors.Clear();
            Snow.Clear();
            for (int first = 0; first < limbs.Length; first += Rows)
            {
                // Each limb keeps its own variation when the sample count changes elsewhere.
                random = new System.Random((seed * 317) ^ first);
                Vector3 span = limbs[first + Rows - 1] - limbs[first];
                float length = span.magnitude;
                Vector3 side = Vector3.Cross(Vector3.up, span).normalized;
                float level = limbs[first].y / height;
                float scale = Min(height * .057f, length * .57f);
                int pairs = Max(3, RoundToInt(length / height * 64 * density));
                for (int j = 0; j < pairs * 2; j++)
                {
                    float s = .08f + .91f * (j + Range(.1f, .9f)) / (pairs * 2);
                    float sample = s * (Rows - 1);
                    int k = FloorToInt(sample);
                    Vector3 origin = Vector3.Lerp(limbs[first + k], limbs[first + k + 1], sample - k);
                    Vector3 forward = (limbs[first + k + 1] - limbs[first + k]).normalized;
                    Vector3 lateral = j % 2 == 0 ? side : -side;
                    float drop = Range(.28f, 1.36f) * (1 - .65f * level);
                    float size = scale * Range(.77f, 1.28f) * (1 - .48f * s * s);
                    // Leave the foot of the tree exposed even under a long, low bough.
                    size = Min(size, Max(0, origin.y - height * .028f) * .46f);
                    Vector3 direction = (forward * (.42f + .6f * s) + lateral * Range(.6f, 1.1f)
                        + Vector3.up * Range(-.35f, .22f)).normalized;
                    float light = (.65f + .28f * s + .12f * level) * Range(.83f, 1.08f);
                    Shoot(origin, direction, size, drop, light);
                    if (j % 2 == 0)
                    {
                        Vector3 tuft = (forward + Vector3.up * Range(.25f, .85f) + side * Range(-.6f, .6f)).normalized;
                        Spray(origin, tuft * (size * .72f), light, Range(-1.3f, 1.3f));
                    }
                }
                Vector3 tip = limbs[first + Rows - 1];
                Vector3 leader = (tip - limbs[first + Rows - 2]).normalized;
                for (int i = -1; i <= 1; i++)
                    Spray(tip - leader * (.12f * scale), (leader + side * (.4f * i)) * (.56f * scale), 1f, i * 1.1f);
                Snow.Add(limbs[first + Rows - 3], tip, tip + leader * (.31f * scale), .14f * scale, .18f);
            }

            // Upright new growth on the exposed central leader.
            for (int j = 0; j < 18; j++)
            {
                float a = j * 2.4f;
                Vector3 direction = new Vector3(Cos(a), 1 + .14f * j, Sin(a)).normalized;
                Vector3 root = SpruceTrunk.Axis(height, diameter, seed, .95f + j * .0024f);
                Spray(root, direction * (height * .014f), 1f, a);
            }
            twigs.Apply(shoots);
            needles.Apply(foliage);
            foliage.SetColors(colors);
        }

        void Shoot(Vector3 root, Vector3 direction, float size, float drop, float light)
        {
            Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;
            float radius = size * Range(.009f, .016f);
            for (int row = 0; row <= TwigSteps; row++)
            {
                float s = row / (float)TwigSteps;
                Vector3 center = root + size * (direction * (s - .19f * s * s) - Vector3.up * (.63f * drop * s * s));
                spine[row] = center;
                Vector3 axis = direction * (1 - .38f * s) - Vector3.up * (1.26f * drop * s);
                Vector3 up = Vector3.Cross(axis, right).normalized;
                for (int col = 0; col <= TwigSides; col++)
                {
                    float angle = 2 * PI * (col % TwigSides) / TwigSides;
                    Vector3 normal = right * Cos(angle) + up * Sin(angle);
                    int i = twigs.Add(center + normal * (radius * (1 - .83f * s)), normal, new Vector2(col / (float)TwigSides, 5 * s));
                    if (row > 0 && col > 0) twigs.Quad(i, TwigSides + 1);
                }
            }

            float roll = Range(-1, 1);
            // Use spatial variation instead of consuming the random stream that shapes the foliage.
            float catchment = PerlinNoise(root.x * 1.7f + root.y, root.z * 1.7f) - .16f * drop;
            bool holdsSnow = catchment > .31f;
            float onset = Clamp(.46f - .62f * catchment, .01f, .32f);
            float width = size * (.16f + .23f * catchment);
            Vector3 end = (spine[TwigSteps] - spine[TwigSteps - 1]).normalized;
            if (holdsSnow)
            {
                float lip = size * (.10f + .15f * Sin(roll * 6));
                Snow.Add(root, spine[2] + end * (.4f * lip), spine[4] + end * lip, width, onset);
            }
            for (int row = 0; row < TwigSteps; row++)
            {
                Vector3 axis = (spine[row + 1] - spine[row]).normalized;
                float sign = row % 2 == 0 ? 1 : -1;
                Vector3 fan = (axis + right * sign * Range(.38f, .92f)).normalized;
                Vector3 spray = fan * (size * Range(.48f, .74f));
                Spray(spine[row], spray, light, roll + sign * .7f);
                if (holdsSnow && row >= 2)
                {
                    float buildup = PerlinNoise(spine[row].x * 4, spine[row].z * 4);
                    if (buildup > .34f)
                    {
                        Vector3 fringe = spray * (.35f + .68f * buildup);
                        Snow.Add(spine[row], spine[row] + fringe * .45f + Vector3.up * (.16f * width),
                            spine[row] + fringe, width * (.27f + .44f * buildup), onset + .13f);
                    }
                }
            }
            Spray(spine[TwigSteps - 1], end * (size * .59f), light * 1.08f, roll);
            Spray(spine[TwigSteps - 1], end * (size * .53f), light, roll + 1.57f);
        }

        void Spray(Vector3 origin, Vector3 delta, float brightness, float roll)
        {
            Vector3 axis = delta.normalized;
            Vector3 side = Vector3.Cross(axis, Vector3.up).normalized;
            Vector3 up = Vector3.Cross(side, axis);
            Vector3 width = (side * Cos(roll) + up * Sin(roll)) * (delta.magnitude * Range(.18f, .295f));
            // Lighting normals are deliberately soft. Store actual snow exposure separately in alpha.
            float exposure = .54f * Abs(up.y * Cos(roll)) + .46f * (1 - Max(0, -axis.y));
            float edge = .27f * Sin(roll) * up.y;
            Vector3 normal = (axis + Vector3.up * 1.2f + side * Sin(roll)).normalized;
            float shade = brightness * Range(.77f, 1.07f);
            float bend = Range(-.14f, .05f) * delta.magnitude;
            for (int row = 0; row < 3; row++)
            {
                float t = row * .5f;
                Vector3 center = origin + delta * t + Vector3.up * (bend * t * t);
                float tone = shade * (.72f + .28f * t);
                Color32 color = new Color((.54f + .115f * t) * tone, .69f * tone, .98f * tone);
                needles.Add(center - width, normal, new Vector2(0, .009f + t * .99f));
                int i = needles.Add(center + width, normal, new Vector2(1, .009f + t * .99f));
                color.a = (byte)(255 * Clamp01(exposure - edge));
                colors.Add(color);
                color.a = (byte)(255 * Clamp01(exposure + edge));
                colors.Add(color);
                if (row > 0) needles.Quad(i, 2);
            }
        }

        sealed class Surface
        {
            readonly List<Vector3> vertices = new();
            readonly List<Vector3> normals = new();
            readonly List<Vector2> uv = new();
            readonly List<int> indices = new();

            public void Clear()
            {
                vertices.Clear();
                normals.Clear();
                uv.Clear();
                indices.Clear();
            }

            public int Add(Vector3 position, Vector3 normal, Vector2 texcoord)
            {
                vertices.Add(position);
                normals.Add(normal);
                uv.Add(texcoord);
                return vertices.Count - 1;
            }

            public void Quad(int last, int stride)
            {
                indices.Add(last - stride - 1);
                indices.Add(last - stride);
                indices.Add(last - 1);
                indices.Add(last - 1);
                indices.Add(last - stride);
                indices.Add(last);
            }

            public void Apply(Mesh mesh)
            {
                bool sameTopology = mesh.vertexCount == vertices.Count;
                if (!sameTopology) mesh.Clear();
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv);
                if (!sameTopology) mesh.SetTriangles(indices, 0);
                else
                {
                    mesh.RecalculateBounds();
                    SceneMeshView.RefreshVertices(mesh, vertices.ToArray());
                }
            }
        }
    }
}
