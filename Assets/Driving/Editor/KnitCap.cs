using System.Linq;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Driving.Editor
{
    internal static class KnitCap
    {
        internal const string Folder = "Assets/Driving/Models/GopnikFriend/";

        internal static void Attach(Animator animator)
        {
            var skin = animator.GetComponentInChildren<SkinnedMeshRenderer>();
            var baked = new Mesh();
            skin.BakeMesh(baked);
            var vertices = baked.vertices.Select(v => skin.transform.position + skin.transform.rotation * v).ToArray();
            Object.DestroyImmediate(baked);
            float top = vertices.Max(v => v.y);
            float unit = (top - vertices.Min(v => v.y)) / 1.8f;
            var skull = new Bounds(new Vector3(0, top, vertices.First(v => v.y == top).z), Vector3.zero);
            foreach (var v in vertices)
                if (v.y >= top - .085f * unit) skull.Encapsulate(v);
            float width = skull.size.x + .019f * unit;
            float depth = skull.size.z + .022f * unit;
            Debug.Log($"Knit cap fit: {width:F3} x {depth:F3}, scale {unit:F3}, skull {skull}");
            var hat = new GameObject("Шапка");
            hat.transform.position = new Vector3(skull.center.x, top - .039f * unit, skull.center.z);
            hat.transform.rotation = Quaternion.Euler(-9, 0, 0);
            hat.transform.SetParent(animator.GetBoneTransform(HumanBodyBones.Head), true);
            hat.AddComponent<MeshFilter>().sharedMesh = Save(Build(width, depth, unit), "Knit.asset");
            var fabric = Save(KnitTexture(), "Ribs.asset");
            var mat = new Material(Shader.Find("Standard")) { mainTexture = fabric };
            mat.SetFloat("_Glossiness", .025f);
            hat.AddComponent<MeshRenderer>().sharedMaterial = Save(mat, "Knit.mat");
            var loose = animator.gameObject.AddComponent<LooseHat>();
            loose.hat = hat.transform;
            loose.mass = .1f;
            loose.colliderSize = new Vector3(width, .121f * unit, depth);
            loose.enabled = false;
        }

        static T Save<T>(T value, string file) where T : Object
        {
            value.name = System.IO.Path.GetFileNameWithoutExtension(file);
            var previous = AssetDatabase.LoadAssetAtPath<T>(Folder + file);
            if (!previous)
            {
                AssetDatabase.CreateAsset(value, Folder + file);
                return value;
            }
            EditorUtility.CopySerialized(value, previous);
            Object.DestroyImmediate(value);
            EditorUtility.SetDirty(previous);
            return previous;
        }

        static Mesh Build(float width, float depth, float unit)
        {
            // Profile from inside the rolled hem over the fold to the crown, in millimetres.
            (float radius, float height)[] rings = {
                (.76f,-48), (.80f,-59), (1.03f,-60), (1.06f,-55), (1.06f,-7),
                (1.04f,-2), (.993f,0), (.99f,8), (.95f,25), (.85f,41),
                (.70f,54), (.50f,64), (.27f,70), (.10f,72), (0,73)
            };
            const int sides = 40;
            var verts = new Vector3[rings.Length * (sides + 1)];
            var uv = new Vector2[verts.Length];
            var triangles = new System.Collections.Generic.List<int>();
            for (int j = 0; j < rings.Length; j++)
            for (int i = 0; i <= sides; i++)
            {
                int k = j * (sides + 1) + i;
                float u = (float)i / sides;
                float angle = (u - .5f) * 2 * PI;
                var (radius, height) = rings[j];
                verts[k] = new Vector3(width * Sin(angle) * radius / 2, height * .001f * unit,
                    depth * Cos(angle) * radius / 2);
                uv[k] = new Vector2(u, (height + 60) / 133);
                if (i == sides || j == rings.Length - 1) continue;
                int next = k + sides + 1;
                triangles.AddRange(new[] { k, k + 1, next });
                if (j < rings.Length - 2) triangles.AddRange(new[] { next, k + 1, next + 1 });
            }
            var mesh = new Mesh { vertices = verts, uv = uv, triangles = triangles.ToArray() };
            mesh.RecalculateNormals();
            var normals = mesh.normals;
            for (int j = 0; j < rings.Length; j++)
            {
                int start = j * (sides + 1);
                normals[start] = normals[start + sides] = (normals[start] + normals[start + sides]).normalized;
            }
            for (int i = verts.Length - sides - 1; i < verts.Length; i++) normals[i] = Vector3.up;
            mesh.normals = normals;
            mesh.RecalculateTangents();
            return mesh;
        }

        static Texture2D KnitTexture()
        {
            const int w = 1024, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, true);
            var pixels = new Color32[w*h];
            var random = new System.Random(95);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + .5f) / w, v = (y + .5f) / h;
                float rib = Abs(Repeat(u * 96, 1) - .5f);
                float yarn = Cos(2 * PI * (v * 34 + rib));
                float light = .64f + .29f * Cos(rib * 2 * PI) + .13f * yarn + .27f * (float)random.NextDouble();
                if (x < 4 || x >= w-4) light *= .65f;
                bool tag = Abs(u - .35f) < .014f && v > .33f && v < .438f;
                pixels[y*w+x] = tag ? new Color(.26f,.065f,.10f) * (.8f + light*.2f)
                    : new Color(.097f,.094f,.105f) * light;
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }
    }
}
