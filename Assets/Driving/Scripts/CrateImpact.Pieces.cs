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

        void Split(Vector3 travel, Vector3 incoming, int count)
        {
            var crate = GetComponent<MarketCrate>();
            var forward = travel.normalized;
            var lateral = Vector3.Cross(Vector3.up, forward);
            var axis = transform.InverseTransformDirection(lateral);
            var meshes = crate.Fracture(count, Mathf.Abs(axis.x) >= Mathf.Abs(axis.z), out var wood);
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
                    chunk.snow = snow;
                    chunk.body.useGravity = true;
                }
                chunk.SetChunk(meshes[i], wood, count);
                chunk.pushingCar = null;
                chunk.printed = false;
                var outward = body.rotation * (chunk.shape.center - fullCenter);
                outward.y = 0;
                int direction = Vector3.Dot(lateral, outward) >= 0 ? 1 : -1;
                // Front pieces travel further; rear pieces fan wider, never backwards.
                float spread = Vector3.Dot(forward, outward) > 0 ? .21f : .29f;
                chunk.lastHit = Time.fixedTime;
                chunk.Launch(travel, incoming, direction * spread);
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
            shape.center = mesh.bounds.center;
            // Keep the serrated cuts outside the contact boxes so freshly
            // separated halves cannot eject one another on the first step.
            var size = mesh.bounds.size;
            shape.size = new Vector3(size.x * .82f, size.y * .94f, size.z * .82f);
            body.mass = 3.2f / count;
            body.ResetCenterOfMass();
            body.ResetInertiaTensor();
        }

        void RestoreCrate()
        {
            if (siblings != null)
            {
                RetireSiblings();
                visual.SetActive(false);
                Destroy(visual);
                Destroy(mesh);
                mesh = null;
                GetComponent<MarketCrate>().RestoreBoards();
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
