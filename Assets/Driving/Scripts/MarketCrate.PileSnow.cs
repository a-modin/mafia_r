using System;
using UnityEngine;

namespace Driving
{
    public sealed partial class MarketCrate
    {
        internal bool PileSnow { get; set; }

        // Orthographic depth buffer over the actual boards, including gaps and splinters.
        // Steep faces block the sky but cannot collect snow.
        void BuildPileSnow(Func<Vector3, float, int> vertex, Action<int, int, int> triangle)
        {
            if (GetComponent<CrateImpact>().Dropping) return;
            // A bevel can point up even when the board itself is diagonal.
            var up = transform.InverseTransformDirection(Vector3.up);
            if (Mathf.Max(Mathf.Abs(up.x), Mathf.Max(Mathf.Abs(up.y), Mathf.Abs(up.z))) < .965926f) return;
            const float step = .01f;
            var bounds = GetComponent<BoxCollider>().bounds;
            var origin = bounds.min - new Vector3(step, 0, step);
            int width = Mathf.CeilToInt(bounds.size.x / step) + 3;
            int length = Mathf.CeilToInt(bounds.size.z / step) + 3;
            var height = new float[width * length];
            Array.Fill(height, float.NegativeInfinity);
            var exposed = new bool[height.Length];
            var indices = new int[height.Length];
            var offset = origin - transform.position;

            void Project(Vector3 a, Vector3 b, Vector3 c, bool own)
            {
                var u = b - a;
                var v = c - a;
                var normal = Vector3.Cross(u, v);
                if (Mathf.Abs(normal.y) < 1e-8f) return;
                bool level = own && normal.y * normal.y >= .933f * normal.sqrMagnitude; // within 15°
                int left = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / step));
                int right = Mathf.Min(width - 1, Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / step));
                int near = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / step));
                int far = Mathf.Min(length - 1, Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / step));
                for (int z = near; z <= far; z++)
                for (int x = left; x <= right; x++)
                {
                    float dx = x * step - a.x, dz = z * step - a.z;
                    float s = (dz * v.x - dx * v.z) / normal.y;
                    float t = (dx * u.z - dz * u.x) / normal.y;
                    if (s < 0 || t < 0 || s + t > 1) continue;
                    float y = a.y + s * u.y + t * v.y;
                    int i = z * width + x;
                    if (height[i] >= y) continue;
                    height[i] = y;
                    exposed[i] = level;
                }
            }

            var column = new Vector3(bounds.extents.x, 10, bounds.extents.z);
            foreach (var box in Physics.OverlapBox(bounds.center + Vector3.up * 9.5f, column,
                Quaternion.identity, CrateImpact.CrateMask, QueryTriggerInteraction.Ignore))
            {
                bool own = box.transform == transform;
                foreach (var filter in box.GetComponentsInChildren<MeshFilter>())
                {
                    if (filter.name.StartsWith("Гвоздь") || filter.name == "Снег на объекте") continue;
                    var mesh = filter.sharedMesh;
                    if (!mesh || !mesh.isReadable || mesh.name == LodMeshName) continue;
                    var points = mesh.vertices;
                    var faces = mesh.triangles;
                    var matrix = filter.transform.localToWorldMatrix;
                    for (int i = 0; i < points.Length; i++)
                        points[i] = matrix.MultiplyPoint3x4(points[i]) - origin;
                    for (int i = 0; i < faces.Length; i += 3)
                        Project(points[faces[i]], points[faces[i + 1]], points[faces[i + 2]], own);
                }
            }

            bool Same(int a, int b) => exposed[b] && Mathf.Abs(height[a] - height[b]) < .005f;
            for (int z = 1; z < length - 1; z++)
            for (int x = 1; x < width - 1; x++)
            {
                int i = z * width + x;
                if (!exposed[i]) continue;
                bool inner = Same(i, i - 1) && Same(i, i + 1) && Same(i, i - width) && Same(i, i + width);
                indices[i] = vertex(offset + new Vector3(x * step, height[i], z * step), inner ? 1f : .32f);
                if (!Same(i, i - width - 1)) continue;
                if (Same(i, i - width)) triangle(indices[i], indices[i - width], indices[i - width - 1]);
                if (Same(i, i - 1)) triangle(indices[i], indices[i - width - 1], indices[i - 1]);
            }
        }
    }
}
