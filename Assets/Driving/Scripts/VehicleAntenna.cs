using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class VehicleAntenna : MonoBehaviour
    {
        internal const string PartName = "Radio antenna";
        // Body vertex on the left rear quarter, clear of the moving trunk lid.
        internal static readonly Vector3 Mount = new(-.7285f, .8801f, -1.7688f);
        const int Sides = 8, Sections = 10, ShaftStart = 6;
        const float SocketHeight = .06f;
        static readonly Vector3[] Radials = MakeRadials();
        [SerializeField] float length;
        Rigidbody chassis;
        Mesh mesh;
        Material rubber, steel;
        Vector3[] points, normals;
        Vector3 lastVelocity, sampleOffset;
        Vector2 bend, previousBend, bendSpeed, renderedBend;
        internal Vector2 Bend => bend;
        float frequency;

        internal static void Install(VehicleController car, bool primary = false)
        {
            if (!car.transform.Find("VAZ2107 Visual/Body") || car.transform.Find(PartName)) return;
            // Stable per parking spot without consuming gameplay random numbers.
            var p = car.transform.position;
            var random = new System.Random(Mathf.RoundToInt(p.x * 10f) * 7919 ^ Mathf.RoundToInt(p.z * 10f));
            if (!primary && random.Next(5) >= 3 && !car.TryGetComponent<CarFirePreview>(out _)) return;

            var root = new GameObject(PartName);
            root.SetActive(false);
            root.transform.SetParent(car.transform, false);
            root.transform.localPosition = Mount;
            root.transform.localRotation = Quaternion.Euler(-3f - 5f * (float)random.NextDouble(), 0, 0);
            var antenna = root.AddComponent<VehicleAntenna>();
            antenna.length = primary ? .96f : .80f + .20f * (float)random.NextDouble();
            root.SetActive(true);
        }

        void OnEnable()
        {
            chassis = GetComponentInParent<Rigidbody>();
            if (!mesh) BuildMesh();
            ResetMotion();
        }

        internal void ResetMotion()
        {
            // Sample above the socket so pitch and roll also excite the bending mode.
            sampleOffset = transform.localRotation * Vector3.up * (.65f * length);
            lastVelocity = PointVelocity();
            previousBend = bend = bendSpeed = Vector2.zero;
            Shape(Vector2.zero);
        }

        Vector3 PointVelocity() => chassis.GetPointVelocity(chassis.position +
            chassis.rotation * (transform.localPosition + sampleOffset));

        void FixedUpdate()
        {
            var velocity = PointVelocity();
            var inverse = Quaternion.Inverse(chassis.rotation * transform.localRotation);
            // Difference in world space first: turning at constant speed still loads the whip.
            var acceleration = inverse * ((velocity - lastVelocity) / Time.fixedDeltaTime);
            lastVelocity = velocity;
            Advance(acceleration, inverse * velocity, Time.fixedDeltaTime);
        }

        internal void Advance(Vector3 acceleration, Vector3 velocity, float dt)
        {
            previousBend = bend;
            var flow = new Vector2(velocity.x, velocity.z);
            var load = -1.6f * new Vector2(acceleration.x, acceleration.z) - .085f * flow.magnitude * flow;
            // First flexural mode, with viscous damping. Substeps keep hard strikes stable.
            int count = Mathf.Max(1, Mathf.CeilToInt(dt * 120f));
            float step = dt / count;
            for (int i = 0; i < count; i++)
            {
                bendSpeed += (load - frequency * frequency * bend - 6f * bendSpeed) * step;
                bendSpeed = Vector2.ClampMagnitude(bendSpeed, 10f);
                bend += bendSpeed * step;
                float limit = length * .52f;
                if (bend.sqrMagnitude > limit * limit)
                {
                    bend = bend.normalized * limit;
                    bendSpeed -= Vector2.Dot(bendSpeed, bend) / bend.sqrMagnitude * bend;
                }
            }
        }

        void LateUpdate()
        {
            // Match the interpolated rigidbody between physics ticks.
            var offset = Vector2.Lerp(previousBend, bend, (Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            if ((renderedBend - offset).sqrMagnitude > 1e-8f) Shape(offset);
        }

        void BuildMesh()
        {
            frequency = 2f * Mathf.PI * 2.8f * Mathf.Pow(.94f / length, 2f);
            int rings = ShaftStart + Sections + 4;
            points = new Vector3[rings * Sides];
            normals = new Vector3[points.Length];
            mesh = new Mesh { name = PartName, subMeshCount = 2 };
            mesh.MarkDynamic();
            mesh.vertices = points;
            var indices = new int[(rings - 1) * Sides * 6];
            int n = 0;
            for (int ring = 0; ring < rings - 1; ring++)
            for (int side = 0; side < Sides; side++)
            {
                int a = ring * Sides + side, b = ring * Sides + (side + 1) % Sides;
                indices[n++] = a; indices[n++] = a + Sides; indices[n++] = b;
                indices[n++] = b; indices[n++] = a + Sides; indices[n++] = b + Sides;
            }
            int socket = 3 * Sides * 6;
            mesh.SetTriangles(indices, 0, socket, 0);
            mesh.SetTriangles(indices, socket, indices.Length - socket, 1);
            GetComponent<MeshFilter>().sharedMesh = mesh;
            var shader = Shader.Find("Standard");
            rubber = new Material(shader) { color = new Color(.07f, .075f, .085f) };
            steel = new Material(shader) { color = new Color(.72f, .75f, .78f) };
            steel.SetFloat("_Metallic", .78f);
            steel.SetFloat("_Glossiness", .83f);
            GetComponent<MeshRenderer>().sharedMaterials = new[] { rubber, steel };
            Ring(0, Vector3.down * .018f, .032f, Quaternion.identity);
            Ring(1, Vector3.up * .013f, .032f, Quaternion.identity);
            Ring(2, Vector3.up * .025f, .024f, Quaternion.identity);
            Ring(3, Vector3.up * .026f, .018f, Quaternion.identity);
            Ring(4, Vector3.up * .044f, .018f, Quaternion.identity);
            Ring(5, Vector3.up * .048f, .011f, Quaternion.identity);
        }

        void Shape(Vector2 offset)
        {
            renderedBend = offset;
            var centre = Vector3.up * SocketHeight;
            var direction = new Vector3(offset.x, 0, offset.y) / (length - SocketHeight);
            var rotation = Quaternion.identity;
            // Integrate unit tangents along the rod. The root is clamped and the tip is free.
            for (int i = 0; i <= Sections; i++)
            {
                float t = i / (float)Sections;
                var tangent = (Vector3.up + direction * (1.5f * t * (2f - t))).normalized;
                if (i > 0)
                    centre += (rotation * Vector3.up + tangent).normalized * ((length - SocketHeight) / Sections);
                rotation = Quaternion.FromToRotation(Vector3.up, tangent);
                Ring(ShaftStart + i, centre, Mathf.Lerp(.007f, .0042f, t), rotation);
            }
            var tip = rotation * Vector3.up;
            Ring(ShaftStart + Sections + 1, centre + tip * .005f, .012f, rotation);
            Ring(ShaftStart + Sections + 2, centre + tip * .017f, .012f, rotation);
            Ring(ShaftStart + Sections + 3, centre + tip * .023f, 0f, rotation);
            mesh.vertices = points;
            mesh.normals = normals;
        }

        static Vector3[] MakeRadials()
        {
            var directions = new Vector3[Sides];
            for (int i = 0; i < Sides; i++)
            {
                float angle = i * (2f * Mathf.PI / Sides);
                directions[i] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }
            return directions;
        }

        void Ring(int index, Vector3 centre, float radius, Quaternion rotation)
        {
            for (int side = 0; side < Sides; side++)
            {
                int i = index * Sides + side;
                normals[i] = rotation * Radials[side];
                points[i] = centre + normals[i] * radius;
            }
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (steel) Destroy(steel);
            if (rubber) Destroy(rubber);
        }
    }
}
