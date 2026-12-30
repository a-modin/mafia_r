using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Driving
{
    // One closed, rounded drift follows a shoot. Smaller lobes follow the forks at its end.
    internal sealed class SpruceSnowCaps
    {
        struct Drift
        {
            public Vector3 root, middle, tip;
            public float radius, onset;
        }

        readonly List<Drift> drifts = new();
        readonly List<Vector3> full = new();
        readonly List<Vector3> anchors = new();
        readonly List<int> indices = new();
        Vector3[] positions;
        bool dirty;

        internal void Clear()
        {
            drifts.Clear();
            dirty = true;
        }

        internal void Add(Vector3 root, Vector3 middle, Vector3 tip, float radius, float onset)
        {
            drifts.Add(new Drift { root = root, middle = middle, tip = tip, radius = radius, onset = onset });
        }

        internal const int Sides = 9, Rings = 7;
        internal const int Count = Rings * Sides + 2;

        void Build(Drift d)
        {
            int start = full.Count;
            Vector3 across = Vector3.Cross(Vector3.up, d.tip - d.root).normalized;
            // A quadratic through the three actual support points keeps the snow on bent shoots.
            Vector3 bow = d.middle - (d.root + d.tip) * .5f;
            float phase = d.root.x * 12 + d.root.z * 7 + d.root.y * 3;
            anchors.Add(d.root);
            full.Add(d.root);
            for (int ring = 1; ring <= Rings; ring++)
            {
                float a = PI * ring / (Rings + 1);
                float t = .5f - .5f * Cos(a);
                Vector3 center = Vector3.Lerp(d.root, d.tip, t) + bow * (4 * t * (1 - t));
                Vector3 tangent = (d.tip - d.root + bow * (4 - 8 * t)).normalized;
                Vector3 top = Vector3.Cross(tangent, across);
                float width = d.radius * Pow(Sin(a), .68f) * (1.38f - .74f * t);
                float swell = 1 + .13f * Sin(phase + 10 * t) + .085f * Cos(phase + 17 * t);
                for (int j = 0; j < Sides; j++)
                {
                    float angle = 2 * PI * j / Sides;
                    float x = Cos(angle), y = Sin(angle);
                    float rough = 1 + .10f * Sin(phase + 3 * angle + 7 * t) + .064f * Cos(5 * angle - 12 * t);
                    // The lower edge wraps around the needles; the crown rises above them.
                    Vector3 offset = across * (x * rough * swell) + top * (.39f + .63f * y * rough);
                    anchors.Add(center);
                    full.Add(center + offset * width);
                    int i = start + 1 + (ring - 1) * Sides + j;
                    int next = start + 1 + (ring - 1) * Sides + (j + 1) % Sides;
                    if (ring == 1) Triangle(start, next, i);
                    else
                    {
                        Triangle(i - Sides, next - Sides, i);
                        Triangle(i, next - Sides, next);
                    }
                    if (ring == Rings) Triangle(i, next, start + Count - 1);
                }
            }
            anchors.Add(d.tip);
            full.Add(d.tip);
        }

        void Triangle(int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        internal void Apply(Mesh mesh, float amount)
        {
            if (dirty)
            {
                full.Clear();
                anchors.Clear();
                indices.Clear();
                foreach (var drift in drifts) Build(drift);
                mesh.Clear();
                mesh.SetVertices(full);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals();
                if (positions == null || positions.Length != full.Count) positions = new Vector3[full.Count];
                dirty = false;
            }

            Fill(positions, amount);
            mesh.vertices = positions;
        }

        // City trees can sample a subset of each drift directly, without copying
        // or reading the full preview mesh back on every impact.
        internal void Fill(Vector3[] target, float amount, int[] samples = null, float width = 1f)
        {
            // Keep the topology and soft normals stable as individual drifts fill in.
            int index = 0, start = 0;
            foreach (var drift in drifts)
            {
                float fill = InverseLerp(drift.onset, 1, amount);
                float weight = fill * (1.55f - .55f * fill);
                int length = samples?.Length ?? Count;
                for (int j = 0; j < length; j++)
                {
                    int i = start + (samples == null ? j : samples[j]);
                    target[index++] = Vector3.LerpUnclamped(anchors[i], full[i], weight * width);
                }
                start += Count;
            }
        }
    }
}
