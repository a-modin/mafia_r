using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // One receiver per rigidbody. Section coordinates stay valid when the bus folds.
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class IkarusDamage : MonoBehaviour
    {
        public MeshFilter[] panels;
        public Renderer[] panes, lamps;
        public bool rear;
        internal const float MaxDent = .30f;
        const float DentStart = 3.2f, LampStart = 5.2f, GlassStart = 8f;

        sealed class Skin
        {
            public Mesh original, bent;
            public Vector3[] rest, points;
        }
        // The tractor exhaust and the section lights have no vertices of their own
        // in the parent mesh. Sample the same dent at their mounting points.
        readonly Dictionary<Transform, Vector3> fittings = new();
        readonly Dictionary<MeshFilter, Skin> skins = new();
        readonly Dictionary<Renderer, PaneFracture> cracks = new();
        readonly List<(Renderer pane, float time, Vector3 local)> falling = new();
        readonly List<Renderer> broken = new();
        readonly Dictionary<Renderer, int> hits = new();
        internal int GlassRevision { get; private set; }
        bool shot;
        internal bool Damaged => shot || skins.Count > 0 || cracks.Count > 0 || broken.Count > 0;
        internal void RegisterBulletHit() => shot = true;
        GlassDebris debris;
        VehicleSnowCover.SettlingMesh bumperSnow;

        void OnCollisionEnter(Collision collision)
        {
            var other = collision.rigidbody;
            if (other && other.GetComponentInParent<ArticulatedBus>() == GetComponentInParent<ArticulatedBus>()) return;
            // A passenger car can buckle a panel, a loose crate or cone cannot.
            float scale = other && !other.isKinematic ? Mathf.Sqrt(Mathf.Clamp01(other.mass / 1800f)) : 1f;
            float peak = 0;
            Vector3 normal = default;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var hit = collision.GetContact(i);
                if (Mathf.Abs(hit.normal.y) > .65f || hit.thisCollider is WheelCollider) continue;
                float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, hit.normal)) * scale;
                if (speed <= peak) continue;
                peak = speed;
                normal = hit.normal;
            }
            if (peak < DentStart) return;
            // A flat wall produces contacts at both corners. Use the centre and
            // width of that contact patch, never add four dents for one blow.
            var bounds = new Bounds();
            int count = 0;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var hit = collision.GetContact(i);
                if (Vector3.Dot(hit.normal, normal) < .9f || hit.thisCollider is WheelCollider) continue;
                var p = transform.InverseTransformPoint(hit.point);
                if (count++ == 0) bounds = new Bounds(p, Vector3.zero);
                else bounds.Encapsulate(p);
            }
            ApplyImpact(bounds.center, transform.InverseTransformDirection(normal), peak, bounds.extents);
        }

        internal void ApplyImpact(Vector3 local, Vector3 inward, float speed, Vector3 extent = default)
        {
            if (speed <= DentStart) return;
            bool side = Mathf.Abs(inward.x) > Mathf.Abs(inward.z);
            float end = rear ? -6.94f : 9.56f;
            if (!side && Mathf.Abs(local.z-end) > 1.1f) return; // inner end at the turntable
            float load = Mathf.InverseLerp(DentStart, 20, speed);
            float span = Mathf.Min(side ? .68f : 1.15f, side ? extent.z : extent.x);
            var centre = new Vector3(side ? Mathf.Sign(local.x)*1.21f : local.x,
                Mathf.Clamp(local.y,-.32f,.65f),side ? local.z : end);
            var direction = side ? -Mathf.Sign(centre.x)*Vector3.right : -Mathf.Sign(end)*Vector3.forward;
            float depth = side ? Mathf.Min(.112f, .155f * load) : MaxDent * load;
            float width = .54f + .50f*load;
            Vector3 Bend(Vector3 point, Vector3 previous)
            {
                Vector3 delta = point - centre;
                if (!side)
                {
                    // The coach beam, apron and grille share a mesh. Carry the
                    // contact width down to the beam even for a tall obstacle.
                    float gap = Mathf.Max(0, Mathf.Abs(delta.x) - span);
                    float across = 1 - Mathf.SmoothStep(0, 1, gap / (.52f + .27f*load));
                    float setback = Vector3.Dot(delta, direction);
                    float nose = 1 - Mathf.SmoothStep(0, 1, (setback-.05f)/.77f);
                    float height = 1 - Mathf.SmoothStep(0, 1, (point.y-.08f)/.54f);
                    float stroke = depth * across * nose * height;
                    if (stroke <= 0) return previous;
                    float beam = 1 - Mathf.SmoothStep(0, 1, (point.y+.23f)/.12f);
                    float corner = Mathf.SmoothStep(0, 1, (Mathf.Abs(point.x)-.82f)/.42f);
                    float crease = Mathf.Sin(15*point.y + 3*delta.x + 5*setback);
                    float retreat = .78f + .22f*beam + .16f*crease*(1-beam);
                    float slump = -.12f - beam*(.15f+.18f*across) + .13f*crease;
                    float flare = Mathf.Sign(point.x)*corner*(.17f+.16f*Mathf.Sin(13*setback));
                    var bent = stroke * (direction*retreat + Vector3.up*slump + Vector3.right*flare);
                    return Vector3.Dot(previous, direction) >= stroke*retreat ? previous :
                        Vector3.ClampMagnitude(bent, MaxDent);
                }
                float a = Mathf.Max(0, Mathf.Abs(delta.z)-span) / width;
                float b = delta.y / .80f;
                float c = delta.x / .64f;
                float q = a*a + b*b + c*c;
                if (q >= 1) return previous;
                // A soft crease through the struck sheet, with the window belt held by its rail.
                float ridge = b + .16f * delta.z;
                float fold = .76f + .24f * Mathf.Exp(-ridge*ridge*70f);
                float extra = depth * (1-q)*(1-q) * fold - Vector3.Dot(previous, direction);
                return extra > .0001f ? Vector3.ClampMagnitude(previous + direction*extra, MaxDent) : previous;
            }
            // The bumper cap shares the section's axes and follows its contact
            // surface, even as the top of the drift settles during the drive.
            if (Mathf.Abs(centre.z - end) < width + span + .30f)
            {
                bumperSnow ??= GetComponentInParent<VehicleSnowCover>()?.BumperOn(transform);
                bumperSnow?.Bend(Matrix4x4.identity, Bend);
            }
            // The displayed mesh may be midway through a distance transition.
            // Dent the original geometry so a close-up retains the full panel.
            var lod = GetComponentInParent<VehicleLod>();
            foreach (var panel in panels)
            {
                var toSection = transform.worldToLocalMatrix * panel.transform.localToWorldMatrix;
                var toPanel = toSection.inverse;
                var mesh = lod ? lod.FullMesh(panel) : panel.sharedMesh;
                if (mesh.bounds.SqrDistance(toPanel.MultiplyPoint3x4(centre)) > (width+span+1)*(width+span+1)) continue;
                bool existing = skins.TryGetValue(panel,out var skin);
                var rest = existing ? skin.rest : mesh.vertices;
                bool changed = false;
                for (int i=0; i<rest.Length; i++)
                {
                    var prior = skin == null ? Vector3.zero : toSection.MultiplyVector(skin.points[i]-rest[i]);
                    var bent = Bend(toSection.MultiplyPoint3x4(rest[i]), prior);
                    if ((bent-prior).sqrMagnitude < 1e-10f) continue;
                    if (skin == null)
                    {
                        skin = new Skin { original = mesh, bent = Instantiate(mesh), rest = rest, points = (Vector3[])rest.Clone() };
                        skin.bent.name = mesh.name + " · impact";
                        skins.Add(panel,skin);
                        if (lod) lod.SetDamaged(panel, true);
                        panel.sharedMesh = skin.bent;
                    }
                    skin.points[i] = rest[i] + toPanel.MultiplyVector(bent);
                    changed = true;
                }
                if (!changed) continue;
                skin.bent.vertices = skin.points;
                skin.bent.RecalculateNormals();
                skin.bent.RecalculateBounds();
            }

            void Follow(Transform item, Vector3 socket)
            {
                if (!item || !item.parent) return;
                if (!fittings.TryGetValue(item, out var rest)) rest = item.localPosition;
                var toSection = transform.worldToLocalMatrix * item.parent.localToWorldMatrix;
                var previous = toSection.MultiplyVector(item.localPosition - rest);
                var shift = Bend(socket, previous);
                if ((shift - previous).sqrMagnitude < 1e-10f) return;
                fittings[item] = rest;
                item.localPosition = rest + toSection.inverse.MultiplyVector(shift);
            }
            if (!rear && transform.Find("Chassis/Exhaust_Tips") is Transform pipe)
            {
                var socket = pipe.GetComponent<MeshFilter>().sharedMesh.bounds;
                var joint = new Vector3(socket.max.x, socket.max.y, socket.max.z);
                Follow(pipe, transform.InverseTransformPoint(pipe.parent.TransformPoint(joint)));
            }
            foreach (var lamp in lamps)
            {
                if (!lamp || !lamp.TryGetComponent<MeshFilter>(out var lens) || !skins.TryGetValue(lens, out var skin)) continue;
                var light = lamp.GetComponentInChildren<Light>(true);
                if (light) Follow(light.transform, transform.InverseTransformPoint(lamp.transform.TransformPoint(skin.original.bounds.center)));
            }

            // The headlamps and the three lenses of each rear cluster have
            // separate emitters. Damage can reach one corner from the side.
            if (speed >= LampStart && Mathf.Abs(local.z-end)<.74f)
                foreach (var lamp in lamps)
                {
                    if (!lamp.enabled) continue;
                    Vector3 p = transform.InverseTransformPoint(lamp.bounds.center);
                    if (Mathf.Abs(p.x-local.x) > (side ? .48f : span+.31f+.22f*load) ||
                        Mathf.Abs(p.y-local.y) > extent.y+(!side && speed>=GlassStart ? .88f : .57f)) continue;
                    Shards(lamp,lamp.bounds.center,direction,false);
                    broken.Add(lamp);
                    lamp.enabled=false;
                    lamp.SetPropertyBlock(null);
                    var light = lamp.GetComponentInChildren<Light>(true);
                    if (light) { light.intensity=0; light.enabled=false; }
                }

            if (speed < GlassStart) return;
            float closest = float.PositiveInfinity;
            Renderer nearest = null;
            Vector3 contact = default;
            foreach (var pane in panes)
            {
                if (!pane.enabled) continue;
                bool flank = pane.name.StartsWith("Window ") || pane.name.StartsWith("Pane ");
                if (side != flank) continue;
                Vector3 p = pane.transform.InverseTransformPoint(transform.TransformPoint(local));
                var bounds = pane.localBounds;
                var gap = p - bounds.ClosestPoint(p);
                if (gap.sqrMagnitude > 1.75f || gap.y > .45f) continue;
                float distance = gap.sqrMagnitude + .02f*(bounds.center-p).sqrMagnitude;
                if (distance >= closest) continue;
                closest = distance;
                nearest = pane;
                contact = Vector3.Lerp(bounds.ClosestPoint(p),bounds.center,.34f);
            }
            if (!nearest) return;
            var strike = nearest.transform.TransformPoint(contact);
            if (nearest.name.StartsWith("Windshield "))
            {
                // A crash crazes the whole laminated half without tearing the film.
                Fracture(nearest).CrackWindshield(strike, load);
                // Only a broad contact crossing the centre post loads both halves.
                if (span > Mathf.Abs(local.x) + .25f)
                    foreach (var pane in panes)
                    {
                        if (pane == nearest || !pane.enabled || !pane.name.StartsWith("Windshield ")) continue;
                        var point = pane.transform.InverseTransformPoint(transform.TransformPoint(local));
                        var hit = Vector3.Lerp(pane.localBounds.ClosestPoint(point),pane.localBounds.center,.52f);
                        Fracture(pane).CrackWindshield(pane.transform.TransformPoint(hit), load);
                    }
            }
            else if (!cracks.ContainsKey(nearest)) Shatter(nearest, strike);
        }

        PaneFracture Fracture(Renderer pane)
        {
            if (!cracks.TryGetValue(pane, out var fracture))
                cracks.Add(pane, fracture = new PaneFracture(pane));
            return fracture;
        }

        void Shatter(Renderer pane, Vector3 point)
        {
            Fracture(pane).Craze(point, .027f);
            falling.Add((pane, Time.time + .19f, pane.transform.InverseTransformPoint(point)));
        }

        internal VehicleDamage.GlassHit HitGlassWithBullet(Renderer pane, Vector3 point, Vector3 direction)
        {
            const int shatterHits = 3, tearHits = 5;
            if (System.Array.IndexOf(panes, pane) < 0) return VehicleDamage.GlassHit.Decal;
            bool laminated = pane.name.StartsWith("Windshield ");
            if (!pane.enabled || (!laminated && cracks.ContainsKey(pane)) || PaneFracture.Open(pane, point))
                return VehicleDamage.GlassHit.Miss;

            RegisterBulletHit();
            hits.TryGetValue(pane, out int count);
            hits[pane] = ++count;
            if (!laminated)
            {
                if (count < shatterHits) return VehicleDamage.GlassHit.Decal;
                Shatter(pane, point);
                return VehicleDamage.GlassHit.Fractured;
            }

            bool torn = count >= tearHits;
            float load = Mathf.Clamp01((float)count / tearHits);
            Fracture(pane).Puncture(point, torn ? .14f : .013f, .175f, load * .5f, count, torn);
            if (!torn) return VehicleDamage.GlassHit.Decal;
            Shards(pane, point, transform.InverseTransformDirection(direction), true);
            return VehicleDamage.GlassHit.Fractured;
        }

        void Update()
        {
            for (int i=falling.Count-1;i>=0;i--)
            {
                var hit=falling[i];
                if (Time.time<hit.time) continue;
                falling.RemoveAt(i);
                Shards(hit.pane,hit.pane.transform.TransformPoint(hit.local),Vector3.down,false);
                hit.pane.enabled=false;
            }
        }

        void Shards(Renderer pane, Vector3 point, Vector3 localDirection, bool laminate)
        {
            if (!Application.isPlaying || pane.forceRenderingOff) return;
            if (!debris)
            {
                var root = new GameObject("Settled glass · Ikarus");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,gameObject.scene);
                debris=root.AddComponent<GlassDebris>();
            }
            var v = GetComponent<Rigidbody>().GetPointVelocity(point) + transform.TransformDirection(localDirection);
            debris.Emit(laminate ? new Bounds(point,Vector3.one*.21f) : pane.bounds,point,v,laminate:laminate);
            if (!laminate && cracks.ContainsKey(pane)) debris.Crumble(pane,v);
        }

        static void Release(Object item)
        {
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }

        internal void Restore()
        {
            shot = false;
            hits.Clear();
            GlassRevision++;
            if (bumperSnow?.Instance) bumperSnow.Repair();
            bumperSnow = null;
            var lod = GetComponentInParent<VehicleLod>();
            foreach (var pair in skins)
            {
                if (pair.Key)
                {
                    pair.Key.sharedMesh = pair.Value.original;
                    if (lod) lod.SetDamaged(pair.Key, false);
                }
                Release(pair.Value.bent);
            }
            skins.Clear();
            foreach (var pair in fittings)
                if (pair.Key) pair.Key.localPosition = pair.Value;
            fittings.Clear();
            foreach (var pair in cracks)
            {
                pair.Value.Release();
                if (pair.Key) pair.Key.enabled=true;
            }
            cracks.Clear();
            falling.Clear();
            foreach (var lamp in broken)
            {
                if (!lamp) continue;
                lamp.enabled=true;
                var light=lamp.GetComponentInChildren<Light>(true);
                if (light) light.enabled=true;
            }
            broken.Clear();
            if (debris) Release(debris.gameObject);
            debris=null;
        }

        void OnDestroy()
        {
            bumperSnow = null; // VehicleSnowCover releases its own meshes.
            Restore();
        }
    }
}
