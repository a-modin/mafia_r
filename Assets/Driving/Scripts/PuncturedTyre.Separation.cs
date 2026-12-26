using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal sealed partial class PuncturedTyre
    {
        void ExposeRim()
        {
            OnRim = true;
            StopSound(ref flap);
            wheel.radius = rimRadius / scale;

            // Imported wheels often have only the outward metal face. Keep its
            // original shape and close the barrel where the tread used to be.
            mesh.SetTriangles(System.Array.Empty<int>(), rubberSlot);
            if (source.subMeshCount == 1) return; // Primitive cars have a separate Rim.
            float halfWidth = 0f;
            foreach (var vertex in rest) halfWidth = Mathf.Max(halfWidth, Mathf.Abs(vertex.x));
            var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
            int metal = rubberSlot == 0 ? 1 : 0;
            for (int i = 0; i < source.subMeshCount; i++)
                if (materials[i] && materials[i].name == "Wheel Steel") metal = i;

            var points = new List<Vector3>(source.vertices);
            var faces = new List<int>(source.GetTriangles(metal));
            AppendRing(points, faces, halfWidth * .88f, rimRadius, rimRadius * .89f, toMesh);
            // Collapse unused sidewall vertices so bounds also follow the rim.
            for (int i = 0; i < rest.Length; i++)
                if (Radial(rest[i]).magnitude > rimRadius) points[i] = Vector3.zero;
            mesh.SetVertices(points);
            mesh.SetTriangles(faces, metal);
            mesh.RecalculateNormals();
            mesh.name = source.name + " · rim";
        }

        // Revolve the metal lip around the axle.
        static void AppendRing(List<Vector3> points, List<int> faces, float width,
            float outer, float inner, Matrix4x4 transform)
        {
            const int segments = 30;
            float shoulder = Mathf.Lerp(inner, outer, .72f);
            var section = new Vector2[]
            {
                new(-width * .87f, inner), new(-width, shoulder), new(-width * .82f, outer),
                new(width * .82f, outer), new(width, shoulder), new(width * .87f, inner)
            };
            int start = points.Count;
            int stride = section.Length;
            for (int i = 0; i < segments; i++)
            {
                float angle = 2f * Mathf.PI * i / segments;
                var radial = new Vector3(0, Mathf.Cos(angle), Mathf.Sin(angle));
                for (int j = 0; j < stride; j++)
                {
                    var p = section[j];
                    points.Add(transform.MultiplyPoint3x4(Vector3.right * p.x + radial * p.y));
                    int a = start + i * stride, b = start + (i + 1) % segments * stride;
                    int next = (j + 1) % stride;
                    faces.Add(a + j); faces.Add(b + j); faces.Add(a + next);
                    faces.Add(a + next); faces.Add(b + j); faces.Add(b + next);
                }
            }
        }
    }
}
