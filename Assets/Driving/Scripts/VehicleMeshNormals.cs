using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal static class VehicleMeshNormals
    {
        // Impacts are processed synchronously. Share scratch space across panels
        // and cars, but never retain a reference to a car or its mesh here.
        [ThreadStatic] static Workspace scratch;
        static readonly float Crease = (float)Math.Cos(55 * Math.PI / 180);

        sealed class Workspace
        {
            readonly List<int> indices = new();
            Vector3[] weighted, unit;
            int[] heads, next;
            Vector3Int[] positions;
            public Vector3[] result;

            public void Calculate(Vector3[] vertices, Mesh mesh, Vector3[] output)
            {
#if UNITY_EDITOR
                using var measureNormals = DriveMainTrace.Measure(MainPart.DentNormals);
#endif
                int count = vertices.Length;
                if (weighted == null || weighted.Length < count)
                {
                    int capacity = Mathf.NextPowerOfTwo(Math.Max(16, count));
                    weighted = new Vector3[capacity];
                    unit = new Vector3[capacity];
                    result = new Vector3[capacity];
                    positions = new Vector3Int[capacity];
                    heads = new int[capacity * 2];
                    next = new int[capacity];
                }
                else Array.Clear(weighted, 0, count);

                // Fetch current indices, including removed bumper faces and LOD changes.
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    mesh.GetTriangles(indices, sub);
                    for (int i = 0; i < indices.Count; i += 3)
                    {
                        int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                        ref var origin = ref vertices[a];
                        ref var p = ref vertices[b];
                        ref var q = ref vertices[c];
                        float px = p.x - origin.x, py = p.y - origin.y, pz = p.z - origin.z;
                        float qx = q.x - origin.x, qy = q.y - origin.y, qz = q.z - origin.z;
                        // Area-weighted cross product. Accumulate in place on the hot path.
                        float x = py * qz - pz * qy, y = pz * qx - px * qz, z = px * qy - py * qx;
                        weighted[a].x += x; weighted[a].y += y; weighted[a].z += z;
                        weighted[b].x += x; weighted[b].y += y; weighted[b].z += z;
                        weighted[c].x += x; weighted[c].y += y; weighted[c].z += z;
                    }
                }

                // Weld UV seams by current position on the same 0.1 mm grid.
                // Heads are index + 1 (zero means empty). Inserting in reverse
                // preserves the original summation order for every vertex.
                int size = Mathf.NextPowerOfTwo(Math.Max(16, count)) * 2;
                Array.Clear(heads, 0, size);
                for (int i = count - 1; i >= 0; i--)
                {
                    var p = vertices[i];
                    var key = new Vector3Int((int)Math.Round(p.x * 10000),
                        (int)Math.Round(p.y * 10000), (int)Math.Round(p.z * 10000));
                    positions[i] = key;
                    int slot = unchecked(key.x * 73856093 ^ key.y * 19349663 ^ key.z * 83492791) & (size - 1);
                    while (heads[slot] != 0 && positions[heads[slot] - 1] != key)
                        slot = (slot + 1) & (size - 1);
                    next[i] = heads[slot] - 1;
                    heads[slot] = i + 1;
                    unit[i] = Unit(weighted[i]);
                }

                output ??= result;
                for (int slot = 0; slot < size; slot++)
                {
                    int first = heads[slot] - 1;
                    if (first < 0) continue;
                    if (next[first] < 0)
                    {
                        output[first] = weighted[first].sqrMagnitude > 1e-24f ? unit[first] : Vector3.up;
                        continue;
                    }
                    for (int i = first; i >= 0; i = next[i])
                    {
                        var sum = weighted[i];
                        for (int j = first; j >= 0; j = next[j])
                            if (j != i && Vector3.Dot(unit[i], unit[j]) >= Crease)
                                sum += weighted[j];
                        output[i] = sum.sqrMagnitude > 1e-24f ? Unit(sum) : Vector3.up;
                    }
                }
            }
        }

        static Vector3 Unit(Vector3 v) => v.sqrMagnitude > 1e-24f ? v / (float)Math.Sqrt(v.sqrMagnitude) : Vector3.zero;

        internal static void Calculate(Vector3[] vertices, Mesh mesh, Vector3[] output) =>
            (scratch ??= new Workspace()).Calculate(vertices, mesh, output);

        internal static void Recalculate(Mesh mesh, Vector3[] vertices = null)
        {
            vertices ??= mesh.vertices;
            var work = scratch ??= new Workspace();
            work.Calculate(vertices, mesh, null);
            mesh.SetNormals(work.result, 0, vertices.Length);
        }
    }
}
