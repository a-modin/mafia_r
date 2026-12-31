using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    public sealed class LampSnowClump : MonoBehaviour
    {
        struct Column
        {
            public Vector3 top, bottom;
            public static Column Lerp(Column a, Column b, float t) => new Column {
                top = Vector3.Lerp(a.top, b.top, t), bottom = Vector3.Lerp(a.bottom, b.bottom, t)
            };
        }

        Mesh ownedMesh;
        Transform post;
        MeshRenderer snow;
        Vector3 velocity, slide, origin, size, landing;
        float age, slideTime, restTime;
        Quaternion crackedRotation;
        Vector3 spinAxis;
        Vector3 restScale;
        const float RestDuration = 4f, MeltDuration = 1.2f;
        bool airborne, landed;
        internal bool IsCrumb { get; private set; }

        static List<Column> Clip(List<Column> face, int axis, float plane, bool above)
        {
            var result = new List<Column>();
            if (face.Count == 0) return result;
            var a = face[face.Count - 1];
            foreach (var b in face)
            {
                float da = a.top[axis] - plane, db = b.top[axis] - plane;
                bool insideA = above ? da >= 0 : da <= 0;
                bool insideB = above ? db >= 0 : db <= 0;
                if (insideA != insideB) result.Add(Column.Lerp(a, b, da / (da - db)));
                if (insideB) result.Add(b);
                a = b;
            }
            return result;
        }

        internal static void Release(MeshFilter cover, MeshRenderer finish, Vector3 incoming, float strength)
        {
            var source = cover.sharedMesh;
            var points = source.vertices;
            var triangles = source.triangles;
            int n = points.Length / 2;
            var bounds = source.bounds;
            var direction = Vector3.ProjectOnPlane(cover.transform.InverseTransformDirection(incoming), Vector3.up).normalized;
            var properties = new MaterialPropertyBlock();
            finish.GetPropertyBlock(properties);
            const int count = 4;
            for (int slice = 0; slice < count; slice++)
            {
                var vertices = new List<Vector3>();
                var indices = new List<int>();
                // Weld adjacent clipped triangles. Walls inside the clump would
                // pull each top normal sideways and leave stripes on wide roofs.
                var columns = new Dictionary<Vector3Int,int>();
                var rim = new HashSet<(int a,int b)>();
                int ColumnIndex(Column col)
                {
                    var key = Vector3Int.RoundToInt(col.top * 100000f);
                    if (columns.TryGetValue(key, out int index)) return index;
                    index = vertices.Count;
                    columns.Add(key, index);
                    vertices.Add(col.top);
                    vertices.Add(col.bottom);
                    return index;
                }
                void Edge(int a, int b)
                {
                    if (!rim.Remove((b,a))) rim.Add((a,b));
                }
                bool right = (slice & 1) != 0, front = (slice & 2) != 0;
                var outward = new Vector3(right ? 1f : -1f, 0, front ? 1f : -1f).normalized;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    if (triangles[i] >= n || triangles[i+1] >= n || triangles[i+2] >= n) continue;
                    var face = new List<Column>(3);
                    for (int j = 0; j < 3; j++)
                    {
                        int k = triangles[i+j];
                        face.Add(new Column { top = points[k], bottom = points[k+n] });
                    }
                    face = Clip(face, 0, bounds.min.x + bounds.size.x * .46f, right);
                    face = Clip(face, 2, bounds.min.z + bounds.size.z * .46f, front);
                    if (face.Count < 3) continue;
                    int first = ColumnIndex(face[0]), b = ColumnIndex(face[1]);
                    for (int j = 2; j < face.Count; j++)
                    {
                        int c = ColumnIndex(face[j]);
                        if (first != b && b != c && c != first)
                        {
                            indices.Add(first); indices.Add(b); indices.Add(c);
                            indices.Add(first+1); indices.Add(c+1); indices.Add(b+1);
                            Edge(first,b); Edge(b,c); Edge(c,first);
                        }
                        b = c;
                    }
                }
                if (indices.Count == 0) continue;
                foreach (var (a,b) in rim)
                {
                    indices.Add(a); indices.Add(a+1); indices.Add(b);
                    indices.Add(b); indices.Add(a+1); indices.Add(b+1);
                }
                var extent = new Bounds(vertices[0], Vector3.zero);
                foreach (var v in vertices) extent.Encapsulate(v);
                for (int i = 0; i < vertices.Count; i++) vertices[i] -= extent.center;
                var mesh = new Mesh { name = "Ком снега" };
                mesh.SetVertices(vertices); mesh.SetTriangles(indices, 0); mesh.RecalculateNormals();
                var obj = new GameObject(mesh.name);
                obj.transform.SetParent(cover.transform, false);
                obj.transform.localPosition = extent.center;
                obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                var part = obj.AddComponent<LampSnowClump>();
                part.snow = obj.AddComponent<MeshRenderer>();
                part.snow.shadowCastingMode = ShadowCastingMode.Off;
                part.snow.sharedMaterial = finish.sharedMaterial;
                part.snow.SetPropertyBlock(properties);
                part.post = cover.transform.parent;
                part.ownedMesh = mesh;
                part.origin = extent.center;
                part.size = extent.size;
                part.slide = direction * .14f + outward * .075f;
                part.velocity = Vector3.ProjectOnPlane(incoming, Vector3.up).normalized * Mathf.Lerp(.12f, .32f, strength);
                part.spinAxis = Vector3.Cross(Vector3.up, outward);
                part.crackedRotation = Quaternion.AngleAxis(14f, part.spinAxis);
                part.slideTime = Mathf.Lerp(.36f, .29f, strength) + slice * .045f;
            }
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            age += dt;
            if (landed)
            {
                restTime += dt;
                float melt = Mathf.SmoothStep(1f, 0f, (restTime - RestDuration) / MeltDuration);
                transform.localScale = restScale * melt;
                transform.position = landing - Vector3.up * (restScale.y * .45f * (1f - melt));
                if (restTime >= RestDuration + MeltDuration) Destroy(gameObject);
                return;
            }
            if (IsCrumb)
            {
                float t = Mathf.Clamp01(age / .18f);
                transform.position = Vector3.Lerp(origin, landing, t) + Vector3.up * (.20f * t * (1f - t));
                if (t >= 1f) { restScale = transform.localScale; landed = true; }
                return;
            }
            if (!airborne)
            {
                float t = Mathf.Clamp01(age / slideTime);
                float split = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t / .7f));
                transform.localPosition = origin + slide * split;
                transform.localRotation = Quaternion.Slerp(Quaternion.identity, crackedRotation, split);
                if (t < 1f) return;
                transform.SetParent(null, true);
                airborne = true;
            }
            velocity += Physics.gravity * dt;
            var step = velocity * dt;
            if (velocity.y < 0 && step.sqrMagnitude > 0)
            {
                // Sweep the underside so even a fast fall reaches the actual parking surface.
                float radius = Mathf.Max(.005f, size.y * .35f);
                var hits = Physics.SphereCastAll(transform.position, radius, step.normalized,
                    step.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float nearest = float.PositiveInfinity;
                RaycastHit ground = default;
                foreach (var hit in hits)
                {
                    if (hit.distance >= nearest || hit.normal.y < .45f || hit.transform.IsChildOf(post) ||
                        hit.collider.GetComponentInParent<VehicleController>()) continue;
                    nearest = hit.distance;
                    ground = hit;
                }
                var pack = DeformableSnow.Active;
                var next = transform.position + step;
                if (pack && DeformableSnow.WithinMap(next.x, next.z))
                {
                    float top = pack.SnowSurfaceY(new Vector2(next.x, next.z));
                    if (next.y - radius <= top && (nearest == float.PositiveInfinity || ground.point.y <= top + .002f))
                    {
                        Scatter(new Vector3(next.x, top, next.z), Vector3.up, null, pack);
                        Destroy(gameObject);
                        return;
                    }
                }
                if (nearest < float.PositiveInfinity)
                {
                    Scatter(ground.point, ground.normal, ground.collider, null);
                    Destroy(gameObject);
                    return;
                }
            }
            transform.position += step;
            transform.Rotate(spinAxis, 35f * dt, Space.Self);
            if (age > 10f) Destroy(gameObject);
        }

        void Scatter(Vector3 point, Vector3 normal, Collider surfaceCollider, DeformableSnow snowpack)
        {
            var properties = new MaterialPropertyBlock();
            snow.GetPropertyBlock(properties);
            for (int i = 0; i < 4; i++)
            {
                var obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                obj.name = "Снежная крошка";
                var collider = obj.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
                var crumb = obj.AddComponent<LampSnowClump>();
                crumb.IsCrumb = true;
                crumb.airborne = true;
                crumb.post = post;
                crumb.snow = obj.GetComponent<MeshRenderer>();
                crumb.snow.shadowCastingMode = ShadowCastingMode.Off;
                crumb.snow.sharedMaterial = snow.sharedMaterial;
                crumb.snow.SetPropertyBlock(properties);
                float width = Mathf.Clamp(Mathf.Pow(size.x * size.y * size.z / 4f, 1f/3f), .02f, .18f);
                crumb.size = new Vector3(width, width * .55f, width * Random.Range(.75f, 1.15f));
                obj.transform.localScale = crumb.size;
                obj.transform.position = point + normal * (crumb.size.y * .6f + .015f);
                var radial = Quaternion.AngleAxis(i * 90f + Random.Range(-20f, 20f), Vector3.up) * Vector3.forward;
                crumb.origin = obj.transform.position;
                var target = point + Vector3.ProjectOnPlane(radial, normal) * Random.Range(.07f, .19f);
                var surfaceNormal = normal;
                if (snowpack)
                    target.y = snowpack.SnowSurfaceY(new Vector2(target.x, target.z));
                else if (surfaceCollider.Raycast(new Ray(target + Vector3.up * .25f, Vector3.down), out var nearby, .55f))
                {
                    target = nearby.point;
                    surfaceNormal = nearby.normal;
                }
                else target = point;
                crumb.landing = target + surfaceNormal * (crumb.size.y * .45f);
            }
        }

        void OnDestroy() { if (ownedMesh) Destroy(ownedMesh); }
    }
}
