using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Main-thread scratch buffers shared by the model viewer and vehicle strikes.
    internal static class MeshPick
    {
        static readonly List<Vector3> pickVertices = new();
        static readonly List<int> pickIndices = new();
        static byte[] sides = System.Array.Empty<byte>();

        internal static bool Closer(Renderer renderer, Ray ray, ref float nearest) =>
            Closer(renderer, ray, ref nearest, out _);

        internal static bool Closer(Renderer renderer, Ray ray, ref float nearest, out Vector3 normal) =>
            Closer(renderer, ray, ref nearest, out normal, out _);

        internal static bool Closer(Renderer renderer, Ray ray, ref float nearest, out Vector3 normal, out int slot)
        {
            slot = -1;
            normal = default;
            if (!renderer || !(renderer is MeshRenderer) || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                !renderer.bounds.IntersectRay(ray, out float entry) || entry > nearest ||
                !renderer.TryGetComponent<MeshFilter>(out var filter)) return false;
            var mesh = filter.sharedMesh;
            if (!mesh || !mesh.isReadable) return false;
            float distance = nearest;
            if (!Closer(mesh, renderer.transform, ray, ref distance, out normal, out slot) ||
                PaneFracture.Open(renderer, ray.GetPoint(distance))) return false;
            nearest = distance;
            return true;
        }

        internal static bool Closer(Mesh mesh, Transform target, Ray ray, ref float nearest, out Vector3 normal) =>
            Closer(mesh, target, ray, ref nearest, out normal, out _);

        internal static bool Closer(Mesh mesh, Transform target, Ray ray, ref float nearest, out Vector3 normal,
            out int slot, List<RaycastHit> crossings = null)
        {
            normal = default;
            slot = -1;
            var inverse = target.worldToLocalMatrix;
            var origin = inverse.MultiplyPoint3x4(ray.origin);
            // Keep the original parameterization so distances agree across scaled meshes.
            var direction = inverse.MultiplyVector(ray.direction);
            mesh.GetVertices(pickVertices);
            // Two planes through the ray reject triangles wholly on one side.
            // Keep the full line: body traces also need exits beyond this step.
            var axis = direction.normalized;
            var u = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right);
            var v = Vector3.Cross(axis, u);
            if (sides.Length < pickVertices.Count) sides = new byte[pickVertices.Count];
            for (int i = 0; i < pickVertices.Count; i++)
            {
                var point = pickVertices[i] - origin;
                float x = Vector3.Dot(u, point), y = Vector3.Dot(v, point);
                const float margin = .00001f;
                sides[i] = (byte)((x > margin ? 1 : x < -margin ? 2 : 0) |
                    (y > margin ? 4 : y < -margin ? 8 : 0));
            }
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                if (mesh.GetTopology(submesh) != MeshTopology.Triangles) continue;
                mesh.GetTriangles(pickIndices, submesh);
                for (int i = 0; i < pickIndices.Count; i += 3)
                {
                    int ia = pickIndices[i], ib = pickIndices[i + 1], ic = pickIndices[i + 2];
                    if ((sides[ia] & sides[ib] & sides[ic]) != 0) continue;
                    var a = pickVertices[ia];
                    var ab = pickVertices[ib] - a;
                    var ac = pickVertices[ic] - a;
                    if (!Intersect(origin, direction, a, ab, ac, out float distance)) continue;
                    // Unlike a picking normal, the winding distinguishes entry from exit.
                    if (crossings != null)
                        crossings.Add(new RaycastHit { distance = distance, point = ray.GetPoint(distance),
                            normal = SurfaceNormal(inverse, Vector3.Cross(ab, ac)) });
                    if (distance >= nearest) continue;
                    nearest = distance;
                    normal = Vector3.Cross(ab, ac);
                    slot = submesh;
                }
            }
            if (slot >= 0)
            {
                normal = SurfaceNormal(inverse, normal);
                if (Vector3.Dot(normal, ray.direction) > 0) normal = -normal;
            }
            return slot >= 0;
        }

        // On small facial triangles Vector3.normalized can round a valid cross
        // product to zero, losing the distinction between an entry and an exit.
        static Vector3 SurfaceNormal(Matrix4x4 inverse, Vector3 normal)
        {
            var world = inverse.transpose.MultiplyVector(normal);
            float length = world.magnitude;
            return length > 0f ? world / length : Vector3.zero;
        }

        static bool Intersect(Vector3 origin, Vector3 direction, Vector3 a, Vector3 ab, Vector3 ac, out float distance)
        {
            distance = 0;
            var cross = Vector3.Cross(direction, ac);
            float determinant = Vector3.Dot(ab, cross);
            if (Mathf.Abs(determinant) < 1e-10f) return false;
            var delta = origin - a;
            float u = Vector3.Dot(delta, cross) / determinant;
            if (u < 0 || u > 1) return false;
            var q = Vector3.Cross(delta, ab);
            float v = Vector3.Dot(direction, q) / determinant;
            if (v < 0 || u + v > 1) return false;
            distance = Vector3.Dot(ac, q) / determinant;
            return distance > 0;
        }

        // Many short rays against the same panel in one simulation update.
        // Group adjacent triangles once and cull entire blocks in local space.
        internal sealed class Panel
        {
            const int BlockSize = 3 * 16;
            readonly List<Vector3> vertices = new();
            readonly List<List<int>> indices = new();
            readonly List<(Vector3 min, Vector3 max, int slot, int first, int end)> blocks = new();
            Matrix4x4 inverse;

            internal void Read(Mesh mesh, Matrix4x4 worldToLocal)
            {
                inverse = worldToLocal;
                mesh.GetVertices(vertices);
                blocks.Clear();
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                    while (indices.Count <= sub) indices.Add(new List<int>());
                    var ids = indices[sub];
                    mesh.GetTriangles(ids, sub);
                    for (int i = 0; i < ids.Count; i += BlockSize)
                    {
                        int end = Mathf.Min(i + BlockSize, ids.Count);
                        var min = vertices[ids[i]];
                        var max = min;
                        for (int j = i + 1; j < end; j++)
                        {
                            var p = vertices[ids[j]];
                            if (p.x < min.x) min.x = p.x;
                            if (p.x > max.x) max.x = p.x;
                            if (p.y < min.y) min.y = p.y;
                            if (p.y > max.y) max.y = p.y;
                            if (p.z < min.z) min.z = p.z;
                            if (p.z > max.z) max.z = p.z;
                        }
                        blocks.Add((min, max, sub, i, end));
                    }
                }
            }

            internal bool Closer(Ray ray, ref float nearest, out Vector3 normal, out int slot)
            {
                normal = default;
                slot = -1;
                var origin = inverse.MultiplyPoint3x4(ray.origin);
                var direction = inverse.MultiplyVector(ray.direction);
                var end = origin + nearest * direction;
                var min = Vector3.Min(origin, end);
                var max = Vector3.Max(origin, end);
                foreach (var block in blocks)
                {
                    if (block.min.x > max.x || block.max.x < min.x ||
                        block.min.y > max.y || block.max.y < min.y ||
                        block.min.z > max.z || block.max.z < min.z) continue;
                    var ids = indices[block.slot];
                    for (int i = block.first; i < block.end; i += 3)
                    {
                        var a = vertices[ids[i]];
                        var ab = vertices[ids[i + 1]] - a;
                        var ac = vertices[ids[i + 2]] - a;
                        if (!Intersect(origin, direction, a, ab, ac, out float distance) || distance >= nearest) continue;
                        nearest = distance;
                        normal = Vector3.Cross(ab, ac);
                        slot = block.slot;
                    }
                }
                if (slot < 0) return false;
                normal = SurfaceNormal(inverse, normal);
                if (Vector3.Dot(normal, ray.direction) > 0) normal = -normal;
                return true;
            }
        }
    }
}
