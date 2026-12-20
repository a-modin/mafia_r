using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class MarketCrate
    {
        // Mesh.Set* copies the buffers on the main thread, so all crates reuse these four builders.
        static readonly Chunk[] builders = { new(), new(), new(), new() };

        // Only visible planks contribute. Keep the dimensions of existing half-boards
        // and posts, but replace bevels and individual nails by one mesh per chunk.
        internal Mesh[] Fracture(int count, bool acrossX, out Material material)
        {
            material = wood;
            for (int i = 0; i < count; i++) builders[i].Clear();
            int index = 0;
            foreach (var filter in GetComponentsInChildren<MeshFilter>())
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!renderer || renderer.sharedMaterial != wood && renderer.sharedMaterial != iron) continue;
                renderer.enabled = false;
                if (renderer.sharedMaterial == iron) continue;
                var part = filter.transform;
                var b = filter.sharedMesh.bounds;
                var center = part.localPosition + part.localRotation * Vector3.Scale(b.center, part.localScale);
                var extent = part.localRotation * Vector3.Scale(b.extents, part.localScale);
                var half = new Vector3(Mathf.Abs(extent.x), Mathf.Abs(extent.y), Mathf.Abs(extent.z));
                int axis = half.x > half.z ? 0 : 2;
                if (half.y > half[axis]) axis = 1;
                bool cut = axis != 1 && (count == 4 || (axis == 0) == acrossX)
                    && Mathf.Abs(center[axis]) < half[axis] * .45f;
                index++;
                for (int end = 0; end < (cut ? 2 : 1); end++)
                {
                    bool right = cut && axis == 0 ? end == 1 : center.x >= 0;
                    bool back = cut && axis == 2 ? end == 1 : center.z >= 0;
                    int group = count == 4 ? (right ? 1 : 0) + (back ? 2 : 0)
                        : ((acrossX ? right : back) ? 1 : 0);
                    builders[group].Plank(center, half, axis, index, cut, end);
                }
            }
            var result = new Mesh[count];
            for (int i = 0; i < count; i++) result[i] = builders[i].Build();
            return result;
        }

        internal void RestoreBoards()
        {
            foreach (var part in GetComponentsInChildren<MeshRenderer>(true))
                if (part.sharedMaterial == wood || part.sharedMaterial == iron) part.enabled = true;
        }

        sealed class Chunk
        {
            readonly List<Vector3> vertices = new(512);
            readonly List<Vector2> uv = new(512);
            readonly List<Color32> colors = new(512);
            readonly List<int> triangles = new(768);
            Vector3 grain, width;
            float strip;

            internal void Clear()
            {
                vertices.Clear();
                uv.Clear();
                colors.Clear();
                triangles.Clear();
            }

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool fresh = false)
            {
                int i = vertices.Count;
                Add(a); Add(b); Add(c); Add(d);
                triangles.Add(i); triangles.Add(i+1); triangles.Add(i+2);
                triangles.Add(i); triangles.Add(i+2); triangles.Add(i+3);
                void Add(Vector3 p)
                {
                    vertices.Add(p);
                    uv.Add(new Vector2(.5f + Vector3.Dot(p, grain) * 1.5f, strip + Vector3.Dot(p, width) * 1.6f));
                    colors.Add(new Color32(fresh ? (byte)255 : (byte)0, 0, 0, 255));
                }
            }

            internal void Plank(Vector3 center, Vector3 half, int axis, int slot, bool cut, int end)
            {
                int wide = (axis + 1) % 3, thin = (axis + 2) % 3;
                if (half[wide] < half[thin]) (wide, thin) = (thin, wide);
                grain = Vector3.zero; grain[axis] = 1;
                width = Vector3.zero; width[wide] = 1;
                var depth = Vector3.Cross(grain, width) * half[thin];
                strip = (slot * .173f) % 1;
                int steps = cut ? 7 : 1;
                // Both halves use the same irregular cut across the grain.
                Vector3 Edge(int step, int side)
                {
                    float x = side == 0 ? -half[axis] : half[axis];
                    if (cut && end != side)
                        x = .013f * Mathf.Sin(slot * 37f) + .019f * Mathf.Sin(step * 2.78f + slot * 17f)
                          + (end == 0 ? -.002f : .002f);
                    return center + grain * x + width * (half[wide] * (2f * step / steps - 1));
                }
                var a = Edge(0, 0);
                var b = Edge(0, 1);
                Quad(a-depth, b-depth, b+depth, a+depth);
                for (int i = 1; i <= steps; i++)
                {
                    var c = Edge(i, 1);
                    var d = Edge(i, 0);
                    Quad(a+depth, b+depth, c+depth, d+depth);
                    Quad(d-depth, c-depth, b-depth, a-depth);
                    Quad(a-depth, a+depth, d+depth, d-depth, cut && end == 1);
                    Quad(b-depth, c-depth, c+depth, b+depth, cut && end == 0);
                    a = d;
                    b = c;
                }
                Quad(a-depth, a+depth, b+depth, b-depth);
            }

            internal Mesh Build()
            {
                var mesh = new Mesh { name = "Часть деревянного ящика" };
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uv);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
