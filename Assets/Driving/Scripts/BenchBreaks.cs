using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class BenchBreaks : MonoBehaviour
    {
        sealed class BrokenBoard
        {
            internal MeshFilter filter;
            internal Mesh original, damaged;
            internal Fracture shape;
        }

        internal struct Fracture
        {
            internal Bounds restBounds;
            internal Vector2 gap;
            internal Matrix4x4 firstHalf, secondHalf;
        }

        readonly Dictionary<MeshRenderer, BrokenBoard> variants = new();
        readonly HashSet<MeshRenderer> active = new();
        int seed;

        internal void Save(BinaryWriter writer, MeshRenderer[] boards)
        {
            writer.Write(boards.Length);
            foreach (var board in boards)
            {
                writer.Write(board.enabled);
                writer.Write(active.Contains(board));
                if (!active.Contains(board)) continue;
                var broken = variants[board];
                writer.Write(broken.shape.gap.x);
                writer.Write(broken.shape.gap.y);
                for (int i = 0; i < 16; i++)
                {
                    writer.Write(broken.shape.firstHalf[i]);
                    writer.Write(broken.shape.secondHalf[i]);
                }
                CityBake.SaveMesh(writer, broken.damaged);
            }
        }

        internal int Restore(BinaryReader reader, MeshRenderer[] boards, int variantSeed)
        {
            ClearVariants();
            seed = variantSeed;
            if (reader.ReadInt32() != boards.Length) throw new InvalidDataException();
            foreach (var board in boards)
            {
                board.enabled = reader.ReadBoolean();
                if (!reader.ReadBoolean()) continue;
                var filter = board.GetComponent<MeshFilter>();
                var shape = new Fracture
                {
                    restBounds = filter.sharedMesh.bounds,
                    gap = new Vector2(reader.ReadSingle(), reader.ReadSingle())
                };
                for (int i = 0; i < 16; i++)
                {
                    shape.firstHalf[i] = reader.ReadSingle();
                    shape.secondHalf[i] = reader.ReadSingle();
                }
                var mesh = new Mesh { name = "Надломленная доска" };
                variants.Add(board, new BrokenBoard { filter = filter, original = filter.sharedMesh,
                    damaged = mesh, shape = shape });
                CityBake.LoadMesh(reader, mesh);
                filter.sharedMesh = mesh;
                active.Add(board);
            }
            return active.Count;
        }

        internal int UpdateBreaks(MeshRenderer[] boards, int count, int variantSeed, float groundHeight)
        {
            if (seed != variantSeed)
            {
                ClearVariants();
                seed = variantSeed;
            }

            int available = 0;
            foreach (var board in boards)
                if (board.enabled && BenchMetalWear.IsSeatBoard(board)) available++;
            count = Mathf.Clamp(count, 0, available);
            var chosen = available == 0 ? null : KhrushchevkaWorkshopModel.Pick(available,
                (float)count / available, seed ^ 0x6258BB);
            active.Clear();
            int slot = 0;
            for (int i = 0; i < boards.Length; i++)
            {
                var board = boards[i];
                if (board.enabled && BenchMetalWear.IsSeatBoard(board) && chosen[slot++])
                {
                    if (!variants.TryGetValue(board, out var broken))
                    {
                        var filter = board.GetComponent<MeshFilter>();
                        broken = new BrokenBoard { filter = filter, original = filter.sharedMesh };
                        var boardToBench = transform.worldToLocalMatrix * board.transform.localToWorldMatrix;
                        broken.damaged = Build(broken.original.bounds, seed ^ (i + 1) * 20899,
                            boardToBench, groundHeight, out broken.shape);
                        variants.Add(board, broken);
                    }
                    broken.filter.sharedMesh = broken.damaged;
                    active.Add(board);
                }
                else if (variants.TryGetValue(board, out var intact))
                    intact.filter.sharedMesh = intact.original;
            }
            return count;
        }

        internal bool TryGetFracture(MeshRenderer board, out Fracture shape)
        {
            if (active.Contains(board) && variants.TryGetValue(board, out var broken))
            {
                shape = broken.shape;
                return true;
            }
            shape = default;
            return false;
        }

        internal bool TryGetGap(MeshRenderer board, out Vector2 gap)
        {
            bool broken = TryGetFracture(board, out var shape);
            gap = shape.gap;
            return broken;
        }

        static Mesh Build(Bounds bounds, int seed, Matrix4x4 boardToBench, float ground, out Fracture shape)
        {
            var random = new System.Random(seed);
            // Even the shorter piece of a seat slat must reach the pavement.
            float fracture = Mathf.Lerp(.36f, .64f, (float)random.NextDouble());
            float opening = Mathf.Lerp(.047f, .078f, (float)random.NextDouble());
            var result = new Fracture
            {
                restBounds = bounds,
                gap = new Vector2(fracture - opening / 2, fracture + opening / 2),
                firstHalf = Matrix4x4.identity,
                secondHalf = Matrix4x4.identity,
            };
            var benchToBoard = boardToBench.inverse;
            var size = bounds.size;
            var origin = bounds.min;
            float bevel = Mathf.Min(size.y, size.z) * .13f;
            Vector2[] rim = {
                new(bevel, 0), new(size.y-bevel, 0), new(size.y, bevel), new(size.y, size.z-bevel),
                new(size.y-bevel, size.z), new(bevel, size.z), new(0, size.z-bevel), new(0, bevel)
            };
            var vertices = new List<Vector3>(96);
            var breakMask = new List<Vector2>(96);
            var restPositions = new List<Vector3>(96);
            var triangles = new List<int>(180);
            var ridge = new float[rim.Length];
            for (int i = 0; i < ridge.Length; i++)
                ridge[i] = ((float)random.NextDouble() - .5f) * size.x * .036f;

            Matrix4x4 pose = Matrix4x4.identity;
            void Add(Vector3 vertex, bool exposed)
            {
                var rest = vertex + origin;
                restPositions.Add(rest);
                vertices.Add(pose.MultiplyPoint3x4(rest));
                breakMask.Add(new Vector2(exposed ? -1 : 0, 0));
            }
            void Half(bool left)
            {
                float outside = left ? 0 : size.x;
                float inside = size.x * (left ? fracture - opening / 2 : fracture + opening / 2);
                float sag = (left ? -.24f : .12f) * Mathf.Min(size.y, size.z);
                var end = new Vector3[rim.Length];
                var start = new Vector3[rim.Length];
                for (int j = 0; j < rim.Length; j++)
                {
                    start[j] = new Vector3(outside, rim[j].x, rim[j].y);
                    end[j] = new Vector3(inside + ridge[j], rim[j].x + sag, rim[j].y);
                }
                var anchoredEnd = new Vector3(outside, size.y / 2, size.z / 2);
                var freeEnd = new Vector3(inside + (left ? 1 : -1) * size.x * .012f,
                    size.y / 2 + sag, size.z / 2);
                var hinge = boardToBench.MultiplyPoint3x4(origin + anchoredEnd);
                var axis = Vector3.Cross(boardToBench.MultiplyVector(left ? Vector3.right : Vector3.left),
                    Vector3.down).normalized;
                float RotateLowest(float angle)
                {
                    var rotation = Quaternion.AngleAxis(angle, axis);
                    float y = (hinge + rotation * (boardToBench.MultiplyPoint3x4(origin + freeEnd) - hinge)).y;
                    foreach (var point in end)
                        y = Mathf.Min(y, (hinge + rotation * (boardToBench.MultiplyPoint3x4(origin + point) - hinge)).y);
                    return y;
                }

                float lower = 0, upper = 86;
                for (int iteration = 0; iteration < 15; iteration++)
                {
                    float middle = (lower + upper) * .5f;
                    if (RotateLowest(middle) > ground) lower = middle;
                    else upper = middle;
                }
                var lean = Matrix4x4.Translate(hinge) * Matrix4x4.Rotate(Quaternion.AngleAxis(lower, axis)) *
                    Matrix4x4.Translate(-hinge);
                if (left) result.firstHalf = lean;
                else result.secondHalf = lean;
                pose = benchToBoard * lean * boardToBench;
                for (int j = 0; j < rim.Length; j++)
                {
                    int k = (j + 1) % rim.Length, n = vertices.Count;
                    Add(left ? start[j] : end[j], false);
                    Add(left ? start[k] : end[k], false);
                    Add(left ? end[k] : start[k], false);
                    Add(left ? end[j] : start[j], false);
                    triangles.Add(n); triangles.Add(n + 1); triangles.Add(n + 2);
                    triangles.Add(n); triangles.Add(n + 2); triangles.Add(n + 3);
                }

                void Cap(Vector3[] points, Vector3 center, bool facingRight, bool exposed)
                {
                    int n = vertices.Count;
                    Add(center, exposed);
                    foreach (var point in points) Add(point, exposed);
                    for (int j = 0; j < points.Length; j++)
                    {
                        int a = n + 1 + j, b = n + 1 + (j + 1) % points.Length;
                        triangles.Add(n); triangles.Add(facingRight ? a : b); triangles.Add(facingRight ? b : a);
                    }
                }
                Cap(start, anchoredEnd, !left, false);
                Cap(end, freeEnd, left, true);
            }
            Half(true);
            Half(false);
            shape = result;
            var mesh = new Mesh { name = "Надломленная доска" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(1, breakMask);
            mesh.SetUVs(2, restPositions);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            // The wood shader derives surface relief in tangent space.
            var tangents = new Vector4[mesh.vertexCount];
            var normals = mesh.normals;
            for (int i = 0; i < tangents.Length; i++)
            {
                var tangent = Vector3.ProjectOnPlane(Vector3.right, normals[i]).normalized;
                if (tangent.sqrMagnitude < .01f) tangent = Vector3.up;
                tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, 1);
            }
            mesh.tangents = tangents;
            mesh.RecalculateBounds();
            return mesh;
        }

        internal void ClearVariants()
        {
            foreach (var pair in variants)
            {
                var board = pair.Value;
                if (board.filter) board.filter.sharedMesh = board.original;
                if (!board.damaged) continue;
                if (Application.isPlaying) Destroy(board.damaged);
                else DestroyImmediate(board.damaged);
            }
            variants.Clear();
            active.Clear();
        }

        void OnDestroy() => ClearVariants();
    }
}
