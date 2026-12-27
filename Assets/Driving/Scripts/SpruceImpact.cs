using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class SpruceImpact : MonoBehaviour
    {
        SpruceTrunk generator;
        MeshFilter caps, wood;
        Mesh localCaps, localWood;
        MeshRenderer needles;
        float amount, nextImpact;

        internal void Bind(SpruceTrunk source, float snow)
        {
            generator = source;
            if (!caps)
            {
                caps = transform.Find("Снежные шапки").GetComponent<MeshFilter>();
                wood = transform.Find("Снег на объекте площадки").GetComponent<MeshFilter>();
                needles = transform.Find("Хвоя").GetComponent<MeshRenderer>();
            }
            amount = snow;
            if (localCaps && snow > 0) generator.FillImpactMeshes(localCaps, localWood, snow);
        }

        void OnCollisionEnter(Collision hit)
        {
            if (!hit.rigidbody || !hit.rigidbody.TryGetComponent<VehicleController>(out _)) return;
            if (hit.contactCount == 0 || Mathf.Abs(Vector3.Dot(hit.relativeVelocity, hit.GetContact(0).normal)) < .5f) return;
            Shake(Time.time, DeformableSnow.SpraySurface(gameObject));
        }

        internal void Shake(float now, DeformableSnow ground)
        {
            if (now < nextImpact) return;
            var cover = GetComponent<CourtyardPropSnow>();
            float before = generator ? amount : cover ? cover.VisibleDepth : 0f;
            if (before <= 0f) return;
            nextImpact = now + .55f;
            float after = before * .7f;
            if (after < (generator ? .01f : .00025f)) after = 0f;
            if (ground) ground.DropSpruceSnow(transform, generator ? caps.sharedMesh : cover.CoverMesh,
                generator ? before : before / .025f);
            if (!generator)
            {
                cover.SetDepth(after);
                return;
            }

            // Only snow geometry becomes private. Trunk, shoots and needles stay shared.
            if (!localCaps)
            {
                caps.sharedMesh = localCaps = Instantiate(caps.sharedMesh);
                wood.sharedMesh = localWood = Instantiate(wood.sharedMesh);
            }
            amount = after;
            generator.FillImpactMeshes(localCaps, localWood, amount);
            caps.GetComponent<MeshRenderer>().enabled = wood.GetComponent<MeshRenderer>().enabled = amount > 0;
            var properties = new MaterialPropertyBlock();
            needles.GetPropertyBlock(properties);
            properties.SetFloat("_Snow", amount);
            needles.SetPropertyBlock(properties);
        }

        void OnDestroy()
        {
            foreach (var mesh in new[] { localCaps, localWood })
                if (mesh)
                {
                    if (Application.isPlaying) Destroy(mesh);
                    else DestroyImmediate(mesh);
                }
        }
    }
}
