using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Streets
{
    // The 10 cm field is a sampling grid, not the submitted triangle grid.
    internal sealed partial class StreetMesh
    {
        internal const int Size = 10, Steps = 100, Row = Steps + 1;
        const int Count = Row * Row;
        readonly SurfacePoint[] samples = new SurfacePoint[Count];
        readonly int[] vertexAt = new int[Count];
        readonly List<Vector3> vertices = new(), contact = new();
        int groundIndices;
        readonly List<Color> colours = new();
        readonly List<Vector4> details = new();
        readonly List<Vector3> snow = new();
        readonly List<int> triangles = new();
        readonly List<(int x, int z, int w, int h)> leaves = new();
        readonly List<int> ring = new();
        readonly KerbStones stones = new();
        internal readonly List<Vector4> tufts = new();
        Vector2 origin;

        // Own corners are independent of the neighbours. Snapshot their requests
        // before a parallel batch, then only revisit seams whose union changed.
        internal sealed class Border
        {
            readonly bool[] own = new bool[4 * Row], used = new bool[4 * Row];
            readonly Border[] neighbours = new Border[4];

            internal void Store(System.IO.BinaryWriter w)
            {
                for (int i = 0; i < own.Length; i++) w.Write(own[i]);
            }

            internal void Restore(System.IO.BinaryReader r)
            {
                for (int i = 0; i < own.Length; i++) own[i] = r.ReadBoolean();
            }

            internal void Link(int side, Border other)
            {
                neighbours[side] = other;
                other.neighbours[side ^ 1] = this;
            }

            internal bool Gather()
            {
                bool changed = false;
                for (int side = 0; side < 4; side++)
                for (int i = 1; i < Steps; i++)
                {
                    int j = side * Row + i;
                    bool needed = own[j] || neighbours[side]?.own[(side ^ 1) * Row + i] == true;
                    changed |= used[j] != needed;
                    used[j] = needed;
                }
                return changed;
            }

            internal void Join(StreetMesh mesh, bool detailed, StreetSurface surface)
            {
                for (int i = 1; i < Steps; i++)
                {
                    JoinPoint(i, i);
                    JoinPoint(Row + i, Steps * Row + i);
                    JoinPoint(2 * Row + i, i * Row);
                    JoinPoint(3 * Row + i, i * Row + Steps);
                }

                void JoinPoint(int j, int index)
                {
                    own[j] = mesh.vertexAt[index] >= 0;
                    if (own[j]) used[j] = true;
                    else if (used[j])
                    {
                        if (!detailed) mesh.samples[index] = surface.Sample(mesh.Position(index % Row, index / Row));
                        mesh.Vertex(index);
                    }
                }
            }
        }

        internal void Build(StreetSurface surface, Vector2 start, bool detailed, Border border = null)
        {
            PrepareGrid(surface, start, detailed, border);
            foreach (var cell in leaves) Stitch(cell.x, cell.z, cell.w, cell.h);
            groundIndices = triangles.Count;
            FinishSurface(surface, detailed, false);
        }

        internal void PrepareGrid(StreetSurface surface, Vector2 start, bool detailed, Border border)
        {
            origin = start;
            vertices.Clear();
            contact.Clear();
            tufts.Clear();
            colours.Clear();
            details.Clear();
            snow.Clear();
            triangles.Clear();
            leaves.Clear();
            Array.Fill(vertexAt, -1);
            // A rolling field needs only 4 x 4 quads per ten metres. Start
            // detailed tiles on that same lattice, refining just the street.
            int span = surface.HasDrifts ? Steps / StreetSurface.SnowCells : Steps;
            int stride = detailed ? 1 : span;
            for (int z = 0; z <= Steps; z += stride)
            for (int x = 0; x <= Steps; x += stride)
                samples[z * Row + x] = surface.Sample(Position(x, z));

            for (int z = 0; z < Steps; z += span)
            for (int x = 0; x < Steps; x += span)
            {
                if (detailed) Divide(x, z, span, span);
                else
                {
                    int a = x + z * Row;
                    Vertex(a);
                    Vertex(a + span * Row);
                    Vertex(a + span * Row + span);
                    Vertex(a + span);
                    leaves.Add((x, z, span, span));
                }
            }
            border?.Join(this, detailed, surface);
        }

        void FinishSurface(StreetSurface surface, bool detailed, bool distant)
        {
            CutDrains(surface);
            if (distant) stones.Distant();
            else if (detailed) stones.Build(this, samples, origin);
            foreach (var part in surface.iron)
            {
                Vector2 local = part.centre - origin;
                if (local.x >= 0 && local.y >= 0 && local.x < Size && local.y < Size)
                    Casting(part, surface.Sample(part.centre).bed + .008f);
            }
        }

        // A tile owns the entire cover, even when its thaw crosses a seam.
        // Keep these faces out of the wheel collider, like the kerb chips.
        void Casting(StreetIron part, float y)
        {
            if (part.anchor.grate)
            {
                Drain(part, y);
                return;
            }
            if (part.anchor.open)
            {
                ShiftedCover(part, y);
                return;
            }
            int Point(float u, float v)
            {
                var p = part.centre + part.Right * u + part.axis * v;
                vertices.Add(new Vector3(p.x, y, p.y));
                snow.Add(new Vector2(y, 0));
                colours.Add(Color.white);
                details.Add(new Vector4(u, v, 0, -3));
                return vertices.Count - 1;
            }
            int centre = Point(0,0);
            const int sides = 24;
            for (int k = 0; k < sides; k++)
            {
                float a = k * 2 * Mathf.PI / sides;
                Point(.375f * Mathf.Sin(a), .375f * Mathf.Cos(a));
            }
            for (int k = 0; k < sides; k++)
                Triangle(centre, centre+1+k, centre+1+(k+1)%sides);
        }

        // Only the render mesh is cut. The original walk stays solid under the gap.
        void ShiftedCover(StreetIron part, float y)
        {
            const int sides = 24;
            int Ring(Vector2 centre, float radius, float level, float shade = -1)
            {
                int start = vertices.Count;
                for (int k = 0; k < sides; k++)
                {
                    float angle = k * 2 * Mathf.PI / sides;
                    var uv = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
                    var p = centre + part.Right * uv.x + part.axis * uv.y;
                    vertices.Add(new Vector3(p.x, level, p.y));
                    snow.Add(new Vector2(level, 0));
                    colours.Add(shade < 0 ? Color.white : Color.white * shade);
                    // Reuse the lid relief on top and the drain wall material inside.
                    details.Add(new Vector4(uv.x, uv.y, shade < 0 ? 0 : 1, -3));
                }
                return start;
            }
            void Join(int a, int b)
            {
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    Quad(a+i, b+i, b+j, a+j);
                }
            }
            void Cap(int ringStart)
            {
                for (int i = 1; i < sides-1; i++)
                    Triangle(ringStart, ringStart+i, ringStart+i+1);
            }
            var c = part.centre;
            Join(Ring(c,.302f,y), Ring(c,.375f,y));
            int bottom = Ring(c,.302f,y-.24f,.025f);
            Join(bottom, Ring(c,.302f,y,.46f));
            Cap(bottom);
            var lid = part.Lid;
            Join(Ring(lid,.322f,y+.034f,.85f), Ring(lid,.322f,y,.46f));
            Cap(Ring(lid,.322f,y+.034f));
        }

        // Reuse the detailed surface samples before the mesh buffer goes to another tile.
        internal void CollectWalks(List<Vector2Int> cells)
        {
            int stride = Mathf.RoundToInt(PedestrianMap.Step * Steps / Size);
            for (int z = 0; z < Steps; z += stride)
            for (int x = 0; x < Steps; x += stride)
            {
                ref var s = ref samples[z * Row + x];
                if (s.asphalt < .1f && s.kerb < .35f && (s.pavement > .65f || s.trail > .25f))
                    cells.Add(PedestrianMap.Cell(Position(x, z)));
            }
        }

        Vector2 Position(float x, float z) => origin + new Vector2(x, z) * (Size / (float)Steps);

        static bool Similar(in SurfacePoint a, in SurfacePoint b)
        {
            // The open field already follows the coarse lattice. The smooth
            // outer slope needs less refinement than an eroded pavement edge.
            if (Mathf.Abs(a.bootProfile - b.bootProfile) > .04f) return false;
            bool shaped = a.shapedSnow || b.shapedSnow;
            if (!shaped && a.fieldBlend == 1 && b.fieldBlend == 1) return true;
            float tolerance = a.fieldBlend > .18f && b.fieldBlend > .18f ? .03f :
                a.bank > 0 && b.bank > 0 ? .026f :
                a.pavement > .95f && b.pavement > .95f ? .006f : .0035f;
            if (shaped) tolerance = Mathf.Min(.008f, tolerance);
            return Mathf.Abs(a.drive - b.drive) < .034f &&
                Mathf.Abs(a.bed - b.bed) < tolerance &&
                // A 0.07 change in the damage mask is 3.5 mm, the same
                // tolerance as the surrounding asphalt. Still refine the lip.
                Mathf.Abs(a.hole - b.hole) < .07f &&
                Mathf.Abs(a.repair - b.repair) < .21f &&
                Mathf.Abs(a.asphalt - b.asphalt) < .04f &&
                Mathf.Abs(a.wear - b.wear) < .04f &&
                Mathf.Abs(a.pavement - b.pavement) < .11f &&
                Mathf.Abs(a.kerb - b.kerb) < .04f &&
                Mathf.Abs(a.grass - b.grass) < .04f && Mathf.Abs(a.shoulder - b.shoulder) < .16f &&
                Mathf.Abs(a.snow - b.snow) < .035f && Mathf.Abs(a.tracks - b.tracks) < .04f;
        }

        void Divide(int x, int z, int w, int h, bool distant = false)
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
            // Follow the same split tree so the perimeter is a subset of the
            // original grid. Keep a narrower band around abrupt changes of height.
            if (distant && w <= 13 && h <= 13)
            {
                float low = samples[a].bed, high = low;
                bool kerb = false, trail = false, alongX = true, alongZ = true;
                for (int j = 0; j <= h; j++)
                for (int i = 0; i <= w; i++)
                {
                    ref var point = ref samples[a + j * Row + i];
                    kerb |= point.kerb > .01f;
                    alongX &= Mathf.Abs(point.kerb - samples[a+j*Row].kerb) < .02f;
                    alongZ &= Mathf.Abs(point.kerb - samples[a+i].kerb) < .02f;
                    trail |= point.bootProfile > .02f;
                    float y = point.bed;
                    low = Mathf.Min(low, y);
                    high = Mathf.Max(high, y);
                }
                // Transition to the exact border in a short strip. A long fan
                // from the fine rim otherwise stretches dark ruts across the snow.
                bool border = x == 0 || z == 0 || x+w == Steps || z+h == Steps;
                // Don't interpolate a ramp through a vertical kerb or bridge a narrow trail.
                int limit = trail ? 2 : (kerb || border) ? 3 : high-low < .065f ? 13 : 7;
                if (kerb && !border && !trail && alongX != alongZ)
                {
                    // Follow a straight kerb with strips. Preserve the full step
                    // across the street, without subdividing along each stone.
                    if (alongX) splitX = false;
                    if (alongZ) splitZ = false;
                }
                else if (w <= limit && h <= limit) splitX = splitZ = false;
            }
            if (splitX && splitZ)
            {
                int u = w / 2, v = h / 2;
                Divide(x, z, u, v, distant);
                Divide(x + u, z, w - u, v, distant);
                Divide(x, z + v, u, h - v, distant);
                Divide(x + u, z + v, w - u, h - v, distant);
            }
            else if (splitX)
            {
                Divide(x, z, w / 2, h, distant);
                Divide(x + w / 2, z, w - w / 2, h, distant);
            }
            else if (splitZ)
            {
                Divide(x, z, w, h / 2, distant);
                Divide(x, z + h / 2, w, h - h / 2, distant);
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
            contact.Add(new Vector3(p.x, s.drive, p.y));
            // Undisturbed height, available depth and painted trail profile.
            snow.Add(new Vector3(s.bed, Mathf.Max(0, s.bed - s.drive), s.bootProfile));
            // Negative blue encodes the loose bank depth. Negative alpha is the asphalt shoulder.
            colours.Add(new Color(s.asphalt, s.pavement, s.bank > 0 ? -s.bank : s.kerb, s.grass - s.shoulder));
            // Positive UV.y is road damage, negative is a sunken footway repair.
            // Coverage above one hides pre-baked traffic under loose powder.
            float buried = s.asphalt * Mathf.Clamp01((s.bed - s.drive - s.bank - .02f) * 10);
            details.Add(new Vector4(s.wear, s.hole - s.repair, s.snow * (1 + buried), s.tracks));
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
            contact.Add((contact[lo] + contact[hi]) * .5f);
            snow.Add((snow[lo] + snow[hi]) * .5f);
            colours.Add((colours[lo] + colours[hi]) * .5f);
            details.Add((details[lo] + details[hi]) * .5f);
            for (int i = 0; i < ring.Count; i++) Triangle(mid, ring[i], ring[(i + 1) % ring.Count]);
        }

        internal int StoneVertex(Vector3 pos, float tint, float t, float wear, float damage, float moss, bool edge, float frost)
        {
            vertices.Add(pos);
            snow.Add(new Vector2(pos.y, 0));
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

        // Share the tessellation up to the first stone. Chips, joints and
        // vertical faces remain in the render mesh only.
        internal void UploadContact(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(contact);
            mesh.SetTriangles(uncut.Count == 0 ? triangles : uncut, 0, groundIndices, 0);
        }

        // Called last, after uploading the full surface and the wheel collider.
        // Reuse the sampled field and exactly the same boundary vertices.
        // Cut the drains again so open grates don't force a whole tile to LOD0.
        internal bool PrepareDistantSnow(StreetSurface surface)
        {
            int original = triangles.Count;
            if (original < 900) return false;
            triangles.Clear();
            vertices.Clear();
            colours.Clear();
            details.Clear();
            snow.Clear();
            contact.Clear();
            leaves.Clear();
            for (int i = 0; i < Count; i++)
            {
                if (vertexAt[i] < 0) continue;
                vertexAt[i] = -1;
                if (i < Row || i >= Count - Row || i % Row == 0 || i % Row == Steps) Vertex(i);
            }
            int span = surface.HasDrifts ? Steps / StreetSurface.SnowCells : Steps;
            for (int z = 0; z < Steps; z += span)
            for (int x = 0; x < Steps; x += span)
                Divide(x, z, span, span, true);
            foreach (var cell in leaves) Stitch(cell.x, cell.z, cell.w, cell.h);
            FinishSurface(surface, true, true);
            return triangles.Count < original * .8f;
        }

        internal void Upload(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.SetUVs(0, details);
            mesh.SetUVs(1, snow);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
        }
    }
}
