using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    // One set per city generator. Keep the actual limb paths, needle atlas,
    // tint and individual snow lobes instead of generating another random tree.
    internal sealed class SpruceLod
    {
        internal enum Detail { Near, Middle, Far }
        internal readonly Mesh trunk, branches, shoots, farTrunk, farBranches, farNeedles;
        internal readonly Mesh[] snow = new Mesh[3];

        internal SpruceLod(Mesh stem, Mesh limbs, Mesh twigs, Mesh sprays, Mesh caps, SpruceSnowCaps drifts, float amount)
        {
            int branchCount = limbs.vertexCount / SpruceBranches.VerticesPerBranch;
            trunk = Tubes(stem, 1, SpruceTrunk.Sides, SpruceTrunk.Rings - 1, 24, 64);
            branches = Tubes(limbs, branchCount, SpruceBranches.Sides, SpruceBranches.Segments, 7, 10);
            const int sides = SpruceFoliage.TwigSides, steps = SpruceFoliage.TwigSteps;
            shoots = Tubes(twigs, twigs.vertexCount / ((sides + 1) * (steps + 1)), sides, steps, sides, 2);
            farTrunk = Tubes(stem, 1, SpruceTrunk.Sides, SpruceTrunk.Rings - 1, 10, 20);
            farBranches = Tubes(limbs, branchCount, SpruceBranches.Sides, SpruceBranches.Segments, 4, 5);
            // Each six-vertex spray becomes a single quad with the same four corners.
            farNeedles = Tubes(sprays, sprays.vertexCount / 6, 1, 2, 1, 1);
            var normals = caps.normals;
            for (int i = 0; i < snow.Length; i++)
            {
                snow[i] = NewMesh("Снежные шапки " + (Detail)i);
                BuildSnow(i, normals);
            }
            UpdateSnow(drifts, amount, snow);
        }

        static Mesh NewMesh(string label) => new Mesh { name = label + " LOD1", indexFormat = IndexFormat.UInt32 };

        static Mesh Tubes(Mesh source, int count, int sides, int segments, int columns, int rows)
        {
            int stride = (sides + 1) * (segments + 1) + (sides == SpruceBranches.Sides ? 1 : 0);
            var samples = new List<int>();
            var faces = new List<int>();
            for (int tube = 0; tube < count; tube++)
            for (int row = 0; row <= rows; row++)
            for (int column = 0; column <= columns; column++)
            {
                samples.Add(tube * stride + row * segments / rows * (sides + 1) +
                    Mathf.RoundToInt((float)column * sides / columns));
                if (row == 0 || column == 0) continue;
                int i = samples.Count - 1;
                faces.Add(i-columns-2); faces.Add(i-columns-1); faces.Add(i-1);
                faces.Add(i-1); faces.Add(i-columns-1); faces.Add(i);
            }
            List<T> Sample<T>(T[] data) => samples.ConvertAll(i => data[i]);
            var result = NewMesh(source.name);
            result.SetVertices(Sample(source.vertices));
            result.SetNormals(Sample(source.normals));
            result.SetUVs(0, Sample(source.uv));
            if (source.HasVertexAttribute(VertexAttribute.Color)) result.SetColors(Sample(source.colors32));
            if (source.HasVertexAttribute(VertexAttribute.Tangent)) result.SetTangents(Sample(source.tangents));
            result.SetTriangles(faces, 0);
            return result;
        }

        // Index into the same seven rings of each drift at all distances. Preserve
        // both ends, the upper contour and the smooth normals of the original snow.
        static readonly int[][] Rows = { new[] { 0, 2, 4, 6 }, new[] { 1, 3, 5 }, new[] { 2, 4 } };
        static readonly int[][] Columns = { new[] { 0, 1, 2, 3, 4, 5, 6, 8 }, new[] { 0, 1, 3, 4, 6, 8 }, new[] { 0, 2, 4, 7 } };

        // Fewer cross sections cut inside the rounded surface. A small increase
        // in radius keeps snow coverage consistent, including during a thaw.
        static readonly float[] Width = { 1.055f, 1.12f, 1.16f };
        readonly int[][] samples = new int[3][];
        readonly Vector3[][] points = new Vector3[3][];

        internal void UpdateSnow(SpruceSnowCaps drifts, float amount, Mesh[] targets)
        {
            for (int i = 0; i < targets.Length; i++)
            {
                drifts.Fill(points[i], amount, samples[i], Width[i]);
                targets[i].vertices = points[i];
                targets[i].RecalculateBounds();
                SceneMeshView.RefreshVertices(targets[i], points[i]);
            }
        }

        void BuildSnow(int level, Vector3[] normals)
        {
            var rows = Rows[level];
            var columns = Columns[level];
            int sides = columns.Length, stride = 2 + rows.Length * sides;
            int count = normals.Length / SpruceSnowCaps.Count;
            var map = samples[level] = new int[stride];
            map[stride - 1] = SpruceSnowCaps.Count - 1;
            for (int row = 0; row < rows.Length; row++)
            for (int j = 0; j < sides; j++)
                map[1 + row * sides + j] = 1 + rows[row] * SpruceSnowCaps.Sides + columns[j];

            var indices = new int[count * rows.Length * sides * 6];
            var directions = new Vector3[count * stride];
            int index = 0;
            for (int i = 0; i < count; i++)
            {
                int a = i * SpruceSnowCaps.Count, b = i * stride;
                for (int j = 0; j < stride; j++) directions[b + j] = normals[a + map[j]];
                for (int row = 0; row < rows.Length; row++)
                for (int j = 0; j < sides; j++)
                {
                    int left = b + 1 + row * sides + j;
                    int right = b + 1 + row * sides + (j + 1) % sides;
                    if (row == 0) Triangle(b, right, left);
                    else
                    {
                        Triangle(left-sides, right-sides, left);
                        Triangle(left, right-sides, right);
                    }
                    if (row == rows.Length-1) Triangle(left, right, b+stride-1);
                }
            }
            var target = snow[level];
            points[level] = new Vector3[count * stride];
            target.vertices = points[level];
            target.normals = directions;
            target.triangles = indices;

            void Triangle(int a, int b, int c)
            {
                indices[index++] = a; indices[index++] = b; indices[index++] = c;
            }
        }

        internal void Release()
        {
            foreach (var mesh in new[] { trunk, branches, shoots, farTrunk, farBranches, farNeedles }) ReleaseMesh(mesh);
            foreach (var mesh in snow) ReleaseMesh(mesh);
        }

        internal static void ReleaseMesh(Mesh mesh)
        {
            if (!mesh) return;
            if (Application.isPlaying) Object.Destroy(mesh);
            else Object.DestroyImmediate(mesh);
        }
    }
}
