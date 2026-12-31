using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        internal bool CanCacheShadows => districtsReady && !open && streets && !streets.enabled && view &&
            (view.cullingMask & (1 << LampShadowCache.Layer)) != 0;
        internal float ShadowSnow => snowAmount;
        readonly List<MeshRenderer> shadowParts = new();

        // Only inspect resident objects. Everything absent from this allowlist,
        // including deformable snow, bending shrubs and animated LODs, stays live.
        internal void GatherLampCasters(LampShadowCache cache, List<MeshRenderer> result)
        {
            result.Clear();
            foreach (var prop in awakeProps)
            {
                var model = (Model)prop.item.model;
                if (model is not (Model.LargeSpruce or Model.NewYearSpruce or Model.House or Model.ShellGarage or Model.MetalGarage
                    or Model.Dome or Model.Slide or Model.HockeyRink or Model.Substation or Model.RuinedWall or Model.Bench)
                    && !IsTyre(model)) continue;
                var root = prop.root;
                if (!root || !root.activeInHierarchy ||
                    !cache.Near(new Bounds(root.transform.position, Vector3.one * (2 * Margin(model))))) continue;
                if (model is (Model.LargeSpruce or Model.NewYearSpruce) && root.TryGetComponent<SpruceImpact>(out var tree) && tree.HasLocalSnow) continue;
                var garage = model == Model.MetalGarage ? root.GetComponent<MetalGarage>() : null;
                root.GetComponentsInChildren(false, shadowParts);
                foreach (var r in shadowParts)
                {
                    if (r.gameObject.layer != 0 || !r.enabled || r.forceRenderingOff ||
                        !cache.Near(r.bounds)) continue;
                    // Entrance benches are children of the house. Boards already
                    // share a single live caster. Only cache the snow and castings.
                    if (model == Model.Bench || (model == Model.House && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly))
                    {
                        if (!r.transform.parent || !r.transform.parent.TryGetComponent<BenchMetalWear>(out _) ||
                            !r.sharedMaterial || r.sharedMaterial.shader.name is not ("Driving/Bench Snow" or "Driving/Bench Painted Iron")) continue;
                    }
                    if (garage && (r.transform.IsChildOf(garage.left) || r.transform.IsChildOf(garage.right) ||
                        r.transform.IsChildOf(garage.wicket) || (garage.padlock && r.transform.IsChildOf(garage.padlock.transform)))) continue;
                    if (!r.GetComponentInParent<LODGroup>()) result.Add(r);
                }
            }
            shadowParts.Clear();
        }
    }

    // The visible renderer stays on its gameplay layer. Only the shadow pass is
    // isolated, so headlights and sunlight still see the original geometry.
    internal sealed class LampShadowCaster
    {
        internal readonly MeshRenderer source, proxy;
        internal readonly Bounds bounds;
        internal readonly Hash128 fingerprint;
        readonly MeshFilter filter;
        readonly Mesh mesh;
        readonly Material material;
        readonly Matrix4x4 matrix;
        readonly bool shadowOnly;
        readonly SpruceImpact spruce;
        readonly BenchSnow bench;
        readonly int revision;

        internal bool Valid => source && proxy && (ReferenceEquals(bench, null) || (bench && bench.Revision == revision)) &&
            (!spruce || !spruce.HasLocalSnow) && source.enabled && !source.forceRenderingOff &&
            source.gameObject.activeInHierarchy && filter && mesh && filter.sharedMesh == mesh &&
            source.sharedMaterial == material && source.localToWorldMatrix.Equals(matrix);

        internal LampShadowCaster(MeshRenderer r, MeshFilter filter, Hash128 geometry)
        {
            source = r;
            spruce = r.GetComponentInParent<SpruceImpact>();
            bench = r.GetComponentInParent<BenchSnow>();
            revision = bench ? bench.Revision : 0;
            bounds = r.bounds;
            this.filter = filter;
            mesh = filter.sharedMesh;
            material = r.sharedMaterial;
            matrix = r.localToWorldMatrix;
            var pose = matrix;
            geometry.Append(ref pose);
            geometry.Append(material.shader.name);
            if (material.HasProperty("_Cutoff"))
            {
                geometry.Append(material.GetFloat("_Cutoff"));
                var texture = material.mainTexture;
                if (texture)
                {
#if UNITY_EDITOR
                    geometry.Append(texture.imageContentsHash.ToString());
#else
                    // Player builds lack imageContentsHash. Keep cached masks local to this build.
                    geometry.Append(Application.buildGUID);
                    geometry.Append(texture.name);
                    geometry.Append(texture.width);
                    geometry.Append(texture.height);
#endif
                }
            }
            fingerprint = geometry;
            shadowOnly = r.shadowCastingMode == ShadowCastingMode.ShadowsOnly;
            if (shadowOnly)
            {
                // Houses already have a separate, invisible shadow hull.
                proxy = r;
                r.gameObject.layer = LampShadowCache.Layer;
                return;
            }
            var go = new GameObject("Lamp shadow caster") { layer = LampShadowCache.Layer, hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(r.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            proxy = go.AddComponent<MeshRenderer>();
            proxy.sharedMaterials = r.sharedMaterials;
            if (r.HasPropertyBlock())
            {
                var properties = new MaterialPropertyBlock();
                r.GetPropertyBlock(properties);
                proxy.SetPropertyBlock(properties);
            }
            proxy.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        internal void Release()
        {
            if (shadowOnly)
            {
                if (source) { source.ResetBounds(); source.gameObject.layer = 0; }
                return;
            }
            if (source) source.shadowCastingMode = ShadowCastingMode.On;
            if (!proxy) return;
            proxy.enabled = false;
            Object.Destroy(proxy.gameObject);
        }

        internal static Hash128 Geometry(Mesh mesh)
        {
            using var buffers = Mesh.AcquireReadOnlyMeshData(mesh);
            var data = buffers[0];
            var hash = new Hash128();
            for (int i = 0; i < data.vertexBufferCount; i++) hash.Append(data.GetVertexData<byte>(i));
            hash.Append(data.GetIndexData<byte>());
            return hash;
        }
    }
}

