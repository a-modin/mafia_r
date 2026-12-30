using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed class SandboxDamage : MonoBehaviour
    {
        sealed class Fragment
        {
            public Mesh mesh;
            public MeshRenderer renderer;
            public Transform pivot;
            public Vector3 start, end;
            public Quaternion initialRotation, rotation;

            public void SetAmount(float amount)
            {
                renderer.enabled = amount > 0;
                pivot.SetLocalPositionAndRotation(Vector3.Lerp(start, end, amount),
                    Quaternion.Slerp(initialRotation, rotation, amount));
            }
        }

        sealed class Board
        {
            public MeshRenderer original;
            public Fragment first, second;
        }

        readonly List<Board> boards = new();
        int applied = -1;

        internal static string BakePath(int seed) => CityBake.PathFor("sandbox1", seed.ToString());

        // Preserve the order, split meshes and final poses. Changing the slider
        // only interpolates existing parts and never cuts a second set of boards.
        internal bool InitializeCity(int percent, int seed)
        {
            var sources = GetComponentsInChildren<MeshFilter>();
            var path = BakePath(seed);
            if (CityBake.Read(path, reader =>
            {
                if (reader.ReadInt32() != sources.Length) throw new InvalidDataException();
                var used = new bool[sources.Length];
                foreach (var _ in sources)
                {
                    int index = CityBake.Count(reader, sources.Length - 1);
                    if (used[index]) throw new InvalidDataException();
                    used[index] = true;
                    var board = new Board { original = sources[index].GetComponent<MeshRenderer>() };
                    boards.Add(board);
                    board.first = ReadFragment(reader, sources[index], board.original, false);
                    board.second = ReadFragment(reader, sources[index], board.original, true);
                }
            }))
            {
                SetPercent(percent);
                return true;
            }
            foreach (var board in boards)
            {
                Discard(board.first);
                Discard(board.second);
            }
            boards.Clear();
            Initialize(percent, seed);
            CityBake.Write(path, writer =>
            {
                writer.Write(boards.Count);
                foreach (var board in boards)
                {
                    writer.Write(System.Array.IndexOf(sources, board.original.GetComponent<MeshFilter>()));
                    WriteFragment(writer, board.first);
                    WriteFragment(writer, board.second);
                }
            });
            return false;
        }

        static void Discard(Fragment fragment)
        {
            if (fragment == null) return;
            fragment.pivot.gameObject.SetActive(false);
            Release(fragment.mesh);
            Release(fragment.pivot.gameObject);
        }

        static void Release(Object obj)
        {
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        static void WriteFragment(BinaryWriter writer, Fragment fragment)
        {
            CityBake.Vector(writer, fragment.start);
            CityBake.Vector(writer, fragment.end);
            var q = fragment.rotation;
            writer.Write(q.x); writer.Write(q.y); writer.Write(q.z); writer.Write(q.w);
            CityBake.SaveMesh(writer, fragment.mesh);
        }

        Fragment ReadFragment(BinaryReader reader, MeshFilter source, MeshRenderer original, bool second)
        {
            var start = CityBake.Vector(reader);
            var end = CityBake.Vector(reader);
            var rotation = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            var mesh = new Mesh { name = source.sharedMesh.name + " (fragment)" };
            try
            {
                CityBake.LoadMesh(reader, mesh);
                var part = Attach(source, original, mesh, second, transform.TransformPoint(start));
                part.end = end;
                part.rotation = rotation;
                return part;
            }
            catch
            {
                Release(mesh);
                throw;
            }
        }

        public void Initialize(int percent, int seed = 0)
        {
            var random = new System.Random(seed == 0 ? 1986 : seed);
            var originals = GetComponentsInChildren<MeshFilter>();
            // Shuffle once so adjacent courses and corner posts give way at different times.
            for (int i = originals.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (originals[i], originals[j]) = (originals[j], originals[i]);
            }
            foreach (var source in originals)
            {
                var original = source.GetComponent<MeshRenderer>();
                var bounds = original.bounds;
                int axis = bounds.size.x > bounds.size.z ? 0 : 2;
                if (bounds.size.y > bounds.size[axis]) axis = 1;
                float cut = .30f + .40f * (float)random.NextDouble();
                boards.Add(new Board {
                    original = original,
                    first = MakeFragment(source, original, axis, cut, false, random),
                    second = MakeFragment(source, original, axis, cut, true, random)
                });
            }
            SetPercent(percent);
        }

        Fragment MakeFragment(MeshFilter source, MeshRenderer original, int axis, float cut, bool second, System.Random random)
        {
            var bounds = original.bounds;
            var mesh = Instantiate(source.sharedMesh);
            var vertices = mesh.vertices;
            int wide = (axis + 1) % 3;
            int thin = (axis + 2) % 3;
            if (bounds.size[wide] < bounds.size[thin]) (wide, thin) = (thin, wide);

            // Both halves meet along the same diagonal across the grain.
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 point = source.transform.TransformPoint(vertices[i]);
                float along = Mathf.InverseLerp(bounds.min[axis], bounds.max[axis], point[axis]);
                float seam = bounds.min[axis] + cut * bounds.size[axis]
                    + (point[wide] - bounds.center[wide]) * 1.35f
                    + (point[thin] - bounds.center[thin]) * .35f;
                point[axis] = second ? Mathf.Lerp(seam, bounds.max[axis], along)
                    : Mathf.Lerp(bounds.min[axis], seam, along);
                vertices[i] = source.transform.InverseTransformPoint(point);
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            Vector3 start = source.transform.TransformPoint(mesh.bounds.center);
            var fragment = Attach(source, original, mesh, second, start);
            var part = fragment.renderer;
            Vector3 longAxis = Vector3.zero;
            longAxis[axis] = 1;
            Quaternion fall = axis == 1 ? Quaternion.AngleAxis(85, Vector3.forward)
                : Quaternion.AngleAxis(wide == 1 ? 86 : 5, longAxis);
            float turn = (float)random.NextDouble() * 65 - 32;
            Quaternion rotation = Quaternion.AngleAxis(turn, Vector3.up) * fall;
            float bottom = float.PositiveInfinity;
            foreach (var vertex in vertices)
                bottom = Mathf.Min(bottom, (rotation * (part.transform.TransformPoint(vertex) - start)).y);
            Vector3 end = start + new Vector3((float)random.NextDouble() - .5f, 0, (float)random.NextDouble() - .5f) * .8f;
            end.y = transform.position.y - bottom;
            fragment.end = transform.InverseTransformPoint(end);
            fragment.rotation = Quaternion.Inverse(transform.rotation) * rotation;
            return fragment;
        }

        Fragment Attach(MeshFilter source, MeshRenderer original, Mesh mesh, bool second, Vector3 start)
        {
            var pivot = new GameObject(original.name + (second ? " B" : " A")).transform;
            pivot.SetParent(transform, false);
            pivot.position = start;
            var part = new GameObject("Обломок");
            part.transform.SetParent(source.transform, false);
            part.transform.SetParent(pivot, true);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = original.sharedMaterials;

            return new Fragment {
                mesh = mesh, renderer = renderer, pivot = pivot,
                start = transform.InverseTransformPoint(start), initialRotation = pivot.localRotation
            };
        }

        public void SetPercent(int percent)
        {
            percent = Mathf.Clamp(percent, 0, 100);
            if (applied == percent) return;
            applied = percent;
            for (int i = 0; i < boards.Count; i++)
            {
                float amount = Mathf.Clamp01(percent * .01f * boards.Count - i);
                var board = boards[i];
                board.original.enabled = amount == 0;
                board.first.SetAmount(amount);
                board.second.SetAmount(amount);
            }
        }

        void OnDestroy()
        {
            foreach (var board in boards)
            {
                if (board.first != null) Release(board.first.mesh);
                if (board.second != null) Release(board.second.mesh);
            }
        }
    }
}
