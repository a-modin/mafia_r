using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class BenchSnow : MonoBehaviour
    {
        internal const float MaxDepth = .10f;
        const int Along = 16, Across = 6, Stride = Along + 1;
        const float MergeDepth = .06f;
        readonly List<SnowStrip> previousStrips = new(2);
        readonly List<SnowStrip> currentStrips = new(2);
        readonly int[] bridgeVertices = new int[(Along + 2) * 3];

        readonly struct SnowStrip
        {
            internal readonly int start;
            internal SnowStrip(int start) => this.start = start;
        }
        readonly List<Vector3> vertices = new();
        readonly List<int> triangles = new();
        Mesh mesh;
        MeshRenderer snowRenderer;
        // The mesh instance survives board edits and weather changes.
        internal int Revision { get; private set; }
        internal float Depth { get; private set; }
        BenchCastingSnow[] castings;

        internal void UpdateCover(MeshRenderer[] boards, float metres)
        {
            Revision++;
            Depth = Mathf.Clamp(metres, 0f, MaxDepth);
            if (Depth <= 0f)
            {
                if (snowRenderer) snowRenderer.enabled = false;
                return;
            }

            if (!snowRenderer)
            {
                var visual = new GameObject("Снег на скамейке");
                visual.transform.SetParent(transform, false);
                mesh = new Mesh { name = "Слой снега на скамейке" };
                mesh.MarkDynamic();
                visual.AddComponent<MeshFilter>().sharedMesh = mesh;
                snowRenderer = visual.AddComponent<MeshRenderer>();
                snowRenderer.sharedMaterial = Resources.Load<Material>("Bench Snow");
            }

            var recipe = GetComponent<BenchMetalWear>()?.InitialBoards;
            string path = null;
            if (recipe != null)
            {
                var iron = BenchDetail.Castings(gameObject);
                int detail = iron.Length > 0 && iron[0].sharedMesh ? iron[0].sharedMesh.vertexCount : 0;
                path = CityBake.PathFor("benchsnow1", $"{recipe}|{detail}|{Depth:R}");
            }
            if (path != null && CityBake.Read(path, reader => CityBake.LoadMesh(reader, mesh)))
            {
                snowRenderer.enabled = mesh.vertexCount > 0;
                return;
            }

            vertices.Clear();
            triangles.Clear();
            if (castings == null)
            {
                var profiles = new List<BenchCastingSnow>();
                foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
                    if (filter.name.StartsWith("Iron_", System.StringComparison.Ordinal) &&
                        filter.sharedMesh && filter.sharedMesh.isReadable)
                        profiles.Add(new BenchCastingSnow(transform, filter));
                castings = profiles.ToArray();
            }
            foreach (var casting in castings) casting.Append(Depth, vertices, triangles);
            var cracks = GetComponent<BenchBreaks>();
            float fusion = Mathf.InverseLerp(MergeDepth, MaxDepth, Depth);
            previousStrips.Clear();
            // In the FBX the slats run from the seat nose up to the backrest.
            // The renderer cache is sorted by name, so visit the seat first.
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < boards.Length; i++)
                {
                    var board = boards[i];
                    bool seat = BenchMetalWear.IsSeatBoard(board);
                    if (seat != (pass == 0)) continue;
                    currentStrips.Clear();
                    if (board.enabled)
                    {
                        if (cracks && cracks.TryGetFracture(board, out var fracture))
                        {
                            // Fallen slats no longer share a snow surface with their neighbors.
                            AddDrift(board, fracture.restBounds, i, 0, fracture.gap.x - .012f,
                                fusion, fracture.firstHalf);
                            AddDrift(board, fracture.restBounds, i, fracture.gap.y + .012f, 1,
                                fusion, fracture.secondHalf);
                        }
                        else currentStrips.Add(AddDrift(board, board.localBounds, i, 0, 1, fusion, Matrix4x4.identity));
                    }
                    if (fusion > 0f)
                        foreach (var previous in previousStrips)
                            foreach (var current in currentStrips)
                                JoinStrips(previous, current, fusion);
                    previousStrips.Clear();
                    previousStrips.AddRange(currentStrips);
                }

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            snowRenderer.enabled = triangles.Count > 0;
            if (path != null && snowRenderer.enabled)
                CityBake.Write(path, writer => CityBake.SaveMesh(writer, mesh));
        }

        internal void RefreshBoards(MeshRenderer[] boards) => UpdateCover(boards, Depth);

        SnowStrip AddDrift(MeshRenderer board, Bounds bounds, int index, float from, float to, float fusion,
            Matrix4x4 pose)
        {
            var boardTransform = board.transform;
            Vector3 Axis(Vector3 axis) => transform.InverseTransformVector(boardTransform.TransformVector(axis));
            var x = Axis(Vector3.right);
            var y = Axis(Vector3.up);
            var z = Axis(Vector3.forward);
            // The visible face of each slat points upwards on the seat, rotating
            // towards the front at the backrest and back upwards at the crown.
            var facing = new Vector3(0, 1, 1).normalized;
            bool useY = Mathf.Abs(Vector3.Dot(y.normalized, facing)) > Mathf.Abs(Vector3.Dot(z.normalized, facing));
            var normalAxis = useY ? y : z;
            if (Vector3.Dot(normalAxis, facing) < 0) normalAxis = -normalAxis;
            var normal = normalAxis.normalized;
            var along = x * bounds.extents.x;
            var across = useY ? z * bounds.extents.z : y * bounds.extents.y;
            if (Vector3.Dot(Vector3.Cross(along, across), normal) < 0) across = -across;
            var center = transform.InverseTransformPoint(boardTransform.TransformPoint(bounds.center))
                + normalAxis * (useY ? bounds.extents.y : bounds.extents.z);
            center += along * (from + to - 1f);
            along *= to - from;
            float flatness = Mathf.Clamp01(normal.y);
            float thickness = Depth * Mathf.Lerp(.26f, 1f, Mathf.SmoothStep(0, 1, flatness));
            float driftOffset = index * 1.37f;
            int start = vertices.Count;
            for (int j = 0; j <= Across; j++)
            {
                float v = 2f * j / Across - 1f;
                for (int i = 0; i <= Along; i++)
                {
                    float u = 2f * i / Along - 1f;
                    float field = Mathf.PerlinNoise(u * 3.7f + 7f, driftOffset * .36f + v * .52f + 4f);
                    var foot = center + along * u + across * v + normal * .001f;
                    float rim = Mathf.Lerp(.56f, 1f, (1 - Mathf.Pow(Mathf.Abs(u), 10)) *
                        (1 - Mathf.Lerp(.42f, .075f, fusion) * Mathf.Pow(Mathf.Abs(v), 4)));
                    var crown = foot + Vector3.up *
                        (thickness * rim * Mathf.Lerp(.69f, 1f, Mathf.Clamp01(field * 1.7f)));
                    bool touchesCasting = u < 0 ? from == 0 : to == 1;
                    if (touchesCasting)
                    {
                        float separation = (1 - Mathf.Abs(u)) * along.magnitude;
                        float blend = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(separation / .16f));
                        if (blend > 0)
                        {
                            float edgeX = foot.x + along.x * (Mathf.Sign(u) - u);
                            foreach (var casting in castings)
                            {
                                if (!casting.TrySnowHeight(edgeX, foot.z, Depth, out float joinedHeight)) continue;
                                // A slight overlap seals the seam without changing the snow footprint.
                                crown.y = Mathf.Lerp(crown.y, joinedHeight + .0004f, blend);
                                break;
                            }
                        }
                    }
                    vertices.Add(pose.MultiplyPoint3x4(crown));
                }
            }

            for (int j = 0; j < Across; j++)
                for (int i = 0; i < Along; i++)
                {
                    int a = start + j * Stride + i;
                    Quad(a, a + 1, a + Stride + 1, a + Stride);
                }

            // Taper the rounded rim back to the timber on all four sides.
            int wallStart = vertices.Count;
            void Rim(int i, int j)
            {
                var basePoint = center + along * (2f * i / Along - 1f)
                    + across * (2f * j / Across - 1f) + normal * .0006f;
                int top = vertices.Count;
                // Keep vertical wall normals out of the upper snow surface.
                vertices.Add(vertices[start + j * Stride + i]);
                vertices.Add(pose.MultiplyPoint3x4(basePoint));
                if (top > wallStart) Quad(top, top - 2, top - 1, top + 1);
            }
            for (int i = 0; i <= Along; i++) Rim(i, 0);
            for (int j = 1; j <= Across; j++) Rim(Along, j);
            for (int i = Along - 1; i >= 0; i--) Rim(i, Across);
            for (int j = Across - 1; j > 0; j--) Rim(0, j);
            Quad(wallStart, vertices.Count - 2, vertices.Count - 1, wallStart + 1);
            return new SnowStrip(start);
        }

        void JoinStrips(SnowStrip first, SnowStrip second, float fusion)
        {
            int firstRow = first.start, secondRow = second.start;
            float nearest = float.PositiveInfinity;
            for (int a = 0; a <= Across * Stride; a += Across * Stride)
                for (int b = 0; b <= Across * Stride; b += Across * Stride)
                {
                    var pa = vertices[first.start + a + Along / 2];
                    var pb = vertices[second.start + b + Along / 2];
                    float distance = (new Vector2(pa.y, pa.z) - new Vector2(pb.y, pb.z)).sqrMagnitude;
                    if (distance >= nearest) continue;
                    firstRow = first.start + a;
                    secondRow = second.start + b;
                    nearest = distance;
                }

            Vector2 Range(int row) => new(Mathf.Min(vertices[row].x, vertices[row + Along].x),
                Mathf.Max(vertices[row].x, vertices[row + Along].x));
            var firstRange = Range(firstRow);
            var secondRange = Range(secondRow);
            float left = Mathf.Max(firstRange.x, secondRange.x);
            float right = Mathf.Min(firstRange.y, secondRange.y);
            if (right - left < .005f) return;

            Vector3 At(int row, float x)
            {
                float column = Mathf.Clamp01((x - vertices[row].x) /
                    (vertices[row + Along].x - vertices[row].x)) * Along;
                int i = Mathf.Min((int)column, Along - 1);
                return Vector3.Lerp(vertices[row + i], vertices[row + i + 1], column - i);
            }

            // Share the edge vertices whenever the slats have the same span.
            // At a fracture, sample the common span and leave the break open.
            bool weld = (firstRange - secondRange).sqrMagnitude < 1e-10f;
            int steps = weld ? Along : Mathf.Clamp(Mathf.CeilToInt(Along * (right - left) / 1.64f), 1, Along + 1);
            for (int i = 0; i <= steps; i++)
            {
                float x = Mathf.Lerp(left, right, (float)i / steps);
                int firstIndex, secondIndex;
                if (weld)
                {
                    firstIndex = firstRow + (vertices[firstRow].x <= vertices[firstRow + Along].x ? i : Along - i);
                    secondIndex = secondRow + (vertices[secondRow].x <= vertices[secondRow + Along].x ? i : Along - i);
                }
                else
                {
                    firstIndex = vertices.Count;
                    vertices.Add(At(firstRow, x));
                    secondIndex = vertices.Count;
                    vertices.Add(At(secondRow, x));
                }
                bridgeVertices[i * 3] = firstIndex;
                bridgeVertices[i * 3 + 1] = vertices.Count;
                bridgeVertices[i * 3 + 2] = secondIndex;
                vertices.Add((vertices[firstIndex] + vertices[secondIndex]) * .5f +
                    Vector3.up * Mathf.Lerp(-.012f, .002f, fusion));
            }

            var face = Vector3.Cross(Vector3.right, vertices[bridgeVertices[2]] - vertices[bridgeVertices[0]]);
            bool flip = Vector3.Dot(face, new Vector3(0, 1, 1)) < 0;
            for (int i = 0; i < steps; i++)
                for (int j = 0; j < 2; j++)
                {
                    int k = i * 3 + j;
                    int a = bridgeVertices[k], b = bridgeVertices[k + 1];
                    int c = bridgeVertices[k + 4], d = bridgeVertices[k + 3];
                    if (flip) Quad(a, b, c, d);
                    else Quad(a, d, c, b);
                }
        }

        void Quad(int a, int b, int c, int d)
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(a); triangles.Add(c); triangles.Add(d);
        }

        void OnDestroy()
        {
            if (!mesh) return;
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }
    }
}
