using UnityEngine;

namespace Driving
{
    internal sealed class PistolCasings
    {
        const float Lifetime = 5f, Radius = .007f;
        readonly Transform parent;
        readonly PistolAim pistol;
        readonly Material brass;
        readonly Mesh mesh = CreateMesh();
        readonly Casing[] pool = new Casing[24];
        int next;

        sealed class Casing
        {
            public Transform body;
            public Vector3 velocity, spin;
            public float age;
            public bool resting;
        }

        internal PistolCasings(Transform parent, PistolAim pistol)
        {
            this.parent = parent;
            this.pistol = pistol;
            brass = new Material(Shader.Find("Standard")) { color = new Color(1f, .66f, .2f) };
            brass.SetFloat("_Metallic", .55f);
            brass.SetFloat("_Glossiness", .7f);
        }

        internal void Dispose()
        {
            Object.Destroy(brass);
            Object.Destroy(mesh);
        }

        // Revolve the profile once for the whole pool, including the rim and hollow mouth.
        static Mesh CreateMesh()
        {
            const int sides = 12;
            Vector2[] profile =
            {
                new(0, -16), new(7, -16), new(7, -14), new(5.5f, -14), new(5.5f, -12),
                new(7, -11), new(7, 10), new(6, 12), new(6, 16), new(5, 16),
                new(5, 7), new(0, 7)
            };
            var points = new Vector3[(profile.Length - 1) * sides * 2];
            var indices = new System.Collections.Generic.List<int>();
            for (int ring = 0; ring < profile.Length - 1; ring++)
            {
                for (int i = 0; i < sides; i++)
                {
                    float angle = 2 * Mathf.PI * i / sides;
                    var radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    int a = (ring * sides + i) * 2;
                    int b = (ring * sides + (i + 1) % sides) * 2;
                    for (int j = 0; j < 2; j++)
                    {
                        var p = profile[ring + j];
                        points[a + j] = (radial * p.x + Vector3.up * p.y) * .001f;
                    }
                    if (profile[ring].x > 0) indices.AddRange(new[] { a, a + 1, b });
                    if (profile[ring + 1].x > 0) indices.AddRange(new[] { b, a + 1, b + 1 });
                }
            }
            var mesh = new Mesh { name = "Гильза", vertices = points, triangles = indices.ToArray() };
            mesh.RecalculateNormals();
            return mesh;
        }

        Casing Create()
        {
            var obj = new GameObject("Гильза");
            obj.transform.SetParent(parent, false);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial = brass;
            return new Casing { body = obj.transform };
        }

        internal void Eject()
        {
            var casing = pool[next] ??= Create();
            next = (next + 1) % pool.Length;
            casing.body.gameObject.SetActive(false);
            casing.age = -.022f;
            casing.resting = false;
        }

        internal void Advance(float dt)
        {
            foreach (var casing in pool)
            {
                if (casing == null || casing.age >= Lifetime) continue;
                casing.age += dt;
                if (casing.age >= Lifetime)
                {
                    casing.body.gameObject.SetActive(false);
                    continue;
                }
                if (casing.age < 0f || casing.resting) continue;
                var body = casing.body;
                if (!body.gameObject.activeSelf)
                {
                    var gun = pistol.Weapon;
                    body.SetPositionAndRotation(gun.TransformPoint(.012f, .008f, .045f),
                        gun.rotation * Quaternion.Euler(90f, 0f, 0f));
                    body.gameObject.SetActive(true);
                    casing.velocity = gun.right * Random.Range(1.6f, 2.3f) + Vector3.up * Random.Range(2f, 2.7f)
                        - gun.forward * Random.Range(.5f, 1.1f);
                    casing.spin = Random.onUnitSphere * 1250f;
                }
                float step = Mathf.Min(dt, casing.age);
                if (step <= 0f) continue;
                var delta = (casing.velocity + Physics.gravity * (.5f * step)) * step;
                casing.velocity += Physics.gravity * step;
                body.Rotate(casing.spin * step, Space.World);
                if (!pistol.Cast(new Ray(body.position, delta), delta.magnitude, out var hit, out _, doors: false))
                {
                    body.position += delta;
                    continue;
                }
                body.position = hit.point + hit.normal * Radius;
                casing.velocity = Vector3.Reflect(casing.velocity, hit.normal) * .32f;
                if (hit.normal.y > .7f && casing.velocity.sqrMagnitude < .8f)
                {
                    body.rotation = Quaternion.LookRotation(hit.normal) * Quaternion.Euler(0, 0, Random.Range(0f, 360f));
                    casing.resting = true;
                }
            }
        }
    }
}
