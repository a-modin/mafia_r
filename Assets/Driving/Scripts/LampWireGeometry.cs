using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // One scratch buffer per editor. Only rebuild a span when its shape, LOD or snow changes.
    internal sealed class LampWireGeometry
    {
        internal const float Reach = .255f;
        readonly List<Vector3> vertices = new();
        readonly List<int> body = new(), cover = new();

        void Quad(List<int> indices, int a, int b, int c, int d)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(a); indices.Add(c); indices.Add(d);
        }

        void Join(List<int> indices, int ring, int count, bool closed)
        {
            for (int i = 0; i < (closed ? count : count - 1); i++)
            {
                int a = ring + i, b = ring + (i + 1) % count;
                Quad(indices, a - count, b - count, b, a);
            }
        }

        void Finish(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, vertices);
            mesh.subMeshCount = cover.Count == 0 ? 1 : 2;
            mesh.SetTriangles(body, 0);
            if (cover.Count > 0) mesh.SetTriangles(cover, 1);
            mesh.RecalculateNormals();
            vertices.Clear();
            body.Clear();
            cover.Clear();
        }

        internal static Vector3 Centre(Vector3 a, Vector3 b, float sag, float t) =>
            Vector3.Lerp(a, b, t) - Vector3.up * (4 * sag * t * (1 - t));

        internal void Span(Mesh mesh, Vector3 a, Vector3 b, float sag, bool close, float snow)
        {
            Vector3 axis = b - a;
            float length = axis.magnitude;
            Vector3 side = Vector3.Cross(Vector3.up, axis).normalized;
            if (side == Vector3.zero) side = Vector3.right;
            Vector3 up = Vector3.Cross(axis.normalized, side);
            int steps = close ? Mathf.Clamp(Mathf.CeilToInt(length * 14), 16, 1200) : 20;
            int sides = close ? 6 : 5;
            // Each strand closes back into the clamp. Slow the twist where the pair opens up.
            for (int strand = 0; strand < (close ? 2 : 1); strand++)
            for (int layer = 0; layer < (snow > 0 ? 2 : 1); layer++)
            {
                for (int i = 0; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    float x = length * t;
                    Vector3 p = Centre(a, b, sag, t);
                    float radius = close ? .0105f : .019f;
                    if (close)
                    {
                        float d = Mathf.Min(x, length - x);
                        float spread = Mathf.SmoothStep(0, 1, d / .55f) * (1 - Mathf.SmoothStep(0, 1, (d - .55f) / 1.35f));
                        float ripple = Mathf.Pow(Mathf.Max(0, Mathf.Sin(x * .87f + .5f)), 6);
                        // Ease into the helix from each end without reversing the winding.
                        float eased = x - .8f * (1 - Mathf.Exp(-x)) + .8f * Mathf.Exp(x - length);
                        float phase = .82f + 5.6f * eased + .45f * Mathf.Sin(1.7f * eased);
                        float offset = .0108f + .055f * spread + .012f * ripple * Mathf.Clamp01(d);
                        p += (side * Mathf.Cos(phase) + up * Mathf.Sin(phase)) * (strand == 0 ? offset : -offset);
                    }
                    int ring = vertices.Count;
                    if (layer == 0)
                    {
                        for (int j = 0; j < sides; j++)
                        {
                            float angle = 2 * Mathf.PI * j / sides;
                            vertices.Add(p + (side * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius);
                        }
                        if (i > 0) Join(body, ring, sides, true);
                    }
                    else
                    {
                        float depth = snow * (.014f + .003f * Mathf.Sin(4 * x) + .002f * Mathf.Sin(9 * x));
                        float width = radius * (.45f + .68f * snow);
                        for (int j = -2; j <= 2; j++)
                        {
                            float u = j * .5f;
                            vertices.Add(p - side * (width * u) + up * ((radius + depth) * (1 - .86f * u * u)));
                        }
                        if (i > 0) Join(cover, ring, 5, false);
                    }
                }
            }
            Finish(mesh);
        }

        void Box(Vector3 center, Vector3 size)
        {
            int k = vertices.Count;
            for (int i = 0; i < 8; i++)
                vertices.Add(center + Vector3.Scale(size, new Vector3((i & 1) - .5f, ((i >> 1) & 1) - .5f, (i >> 2) - .5f)));
            Quad(body,k,k+2,k+3,k+1); Quad(body,k+4,k+5,k+7,k+6);
            Quad(body,k,k+1,k+5,k+4); Quad(body,k+2,k+6,k+7,k+3);
            Quad(body,k,k+4,k+6,k+2); Quad(body,k+1,k+3,k+7,k+5);
        }

        // Local +Z points away from the pole, +X follows the wire through the saddle.
        internal Mesh Clamp()
        {
            foreach (float height in new[] { .12f, .236f })
            {
                for (int end = 0; end < 2; end++)
                {
                    for (int i = 0; i < 16; i++)
                    {
                        float angle = i * Mathf.PI / 8;
                        vertices.Add(new Vector3(.095f * Mathf.Cos(angle), height + end * .025f, -.095f * Mathf.Sin(angle)));
                    }
                }
                Join(body, vertices.Count - 16, 16, true);
                Box(new Vector3(.054f, height + .012f, .079f), new Vector3(.035f,.034f,.026f));
            }
            Box(new Vector3(0,.19f,.097f), new Vector3(.092f,.19f,.024f));
            Box(new Vector3(0,.212f,.18f), new Vector3(.058f,.049f,.193f));
            Box(new Vector3(0,.151f,Reach), new Vector3(.036f,.105f,.034f));
            for (int i = -1; i <= 1; i += 2)
                Box(new Vector3(0,.069f,Reach + i * .023f), new Vector3(.018f,.105f,.013f));
            Box(new Vector3(0,0,Reach + .044f), new Vector3(.026f,.026f,.012f));
            // Hollow octagonal barrel with bevelled ends.
            for (int ring = 0; ring <= 4; ring++)
            {
                float r = ring == 0 || ring >= 3 ? .022f : .044f;
                float x = ring == 1 || ring == 2 ? .052f : .061f;
                if (ring == 0 || ring == 1 || ring == 4) x = -x;
                for (int j = 0; j < 8; j++)
                    vertices.Add(new Vector3(x, r * Mathf.Cos(j * Mathf.PI / 4), Reach + r * Mathf.Sin(j * Mathf.PI / 4)));
                if (ring > 0) Join(cover, vertices.Count - 8, 8, true);
            }
            var mesh = new Mesh { name = "Хомут и зажим провода" };
            Finish(mesh);
            return mesh;
        }
    }
}
