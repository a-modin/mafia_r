using UnityEngine;

namespace Driving
{
    // One instance per hit wheel. Work in metres around the spinning axle (+X),
    // independent of model scale and the orientation of the source mesh.
    [System.Serializable]
    internal sealed partial class PuncturedTyre
    {
        const float DeflationSeconds = 2.5f;
        const float UnloadedFraction = .16f;
        WheelCollider wheel;
        Transform pivot;
        MeshFilter filter;
        Mesh source, mesh;
        Vector3[] rest, vertices;
        Matrix4x4 toMesh;
        float originalRadius, scale, elapsed, drop;
        Vector3 lastDown;
        float lastDrop = -1f;
        float rimRadius;
        int rubberSlot;
        AudioSource leak, flap, scrape;
        float turns, flatDistance, sparkCooldown;

        internal const float SeparationDistance = 120f;
        internal bool OnRim { get; private set; }
        internal float Deflation { get; private set; }
        internal float RadiusRatio => wheel.radius / originalRadius;
        internal int FlapCount { get; private set; }

        internal bool IsRubber(int slot, float distance) => !OnRim && slot == rubberSlot && distance > rimRadius;

        internal static PuncturedTyre Create(WheelCollider wheel, Transform pivot, MeshFilter filter,
            Mesh source, int hitSlot, float hitRadius)
        {
            float scale = Mathf.Abs(wheel.transform.lossyScale.y);
            float radius = wheel.radius * scale;
            // Some W140 hub faces share the rubber material. Use the actual
            // outer lip of the other submeshes as the inner edge of the tyre.
            float rim = radius * .63f;
            if (hitRadius <= rim || !source || !source.isReadable) return null;
            var toWheel = Matrix4x4.TRS(pivot.position, pivot.rotation, Vector3.one).inverse *
                filter.transform.localToWorldMatrix;
            var points = source.vertices;
            for (int i = 0; i < points.Length; i++) points[i] = toWheel.MultiplyPoint3x4(points[i]);
            // Left and right wheels can have opposite material orders. A hit on
            // metal leaves the full tread in the other slots and fails this check.
            for (int slot = 0; slot < source.subMeshCount; slot++)
            {
                if (slot == hitSlot) continue;
                foreach (int i in source.GetTriangles(slot))
                    rim = Mathf.Max(rim, Radial(points[i]).magnitude);
            }
            if (hitRadius <= rim || rim >= radius) return null;

            var instance = Object.Instantiate(source);
            instance.name = source.name + " · punctured";
            instance.MarkDynamic();
            filter.sharedMesh = instance;
            return new PuncturedTyre
            {
                wheel = wheel, pivot = pivot, filter = filter, source = source, mesh = instance,
                rest = points, vertices = source.vertices, toMesh = toWheel.inverse,
                scale = scale, originalRadius = wheel.radius, rimRadius = rim, rubberSlot = hitSlot,
                leak = VehicleAudio.PlayTyreLeak(wheel),
                // Stagger the four contact patches if several tyres go flat together.
                turns = Mathf.Repeat(pivot.localPosition.x + pivot.localPosition.z, 1f)
            };
        }

        static Vector3 Radial(Vector3 p) => new Vector3(0, p.y, p.z);

        internal void Advance(float dt)
        {
            if (!wheel || !wheel.enabled || elapsed >= DeflationSeconds) return;
            elapsed = Mathf.Min(DeflationSeconds, elapsed + dt);
            // Leave a layer of folded rubber between the rim and the road.
            Deflation = Mathf.SmoothStep(0f, 1f, elapsed / DeflationSeconds);
            drop = (originalRadius * scale - rimRadius) * .81f * Deflation;
            wheel.radius = originalRadius - drop / scale;
            if (leak)
            {
                leak.pitch = Time.timeScale;
                if (elapsed >= DeflationSeconds) StopSound(ref leak);
            }
            var body = wheel.attachedRigidbody;
            if (body && !body.isKinematic) body.WakeUp();
        }

        internal bool Contact(WheelHit hit, Vector3 velocity, float dt)
        {
            float speed = velocity.magnitude;
            if (!OnRim && Deflation >= 1f && speed > .25f)
            {
                flatDistance += speed * dt;
                if (flatDistance >= SeparationDistance) ExposeRim();
            }
            if (!OnRim)
            {
                Roll(Vector3.Dot(velocity, hit.forwardDir), dt);
                return false;
            }
            if (speed < .4f || !Application.IsPlaying(wheel.gameObject))
            {
                StopScrape();
                return false;
            }
            scrape = VehicleAudio.PlayRimScrape(wheel, scrape, speed);
            sparkCooldown -= dt;
            if (speed < 1.5f || sparkCooldown > 0) return false;
            sparkCooldown = Mathf.Lerp(.09f, .03f, Mathf.InverseLerp(1.5f, 14f, speed));
            return true;
        }

        internal void StopScrape()
        {
            if (scrape && scrape.isPlaying) scrape.Stop();
        }

        void Roll(float speed, float dt)
        {
            speed = Mathf.Abs(speed);
            if (speed < .25f || Deflation < .25f) return;
            // Use distance along the road. WheelCollider RPM can drop to zero
            // while coasting, or climb during a stationary burnout.
            float circumference = 2f * Mathf.PI * wheel.radius * scale;
            turns += speed * dt / circumference;
            if (turns < 1f) return;
            turns -= Mathf.Floor(turns);
            int hit = FlapCount++;
            if (!Application.IsPlaying(wheel.gameObject)) return;
            float gain = Mathf.InverseLerp(.25f, .9f, Deflation) * Mathf.Lerp(.45f, .86f, Mathf.InverseLerp(0f, 9f, speed));
            VehicleAudio.PlayTyreFlap(wheel, ref flap, hit, gain);
        }

        internal void Deform()
        {
            if (OnRim) return;
            var down = wheel.GetGroundHit(out var hit)
                ? pivot.InverseTransformDirection(-hit.normal) : Vector3.zero;
            Shape(down);
        }

        // A loose wheel has no chassis load. Don't bake a rotating flat spot into the debris.
        internal void Unload()
        {
            StopSound(ref leak);
            StopSound(ref flap);
            StopSound(ref scrape);
            if (OnRim) return;
            Shape(Vector3.zero);
            wheel.radius = originalRadius - drop * UnloadedFraction / scale;
        }

        void Shape(Vector3 down)
        {
            if (lastDrop == drop && (down - lastDown).sqrMagnitude < 1e-8f) return;
            lastDrop = drop;
            lastDown = down;
            float radius = originalRadius * scale;
            float sidewall = radius - rimRadius;
            float ground = radius - drop;
            float shoulder = sidewall * .25f;
            float contact = Mathf.Clamp01(drop / (.18f * sidewall));
            for (int i = 0; i < rest.Length; i++)
            {
                var point = rest[i];
                var radial = Radial(point);
                float r = radial.magnitude;
                if (r <= rimRadius) continue;
                float outer = Mathf.Clamp01((r - rimRadius) / sidewall);
                point -= radial * (drop * UnloadedFraction * outer / r);

                // The sidewalls fold out above the contact patch. Round the
                // shoulders into the road plane without moving the metal lip.
                float depth = Vector3.Dot(point, down);
                float load = Mathf.InverseLerp(radius * .42f, ground, depth);
                float bulge = drop * load * Mathf.SmoothStep(0f, 1f, outer * 2f);
                point.x += Mathf.Clamp(point.x / (.2f * radius), -1f, 1f) * bulge * (.58f - .34f * outer);
                // Keep the fold above the tread instead of collapsing both
                // onto the same plane and exposing overlapping triangles.
                float fold = bulge * .24f * (1f - outer);
                float overlap = Vector3.Dot(point, down) - ground + fold;
                float blend = Mathf.Max(0, shoulder - Mathf.Abs(overlap));
                float lift = Mathf.Max(0, overlap) + blend * blend / (4f * shoulder);
                point -= down * (lift * contact);
                vertices[i] = toMesh.MultiplyPoint3x4(point);
            }
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();
            SceneMeshView.RefreshVertices(mesh, vertices);
        }

        static void StopSound(ref AudioSource sound)
        {
            if (!sound) return;
            sound.Stop();
            Object.Destroy(sound.gameObject);
            sound = null;
        }

        internal void Restore(VehicleLod lod)
        {
            StopSound(ref leak);
            StopSound(ref flap);
            StopSound(ref scrape);
            if (wheel) wheel.radius = originalRadius;
            if (filter)
            {
                filter.sharedMesh = source;
                if (lod) lod.SetDamaged(filter, false);
            }
            if (!mesh) return;
            if (Application.isPlaying) Object.Destroy(mesh);
            else Object.DestroyImmediate(mesh);
        }
    }
}
