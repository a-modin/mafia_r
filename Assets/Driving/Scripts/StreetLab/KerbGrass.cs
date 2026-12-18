using System.Collections.Generic;
using UnityEngine;

namespace Driving.Streets
{
    // One visual mesh for all the grass in the joints, separate from the wheel colliders.
    internal sealed class KerbGrass
    {
        internal readonly GameObject root;
        internal readonly Mesh mesh = new() { name = "Трава в швах" };
        readonly List<Vector3> vertices = new();
        readonly List<Color> colours = new();
        readonly List<Vector4> uv = new();
        readonly List<int> indices = new();

        internal KerbGrass(Transform parent, Material material)
        {
            var go = root = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        internal void Clear()
        {
            vertices.Clear();
            colours.Clear();
            uv.Clear();
            indices.Clear();
        }

        internal void Add(Vector4 root)
        {
            float size = .055f + root.w * .076f;
            for (int i = 0; i < 9; i++)
            {
                float angle = root.w * 17 + i * 2.4f;
                Vector3 dir = new(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                Vector3 basePoint = (Vector3)root + dir * (.003f * i);
                Vector3 side = Vector3.Cross(dir, Vector3.up) * (.055f * size);
                Vector3 tip = basePoint + size * (dir * (.13f + .085f * i) + Vector3.up * (1 - i * .081f + .13f * Mathf.Cos(angle * 3)));
                int start = vertices.Count;
                vertices.Add(basePoint - side);
                vertices.Add(basePoint + side);
                vertices.Add(tip);
                colours.Add(new Color(.125f,.115f,.04f));
                colours.Add(new Color(.18f,.195f,.054f));
                colours.Add(Color.Lerp(new Color(.36f,.45f,.12f),new Color(.65f,.56f,.24f),i / 9f));
                for (int j = 0; j < 3; j++) uv.Add(new Vector4(0,0,0,-2));
                indices.Add(start); indices.Add(start+1); indices.Add(start+2);
                indices.Add(start); indices.Add(start+2); indices.Add(start+1);
            }
        }

        internal void Upload()
        {
            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            // Both sides of each blade receive the same sky light.
            for (int i = 0; i < vertices.Count; i++) vertices[i] = Vector3.up;
            mesh.SetNormals(vertices);
        }
    }
}
