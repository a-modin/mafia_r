using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    // One world-space mesh per emitter. Recycle the oldest stains on long sessions.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    internal sealed class BoxingBlood : MonoBehaviour
    {
        const int MaxStains = 1024, MaxShotDrops = 1024, BurstSize = 12, HeadKickBurstSize = 27;
        const float MinDiameter = .00019f, MistDiameter = .0007f, MaxDiameter = .0019f;
        enum Spray { Punch, HeadKick, Vehicle }
        struct Drop
        {
            public Vector3 point, velocity;
            public float size, age, diameter;
        }

        // Retain the original contact so the two ground sliders can preview
        // changes without moving the stain or replaying its slide.
        struct Impact
        {
            public Vector3 point, normal, velocity;
            public float radius;
        }
        Impact[] shotMarks;

        readonly List<Drop> drops = new();
        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly List<Vector3> vertices = new();
        readonly List<Vector3> uv = new();
        // Distance in stain radii and time of contact for the short slide.
        readonly List<Vector2> slides = new();
        readonly List<int> triangles = new();
        int nextStain;
        Mesh mesh;
        Material material;

        internal SnowFootprints Footprints { get; set; }
        internal int Airborne => drops.Count;
        readonly BloodSurfaces surfaces = new();
        int groundCount;
        internal int Stains => groundCount + surfaces.Count;
        internal int SurfaceStains => surfaces.Count;
        void LateUpdate()
        {
            if (FightSettings.ShowBlood) surfaces.Draw();
        }

        void OnEnable()
        {
            // During a script reload Unity preserves the mesh and counters but
            // recreates the readonly buffers. Recover the stationary quads first.
            if (!mesh || vertices.Count != 0) return;
            if (mesh.vertexCount > 0)
            {
                mesh.GetVertices(vertices);
                mesh.GetUVs(0, uv);
                mesh.GetUVs(1, slides);
                while (slides.Count < vertices.Count) slides.Add(default);
                mesh.GetTriangles(triangles, 0);
            }
            groundCount = Mathf.Min(groundCount, vertices.Count / 4);
            if (groundCount < MaxStains) nextStain = groundCount;
            Upload(groundCount);
        }

        internal void Emit(Vector3 point, Vector3 direction, bool headKick = false)
            => EmitDrops(point, direction, headKick ? Spray.HeadKick : Spray.Punch);

        internal void EmitVehicleSplash(Vector3 point, Vector3 direction)
            => EmitDrops(point, direction, Spray.Vehicle);

        void EnsureMesh()
        {
            if (!mesh)
            {
                mesh = new Mesh { name = "Boxing splashes" };
                mesh.MarkDynamic();
                GetComponent<MeshFilter>().sharedMesh = mesh;
                material = new Material(Resources.Load<Shader>("BoxingBlood"));
                var view = GetComponent<MeshRenderer>();
                view.sharedMaterial = material;
                view.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // Diameter in metres drives drag. Each visible sample represents
        // a small cluster, so the spray remains legible from overhead.
        internal void EmitShot(Vector3 point, Vector3 normal, Vector3 direction, float energy, bool exiting)
        {
            if (!FightSettings.ShowBlood || drops.Count >= MaxShotDrops) return;
            EnsureMesh();
            var travel = exiting ? direction : -direction;
            float incidence = Mathf.Clamp01(Vector3.Dot(normal, travel));
            var axis = Vector3.Lerp(travel, normal, exiting ? .14f : .38f).normalized;
            float strength = Mathf.Sqrt(energy) * Mathf.Lerp(.45f, 1f, incidence);
            int limit = exiting ? FightSettings.ExitDrops.Value : FightSettings.EntryDrops.Value;
            int count = Mathf.Min(MaxShotDrops - drops.Count, Mathf.RoundToInt(limit * strength));
            int fineCount = Mathf.RoundToInt(count * FightSettings.FineDrops.Factor);
            float split = Mathf.Sqrt(Mathf.InverseLerp(MinDiameter, MaxDiameter, MistDiameter));
            for (int i = 0; i < count; i++)
            {
                bool fine = i < fineCount;
                float t = fine ? Random.Range(0f, split) : Random.Range(split, 1f);
                float diameter = Mathf.Lerp(MinDiameter, MaxDiameter, t * t);
                float spread = (Random.value < .72f ? (exiting ? .28f : .46f) : .93f) * FightSettings.DropSpread.Factor;
                var heading = (axis + Random.insideUnitSphere * spread).normalized;
                if (Vector3.Dot(heading, normal) <= 0f || Vector3.Dot(heading, travel) <= 0f)
                    heading = axis;
                float speed = Mathf.Lerp(exiting ? 36f : 20f, 2f, t) * Random.Range(.32f, 1f);
                if (exiting) speed *= 1.12f;
                speed *= FightSettings.DropSpeed.Factor;
                drops.Add(new Drop {
                    point = point,
                    velocity = heading * (speed * strength),
                    diameter = diameter,
                    age = -Random.value * (exiting ? .004f : .012f),
                    size = fine ? .0013f + diameter * 1.8f : diameter * 5.8f
                });
            }
        }

        internal void EmitDrip(Vector3 point, Vector3 normal)
        {
            if (!FightSettings.ShowBlood || drops.Count >= MaxShotDrops) return;
            EnsureMesh();
            drops.Add(new Drop {
                point = point + normal * .008f,
                velocity = Vector3.down * .12f + Vector3.ProjectOnPlane(normal, Vector3.up) * Random.Range(.04f, .16f),
                diameter = Random.Range(.0013f, MaxDiameter),
                size = .011f
            });
        }

        void EmitDrops(Vector3 point, Vector3 direction, Spray kind)
        {
            if (!FightSettings.ShowBlood) return;
            EnsureMesh();
            bool vehicle = kind == Spray.Vehicle;
            bool headKick = kind == Spray.HeadKick;
            int count = vehicle ? Random.Range(2, 5) : headKick ? HeadKickBurstSize : BurstSize;
            var across = Vector3.Cross(Vector3.up, direction);
            var spray = headKick ? direction * 1.8f : direction * .8f + across * (Random.value < .5f ? -1f : 1f);
            if (vehicle) spray *= 1.6f;
            for (int i = 0; i < count; i++)
            {
                drops.Add(new Drop {
                    point = point,
                    velocity = spray * Random.Range(.6f, 1.65f) + Vector3.up * Random.Range(.15f, 1.4f)
                               + Random.insideUnitSphere * .7f,
                    size = vehicle ? Random.Range(.005f, .011f) : i == 0 ? .023f : Random.Range(.006f, .015f)
                });
            }
        }

        void Update()
        {
            if (!FightSettings.ShowBlood)
            {
                surfaces.Clear();
                drops.Clear();
                vertices.Clear();
                uv.Clear();
                slides.Clear();
                triangles.Clear();
                groundCount = nextStain = 0;
                if (mesh) mesh.Clear();
                return;
            }
            if (!SceneModeSwitch.IsPaused) Advance(Time.deltaTime);
        }

        internal void Advance(float dt)
        {
            if (drops.Count == 0 || dt <= 0f) return;
            var bounds = new Bounds(drops[0].point, Vector3.zero);
            foreach (var d in drops)
            {
                bounds.Encapsulate(d.point);
                bounds.Encapsulate(d.point + d.velocity * dt);
            }
            bounds.Expand(Vector3.one * (.02f + Physics.gravity.magnitude * dt * dt));
            surfaces.Prepare(bounds);
            var snow = Footprints ? Footprints.Ground : DeformableSnow.FireSurface(gameObject);
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var drop = drops[i];
                if (drop.diameter > 0f)
                {
                    if (FlyShot(ref drop, dt, snow)) drops.RemoveAt(i);
                    else drops[i] = drop;
                    continue;
                }
                var previous = drop.point;
                var startVelocity = drop.velocity;
                drop.age += dt;
                drop.point += (drop.velocity + Physics.gravity * (.5f * dt)) * dt;
                drop.velocity += Physics.gravity * dt;
                if (Intercept(previous, drop, startVelocity, snow) || drop.age > 3f)
                    drops.RemoveAt(i);
                else drops[i] = drop;
            }

            RenderDrops();
        }

        // A single gun or car can leave marks in several parts of town.
        internal void TrimGroundStains(Vector3 focus, Vector3 eye, Plane[] planes)
        {
            surfaces.Trim(focus, planes);
            int kept = 0, newer = 0;
            for (int i = 0; i < groundCount; i++)
            {
                int start = i * 4;
                var centre = (vertices[start] + vertices[start + 2]) * .5f;
                if (!NearbyActors.CloseOrVisible(centre, focus, eye, planes)) continue;
                if (kept != i)
                {
                    for (int j = 0; j < 4; j++)
                    {
                        vertices[kept * 4 + j] = vertices[start + j];
                        uv[kept * 4 + j] = uv[start + j];
                        slides[kept * 4 + j] = slides[start + j];
                    }
                    if (shotMarks != null) shotMarks[kept] = shotMarks[i];
                }
                if (i < nextStain) newer++;
                kept++;
            }
            if (kept == groundCount) return;
            // After the ring wraps, its newest marks precede the oldest ones.
            // Rotate the compacted prefix back into insertion order before appending.
            if (newer > 0 && newer < kept)
            {
                Reverse(0, newer);
                Reverse(newer, kept - newer);
                Reverse(0, kept);
            }
            groundCount = nextStain = kept;
            RenderDrops();

            void Reverse(int first, int count)
            {
                vertices.Reverse(first * 4, count * 4);
                uv.Reverse(first * 4, count * 4);
                slides.Reverse(first * 4, count * 4);
                if (shotMarks != null) System.Array.Reverse(shotMarks, first, count);
            }
        }

        internal void ClearStains()
        {
            surfaces.Clear();
            groundCount = nextStain = 0;
            if (mesh) RenderDrops();
        }

        void RenderDrops()
        {
            // Ground stains occupy the first slots. Two crossed slivers follow each airborne drop.
            int index = groundCount;
            var camera = Camera.main;
            var eye = camera ? camera.transform.position : default;
            var forward = camera ? camera.transform.forward : default;
            foreach (var drop in drops)
            {
                if (drop.age < 0f) continue;
                float size = drop.size;
                bool shot = drop.diameter > 0f;
                if (shot) size *= FightSettings.DropSize.Factor;
                if (shot && camera)
                {
                    float depth = Vector3.Dot(drop.point - eye, forward);
                    size *= Mathf.Lerp(1f, 3.6f, Mathf.InverseLerp(3f, 23f, depth));
                }
                float length = shot ? size + Mathf.Min(.036f, drop.velocity.magnitude * .0017f) : size * 2.3f;
                var along = drop.velocity.normalized * length;
                var side = Vector3.Cross(drop.velocity, Vector3.up);
                if (side.sqrMagnitude < 1e-8f) side = Vector3.right;
                var across = side.normalized * size;
                float seed = shot ? -1f : 0f;
                Quad(index++, drop.point, along, across, seed);
                Quad(index++, drop.point, along, Vector3.Cross(drop.velocity, across).normalized * size, seed);
            }
            Upload(index);
        }

        bool FlyShot(ref Drop drop, float dt, DeformableSnow snow)
        {
            if (drop.age < 0f)
            {
                drop.age += dt;
                if (drop.age <= 0f) return false;
                dt = drop.age;
                drop.age = 0f;
            }
            // Integrate at most 1/120 s at a time. Sphere drag per unit mass is
            // 3 rhoAir Cd |v| v / (4 rhoLiquid d), with a Reynolds-dependent Cd.
            while (dt > 0f)
            {
                float step = Mathf.Min(dt, 1f / 120f);
                dt -= step;
                drop.age += step;
                if (drop.age > 5f) return true;
                var start = drop.point;
                var v = drop.velocity;
                float speed = v.magnitude;
                float re = Mathf.Max(.1f, speed * drop.diameter / 1.5e-5f);
                float cd = re < 1000f ? 24f / re * (1f + .15f * Mathf.Pow(re, .687f)) : .44f;
                float drag = .75f * 1.2f / 1060f * cd * speed / drop.diameter;
                drop.velocity = (v + Physics.gravity * step) / (1f + drag * step);
                drop.point += (v + drop.velocity) * (.5f * step);
                if (Intercept(start, drop, v, snow)) return true;
            }
            return false;
        }

        bool Intercept(Vector3 start, Drop drop, Vector3 velocity, DeformableSnow snow)
        {
            var delta = drop.point - start;
            bool struck = surfaces.First(start, delta, out var hit, out var surface, out int slot);
            // Snow sits above its physics plane. Limit the snow test to the
            // segment in front of the nearest obstacle.
            if (struck)
            {
                float t = hit.distance / Mathf.Max(delta.magnitude, 1e-6f);
                drop.point = hit.point;
                drop.velocity = Vector3.Lerp(velocity, drop.velocity, t);
            }
            if (snow && delta.y < 0f && Land(start, drop, velocity, snow)) return true;
            if (!struck) return false;
            bool ground = hit.collider && !hit.rigidbody && hit.normal.y > .55f &&
                (!surface || (snow ? OnSnow(hit, snow) : DeformableSnow.Covers(hit.point) ||
                    // Large raised floor slabs can be far above the terrain datum.
                    surface.bounds.size.x > 10f && surface.bounds.size.z > 10f));
            if (ground) return Land(start, drop, velocity, snow, hit);
            if (!surface) return true;
            bool shot = drop.diameter > 0;
            float radius = Radius(drop, hit.normal);
            var slide = Slide(drop.velocity, hit.normal, radius);
            surfaces.Add(surface, slot, hit.point, hit.normal, Along(hit.normal, slide),
                radius, slide.magnitude, Random.Range(1f, 100f) + (shot ? 100f : 0f));
            return true;
        }

        bool OnSnow(RaycastHit floor, DeformableSnow snow) => Footprints ? Footprints.OnGround(floor) :
            snow.IsStreetGround ? floor.collider.transform.parent == snow.transform.parent : DeformableSnow.Covers(floor.point);

        void Upload(int index)
        {
            mesh.Clear();
            mesh.SetVertices(vertices, 0, index * 4);
            mesh.SetUVs(0, uv, 0, index * 4);
            mesh.SetUVs(1, slides, 0, index * 4);
            mesh.SetTriangles(triangles, 0, index * 6, 0);
        }

        bool Land(Vector3 previous, Drop drop, Vector3 startVelocity, DeformableSnow snow, RaycastHit floor = default)
        {
            var origin = drop.point;
            origin.y = previous.y + .12f;
            int count = floor.collider ? 0 : Physics.RaycastNonAlloc(origin, Vector3.down, hits,
                Mathf.Max(.3f, origin.y - drop.point.y + DeformableSnow.MaxSnowHeight), ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.normal.y < .55f || hit.rigidbody || hit.collider is CharacterController ||
                    BulletTrace.Person(hit.collider) || (snow && !OnSnow(hit, snow)) ||
                    (floor.collider && hit.distance >= floor.distance)) continue;
                floor = hit;
            }
            if (!floor.collider) return false;
            if (snow && !OnSnow(floor, snow)) return drop.point.y <= floor.point.y;

            var point = floor.point;
            if (snow && snow.IsStreetGround)
                point.y = snow.StreetStainHeight(point);
            else point = GroundAsh.SurfacePoint(point);
            var normal = point.y > floor.point.y + .01f ? Vector3.up : floor.normal;
            // Intersect the last flight segment with the visible surface. Using the
            // end of the frame instead would move the entire stain past the hit.
            float end = Vector3.Dot(drop.point - point, normal);
            if (end > .00001f) return false;
            float start = Vector3.Dot(previous - point, normal);
            if (start > 0 && end < 0)
            {
                float t = start / (start - end);
                point = Vector3.Lerp(previous, drop.point, t);
                drop.velocity = Vector3.Lerp(startVelocity, drop.velocity, t);
            }
            // Each simulated drop that reaches the ground owns a mark, including mist.
            bool shot = drop.diameter > 0f;
            float radius = Radius(drop, normal);
            int slot = nextStain;
            nextStain = (nextStain + 1) % MaxStains;
            groundCount = Mathf.Min(MaxStains, groundCount + 1);
            var impact = new Impact { point = point, normal = normal, velocity = drop.velocity, radius = radius };
            if (shot)
            {
                shotMarks ??= new Impact[MaxStains];
                shotMarks[slot] = impact;
            }
            StampImpact(slot, impact, Random.Range(1f, 100f) + (shot ? 100f : 0f), Time.time);
            return true;
        }

        static float Radius(Drop drop, Vector3 normal)
        {
            if (drop.diameter <= 0f) return drop.size * 3.6f;
            float speed = Mathf.Max(0, -Vector3.Dot(normal, drop.velocity));
            float amount = drop.diameter / MaxDiameter;
            return (.011f + .035f * amount * Mathf.Sqrt(amount)) * Mathf.Lerp(.8f, 1.1f, speed / 5f);
        }

        static Vector3 Along(Vector3 normal, Vector3 slide) => slide.sqrMagnitude > 1e-10f
            ? slide.normalized : Vector3.Cross(normal, Mathf.Abs(normal.x) < .9f ? Vector3.right : Vector3.up).normalized;

        // Oblique impacts retain more motion along the surface. Bound the
        // travel of a single drop even for near-grazing, high-speed hits.
        internal static Vector3 Slide(Vector3 velocity, Vector3 normal, float radius)
        {
            var tangent = Vector3.ProjectOnPlane(velocity, normal);
            float speed = velocity.magnitude;
            if (speed < .01f || tangent.sqrMagnitude < 1e-8f) return Vector3.zero;
            float sine = tangent.magnitude / speed;
            float travel = radius * 5f * sine * Mathf.Sqrt(sine) * Mathf.Clamp01(speed / 5f);
            return tangent.normalized * Mathf.Min(.14f, travel);
        }

        static float Lift(bool shot) => shot ? .0015f : .006f;

        // Only lower exposed marks. Snow added above a stain still covers it.
        internal void LowerStains(float height)
        {
            if (!mesh || groundCount == 0) return;
            bool changed = false;
            for (int i = 0; i < groundCount * 4; i++)
            {
                var point = vertices[i];
                float limit = height + Lift(uv[i].z > 100f);
                if (point.y <= limit) continue;
                point.y = limit;
                vertices[i] = point;
                if (shotMarks != null && uv[i].z > 100f) shotMarks[i / 4].point.y = height;
                changed = true;
            }
            if (!changed) return;
            mesh.SetVertices(vertices, 0, mesh.vertexCount);
            mesh.RecalculateBounds();
        }

        internal void RefreshStains()
        {
            if (shotMarks == null || groundCount == 0) return;
            for (int i = 0; i < groundCount; i++)
            {
                float seed = uv[i * 4].z;
                if (seed > 100f) StampImpact(i, shotMarks[i], seed, slides[i * 4].y);
            }
            RenderDrops();
        }

        void StampImpact(int slot, Impact impact, float seed, float time)
        {
            bool shot = seed > 100f;
            var normal = impact.normal;
            float radius = impact.radius * (shot ? FightSettings.BlotSize.Factor : 1f);
            var slide = Slide(impact.velocity, normal, radius);
            if (shot) slide *= FightSettings.BlotTail.Factor;
            var along = Along(normal, slide);
            var across = Vector3.Cross(normal, along);
            // Extend only the leading edge. The round head stays at first contact.
            Quad(slot, impact.point + normal * Lift(shot) + slide * .5f,
                along * radius + slide * .5f, across * radius, seed, slide.magnitude / radius, time);
        }

        void Quad(int index, Vector3 point, Vector3 a, Vector3 b, float seed, float travel = 0f, float time = 0f)
        {
            int n = index * 4;
            var slide = new Vector2(travel, time);
            if (n == vertices.Count)
            {
                for (int i = 0; i < 4; i++) { vertices.Add(default); uv.Add(default); slides.Add(default); }
                triangles.Add(n); triangles.Add(n+1); triangles.Add(n+2);
                triangles.Add(n); triangles.Add(n+2); triangles.Add(n+3);
            }
            for (int i = 0; i < 4; i++)
            {
                float x = i < 2 ? -1f : 1f, y = i == 0 || i == 3 ? -1f : 1f;
                vertices[n+i] = point + a*x + b*y;
                uv[n+i] = new Vector3(x, y, seed);
                slides[n+i] = slide;
            }
        }

        void OnDestroy()
        {
            surfaces.Dispose();
            if (Application.isPlaying) { Destroy(mesh); Destroy(material); }
            else { DestroyImmediate(mesh); DestroyImmediate(material); }
        }
    }
}
