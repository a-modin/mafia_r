using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Driving
{
    public sealed partial class MarketCrate
    {
        const string LodMeshName = "Crate boards LOD1";
        LODGroup lod;
        Mesh farMesh;
        MeshRenderer farRenderer;

        // Only physical crates use LOD. The model viewer and placement ghost
        // always keep the original parts and their individual materials.
        internal void EnableLod()
        {
            if (lod || !wood) return;
            crateParts ??= System.Array.FindAll(GetComponentsInChildren<MeshRenderer>(true),
                r => r.sharedMaterial == wood || r.sharedMaterial == iron);
            var child = new GameObject(LodMeshName) { layer = gameObject.layer };
            child.transform.SetParent(transform, false);
            farMesh = new Mesh { name = LodMeshName };
            child.AddComponent<MeshFilter>().sharedMesh = farMesh;
            farRenderer = child.AddComponent<MeshRenderer>();
            farRenderer.sharedMaterial = wood;
            var block = new MaterialPropertyBlock();
            block.SetFloat("_Combined", 1f);
            farRenderer.SetPropertyBlock(block);
            lod = gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.085f, crateParts), new LOD(0, new Renderer[] { farRenderer }) });
            RefreshLod();
        }

        void RefreshLod()
        {
            farRenderer.gameObject.SetActive(!IsPallet);
            lod.enabled = !IsPallet;
            if (IsPallet) return;
            Builder.Build(crateParts, wood, farMesh);
            lod.localReferencePoint = farMesh.bounds.center;
            lod.size = .61f;
        }

        // Reuse temporary buffers on the main thread. Each crate has its own
        // mesh, rebuilt only when its layout or damage changes.
        static class Builder
        {
            static readonly List<Vector3> points = new(), normals = new(), source = new();
            static readonly List<Vector2> uv = new(), sourceUV = new();
            static readonly List<Vector4> centers = new(), strips = new();
            static readonly List<int> indices = new();
            // Intact planks share the FBX meshes. Let the cached UVs expire
            // with their source, including per-crate broken planks.
            static readonly ConditionalWeakTable<Mesh, Vector2[]> cornerUV = new();
            static readonly float[] distances = new float[8];

            static Vector2[] SampleCorners(Mesh board)
            {
                var bounds = board.bounds;
                var corners = new Vector2[8];
                // Sample the original UV nearest each corner, including shortened rails.
                board.GetVertices(source);
                board.GetUVs(0, sourceUV);
                System.Array.Fill(distances, float.MaxValue);
                for (int i = 0; i < source.Count; i++)
                {
                    var d = source[i] - bounds.center;
                    int k = (d.x > 0 ? 1 : 0) | (d.y > 0 ? 2 : 0) | (d.z > 0 ? 4 : 0);
                    float dist = (bounds.extents - new Vector3(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z))).sqrMagnitude;
                    if (dist >= distances[k]) continue;
                    distances[k] = dist;
                    corners[k] = sourceUV[i];
                }
                return corners;
            }

            internal static void Build(MeshRenderer[] parts, Material wood, Mesh mesh)
            {
                points.Clear(); normals.Clear(); uv.Clear(); indices.Clear();
                centers.Clear(); strips.Clear();
                var block = new MaterialPropertyBlock();
                foreach (var part in parts)
                {
                    if (!part.gameObject.activeSelf || part.sharedMaterial != wood) continue;
                    part.GetPropertyBlock(block);
                    var t = part.transform;
                    var board = part.GetComponent<MeshFilter>().sharedMesh;
                    var bounds = board.bounds;
                    var corners = cornerUV.GetValue(board, SampleCorners);
                    var center = block.GetVector("_Center");
                    var rail = block.GetVector("_Rail");
                    var matrix = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
                    Face(0, 4, 6, 2, Vector3.left);
                    Face(1, 3, 7, 5, Vector3.right);
                    Face(0, 1, 5, 4, Vector3.down);
                    Face(2, 6, 7, 3, Vector3.up);
                    Face(0, 2, 3, 1, Vector3.back);
                    Face(4, 5, 7, 6, Vector3.forward);

                    void Face(int a, int b, int c, int d, Vector3 normal)
                    {
                        int start = points.Count;
                        var n = t.localRotation * normal;
                        Add(a); Add(b); Add(c); Add(d);
                        indices.Add(start); indices.Add(start+1); indices.Add(start+2);
                        indices.Add(start); indices.Add(start+2); indices.Add(start+3);
                        void Add(int k)
                        {
                            var lo = bounds.min;
                            var hi = bounds.max;
                            points.Add(matrix.MultiplyPoint3x4(new Vector3((k&1)==0 ? lo.x : hi.x,
                                (k&2)==0 ? lo.y : hi.y, (k&4)==0 ? lo.z : hi.z)));
                            normals.Add(n);
                            uv.Add(corners[k]);
                            centers.Add(center);
                            strips.Add(rail);
                        }
                    }
                }
                mesh.Clear();
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv);
                mesh.SetUVs(1, centers);
                mesh.SetUVs(2, strips);
                mesh.SetTriangles(indices, 0);
            }
        }
    }
}
