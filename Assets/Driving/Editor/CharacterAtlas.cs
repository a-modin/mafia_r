using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Driving.Editor
{
    // Project the new body atlas onto the original surface in bind pose.
    // The source has thousands of UV islands, so interpolating old UVs across
    // collapsed edges would sample unrelated parts of the clothing and face.
    internal sealed class CharacterAtlas
    {
        const int Size = 1024;
        readonly Vector2[] lookup = new Vector2[Size * Size];
        readonly bool[] filled = new bool[Size * Size];
        readonly Vector3[] vertices;
        readonly Vector2[] uv;
        readonly int[] indices;
        readonly int[] faces;
        readonly Vector3[] centers;
        readonly Node root;

        sealed class Node
        {
            public Bounds bounds;
            public Node left, right;
            public int start, end;
        }

        public CharacterAtlas(Mesh source, Mesh target)
        {
            vertices = source.vertices;
            uv = source.uv;
            indices = source.GetTriangles(0);
            faces = Enumerable.Range(0, indices.Length / 3).Select(i => i * 3).ToArray();
            centers = faces.Select(i => (Vertex(i) + Vertex(i+1) + Vertex(i+2)) / 3).ToArray();
            root = Build(0, faces.Length);
            var positions = target.vertices;
            var atlas = target.uv;
            var tris = target.GetTriangles(0);
            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i+1], c = tris[i+2];
                Rasterize(atlas[a], atlas[b], atlas[c], positions[a], positions[b], positions[c]);
            }
            // Extend chart borders for bilinear filtering and mipmaps.
            for (int pass = 0; pass < 8; pass++)
            {
                var old = (bool[])filled.Clone();
                for (int i = 0; i < old.Length; i++)
                {
                    if (old[i]) continue;
                    int from = i >= Size && old[i-Size] ? i-Size :
                        i+Size < old.Length && old[i+Size] ? i+Size :
                        i%Size > 0 && old[i-1] ? i-1 :
                        i%Size < Size-1 && old[i+1] ? i+1 : -1;
                    if (from < 0) continue;
                    lookup[i] = lookup[from];
                    filled[i] = true;
                }
            }
        }

        Vector3 Vertex(int i) => vertices[indices[i]];

        Node Build(int start, int end)
        {
            var node = new Node { start = start, end = end, bounds = new Bounds(Vertex(faces[start]), Vector3.zero) };
            for (int j = start; j < end; j++)
                for (int k = 0; k < 3; k++) node.bounds.Encapsulate(Vertex(faces[j]+k));
            if (end-start <= 8) return node;
            var size = node.bounds.size;
            int axis = size.x > size.y ? 0 : 1;
            if (size.z > size[axis]) axis = 2;
            Array.Sort(faces, start, end-start, System.Collections.Generic.Comparer<int>.Create(
                (a,b) => centers[a/3][axis].CompareTo(centers[b/3][axis])));
            int mid = (start+end)/2;
            node.left = Build(start, mid);
            node.right = Build(mid, end);
            return node;
        }

        // Closest point on a triangle, returned as weights for B and C.
        static Vector2 Closest(Vector3 ab, Vector3 ac, Vector3 ap)
        {
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return Vector2.zero;
            float d3 = Vector3.Dot(ab, ap-ab), d4 = Vector3.Dot(ac, ap-ab);
            if (d3 >= 0 && d4 <= d3) return Vector2.right;
            float vc = d1*d4 - d3*d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0 && d1 > d3) return new Vector2(d1/(d1-d3), 0);
            float d5 = Vector3.Dot(ab, ap-ac), d6 = Vector3.Dot(ac, ap-ac);
            if (d6 >= 0 && d5 <= d6) return Vector2.up;
            float vb = d5*d2 - d1*d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0 && d2 > d6) return new Vector2(0, d2/(d2-d6));
            float va = d3*d6 - d5*d4;
            if (va <= 0 && d4 >= d3 && d5 >= d6 && d4-d3+d5-d6 > 0)
                return new Vector2(d5-d6,d4-d3)/(d4-d3+d5-d6);
            return new Vector2(vb,vc)/(va+vb+vc);
        }

        void Project(Node node, Vector3 point, ref float best, ref Vector2 result)
        {
            if (node.left != null)
            {
                float a = node.left.bounds.SqrDistance(point), b = node.right.bounds.SqrDistance(point);
                if (Mathf.Min(a,b) < best) Project(a < b ? node.left : node.right, point, ref best, ref result);
                if (Mathf.Max(a,b) < best) Project(a < b ? node.right : node.left, point, ref best, ref result);
                return;
            }
            for (int j = node.start; j < node.end; j++)
            {
                int i = faces[j];
                var a = Vertex(i);
                var ab = Vertex(i+1)-a;
                var ac = Vertex(i+2)-a;
                var w = Closest(ab, ac, point-a);
                float distance = (point-a-ab*w.x-ac*w.y).sqrMagnitude;
                if (!(distance < best)) continue;
                best = distance;
                result = uv[indices[i]]*(1-w.x-w.y) + uv[indices[i+1]]*w.x + uv[indices[i+2]]*w.y;
            }
        }

        static float Cross(Vector2 u, Vector2 v) => u.x*v.y - u.y*v.x;

        void Rasterize(Vector2 u, Vector2 v, Vector2 w, Vector3 a, Vector3 b, Vector3 c)
        {
            var min = Vector2Int.FloorToInt(Vector2.Min(u,Vector2.Min(v,w))*Size);
            var max = Vector2Int.CeilToInt(Vector2.Max(u,Vector2.Max(v,w))*Size);
            float area = Cross(v-u,w-u);
            if (Mathf.Abs(area) < 1e-12f) return;
            for (int y = Mathf.Max(0,min.y); y < Mathf.Min(Size,max.y); y++)
            for (int x = Mathf.Max(0,min.x); x < Mathf.Min(Size,max.x); x++)
            {
                var d = new Vector2(x+.5f,y+.5f)/Size-u;
                float s = Cross(d,w-u)/area, t = Cross(v-u,d)/area;
                if (s < 0 || t < 0 || s+t > 1) continue;
                int index = y*Size+x;
                float best = float.PositiveInfinity;
                Project(root, a+(b-a)*s+(c-a)*t, ref best, ref lookup[index]);
                filled[index] = true;
            }
        }

        public Texture2D Bake(Texture input, string path, bool mask = false)
        {
            var original = new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            var output = new Texture2D(Size,Size,TextureFormat.RGBA32,false,true);
            try
            {
                if (!original.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(input))))
                    throw new InvalidDataException(input.name);
                var colors = new Color32[lookup.Length];
                for (int i = 0; i < colors.Length; i++)
                    if (filled[i]) colors[i] = original.GetPixelBilinear(lookup[i].x, lookup[i].y);
                output.SetPixels32(colors);
                File.WriteAllBytes(path, output.EncodeToPNG());
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.sRGBTexture = !mask;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.alphaSource = TextureImporterAlphaSource.None;
                importer.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            finally
            {
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(output);
            }
        }
    }
}
