using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Main-thread scratch buffers shared by the model viewer and vehicle strikes.
    internal static class MeshPick
    {
        static readonly List<Vector3> pickVertices = new();
        static readonly List<int> pickIndices = new();

        internal static bool Closer(Renderer renderer, Ray ray, ref float nearest)
        {
            bool hit = false;
            if (!renderer || !(renderer is MeshRenderer) || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                !renderer.bounds.IntersectRay(ray, out float entry) || entry > nearest ||
                !renderer.TryGetComponent<MeshFilter>(out var filter)) return false;
            var mesh = filter.sharedMesh;
            if (!mesh || !mesh.isReadable) return false;
            var inverse = renderer.transform.worldToLocalMatrix;
            var origin = inverse.MultiplyPoint3x4(ray.origin);
            // Keep the original parameterization so distances agree across scaled meshes.
            var direction = inverse.MultiplyVector(ray.direction);
            mesh.GetVertices(pickVertices);
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                if (mesh.GetTopology(submesh) != MeshTopology.Triangles) continue;
                mesh.GetTriangles(pickIndices, submesh);
                for (int i = 0; i < pickIndices.Count; i += 3)
                {
                    var a = pickVertices[pickIndices[i]];
                    var ab = pickVertices[pickIndices[i + 1]] - a;
                    var ac = pickVertices[pickIndices[i + 2]] - a;
                    var cross = Vector3.Cross(direction, ac);
                    float determinant = Vector3.Dot(ab, cross);
                    if (Mathf.Abs(determinant) < 1e-10f) continue;
                    var delta = origin - a;
                    float u = Vector3.Dot(delta, cross) / determinant;
                    if (u < 0 || u > 1) continue;
                    var q = Vector3.Cross(delta, ab);
                    float v = Vector3.Dot(direction, q) / determinant;
                    if (v < 0 || u + v > 1) continue;
                    float distance = Vector3.Dot(ac, q) / determinant;
                    if (distance <= 0 || distance >= nearest) continue;
                    nearest = distance;
                    hit = true;
                }
            }
            return hit;
        }
    }
}
