using UnityEngine;
using UnityEngine.Rendering;
using Detail = Driving.SpruceLod.Detail;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class SpruceImpact : MonoBehaviour
    {
        SpruceTrunk generator;
        CourtyardPropSnow small;
        MeshFilter caps, wood;
        Mesh localWood;
        Mesh[] localSnow;
        MeshFilter capShadow;
        MeshRenderer shadowSnow;
        Detail detail;
        MeshFilter trunk, branches, sprays;
        Mesh fullSprays;
        MeshRenderer shoots, woodSnow;
        internal bool HasLocalSnow => localWood;
        bool far;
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
                trunk = transform.Find("Ствол ели").GetComponent<MeshFilter>();
                branches = transform.Find("Основные ветви").GetComponent<MeshFilter>();
                shoots = transform.Find("Побеги").GetComponent<MeshRenderer>();
                woodSnow = wood.GetComponent<MeshRenderer>();
                sprays = needles.GetComponent<MeshFilter>();
                fullSprays = sprays.sharedMesh;
                shoots.GetComponent<MeshFilter>().sharedMesh = generator.Levels.shoots;
                // The same distant snow mesh casts the shadow across all three levels.
                caps.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                var proxy = caps.transform.Find("Тень снега");
                if (!proxy)
                {
                    proxy = new GameObject("Тень снега", typeof(MeshFilter), typeof(MeshRenderer)).transform;
                    proxy.SetParent(caps.transform, false);
                }
                capShadow = proxy.GetComponent<MeshFilter>();
                shadowSnow = proxy.GetComponent<MeshRenderer>();
                shadowSnow.sharedMaterial = caps.GetComponent<MeshRenderer>().sharedMaterial;
                shadowSnow.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
            amount = snow;
            shadowSnow.enabled = snow > 0;
            if (HasLocalSnow && snow > 0) generator.FillImpactMeshes(localSnow, localWood, amount);
            SetDetail(detail);
        }

        void LateUpdate()
        {
            var view = Camera.main;
            if (!view) return;
            if (!generator)
            {
                if (!small) small = GetComponent<CourtyardPropSnow>();
                if (!small || !small.CoverRenderer) return;
                far = VehicleLod.IsFar(view, small.CoverRenderer.bounds.center, far);
                small.ShowTopOnly(far);
                return;
            }
            var bounds = generator.Levels.trunk.bounds;
            var centre = trunk.transform.TransformPoint(bounds.center);
            float half = view.orthographic ? view.orthographicSize :
                Vector3.Distance(view.transform.position, centre) * Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f);
            float height = bounds.size.y * transform.lossyScale.y * QualitySettings.lodBias;
            var next = SelectDetail(half, height, detail);
            if (next != detail) SetDetail(next);
        }

        // Separate thresholds in each direction prevent flicker when zooming.
        internal static Detail SelectDetail(float half, float height, Detail current)
        {
            if (half > height * (current == Detail.Far ? .55f : .65f)) return Detail.Far;
            if (half > height * (current == Detail.Near ? .48f : .40f)) return Detail.Middle;
            return Detail.Near;
        }

        void OnDisable()
        {
            if (small) small.ShowTopOnly(false);
            far = false;
        }

        internal void SetDetail(Detail value)
        {
            detail = value;
            var levels = generator.Levels;
            bool near = value == Detail.Near;
            trunk.sharedMesh = near ? levels.trunk : levels.farTrunk;
            branches.sharedMesh = near ? levels.branches : levels.farBranches;
            sprays.sharedMesh = value == Detail.Far ? levels.farNeedles : fullSprays;
            shoots.forceRenderingOff = woodSnow.forceRenderingOff = !near;
            var snow = HasLocalSnow ? localSnow : levels.snow;
            caps.sharedMesh = snow[(int)value];
            capShadow.sharedMesh = snow[(int)Detail.Far];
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
            if (!HasLocalSnow)
            {
                var shared = generator.Levels.snow;
                localSnow = new Mesh[shared.Length];
                for (int i = 0; i < shared.Length; i++) localSnow[i] = Instantiate(shared[i]);
                wood.sharedMesh = localWood = Instantiate(wood.sharedMesh);
            }
            amount = after;
            generator.FillImpactMeshes(localSnow, localWood, amount);
            SetDetail(detail);
            shadowSnow.enabled = caps.GetComponent<MeshRenderer>().enabled = wood.GetComponent<MeshRenderer>().enabled = amount > 0;
            var properties = new MaterialPropertyBlock();
            needles.GetPropertyBlock(properties);
            properties.SetFloat("_Snow", amount);
            needles.SetPropertyBlock(properties);
        }

        void OnDestroy()
        {
            SpruceLod.ReleaseMesh(localWood);
            if (localSnow != null)
                foreach (var mesh in localSnow) SpruceLod.ReleaseMesh(mesh);
        }
    }
}
