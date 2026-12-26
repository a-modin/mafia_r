using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Driving.Editor
{
    public sealed class YoungWomanImport : AssetPostprocessor
    {
        void OnPostprocessModel(GameObject model)
        {
            if (assetPath != "Assets/Driving/Models/YoungWoman/YoungWoman.fbx") return;

            // Tripo exports one material. Split the surfaces in this FBX's one-unit bind pose,
            // keeping its UVs, bone weights and original vertex normals intact.
            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = skin.sharedMesh;
            var vertices = mesh.vertices;
            // The automatic rig pulls the hem with the opposite knee on long steps.
            // Bind each side to the matching thigh and blend across the centre seam.
            var bones = skin.bones;
            int left = System.Array.FindIndex(bones, b => b.name == "Left_UpperLeg");
            int right = System.Array.FindIndex(bones, b => b.name == "Right_UpperLeg");
            var weights = mesh.boneWeights;
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = skin.transform.TransformPoint(vertices[i]);
                if (p.y < .294f || p.y > .417f) continue;
                float mix = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.04f, .04f, p.x));
                weights[i] = new BoneWeight {
                    boneIndex0 = mix > .5f ? right : left, weight0 = Mathf.Max(mix, 1 - mix),
                    boneIndex1 = mix > .5f ? left : right, weight1 = Mathf.Min(mix, 1 - mix)
                };
            }
            mesh.boneWeights = weights;
            var faces = mesh.triangles;
            var groups = new[] { new List<int>(), new List<int>(), new List<int>() };
            for (int i = 0; i < faces.Length; i += 3)
            {
                var center = (vertices[faces[i]] + vertices[faces[i + 1]] + vertices[faces[i + 2]]) / 3f;
                var point = skin.transform.TransformPoint(center);
                point.x = Mathf.Abs(point.x);
                var earring = point - new Vector3(.042f, .875f, .026f);
                var group = groups[point.y < .239f ? 1 : earring.sqrMagnitude < .012f * .012f ? 2 : 0];
                group.Add(faces[i]);
                group.Add(faces[i + 1]);
                group.Add(faces[i + 2]);
            }
            mesh.subMeshCount = groups.Length;
            for (int i = 0; i < groups.Length; i++) mesh.SetTriangles(groups[i], i, false);
            skin.sharedMaterials = new Material[groups.Length];
            skin.quality = SkinQuality.Bone4;
        }
    }
}
