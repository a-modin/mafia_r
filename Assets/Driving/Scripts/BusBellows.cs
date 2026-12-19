using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class BusBellows : MonoBehaviour
    {
        public Transform rear;
        public const float HalfGap = .86f;
        internal const int FoldsPerHalf = 8;
        internal const int HalfPanels = 2 * FoldsPerHalf;
        internal const float FrameHalfWidth = .064f;
        // Front seat, shoulder, bevels and rear seat of the painted hoop.
        static readonly Vector2[] FrameSection =
        {
            new(FrameHalfWidth, 0), new(FrameHalfWidth, .89f), new(.053f, 1),
            new(-.053f, 1), new(-FrameHalfWidth, .89f), new(-FrameHalfWidth, 0)
        };
        static int RearStart => HalfPanels + FrameSection.Length - 1;
        const float Panel = .111f;
        // CCW perimeter of the inner pleat, relative to the pivot (0.93 m above ground).
        static readonly Vector3[] Profile =
        {
            new(1.115f, .20f, 0), new(1.115f, 1.89f, 0), new(1.02f, 1.985f, 0),
            new(-1.02f, 1.985f, 0), new(-1.115f, 1.89f, 0), new(-1.115f, .20f, 0),
            new(-1.02f, .105f, 0), new(1.02f, .105f, 0)
        };
        static readonly Vector3[] FrameLip =
        {
            new(1.24f, .135f, 0), new(1.24f, 2.03f, 0), new(1.13f, 2.14f, 0),
            new(-1.13f, 2.14f, 0), new(-1.24f, 2.03f, 0), new(-1.24f, .135f, 0),
            new(-1.13f, .025f, 0), new(1.13f, .025f, 0)
        };
        static readonly Vector3[] Outward =
        {
            new(1, -.4f, 0), new(1, .4f, 0), new(.4f, 1, 0), new(-.4f, 1, 0),
            new(-1, .4f, 0), new(-1, -.4f, 0), new(-.4f, -1, 0), new(.4f, -1, 0)
        };
        readonly Vector3[] rings = new Vector3[(RearStart + HalfPanels + 1) * Profile.Length];
        // Split vertices at the creases for sharp alternating highlights.
        readonly Vector3[] vertices = new Vector3[4 * (RearStart + HalfPanels) * Profile.Length];
        Mesh mesh;

        void Awake()
        {
            mesh = new Mesh { name = "Ikarus • bellows" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            var indices = new int[vertices.Length / 4 * 6];
            for (int v = 0, t = 0; v < vertices.Length; v += 4)
            {
                indices[t++] = v; indices[t++] = v+1; indices[t++] = v+2;
                indices[t++] = v; indices[t++] = v+2; indices[t++] = v+3;
            }
            var relief = new Color32[vertices.Length];
            for (int v = 0; v < relief.Length; v += 4)
            {
                int strip = v / (4 * Profile.Length);
                bool rising = (strip < HalfPanels ? strip : strip - RearStart) % 2 == 0;
                Color valley = new Color32(65, 65, 65, 255);
                relief[v] = relief[v+3] = rising ? valley : Color.white;
                relief[v+1] = relief[v+2] = rising ? Color.white : valley;
            }
            mesh.vertices = vertices;
            mesh.colors32 = relief;
            // Keep both fabric sections in one draw, with the body paint on the hoop.
            int half = HalfPanels * Profile.Length * 6;
            var fabric = new int[2 * half];
            System.Array.Copy(indices, fabric, half);
            System.Array.Copy(indices, indices.Length - half, fabric, half, half);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(fabric, 0);
            mesh.SetTriangles(indices, half, indices.Length - 2 * half, 1);
            LateUpdate();
        }

        void LateUpdate()
        {
            Shape(transform.InverseTransformPoint(rear.position), Quaternion.Inverse(transform.rotation) * rear.rotation);
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        internal void Shape(Vector3 offset, Quaternion bend)
        {
            int n = Profile.Length;
            Quaternion middle = Quaternion.Slerp(Quaternion.identity, bend, .5f);
            Vector3 pivot = offset * .5f;
            ShapeHalf(0, Vector3.zero, Quaternion.identity, HalfGap, pivot, middle, FrameHalfWidth);
            ShapeHalf(RearStart, pivot, middle, -FrameHalfWidth, offset, bend, -HalfGap);

            // The seats share the end rings of the fabric. The outer lip stands
            // slightly proud of the ribs and follows the roof and sill heights.
            for (int i = 1; i < FrameSection.Length - 1; i++)
            for (int j = 0; j < n; j++)
            {
                Vector2 section = FrameSection[i];
                rings[(HalfPanels+i)*n+j] = pivot + middle *
                    (Vector3.Lerp(Profile[j], FrameLip[j], section.y) + Vector3.forward * section.x);
            }

            int v = 0;
            for (int i = 0; i < RearStart + HalfPanels; ++i)
            for (int j = 0; j < n; ++j)
            {
                int a = i*n+j, b = i*n+(j+1)%n;
                vertices[v++] = rings[a]; vertices[v++] = rings[a+n];
                vertices[v++] = rings[b+n]; vertices[v++] = rings[b];
            }
        }

        void ShapeHalf(int start, Vector3 from, Quaternion first, float z0,
            Vector3 to, Quaternion last, float z1)
        {
            int n = Profile.Length;
            for (int i = 0; i <= FoldsPerHalf; i++)
            {
                float t = (float)i / FoldsPerHalf;
                Quaternion rotation = Quaternion.Slerp(first, last, t);
                Vector3 centre = Vector3.Lerp(from, to, t) + rotation * Vector3.forward * Mathf.Lerp(z0, z1, t);
                for (int j = 0; j < n; j++)
                    rings[(start + 2*i)*n+j] = centre + rotation * Profile[j];
            }

            // Each rib is the apex of an isosceles triangle. Solve it separately
            // around the perimeter so pitch, roll and yaw can act together.
            for (int i = 0; i < FoldsPerHalf; i++)
            {
                Quaternion mid = Quaternion.Slerp(first, last, (i + .5f) / FoldsPerHalf);
                for (int j = 0; j < n; j++)
                {
                    int k = (start + 2*i)*n+j;
                    Vector3 span = rings[k+2*n] - rings[k];
                    Vector3 normal = Vector3.ProjectOnPlane(mid * Outward[j], span).normalized;
                    float depth = Mathf.Sqrt(Mathf.Max(0, Panel * Panel - .25f * span.sqrMagnitude));
                    rings[k+n] = rings[k] + .5f * span + normal * depth;
                }
            }
        }

        internal Vector3 Point(bool trailer, int ring, int corner) =>
            rings[((trailer ? RearStart : 0) + ring) * Profile.Length + corner];

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
        }
    }
}
