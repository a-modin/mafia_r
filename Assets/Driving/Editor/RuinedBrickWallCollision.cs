using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Driving.Editor
{
    internal static class RuinedBrickWallCollision
    {
        // Measured in the wall prefab's coordinates, after the model is scaled to 12 m.
        // Detached rubble stays below this height. Keep the entire connected masonry above it,
        // including its lowest courses, openings and irregular edges.
        const float StandingMasonryHeight = 1f;
        const float WeldCellsPerMetre = 10000f;
        static string MeshPath => Path.Combine(Path.GetDirectoryName(RuinedBrickWallInstaller.PrefabPath), "Standing Masonry Collision.asset");

        [MenuItem("Driving/Rebuild ruined wall collider")]
        public static void RebuildPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(RuinedBrickWallInstaller.PrefabPath);
            try
            {
                var visualMeshes = root.GetComponentsInChildren<MeshFilter>()
                    .Where(filter => filter.sharedMesh && AssetDatabase.GetAssetPath(filter.sharedMesh).EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));
                Build(root, visualMeshes);
                PrefabUtility.SaveAsPrefabAsset(root, RuinedBrickWallInstaller.PrefabPath);
                AssetDatabase.SaveAssets();
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        internal static void Build(GameObject root, IEnumerable<MeshFilter> visualMeshes)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var filter in visualMeshes)
            {
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.isReadable) continue;
                AppendMasonry(mesh, root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix, vertices, triangles);
            }
            if (triangles.Count == 0) throw new InvalidOperationException("No standing masonry found for the wall collider.");

            var generated = new Mesh { name = "Standing Masonry Collision", indexFormat = IndexFormat.UInt32 };
            generated.SetVertices(vertices);
            generated.SetTriangles(triangles, 0);
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (saved)
            {
                EditorUtility.CopySerialized(generated, saved);
                Object.DestroyImmediate(generated);
                EditorUtility.SetDirty(saved);
            }
            else
            {
                saved = generated;
                AssetDatabase.CreateAsset(saved, MeshPath);
            }
            var body = root.GetComponent<MeshCollider>();
            foreach (var collider in root.GetComponentsInChildren<MeshCollider>())
                if (collider != body) Object.DestroyImmediate(collider);
            if (!body) body = root.AddComponent<MeshCollider>();
            body.sharedMesh = null;
            body.sharedMesh = saved;
        }

        static void AppendMasonry(Mesh mesh, Matrix4x4 toWall, List<Vector3> vertices, List<int> triangles)
        {
            var points = mesh.vertices;
            var faces = mesh.triangles;
            var parents = new int[points.Length];
            var welded = new int[points.Length];
            var pointOwners = new Dictionary<Vector3Int, int>(points.Length);
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = toWall.MultiplyPoint3x4(points[i]);
                var key = Vector3Int.RoundToInt(points[i] * WeldCellsPerMetre);
                if (!pointOwners.TryGetValue(key, out int owner)) pointOwners.Add(key, owner = i);
                welded[i] = owner;
                parents[i] = i;
            }
            int Find(int i)
            {
                while (parents[i] != i)
                {
                    parents[i] = parents[parents[i]];
                    i = parents[i];
                }
                return i;
            }
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = Find(welded[faces[i]]);
                parents[Find(welded[faces[i + 1]])] = a;
                parents[Find(welded[faces[i + 2]])] = a;
            }
            var standing = new HashSet<int>();
            for (int i = 0; i < points.Length; i++)
                if (points[i].y >= StandingMasonryHeight) standing.Add(Find(welded[i]));

            var remap = new Dictionary<int, int>();
            int AppendVertex(int index)
            {
                if (remap.TryGetValue(index, out int existing)) return existing;
                remap.Add(index, vertices.Count);
                vertices.Add(points[index]);
                return vertices.Count - 1;
            }
            bool mirrored = toWall.determinant < 0f;
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = welded[faces[i]], b = welded[faces[i + 1]], c = welded[faces[i + 2]];
                if (a == b || b == c || a == c || !standing.Contains(Find(a))) continue;
                triangles.Add(AppendVertex(a));
                triangles.Add(AppendVertex(mirrored ? c : b));
                triangles.Add(AppendVertex(mirrored ? b : c));
            }
        }
    }
}
