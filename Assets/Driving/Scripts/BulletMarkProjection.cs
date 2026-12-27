using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // One scratch buffer per shooter. Only the clipped triangles live with each mark.
    internal sealed class BulletMarkProjection
    {
        readonly List<Vector3> source = new(), vertices = new();
        readonly List<int> indices = new(), triangles = new();
        readonly List<Vector4> uv = new();
        byte[] outside = System.Array.Empty<byte>();
        // Clipping a triangle against six planes adds at most six vertices.
        readonly Vector3[] polygon = new Vector3[10], scratch = new Vector3[10];

        internal Mesh Project(Mesh panel, Matrix4x4 toMark, Mesh result, List<int> skinIndices = null)
        {
            skinIndices?.Clear();
            vertices.Clear();
            uv.Clear();
            triangles.Clear();
            panel.GetVertices(source);
            if (outside.Length < source.Count) outside = new byte[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                var v = source[i] = toMark.MultiplyPoint3x4(source[i]);
                // A shared bit means all three vertices lie beyond the same face.
                outside[i] = (byte)((v.x > .5f ? 1 : v.x < -.5f ? 2 : 0) |
                    (v.y > .5f ? 4 : v.y < -.5f ? 8 : 0) |
                    (v.z > .16f ? 16 : v.z < -.16f ? 32 : 0));
            }

            for (int sub = 0; sub < panel.subMeshCount; sub++)
            {
                if (panel.GetTopology(sub) != MeshTopology.Triangles) continue;
                panel.GetTriangles(indices, sub);
                for (int i = 0; i < indices.Count; i += 3)
                {
                    int ia = indices[i], ib = indices[i + 1], ic = indices[i + 2];
                    if ((outside[ia] & outside[ib] & outside[ic]) != 0) continue;
                    var a = source[ia];
                    var b = source[ib];
                    var c = source[ic];
                    if (skinIndices != null)
                    {
                        // Keep whole triangles and clip in the shader. Their original
                        // indices follow the exact deformation, even across a joint.
                        if (Vector3.Cross(b - a, c - a).z >= 0f) continue;
                        for (int j = i; j < i + 3; j++)
                        {
                            var v = source[indices[j]];
                            skinIndices.Add(indices[j]);
                            triangles.Add(vertices.Count);
                            vertices.Add(v);
                            uv.Add(new Vector3(v.x + .5f, v.y + .5f, v.z));
                        }
                        continue;
                    }
                    polygon[0] = a;
                    polygon[1] = b;
                    polygon[2] = c;
                    int count = 3;
                    for (int axis = 0; axis < 3 && count >= 3; axis++)
                    {
                        float extent = axis == 2 ? .16f : .5f;
                        count = Clip(polygon, scratch, count, axis, 1, extent);
                        if (count < 3) break;
                        count = Clip(scratch, polygon, count, axis, -1, extent);
                    }
                    if (count < 3) continue;
                    int start = vertices.Count;
                    for (int j = 0; j < count; j++)
                    {
                        var v = polygon[j];
                        vertices.Add(v);
                        uv.Add(new Vector2(v.x + .5f, v.y + .5f));
                        if (j < 2) continue;
                        triangles.Add(start);
                        triangles.Add(start + j - 1);
                        triangles.Add(start + j);
                    }
                }
            }

            if (!result) result = new Mesh { name = "Bullet mark" };
            result.Clear();
            if (vertices.Count > 65535) result.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            result.SetVertices(vertices);
            result.SetUVs(0, uv);
            result.SetTriangles(triangles, 0);
            return result;
        }

        internal void ReadPose(Mesh pose) => pose.GetVertices(source);

        readonly Dictionary<Mesh, BloodRunoff.Surface> surfaces = new();

        internal BloodRunoff BeginRunoff(Mesh mesh, Mesh baked, List<int> indices, int seed)
        {
            if (!surfaces.TryGetValue(mesh, out var surface))
                surfaces.Add(mesh, surface = new BloodRunoff.Surface(baked));
            return new BloodRunoff(surface, indices, vertices, seed);
        }

        internal void Follow(Mesh result, List<int> skinIndices, Matrix4x4 toMark,
            BloodRunoff runoff, Matrix4x4 world, float dt, BoxingBlood blood = null)
        {
            vertices.Clear();
            foreach (int index in skinIndices)
                vertices.Add(toMark.MultiplyPoint3x4(source[index]));
            runoff.Advance(source, world, dt, blood);
            bool growing = vertices.Count + runoff.VertexCount != result.vertexCount;
            if (growing)
            {
                result.GetUVs(0, uv);
                uv.RemoveRange(vertices.Count, uv.Count - vertices.Count);
                triangles.Clear();
                for (int i = 0; i < vertices.Count; i++) triangles.Add(i);
            }
            runoff.Draw(source, toMark, vertices, growing ? uv : null, triangles);
            result.SetVertices(vertices);
            if (growing)
            {
                result.SetUVs(0, uv);
                result.SetTriangles(triangles, 0, false);
            }
            result.RecalculateBounds();
        }

        static int Clip(Vector3[] input, Vector3[] output, int count, int axis, int sign, float extent)
        {
            int written = 0;
            var a = input[count - 1];
            float da = extent - sign * a[axis];
            for (int i = 0; i < count; i++)
            {
                var b = input[i];
                float db = extent - sign * b[axis];
                if ((da < 0 && db > 0) || (da > 0 && db < 0))
                    output[written++] = Vector3.LerpUnclamped(a, b, da / (da - db));
                if (db >= 0) output[written++] = b;
                a = b;
                da = db;
            }
            return written;
        }
    }
}
