using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Installed on each lamp root: child colliders forward car contacts to its kinematic body.
    [DisallowMultipleComponent]
    public sealed class StreetLampImpact : MonoBehaviour
    {
        sealed class Skin
        {
            public MeshFilter filter;
            public Mesh original, mesh;
            public Vector3[] points, bent;
        }
        sealed class Attachment
        {
            public Transform transform;
            public Vector3 position;
            public Quaternion rotation;
        }
        readonly List<Skin> skins = new();
        readonly List<Attachment> attachments = new();
        MeshRenderer cap;
        Light lamp;
        ParticleSystem sparks;
        Material sparkMaterial;
        float shortStarted = float.NegativeInfinity;
        internal static float ShortChance(float speed) => Mathf.InverseLerp(10f / 3.6f, 50f / 3.6f, speed);
        const float BlinkHold = .13f, BlinkEnd = .23f;
        static readonly float[] ArcTimes = { 0f, .36f };

        internal float ElectricalOutput(float time)
        {
            float elapsed = time - shortStarted;
            if (elapsed >= ArcTimes[ArcTimes.Length - 1] + BlinkEnd) return 1f;
            foreach (float onset in ArcTimes)
            {
                float phase = elapsed - onset;
                if (phase < 0f) break;
                if (phase < BlinkHold) return .035f;
                if (phase < BlinkEnd) return Mathf.Lerp(.035f, 1f, Mathf.InverseLerp(BlinkHold, BlinkEnd, phase));
            }
            return 1f;
        }
        sealed class Crease
        {
            public float start;
            public Vector3 rest, current, previous, kick;
            public float elapsed;
        }
        // Highest first so each lower bend carries the already-deformed upper section.
        readonly List<Crease> creases = new();
        const float RingSpacing = .2f;
        const float BendLength = 2f * RingSpacing;
        const float SettleTime = 1.45f;
        Vector3 armDirection;
        float nextImpact;
        bool captured;
        public bool SnowShed { get; private set; }
        public float BendDegrees { get; private set; }

        public void Configure(WorldAtmosphere atmosphere, MeshRenderer snowCap)
        {
            cap = snowCap;
            lamp = GetComponentInChildren<Light>(true);
            if (lamp) armDirection = Vector3.ProjectOnPlane(transform.InverseTransformPoint(lamp.transform.position), Vector3.up).normalized;
            if (!TryGetComponent<Rigidbody>(out var body)) body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (Time.time < nextImpact || !collision.rigidbody ||
                !collision.rigidbody.TryGetComponent<VehicleController>(out _)) return;
            // Normal speed excludes a fast glancing scrape along the pole.
            float speed = 0f;
            Vector3 direction = Vector3.zero;
            float contactHeight = 0f;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                float approach = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
                if (approach <= speed) continue;
                speed = approach;
                direction = contact.normal;
                contactHeight = transform.InverseTransformPoint(contact.point).y;
            }
            // Orient the relative velocity toward the post, retaining the tangential travel on oblique hits.
            var travel = collision.relativeVelocity;
            if (Vector3.Dot(travel, direction) < 0f) travel = -travel;
            if (ApplyImpact(speed, direction, travel, contactHeight)) nextImpact = Time.time + .3f;
        }

        internal bool ApplyImpact(float speed, Vector3 worldDirection, Vector3? snowTravel = null, float contactHeight = .8f)
        {
            if (!float.IsFinite(speed) || speed < 2f || !float.IsFinite(worldDirection.sqrMagnitude)) return false;
            var direction = Vector3.ProjectOnPlane(transform.InverseTransformDirection(worldDirection), Vector3.up).normalized;
            if (direction.sqrMagnitude < .01f) return false;
            float strength = Mathf.Clamp01((speed - 2f) / 12f);
            float start = Mathf.Clamp(contactHeight - BendLength * .5f, 0f, 6f);
            var crease = creases.Find(c => Mathf.Abs(c.start - start) < .08f);
            if (crease == null)
            {
                crease = new Crease { start = start };
                creases.Add(crease);
                creases.Sort((a, b) => b.start.CompareTo(a.start));
                Capture();
                foreach (var skin in skins)
                {
                    if (!skin.filter) continue;
                    // Cut in rest coordinates even when another impact already bent this mesh.
                    var toMesh = skin.filter.transform.worldToLocalMatrix * transform.localToWorldMatrix;
                    skin.points = AddCreaseRings(skin.mesh, skin.points, toMesh, start);
                    skin.bent = new Vector3[skin.points.Length];
                }
            }
            float otherBends = Mathf.Max(0f, BendDegrees - crease.rest.magnitude);
            crease.previous = crease.current;
            // The off-centre head loads the shaft sideways as it flexes at the contact.
            var crosswise = Vector3.ProjectOnPlane(armDirection, direction);
            var lean = (direction + .9f * crosswise).normalized;
            crease.rest = Vector3.ClampMagnitude(crease.rest + lean * Mathf.Lerp(1.2f, 6f, strength),
                Mathf.Max(0f, 7f - otherBends));
            BendDegrees = otherBends + crease.rest.magnitude;
            crease.kick = (direction + 1.5f * crosswise).normalized * Mathf.Lerp(1f, 3f, strength);
            crease.elapsed = 0f;
            ShedSnow(snowTravel ?? worldDirection, strength);
            if (Application.isPlaying && lamp && lamp.isActiveAndEnabled && lamp.intensity > 0f)
            {
                float chance = ShortChance(speed);
                if (chance >= 1f || (chance > 0f && Random.value < chance)) StartShort();
            }
            return true;
        }

        void StartShort()
        {
            shortStarted = Time.time;
            if (!sparks)
            {
                var socket = new GameObject("Искры у плафона");
                socket.transform.SetParent(lamp.transform, false);
                sparks = socket.AddComponent<ParticleSystem>();
                sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = sparks.main;
                main.loop = false;
                main.playOnAwake = false;
                main.duration = ArcTimes[ArcTimes.Length - 1] + BlinkEnd;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.13f, .23f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.7f, 4.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(.06f, .11f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .57f, .15f), Color.white);
                main.gravityModifier = .9f;
                var shape = sparks.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 68f;
                shape.radius = .035f;
                var bursts = new ParticleSystem.Burst[ArcTimes.Length];
                for (int i = 0; i < bursts.Length; i++)
                    bursts[i] = new ParticleSystem.Burst(ArcTimes[i], 10, 15);
                var emission = sparks.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(bursts);
                var renderer = sparks.GetComponent<ParticleSystemRenderer>();
                sparkMaterial = new Material(Resources.Load<Shader>("LampSpark"));
                renderer.sharedMaterial = sparkMaterial;
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = .045f;
                renderer.lengthScale = 1.8f;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            sparks.Play();
        }

        void Capture()
        {
            if (captured) return;
            captured = true;
            var model = transform.Find("Imported lamp visual");
            if (model)
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                {
                    if (!filter.sharedMesh || !filter.sharedMesh.isReadable) continue;
                    var original = filter.sharedMesh;
                    var points = original.vertices;
                    for (int i = 0; i < points.Length; i++)
                        points[i] = transform.InverseTransformPoint(filter.transform.TransformPoint(points[i]));
                    var mesh = Instantiate(original);
                    mesh.name = original.name;
                    mesh.MarkDynamic();
                    filter.sharedMesh = mesh;
                    skins.Add(new Skin { filter = filter, original = original, mesh = mesh, points = points });
                }
            foreach (Transform child in transform)
            {
                if (child == model || (cap && child == cap.transform)) continue;
                attachments.Add(new Attachment { transform = child, position = child.localPosition, rotation = child.localRotation });
            }
        }

        // Cut the long imported shaft faces at bumper height so the foot can stay planted.
        static Vector3[] AddCreaseRings(Mesh mesh, Vector3[] original, Matrix4x4 toMesh, float start)
        {
            var points = new List<Vector3>(original);
            var vertices = new List<Vector3>(mesh.vertices);
            var uv = new List<Vector2>(mesh.uv);
            var sections = new List<int>[mesh.subMeshCount];
            for (int section = 0; section < sections.Length; section++)
                sections[section] = new List<int>(mesh.GetTriangles(section));

            for (int ring = 0; ring <= 2; ring++)
            {
                float height = start + ring * RingSpacing;
                var cuts = new Dictionary<(int, int), int>();
                int Cut(int a, int b)
                {
                    if (points[a].y == height) return a;
                    if (points[b].y == height) return b;
                    var edge = a < b ? (a, b) : (b, a);
                    if (cuts.TryGetValue(edge, out int index)) return index;
                    float t = (height - points[a].y) / (points[b].y - points[a].y);
                    var point = Vector3.Lerp(points[a], points[b], t);
                    point.y = height;
                    index = points.Count;
                    points.Add(point);
                    vertices.Add(toMesh.MultiplyPoint3x4(point));
                    if (uv.Count > 0) uv.Add(Vector2.Lerp(uv[a], uv[b], t));
                    cuts.Add(edge, index);
                    return index;
                }
                for (int section = 0; section < sections.Length; section++)
                {
                    var indices = sections[section];
                    var result = new List<int>(indices.Count);
                    for (int i = 0; i < indices.Count; i += 3)
                    {
                        int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                        bool lowA = points[a].y < height, lowB = points[b].y < height, lowC = points[c].y < height;
                        void Face(int x, int y, int z)
                        {
                            if (x == y || y == z || x == z) return;
                            result.Add(x); result.Add(y); result.Add(z);
                        }
                        if (lowA == lowB && lowB == lowC) { Face(a, b, c); continue; }
                        // Rotate the winding until a is the single vertex on its side.
                        if (lowA == lowB) (a, b, c) = (c, a, b);
                        else if (lowA == lowC) (a, b, c) = (b, c, a);
                        int ab = Cut(a, b), ca = Cut(c, a);
                        Face(a, ab, ca);
                        Face(ab, b, c);
                        Face(ab, c, ca);
                    }
                    sections[section] = result;
                }
            }
            mesh.SetVertices(vertices);
            if (uv.Count > 0) mesh.SetUVs(0, uv);
            for (int i = 0; i < sections.Length; i++) mesh.SetTriangles(sections[i], i);
            return points.ToArray();
        }

        static Vector3 BendAt(Vector3 point, float start, Vector3 amount, out Quaternion rotation)
        {
            float height = Mathf.Max(0f, point.y - start);
            float angle = amount.magnitude * Mathf.Deg2Rad;
            rotation = Quaternion.identity;
            if (height <= 0f || angle < .00001f) return point;
            var direction = amount.normalized;
            var axis = Vector3.Cross(Vector3.up, direction);
            float curve = angle / BendLength;
            float arc = Mathf.Min(height, BendLength);
            float theta = arc * curve;
            rotation = Quaternion.AngleAxis(theta * Mathf.Rad2Deg, axis);
            var centre = Vector3.up * (start + Mathf.Sin(theta) / curve) + direction * ((1f - Mathf.Cos(theta)) / curve);
            return centre + rotation * new Vector3(point.x, Mathf.Max(0f, height - arc), point.z);
        }

        internal Vector3 WireAnchor(Vector3 local, out Quaternion rotation)
        {
            var point = BendPoint(local, out var bend);
            rotation = transform.rotation * bend;
            return transform.TransformPoint(point);
        }

        Vector3 BendPoint(Vector3 point, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            foreach (var crease in creases)
            {
                point = BendAt(point, crease.start, crease.current, out var turn);
                rotation = turn * rotation;
            }
            return point;
        }

        internal void Advance(float dt)
        {
            if (!captured || dt <= 0f) return;
            bool changed = false;
            foreach (var crease in creases)
            {
                if (crease.elapsed >= SettleTime) continue;
                changed = true;
                crease.elapsed = Mathf.Min(SettleTime, crease.elapsed + dt);
                float t = crease.elapsed;
                float residual = Mathf.SmoothStep(0f, 1f, t / .18f);
                float envelope = Mathf.Exp(-1.35f * t) * (1f - t / SettleTime);
                crease.current = Vector3.Lerp(crease.previous, crease.rest, residual)
                    + crease.kick * (Mathf.Sin(t * 9.5f) * envelope);
            }
            if (!changed) return;
            foreach (var skin in skins)
            {
                if (!skin.filter) continue;
                for (int i = 0; i < skin.points.Length; i++)
                    skin.bent[i] = skin.filter.transform.InverseTransformPoint(transform.TransformPoint(BendPoint(skin.points[i], out _)));
                skin.mesh.vertices = skin.bent;
                skin.mesh.RecalculateNormals();
                skin.mesh.RecalculateBounds();
            }
            if (cap)
            {
                var anchor = Vector3.up * 6.8f;
                var position = BendPoint(anchor, out var rotation);
                cap.transform.localPosition = position - rotation * anchor;
                cap.transform.localRotation = rotation;
            }
            foreach (var item in attachments)
            {
                if (!item.transform) continue;
                item.transform.localPosition = BendPoint(item.position, out var rotation);
                item.transform.localRotation = rotation * item.rotation;
            }
        }
        void LateUpdate() { if (!SceneModeSwitch.IsPaused) Advance(Time.deltaTime); }

        void ShedSnow(Vector3 direction, float strength)
        {
            if (SnowShed || !cap || !cap.enabled || !cap.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return;
            if (filter.sharedMesh.vertexCount == 0) return;
            if (Application.isPlaying) LampSnowClump.Release(filter, cap, direction, strength);
            SnowShed = true;
            cap.enabled = false;
        }

        float soot;
        Vector3 sootDirection;
        Material sootyFinish;
        readonly List<(MeshRenderer renderer, Material original)> coatedParts = new();

        internal void DepositSoot(Vector3 source, float exposure)
        {
            if (exposure <= 0f || soot >= 1f) return;
            var towardFire = Vector3.ProjectOnPlane(source - transform.position, Vector3.up);
            if (towardFire.sqrMagnitude < .0001f) return;
            if (!sootyFinish)
            {
                var model = transform.Find("Imported lamp visual");
                if (!model) return;
                foreach (var part in model.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!part.sharedMaterial) continue;
                    // The imported post uses one shared atlas. Keep other posts clean.
                    if (!sootyFinish)
                    {
                        sootyFinish = new Material(part.sharedMaterial);
                        sootyFinish.shader = Resources.Load<Shader>("StreetLampSoot");
                        sootyFinish.SetVector("_Foot", transform.position);
                    }
                    coatedParts.Add((part, part.sharedMaterial));
                    part.sharedMaterial = sootyFinish;
                }
                if (!sootyFinish) return;
            }
            // Weight the direction by deposited soot so a moving flame doesn't flip the stain.
            float added = Mathf.Min(1f - soot, .08f * exposure);
            sootDirection += towardFire.normalized * added;
            soot += added;
            sootyFinish.SetVector("_TowardFire", sootDirection.normalized);
            sootyFinish.SetFloat("_Soot", soot);
        }

        void OnDestroy()
        {
            foreach (var part in coatedParts)
                if (part.renderer && part.renderer.sharedMaterial == sootyFinish)
                    part.renderer.sharedMaterial = part.original;
            if (sootyFinish)
            {
                if (Application.isPlaying) Destroy(sootyFinish); else DestroyImmediate(sootyFinish);
            }
            if (sparkMaterial) Destroy(sparkMaterial);
            foreach (var skin in skins)
            {
                if (skin.filter && skin.filter.sharedMesh == skin.mesh) skin.filter.sharedMesh = skin.original;
                if (!skin.mesh) continue;
                if (Application.isPlaying) Destroy(skin.mesh); else DestroyImmediate(skin.mesh);
            }
        }
    }
}
