using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // A window and the interior behind it can share one chassis collider. Collect
    // the actual surfaces in this flight segment, including when it starts inside.
    internal sealed class BulletTrace
    {
        internal struct Contact
        {
            internal RaycastHit hit, exit;
            internal MeshRenderer part;
            internal SkinnedMeshRenderer skin;
            internal Component person;
            internal int slot;
            internal Rigidbody body;
            internal Transform Target => skin ? skin.transform : part ? part.transform : hit.collider.transform;

            internal bool TryPunctureTyre() => part && body && body.TryGetComponent<VehicleVisuals>(out var wheels)
                && wheels.TryPuncture(part, slot, hit.point);
        }

        Collider[] nearby = new Collider[32];
        readonly HashSet<Component> visited = new();
        readonly List<MeshRenderer> parts = new();
        readonly List<Contact> contacts = new();
        readonly List<SkinnedMeshRenderer> skins = new();
        readonly List<RaycastHit> crossings = new();
        Mesh pose;
        SkinnedMeshRenderer sampled;

        // Only share the scratch mesh within one synchronous shot update.
        // Animation or manual pose edits can occur even within a Unity frame.
        internal void ResetPose() => sampled = null;

        internal Mesh Sample(SkinnedMeshRenderer skin)
        {
            if (sampled == skin && pose) return pose;
            if (!pose) pose = new Mesh();
            // The FBX scale is applied by the transform during picking and projection.
            skin.BakeMesh(pose, useScale: true);
            sampled = skin;
            return pose;
        }

        internal void Dispose()
        {
            if (!pose) return;
            if (Application.isPlaying) Object.Destroy(pose);
            else Object.DestroyImmediate(pose);
        }

        internal static Component Person(Collider shape)
        {
            var setting = shape.GetComponentInParent<BulletSurface>();
            if (setting) return setting.surface == BulletSurface.Kind.Person ? setting : null;
            return shape.GetComponentInParent<WalkingPlayer>();
        }

        // The substation box includes the roof overhang. Its concrete apron
        // has a separate collider and must not be treated as a metal panel.
        internal static CourtyardPropSnow Substation(Collider shape) =>
            shape.TryGetComponent<CourtyardPropSnow>(out var prop) &&
            prop.GetComponentInChildren<SubstationApron>(true) ? prop : null;

        internal static Component Assembly(Collider shape)
        {
            Component assembly = shape.GetComponentInParent<VehicleDamage>();
            if (!assembly) assembly = shape.GetComponentInParent<PhysicalLid>();
            if (!assembly) assembly = shape.GetComponentInParent<WindowVents>();
            // The lamp's traffic capsule is wider than its tapered shaft.
            if (!assembly) assembly = shape.GetComponentInParent<StreetLampImpact>();
            if (!assembly) assembly = shape.GetComponentInParent<KioskStreetLamp>();
            if (!assembly) assembly = shape.GetComponentInParent<KioskSnowWear>();
            if (!assembly) assembly = Substation(shape);
            return assembly;
        }

        void TracePerson(Component person, Ray ray, float length, bool aiming)
        {
            person.GetComponentsInChildren(skins);
            float distance = length + .00001f;
            SkinnedMeshRenderer closest = null;
            Vector3 normal = default;
            foreach (var skin in skins)
            {
                if (!skin.enabled || skin.forceRenderingOff || !skin.sharedMesh ||
                    !skin.bounds.IntersectRay(ray, out float entry) || entry > distance) continue;
                var lod = skin.GetComponentInParent<CharacterLod>();
                if (lod && Camera.main && !lod.SelectedForCamera(skin, Camera.main)) continue;
                Sample(skin);
                if (!aiming)
                {
                    // Resolve both surfaces in the same animated pose, even for
                    // a short step ending inside the model.
                    crossings.Clear();
                    float limit = length;
                    MeshPick.Closer(pose, skin.transform, ray, ref limit, out _, out _, crossings);
                    PairCrossings(person, skin, ray.direction, length);
                    continue;
                }
                if (!MeshPick.Closer(pose, skin.transform, ray, ref distance, out var facing)) continue;
                closest = skin;
                normal = facing;
            }
            if (closest) contacts.Add(new Contact
            {
                person = person, skin = closest,
                hit = new RaycastHit { point = ray.GetPoint(distance), normal = normal, distance = distance }
            });
        }

        void PairCrossings(Component person, SkinnedMeshRenderer skin, Vector3 direction, float length)
        {
            crossings.Sort((a, b) => a.distance.CompareTo(b.distance));
            // Union overlapping shells and small clothing gaps. Keep distinct
            // passages through separated limbs. Ignore shared triangle edges.
            const float clothingGap = .03f;
            int depth = 0;
            float last = -1f;
            RaycastHit entry = default, exit = default;
            foreach (var face in crossings)
            {
                if (face.distance - last < .0001f) continue;
                last = face.distance;
                if (Vector3.Dot(face.normal, direction) < 0f)
                {
                    if (depth++ > 0) continue;
                    if (exit.distance > 0f && face.distance - exit.distance <= clothingGap)
                    {
                        exit = default;
                        continue;
                    }
                    if (entry.distance > 0f) contacts.Add(new Contact { person = person, skin = skin, hit = entry, exit = exit });
                    if (face.distance > length) return;
                    entry = face;
                    exit = default;
                }
                else if (depth > 0 && --depth == 0) exit = face;
            }
            // An unpaired entry has no exit and stops the shot.
            if (entry.distance > 0f) contacts.Add(new Contact { person = person, skin = skin, hit = entry, exit = exit });
        }

        internal List<Contact> Sweep(Ray ray, float length, Transform shooter, bool peopleOnly = false, bool reusePose = false)
        {
            if (!reusePose) ResetPose();
            contacts.Clear();
            visited.Clear();
            if (length <= 0f) return contacts;
            // Some chassis boxes end below the windows. The extra margin only
            // discovers candidates, never widens the shot itself.
            var half = new Vector3(.65f, .65f, length * .5f + .65f);
            var centre = ray.GetPoint(length * .5f);
            var rotation = Quaternion.FromToRotation(Vector3.forward, ray.direction);
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(centre, half, nearby, rotation,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide)) == nearby.Length)
                System.Array.Resize(ref nearby, count * 2);

            for (int i = 0; i < count; i++)
            {
                var shape = nearby[i];
                if (shape.transform.IsChildOf(shooter)) continue;
                if (!shape.isTrigger)
                {
                    var person = Person(shape);
                    if (person)
                    {
                        // The capsule only finds candidates. A gap between limbs is a miss.
                        if (visited.Add(person)) TracePerson(person, ray, length, peopleOnly);
                        continue;
                    }
                }
                if (peopleOnly) continue;
                if (shape.isTrigger)
                {
                    var car = shape.GetComponentInParent<VehicleInteractions>();
                    if (!car || !car.IsSwingingDoor(shape)) continue;
                }
                var assembly = Assembly(shape);
                if (assembly && !assembly.GetComponent<BulletSurface>())
                {
                    if (!visited.Add(assembly)) continue;
                    assembly.GetComponentsInChildren(parts);
                    foreach (var part in parts)
                    {
                        if (assembly is CourtyardPropSnow && part.TryGetComponent<SubstationApron>(out _)) continue;
                        if (part.forceRenderingOff || BulletMarks.IsGlassFilm(part)) continue;
                        float distance = length + .00001f;
                        if (!MeshPick.Closer(part, ray, ref distance, out var normal, out int slot)) continue;
                        contacts.Add(new Contact
                        {
                            part = part,
                            slot = slot,
                            body = assembly.GetComponent<Rigidbody>(),
                            hit = new RaycastHit { point = ray.GetPoint(distance), normal = normal, distance = distance }
                        });
                    }
                }
                else if (!shape.isTrigger && shape.Raycast(ray, out var hit, length))
                    contacts.Add(new Contact { hit = hit, body = shape.attachedRigidbody });
            }
            contacts.Sort((a, b) => a.hit.distance.CompareTo(b.hit.distance));
            return contacts;
        }
    }
}
