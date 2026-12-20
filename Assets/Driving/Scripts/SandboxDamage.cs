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

            var pivot = new GameObject(original.name + (second ? " B" : " A")).transform;
            pivot.SetParent(transform, false);
            Vector3 start = source.transform.TransformPoint(mesh.bounds.center);
            pivot.position = start;
            var part = new GameObject("Обломок");
            part.transform.SetParent(source.transform, false);
            part.transform.SetParent(pivot, true);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = original.sharedMaterials;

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
            return new Fragment {
                mesh = mesh, renderer = renderer, pivot = pivot,
                start = transform.InverseTransformPoint(start),
                end = transform.InverseTransformPoint(end),
                initialRotation = pivot.localRotation,
                rotation = Quaternion.Inverse(transform.rotation) * rotation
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
                Destroy(board.first.mesh);
                Destroy(board.second.mesh);
            }
        }
    }
}
