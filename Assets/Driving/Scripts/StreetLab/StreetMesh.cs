using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Streets
{
    // The 10 cm field is a sampling grid, not the submitted triangle grid.
    internal sealed class StreetMesh
    {
        internal const int Size = 10, Steps = 100, Row = Steps + 1;
        const int Count = Row * Row;
        readonly SurfacePoint[] samples = new SurfacePoint[Count];
        readonly int[] vertexAt = new int[Count];
        readonly List<Vector3> vertices = new();
        readonly List<Color> colours = new();
        readonly List<Vector4> details = new();
        readonly List<int> triangles = new();
        readonly List<(int x, int z, int w, int h)> leaves = new();
        readonly List<int> ring = new();
        readonly KerbStones stones = new();
        internal readonly List<Vector4> tufts = new();
        Vector2 origin;

        internal void Build(StreetSurface surface, Vector2 start, bool detailed)
        {
            origin = start;
            vertices.Clear();
            tufts.Clear();
            colours.Clear();
            details.Clear();
            triangles.Clear();
            leaves.Clear();
            Array.Fill(vertexAt, -1);
            int stride = detailed ? 1 : Steps;
            for (int z = 0; z <= Steps; z += stride)
            for (int x = 0; x <= Steps; x += stride)
                samples[z * Row + x] = surface.Sample(Position(x, z));

            if (!detailed)
            {
                Quad(Vertex(0), Vertex(Steps * Row), Vertex(Count - 1), Vertex(Steps));
                return;
            }
            Divide(0, 0, Steps, Steps);
            // Adjacent tiles rebuild independently. Keep identical boundary samples on both.
            for (int i = 0; i <= Steps; i++)
            {
                Vertex(i);
                Vertex(Steps * Row + i);
                Vertex(i * Row);
                Vertex(i * Row + Steps);
            }
            foreach (var cell in leaves) Stitch(cell.x, cell.z, cell.w, cell.h);
            stones.Build(this, samples, start);
        }

        Vector2 Position(float x, float z) => origin + new Vector2(x, z) * (Size / (float)Steps);

        static bool Similar(in SurfacePoint a, in SurfacePoint b)
        {
            return Mathf.Abs(a.bed - b.bed) < (a.pavement > .95f && b.pavement > .95f ? .006f : .0035f) &&
                Mathf.Abs(a.hole - b.hole) < .035f &&
                Mathf.Abs(a.repair - b.repair) < .21f &&
                Mathf.Abs(a.asphalt - b.asphalt) < .04f &&
                Mathf.Abs(a.wear - b.wear) < .04f &&
                Mathf.Abs(a.pavement - b.pavement) < .11f &&
                Mathf.Abs(a.kerb - b.kerb) < .04f &&
                Mathf.Abs(a.grass - b.grass) < .04f && Mathf.Abs(a.shoulder - b.shoulder) < .16f &&
                Mathf.Abs(a.snow - b.snow) < .035f && Mathf.Abs(a.tracks - b.tracks) < .04f;
        }

        void Divide(int x, int z, int w, int h)
        {
            int a = z * Row + x;
            bool splitX = false, splitZ = false;
            // A straight kerb can be one long strip. Split only across changing profiles.
            for (int j = 0; j <= h && !(splitX && splitZ); j++)
            for (int i = 0; i <= w && !(splitX && splitZ); i++)
            {
                ref var sample = ref samples[a + j * Row + i];
                if (w > 1 && !splitX && !Similar(sample, samples[a + j * Row])) splitX = true;
                if (h > 1 && !splitZ && !Similar(sample, samples[a + i])) splitZ = true;
            }
            if (splitX && splitZ)
            {
                int u = w / 2, v = h / 2;
                Divide(x, z, u, v);
                Divide(x + u, z, w - u, v);
                Divide(x, z + v, u, h - v);
                Divide(x + u, z + v, w - u, h - v);
            }
            else if (splitX)
            {
                Divide(x, z, w / 2, h);
                Divide(x + w / 2, z, w - w / 2, h);
            }
            else if (splitZ)
            {
                Divide(x, z, w, h / 2);
                Divide(x, z + h / 2, w, h - h / 2);
            }
            else
            {
                leaves.Add((x,z,w,h));
                Vertex(a);
                Vertex(a + w);
                Vertex(a + h * Row);
                Vertex(a + h * Row + w);
            }
        }

        int Vertex(int i)
        {
            if (vertexAt[i] >= 0) return vertexAt[i];
            var p = Position(i % Row, i / Row);
            ref var s = ref samples[i];
            vertexAt[i] = vertices.Count;
            vertices.Add(new Vector3(p.x, s.bed, p.y));
            // Grass and asphalt shoulders are mutually exclusive; pack the shoulder below zero.
            colours.Add(new Color(s.asphalt, s.pavement, s.kerb, s.grass - s.shoulder));
            // Positive UV.y is road damage, negative is a sunken footway repair.
            details.Add(new Vector4(s.wear, s.hole - s.repair, s.snow, s.tracks));
            return vertexAt[i];
        }

        void Edge(int start, int step, int count)
        {
            for (int j = 0; j < count; j++)
            {
                int index = vertexAt[start + step * j];
                if (index >= 0) ring.Add(index);
            }
        }

        // Include every fine neighbour's corner in the coarse patch. No T-junctions.
        void Stitch(int x, int z, int w, int h)
        {
            int a = z * Row + x, b = a + h * Row;
            ring.Clear();
            Edge(a, Row, h);
            int left = ring.Count;
            Edge(b, 1, w);
            int top = ring.Count - left;
            Edge(b + w, -Row, h);
            int right = ring.Count - left - top;
            Edge(a + w, -1, w);
            int bottom = ring.Count - left - top - right;
            if (ring.Count == 4)
            {
                Quad(ring[0], ring[1], ring[2], ring[3]);
                return;
            }
            // A corner between two undivided edges can see the entire opposite
            // boundary. Fan from there without adding a centre or any sliver
            // triangles along the two edges meeting at that corner.
            int corner = left + bottom == 2 ? 0 : left + top == 2 ? left :
                top + right == 2 ? left + top : right + bottom == 2 ? left + top + right : -1;
            if (corner >= 0)
            {
                for (int i = 1; i < ring.Count - 1; i++)
                    Triangle(ring[corner], ring[(corner + i) % ring.Count], ring[(corner + i + 1) % ring.Count]);
                return;
            }
            int mid = vertices.Count, lo = vertexAt[a], hi = vertexAt[b + w];
            vertices.Add((vertices[lo] + vertices[hi]) * .5f);
            colours.Add((colours[lo] + colours[hi]) * .5f);
            details.Add((details[lo] + details[hi]) * .5f);
            for (int i = 0; i < ring.Count; i++) Triangle(mid, ring[i], ring[(i + 1) % ring.Count]);
        }

        internal int StoneVertex(Vector3 pos, float tint, float t, float wear, float damage, float moss, bool edge, float frost)
        {
            vertices.Add(pos);
            // Negative UV.w selects concrete. UV.z carries the snow line on the stone.
            colours.Add(new Color(damage, moss, edge ? 1 : 0, wear));
            details.Add(new Vector4(tint, -t, frost, -1));
            return vertices.Count - 1;
        }

        internal void Triangle(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        internal void Quad(int a, int b, int c, int d)
        {
            Triangle(a,b,c);
            Triangle(a,c,d);
        }

        internal void Upload(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.SetUVs(0, details);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
        }
    }
}
