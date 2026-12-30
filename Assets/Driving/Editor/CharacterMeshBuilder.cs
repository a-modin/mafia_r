using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Driving.Editor
{
    public static class CharacterMeshBuilder
    {
        const string Folder = "Assets/Driving/Resources/";
        static readonly string[] Models = { "TripoHero/Hero", "Gopnik/Gopnik", "WinterWoman/WinterWoman" };

        [MenuItem("Driving/Rebuild low detail characters")]
        public static void Build()
        {
            var pairs = new List<CharacterMeshes.Pair>();
            foreach (var model in Models)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/{model}.fbx");
                var renderer = prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
                var full = renderer.sharedMesh;
                var low = Simplify(full);
                var path = Folder + prefab.name + "Low.asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing)
                {
                    EditorUtility.CopySerialized(low, existing);
                    Object.DestroyImmediate(low);
                    low = existing;
                }
                else AssetDatabase.CreateAsset(low, path);
                var body = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Driving/Models/{model}.mat");
                var atlas = new CharacterAtlas(full, low);
                var color = atlas.Bake(body.mainTexture, Folder + prefab.name + "Low.png");
                var pair = new CharacterMeshes.Pair {
                    full = full, low = low, body = body, imported = renderer.sharedMaterial,
                    simple = LowMaterial(body, color, null)
                };
                if (full.subMeshCount > 1)
                {
                    pair.clothing = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Models/TripoHero/PlaygroundClothing.mat");
                    var mask = atlas.Bake(pair.clothing.GetTexture("_ClothMask"), Folder + "ClothingLow.png", true);
                    pair.simpleClothing = LowMaterial(pair.clothing, color, mask);
                }
                pairs.Add(pair);
                Debug.Log($"{model}: {full.triangles.Length/3} -> {low.triangles.Length/3} triangles, {low.vertexCount} vertices");
            }
            AddNpcModels(pairs);
            SaveCatalog(pairs);
        }

        static void SaveCatalog(List<CharacterMeshes.Pair> pairs)
        {
            const string asset = Folder + "CharacterMeshes.asset";
            var catalog = AssetDatabase.LoadAssetAtPath<CharacterMeshes>(asset);
            if (!catalog)
            {
                catalog = ScriptableObject.CreateInstance<CharacterMeshes>();
                AssetDatabase.CreateAsset(catalog, asset);
            }
            catalog.models = pairs.ToArray();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Driving/Rebuild additional NPC meshes")]
        public static void BuildNpcs()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<CharacterMeshes>(Folder + "CharacterMeshes.asset");
            var pairs = catalog.models.Where(p => p.body).ToList();
            AddNpcModels(pairs);
            SaveCatalog(pairs);
        }

        static void AddNpcModels(List<CharacterMeshes.Pair> pairs)
        {
            // Both dog prefabs share geometry but use different materials.
            foreach (var key in new[] { "GopnikFriend", "YoungWoman", "WalkingGrandmother", "Grandmother",
                "ElderlyMan", "MilitiaOfficer", "FsbOfficer", "FsbCoat", "CourtyardDog", "CityPigeon" })
            {
                var prefab = Resources.Load<GameObject>(key);
                int part = 0;
                foreach (var skin in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var full = skin.sharedMesh;
                    var low = ReduceNpc(full);
                    var path = $"{Folder}{key}Part{part++}Low.asset";
                    var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (existing)
                    {
                        EditorUtility.CopySerialized(low, existing);
                        Object.DestroyImmediate(low);
                        low = existing;
                    }
                    else AssetDatabase.CreateAsset(low, path);
                    pairs.Add(new CharacterMeshes.Pair { full = full, low = low });
                    Debug.Log($"{key}: {full.triangles.Length/3} -> {low.triangles.Length/3} triangles");
                }
            }
        }

        // Retain original UV seams and material slots, including per-instance outfits.
        static Mesh ReduceNpc(Mesh source)
        {
            var copy = Object.Instantiate(source);
            try
            {
                MeshLodUtility.GenerateMeshLods(copy, 3);
                var used = new List<int>();
                var remap = new Dictionary<int, int>();
                var parts = new List<int[]>();
                for (int sub = 0; sub < source.subMeshCount; sub++)
                {
                    var indices = copy.GetIndices(sub, copy.lodCount - 1, true);
                    if (indices.Length == 0) indices = source.GetTriangles(sub);
                    for (int i = 0; i < indices.Length; i++)
                    {
                        int old = indices[i];
                        if (!remap.TryGetValue(old, out int index))
                        {
                            remap.Add(old, index = used.Count);
                            used.Add(old);
                        }
                        indices[i] = index;
                    }
                    parts.Add(indices);
                }
                T[] Pack<T>(T[] data) => data.Length == 0 ? data : used.Select(i => data[i]).ToArray();
                var result = new Mesh {
                    name = source.name + " Low",
                    vertices = Pack(source.vertices), normals = Pack(source.normals),
                    tangents = Pack(source.tangents), uv = Pack(source.uv),
                    colors32 = Pack(source.colors32), bindposes = source.bindposes,
                    boneWeights = Pack(source.boneWeights), subMeshCount = parts.Count
                };
                for (int i = 0; i < parts.Count; i++) result.SetTriangles(parts[i], i, false);
                // GrandmotherClothes uses bind-pose coordinates in TEXCOORD2.
                var rest = new List<Vector3>();
                source.GetUVs(2, rest);
                if (rest.Count > 0) result.SetUVs(2, Pack(rest.ToArray()));
                for (int shape = 0; shape < source.blendShapeCount; shape++)
                {
                    var delta = new Vector3[source.vertexCount];
                    var normals = new Vector3[source.vertexCount];
                    var tangents = new Vector3[source.vertexCount];
                    for (int frame = 0; frame < source.GetBlendShapeFrameCount(shape); frame++)
                    {
                        source.GetBlendShapeFrameVertices(shape, frame, delta, normals, tangents);
                        result.AddBlendShapeFrame(source.GetBlendShapeName(shape),
                            source.GetBlendShapeFrameWeight(shape, frame), Pack(delta), Pack(normals), Pack(tangents));
                    }
                }
                result.bounds = source.bounds;
                return result;
            }
            finally { Object.DestroyImmediate(copy); }
        }

        static Material LowMaterial(Material original, Texture color, Texture mask)
        {
            string path = Folder + original.name + "Low.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(original);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = original.shader;
                mat.CopyPropertiesFromMaterial(original);
            }
            mat.mainTexture = color;
            // Tangent-space maps from the old chart layout cannot be reused.
            mat.SetTexture("_BumpMap", null);
            mat.SetTexture("_MetallicGlossMap", null);
            mat.DisableKeyword("_NORMALMAP");
            mat.DisableKeyword("_METALLICGLOSSMAP");
            if (mask) mat.SetTexture("_ClothMask", mask);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Vector2[] SimplifyBody(Mesh source, out int[] indices, Vector3[] normals)
        {
            var body = new Mesh();
            try
            {
                var positions = source.vertices;
                var unique = new Dictionary<Vector3,int>();
                var first = new List<int>();
                indices = source.GetTriangles(0);
                var welded = indices.Select(i => {
                    var p = positions[i];
                    if (!unique.TryGetValue(p, out int id))
                    {
                        unique.Add(p, id = unique.Count);
                        first.Add(i);
                    }
                    return id;
                }).ToArray();
                body.vertices = first.Select(i => positions[i]).ToArray();
                body.triangles = welded;
                // Decimate welded geometry, independently of the dense original seams.
                MeshLodUtility.GenerateMeshLods(body, 3);
                var reduced = body.GetIndices(0, body.lodCount-1, true);
                indices = reduced.Select(i => first[i]).ToArray();
                body.Clear();
                body.vertices = first.Select(i => positions[i]).ToArray();
                body.triangles = reduced;
                body.RecalculateNormals();
                var smooth = body.normals;
                // Opposite faces of thin cloth can cancel after welding.
                // Keep the source normal there to avoid bright lighting artifacts.
                foreach (int i in reduced)
                    if (smooth[i].sqrMagnitude > .5f) normals[first[i]] = smooth[i];
                UnwrapParam.SetDefaults(out var settings);
                settings.packMargin = .008f;
                return Unwrapping.GeneratePerTriangleUV(body, settings);
            }
            finally { Object.DestroyImmediate(body); }
        }

        static Mesh Simplify(Mesh source)
        {
            var copy = Object.Instantiate(source);
            try
            {
                if (copy.subMeshCount > 1) MeshLodUtility.GenerateMeshLods(copy, 1);
                var normals = source.normals;
                var parts = new List<int[]>();
                var remap = new Dictionary<(int,Vector2), int>();
                var mapped = new List<Vector2>();
                var original = source.uv;
                var used = new List<int>();
                for (int sub = 0; sub < copy.subMeshCount; sub++)
                {
                    int[] indices;
                    Vector2[] atlas = null;
                    if (sub == 0) atlas = SimplifyBody(source, out indices, normals);
                    else if (sub == 3) indices = copy.GetIndices(sub, copy.lodCount-1, true);
                    else indices = source.GetTriangles(sub); // Preserve facial features and eyes.
                    for (int i = 0; i < indices.Length; i++)
                    {
                        int old = indices[i];
                        var coord = atlas == null ? original[old] : atlas[i];
                        if (!remap.TryGetValue((old,coord), out int index))
                        {
                            remap.Add((old,coord), index = used.Count);
                            mapped.Add(coord);
                            used.Add(old);
                        }
                        indices[i] = index;
                    }
                    parts.Add(indices);
                }
                // Compact every vertex stream with the same mapping, retaining bone indices.
                T[] Pack<T>(T[] data) => data.Length == 0 ? data : used.Select(i => data[i]).ToArray();
                var result = new Mesh {
                    name = source.name + " Low",
                    vertices = Pack(source.vertices), normals = Pack(normals),
                    uv = mapped.ToArray(),
                    bindposes = source.bindposes, boneWeights = Pack(source.boneWeights),
                    subMeshCount = parts.Count
                };
                for (int i = 0; i < parts.Count; i++) result.SetTriangles(parts[i], i, true);
                result.RecalculateTangents();
                result.bounds = source.bounds;
                return result;
            }
            finally { Object.DestroyImmediate(copy); }
        }
    }
}
