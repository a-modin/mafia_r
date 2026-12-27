using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Driving.Editor
{
    // Only the skirts of the overcoat need a cloth solver. Split below the waist
    // in the one-unit Tripo bind pose and keep the original skin along the join.
    public sealed class FsbCoatImport : AssetPostprocessor
    {
        // Split after GarmentWeights so both sides of the seam deform identically.
        public override int GetPostprocessOrder() => 200;

        void OnPostprocessModel(GameObject model)
        {
            if (assetPath != "Assets/Driving/Models/Fsb/FsbCoat.fbx") return;
            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            var source = skin.sharedMesh;
            var vertices = source.vertices;
            var points = vertices.Select(skin.transform.TransformPoint).ToArray();
            var triangles = source.triangles;
            // Weld across UV seams for connectivity only. The trousers and shoes
            // are separate islands, even where they touch the lining.
            var edges = new Dictionary<Vector3, List<int>>();
            var pending = new Stack<Vector3>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                if (points[triangles[i]].y > .54f || points[triangles[i+1]].y > .54f ||
                    points[triangles[i+2]].y > .54f) continue;
                for (int j = i; j < i + 3; j++)
                {
                    var p = points[triangles[j]];
                    if (!edges.TryGetValue(p, out var faces)) edges[p] = faces = new();
                    faces.Add(i);
                    if (Mathf.Abs(p.x) > .15f) pending.Push(p);
                }
            }
            var hem = new HashSet<int>();
            while (pending.Count > 0)
            {
                var point = pending.Pop();
                if (!edges.Remove(point, out var faces)) continue;
                foreach (var face in faces)
                    if (hem.Add(face))
                        for (int j = face; j < face + 3; j++) pending.Push(points[triangles[j]]);
            }

            // Keep the triangle order deterministic: Unity stores the painted
            // Cloth coefficients by particle index on the prefab.
            var body = new List<int>();
            var skirt = new List<int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var target = hem.Contains(i) ? skirt : body;
                for (int j = i; j < i + 3; j++) target.Add(triangles[j]);
            }
            var ids = skirt.Distinct().ToArray();
            var remap = new int[vertices.Length];
            for (int i = 0; i < ids.Length; i++) remap[ids[i]] = i;
            T[] SelectHem<T>(T[] data) => ids.Select(i => data[i]).ToArray();
            // The automatic skin binds even the tips to the thighs. Let the
            // bottom follow the bend of the knee without moving the waist seam.
            var weights = SelectHem(source.boneWeights);
            var bones = skin.bones;
            int left = System.Array.FindIndex(bones, b => b.name == "Left_LowerLeg");
            int right = System.Array.FindIndex(bones, b => b.name == "Right_LowerLeg");
            var mix = new GarmentWeights.WeightMix();
            for (int i = 0; i < ids.Length; i++)
            {
                var p = points[ids[i]];
                float knee = Mathf.InverseLerp(.365f, .22f, p.y) * Mathf.InverseLerp(.01f, .09f, p.z);
                if (knee == 0) continue;
                mix.Add(weights[i], 1f - .45f * knee);
                mix.Add(p.x < 0 ? left : right, .45f * knee);
                weights[i] = mix.Finish();
            }
            var clothMesh = new Mesh
            {
                name = "Coat hem",
                vertices = SelectHem(vertices),
                normals = SelectHem(source.normals),
                tangents = SelectHem(source.tangents),
                uv = SelectHem(source.uv),
                bindposes = source.bindposes,
                boneWeights = weights,
                triangles = skirt.Select(i => remap[i]).ToArray()
            };
            source.triangles = body.ToArray();
            context.AddObjectToAsset("CoatHem", clothMesh);
            var cloth = new GameObject("Coat hem").AddComponent<SkinnedMeshRenderer>();
            cloth.transform.SetParent(skin.transform, false);
            cloth.sharedMesh = clothMesh;
            cloth.quality = skin.quality;
            cloth.bones = skin.bones;
            cloth.rootBone = skin.rootBone;
            cloth.localBounds = skin.localBounds;
            cloth.sharedMaterials = skin.sharedMaterials;
        }
    }
}
