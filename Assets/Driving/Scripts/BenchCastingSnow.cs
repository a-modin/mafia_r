using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Cache the upper surface of a casting in bench space. Sampling from above
    // excludes the legs and the underside of the arch from the snow cover.
    internal sealed class BenchCastingSnow
    {
        const int Width = 12, Length = 56;
        const int Stride = Width + 1;
        readonly Vector3[] surface = new Vector3[Stride * (Length + 1)];
        readonly float[] slope = new float[Stride * (Length + 1)];
        readonly List<Vector3Int> faces = new();
        readonly HashSet<Vector2Int> outline = new();
        readonly Dictionary<int, int> vertexBySample = new();
        readonly Vector3 origin;
        readonly float stepX, stepZ;

        internal BenchCastingSnow(Transform bench, MeshFilter casting)
        {
            var mesh = casting.sharedMesh;
            var points = mesh.vertices;
            var matrix = bench.worldToLocalMatrix * casting.transform.localToWorldMatrix;
            var bounds = new Bounds(matrix.MultiplyPoint3x4(points[0]), Vector3.zero);
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = matrix.MultiplyPoint3x4(points[i]);
                bounds.Encapsulate(points[i]);
            }

            origin = bounds.min;
            stepX = bounds.size.x / Width;
            stepZ = bounds.size.z / Length;
            for (int z = 0; z <= Length; z++)
                for (int x = 0; x <= Width; x++)
                    surface[z * Stride + x] = new Vector3(origin.x + x * stepX, float.NegativeInfinity,
                        origin.z + z * stepZ);

            var indices = mesh.triangles;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = points[indices[i]];
                var b = points[indices[i + 1]];
                var c = points[indices[i + 2]];
                var ab = b - a;
                var ac = c - a;
                float area = ab.x * ac.z - ab.z * ac.x;
                if (Mathf.Abs(area) < 1e-8f) continue;
                float incline = Mathf.Abs(Vector3.Cross(ab, ac).normalized.y);
                int minX = Mathf.Clamp(Mathf.CeilToInt((Mathf.Min(a.x, b.x, c.x) - origin.x) / stepX), 0, Width);
                int maxX = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.x, b.x, c.x) - origin.x) / stepX), 0, Width);
                int minZ = Mathf.Clamp(Mathf.CeilToInt((Mathf.Min(a.z, b.z, c.z) - origin.z) / stepZ), 0, Length);
                int maxZ = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.z, b.z, c.z) - origin.z) / stepZ), 0, Length);
                for (int z = minZ; z <= maxZ; z++)
                    for (int x = minX; x <= maxX; x++)
                    {
                        int cell = z * Stride + x;
                        var p = surface[cell] - a;
                        float u = (p.x * ac.z - p.z * ac.x) / area;
                        float v = (ab.x * p.z - ab.z * p.x) / area;
                        if (u < -.0001f || v < -.0001f || u + v > 1.0001f) continue;
                        float height = a.y + u * ab.y + v * ac.y;
                        if (height <= surface[cell].y) continue;
                        surface[cell].y = height;
                        slope[cell] = incline;
                    }
            }

            for (int z = 0; z < Length; z++)
                for (int x = 0; x < Width; x++)
                {
                    int a = z * Stride + x, b = a + 1, c = a + Stride, d = c + 1;
                    Face(a, c, b);
                    Face(b, c, d);
                }
        }

        void Face(int a, int b, int c)
        {
            if (!HasSurface(a, b, c)) return;
            Register(a);
            Register(b);
            Register(c);
            faces.Add(new Vector3Int(a, b, c));
            Edge(a, b);
            Edge(b, c);
            Edge(c, a);
        }

        bool HasSurface(int a, int b, int c)
        {
            float lowest = Mathf.Min(surface[a].y, surface[b].y, surface[c].y);
            return lowest >= .38f && Mathf.Min(slope[a], slope[b], slope[c]) >= .21f &&
                Mathf.Max(surface[a].y, surface[b].y, surface[c].y) - lowest <= .09f;
        }

        float SnowHeight(int sample, float depth)
        {
            var point = surface[sample];
            float drift = Mathf.PerlinNoise(point.z * 6f + 8, point.x * 20f + 3);
            return point.y + .0008f + depth * (.22f + .64f * slope[sample]) * Mathf.Lerp(.73f, 1f, drift);
        }

        internal bool TrySnowHeight(float x, float z, float depth, out float height)
        {
            height = 0f;
            float column = (x - origin.x) / stepX, row = (z - origin.z) / stepZ;
            if (column < 0 || column >= Width || row < 0 || row >= Length) return false;
            int i = (int)column, j = (int)row;
            float u = column - i, v = row - j;
            int a = j * Stride + i, b = a + 1, c = a + Stride, d = c + 1;
            if (u + v <= 1)
            {
                if (!HasSurface(a, b, c)) return false;
                height = (1 - u - v) * SnowHeight(a, depth) + u * SnowHeight(b, depth) + v * SnowHeight(c, depth);
            }
            else
            {
                if (!HasSurface(b, c, d)) return false;
                height = (1 - v) * SnowHeight(b, depth) + (1 - u) * SnowHeight(c, depth) +
                    (u + v - 1) * SnowHeight(d, depth);
            }
            return true;
        }

        void Register(int sample)
        {
            if (!vertexBySample.ContainsKey(sample)) vertexBySample.Add(sample, vertexBySample.Count);
        }

        void Edge(int a, int b)
        {
            if (!outline.Remove(new Vector2Int(b, a)))
                outline.Add(new Vector2Int(a, b));
        }

        internal void Append(float depth, List<Vector3> vertices, List<int> triangles)
        {
            int start = vertices.Count;
            for (int i = 0; i < vertexBySample.Count; i++) vertices.Add(Vector3.zero);
            foreach (var pair in vertexBySample)
            {
                var point = surface[pair.Key];
                point.y = SnowHeight(pair.Key, depth);
                vertices[start + pair.Value] = point;
            }
            int Index(int sample) => start + vertexBySample[sample];
            foreach (var face in faces)
            {
                triangles.Add(Index(face.x));
                triangles.Add(Index(face.y));
                triangles.Add(Index(face.z));
            }

            // Close the exposed perimeter down to the casting. Vertices are
            // shared on the top so the snow reads as one smooth cap.
            foreach (var edge in outline)
            {
                int a = Index(edge.x), b = Index(edge.y);
                int foot = vertices.Count;
                vertices.Add(surface[edge.x] - Vector3.up * .001f);
                vertices.Add(surface[edge.y] - Vector3.up * .001f);
                triangles.Add(b); triangles.Add(a); triangles.Add(foot);
                triangles.Add(b); triangles.Add(foot); triangles.Add(foot + 1);
            }

        }
    }
}
