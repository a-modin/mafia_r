using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    // One world-space mesh per emitter. Recycle the oldest stains on long sessions.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    internal sealed class BoxingBlood : MonoBehaviour
    {
        const int MaxStains = 1024, BurstSize = 12, HeadKickBurstSize = 27;
        enum Spray { Punch, HeadKick, Vehicle }
        struct Drop
        {
            public Vector3 point, velocity;
            public float size, age;
        }

        readonly List<Drop> drops = new();
        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly List<Vector3> vertices = new();
        readonly List<Vector3> uv = new();
        readonly List<int> triangles = new();
        int nextStain;
        Mesh mesh;
        Material material;

        internal SnowFootprints Footprints { get; set; }
        internal int Airborne => drops.Count;
        internal int Stains { get; private set; }

        void OnEnable()
        {
            // During a script reload Unity preserves the mesh and counters but
            // recreates the readonly buffers. Recover the stationary quads first.
            if (!mesh || vertices.Count != 0) return;
            if (mesh.vertexCount > 0)
            {
                mesh.GetVertices(vertices);
                mesh.GetUVs(0, uv);
                mesh.GetTriangles(triangles, 0);
            }
            Stains = Mathf.Min(Stains, vertices.Count / 4);
            if (Stains < MaxStains) nextStain = Stains;
            Upload(Stains);
        }

        internal void Emit(Vector3 point, Vector3 direction, bool headKick = false)
            => EmitDrops(point, direction, headKick ? Spray.HeadKick : Spray.Punch);

        internal void EmitVehicleSplash(Vector3 point, Vector3 direction)
            => EmitDrops(point, direction, Spray.Vehicle);

        void EmitDrops(Vector3 point, Vector3 direction, Spray kind)
        {
            if (!FightSettings.ShowBlood) return;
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
                drops.Clear();
                vertices.Clear();
                uv.Clear();
                triangles.Clear();
                Stains = nextStain = 0;
                if (mesh) mesh.Clear();
                return;
            }
            if (!SceneModeSwitch.IsPaused) Advance(Time.deltaTime);
        }

        internal void Advance(float dt)
        {
            if (drops.Count == 0 || dt <= 0f) return;
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var drop = drops[i];
                var previous = drop.point;
                drop.age += dt;
                drop.point += (drop.velocity + Physics.gravity * (.5f * dt)) * dt;
                drop.velocity += Physics.gravity * dt;
                if (drop.age > 3f || (drop.velocity.y < 0f && Land(previous, drop)))
                    drops.RemoveAt(i);
                else drops[i] = drop;
            }

            // Stains occupy the first slots. Two crossed slivers follow each airborne drop.
            int index = Stains;
            foreach (var drop in drops)
            {
                var along = drop.velocity.normalized * drop.size * 2.3f;
                var across = Vector3.Cross(drop.velocity, Vector3.up).normalized * drop.size;
                Quad(index++, drop.point, along, across, 0f);
                Quad(index++, drop.point, along, Vector3.Cross(drop.velocity, across).normalized * drop.size, 0f);
            }
            Upload(index);
        }

        void Upload(int index)
        {
            mesh.Clear();
            mesh.SetVertices(vertices, 0, index * 4);
            mesh.SetUVs(0, uv, 0, index * 4);
            mesh.SetTriangles(triangles, 0, index * 6, 0);
        }

        bool Land(Vector3 previous, Drop drop)
        {
            var origin = drop.point;
            origin.y = previous.y + .12f;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits,
                Mathf.Max(.3f, origin.y - drop.point.y + DeformableSnow.MaxSnowHeight), ~0, QueryTriggerInteraction.Ignore);
            RaycastHit floor = default;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.normal.y < .55f || hit.rigidbody || hit.collider is CharacterController ||
                    (floor.collider && hit.distance >= floor.distance)) continue;
                floor = hit;
            }
            if (!floor.collider) return false;
            // A bench or another prop can have an invisible box above the
            // visible boards. Consume the drop there, without a world-space quad.
            var snow = Footprints ? Footprints.Ground : DeformableSnow.Active;
            if (snow && !(Footprints ? Footprints.OnGround(floor) : DeformableSnow.Covers(floor.point)))
                return drop.point.y <= floor.point.y;

            var point = floor.point;
            if (snow && snow.IsStreetGround)
                point.y = snow.StreetStainHeight(point);
            else point = GroundAsh.SurfacePoint(point);
            if (drop.point.y > point.y) return false;
            var normal = point.y > floor.point.y + .01f ? Vector3.up : floor.normal;
            var along = Vector3.ProjectOnPlane(drop.velocity, normal).normalized;
            var across = Vector3.Cross(normal, along);
            Quad(nextStain, point + normal * .006f, along * drop.size * 4.5f, across * drop.size * 3.6f,
                Random.Range(1f, 100f));
            nextStain = (nextStain + 1) % MaxStains;
            Stains = Mathf.Min(MaxStains, Stains + 1);
            return true;
        }

        void Quad(int index, Vector3 point, Vector3 a, Vector3 b, float seed)
        {
            int n = index * 4;
            if (n == vertices.Count)
            {
                for (int i = 0; i < 4; i++) { vertices.Add(default); uv.Add(default); }
                triangles.Add(n); triangles.Add(n+1); triangles.Add(n+2);
                triangles.Add(n); triangles.Add(n+2); triangles.Add(n+3);
            }
            for (int i = 0; i < 4; i++)
            {
                float x = i < 2 ? -1f : 1f, y = i == 0 || i == 3 ? -1f : 1f;
                vertices[n+i] = point + a*x + b*y;
                uv[n+i] = new Vector3(x, y, seed);
            }
        }

        void OnDestroy()
        {
            if (Application.isPlaying) { Destroy(mesh); Destroy(material); }
            else { DestroyImmediate(mesh); DestroyImmediate(material); }
        }
    }
}
