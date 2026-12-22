using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal sealed partial class CrateImpact
    {
        // Reuse the original crate body for one chunk. Only extra chunks count
        // towards the limit. Removing the oldest never changes the saved layout.
        const int ExtraLimit = 48;
        static readonly LinkedList<CrateImpact> extras = new();
        LinkedListNode<CrateImpact> node;
        CrateImpact[] siblings;
        static PhysicsMaterial slidingWood;
        PhysicsMaterial originalMaterial;
        float originalSeparationSpeed;
        Mesh mesh;
        GameObject visual;
        Vector3 fullSize, fullCenter;
        int originalBroken, originalMissing;
        bool damaged;

        internal int PieceCount => siblings == null ? 1 : siblings.Length + 1;

        void RememberDamage(MarketCrate crate)
        {
            damaged = true;
            originalBroken = crate.Broken;
            originalMissing = crate.Missing;
        }

        void Split(Vector3 travel, int count)
        {
            var crate = GetComponent<MarketCrate>();
            var center = body.worldCenterOfMass;
            var velocity = body.linearVelocity;
            var spin = body.angularVelocity;
            var forward = travel.normalized;
            var lateral = Vector3.Cross(Vector3.up, forward);
            var axis = transform.InverseTransformDirection(lateral);
            var meshes = crate.Fracture(count, Mathf.Abs(axis.x) >= Mathf.Abs(axis.z), out var wood);
            originalMaterial = shape.sharedMaterial;
            originalSeparationSpeed = body.maxDepenetrationVelocity;
            fullCenter = shape.center;
            fullSize = shape.size;
            siblings = new CrateImpact[count - 1];
            for (int i = 0; i < count; i++)
            {
                CrateImpact chunk = this;
                if (i > 0)
                {
                    if (extras.Count >= ExtraLimit) extras.First.Value.Retire();
                    var root = new GameObject("Обломок ящика");
                    root.transform.SetParent(transform.parent, false);
                    root.transform.SetPositionAndRotation(body.position, body.rotation);
                    chunk = root.AddComponent<CrateImpact>();
                    chunk.node = extras.AddLast(chunk);
                    siblings[i - 1] = chunk;
                    chunk.body.collisionDetectionMode = body.collisionDetectionMode;
                    chunk.Release(snow);
                }
                chunk.SetChunk(meshes[i], wood, count);
                chunk.printed = false;
                // Inherit the velocity at each new centre of mass before further contacts.
                chunk.body.linearVelocity = velocity + Vector3.Cross(spin, chunk.body.worldCenterOfMass - center);
                chunk.body.angularVelocity = spin;
            }
        }

        void SetChunk(Mesh part, Material wood, int count)
        {
            mesh = part;
            visual = new GameObject("Сколотые доски");
            visual.transform.SetParent(transform, false);
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = wood;
            var props = new MaterialPropertyBlock();
            props.SetFloat("_Fragment", 1f);
            renderer.SetPropertyBlock(props);
            if (!slidingWood)
                slidingWood = new PhysicsMaterial("Broken crate wood")
                {
                    dynamicFriction = .22f, staticFriction = .28f,
                    frictionCombine = PhysicsMaterialCombine.Minimum
                };
            shape.sharedMaterial = slidingWood;
            shape.center = mesh.bounds.center;
            // Keep the serrated cuts outside the contact boxes so freshly
            // separated halves cannot eject one another on the first step.
            var size = mesh.bounds.size;
            shape.size = new Vector3(size.x * .82f, size.y * .84f, size.z * .82f);
            // Limit overlap correction in a packed pile without limiting travel.
            body.maxDepenetrationVelocity = Mathf.Min(body.maxDepenetrationVelocity, 3f);
            body.mass = 3.2f / count;
            body.ResetCenterOfMass();
            body.ResetInertiaTensor();
        }

        GlassDebris splinters;

        void ScatterSplinters(Vector3 center, Vector3 motion)
        {
            // Cosmetic chips share the existing ballistic debris simulation.
            // Keep them independent of the tumbling chunk and out of PhysX.
            var root = new GameObject("Щепки ящика");
            root.transform.SetParent(transform.parent, false);
            root.transform.position = center;
            splinters = root.AddComponent<GlassDebris>();
            splinters.EmitWood(visual.GetComponent<MeshRenderer>().sharedMaterial, motion);
            StartCoroutine(FadeSplinters(root.transform));
        }

        static System.Collections.IEnumerator FadeSplinters(Transform root)
        {
            yield return new WaitForSeconds(3f);
            if (!root) yield break;
            var sizes = new Vector3[root.childCount];
            for (int i = 0; i < sizes.Length; i++) sizes[i] = root.GetChild(i).localScale;
            // Each chip shrinks around its own centre after landing.
            for (float age = 0; root && age < 2f + .35f * sizes.Length; age += Time.deltaTime)
            {
                for (int i = 0; i < sizes.Length; i++)
                    root.GetChild(i).localScale = sizes[i] * Mathf.SmoothStep(1f, 0f, (age - .35f * i) / 2f);
                yield return null;
            }
            if (root) Destroy(root.gameObject);
        }

        void ClearSplinters()
        {
            if (!splinters) return;
            splinters.gameObject.SetActive(false);
            Destroy(splinters.gameObject);
            splinters = null;
        }

        void RestoreCrate()
        {
            if (siblings is { Length: > 0 })
            {
                RetireSiblings();
                visual.SetActive(false);
                Destroy(visual);
                Destroy(mesh);
                mesh = null;
                GetComponent<MarketCrate>().RestoreBoards();
                shape.sharedMaterial = originalMaterial;
                body.maxDepenetrationVelocity = originalSeparationSpeed;
                shape.center = fullCenter;
                shape.size = fullSize;
                body.ResetCenterOfMass();
                body.ResetInertiaTensor();
            }
            if (damaged) GetComponent<MarketCrate>().SetDamage(originalBroken, originalMissing);
            damaged = false;
        }

        void RetireSiblings()
        {
            ClearSplinters();
            if (siblings == null) return;
            foreach (var piece in siblings)
                if (piece && piece.node != null) piece.Retire();
            siblings = null;
        }

        void Retire()
        {
            extras.Remove(node);
            node = null;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (node != null) extras.Remove(node);
            RetireSiblings();
            if (mesh) Destroy(mesh);
        }
    }
}
