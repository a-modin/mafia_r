using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // One animator drives both renderers. Unity selects the level per camera.
    [DisallowMultipleComponent]
    internal sealed class CharacterLod : MonoBehaviour
    {
        const float Height = 1.8f;
        const float ScreenFraction = .105f;
        [SerializeField] LODGroup group;
        [SerializeField] SkinnedMeshRenderer near, far;
        internal SkinnedMeshRenderer Far => far;
        static readonly Dictionary<Material, Material> fading = new();

        // Built-in Standard lacks the LOD_FADE_CROSSFADE variant. Share the
        // compatible materials across NPCs without modifying the source assets.
        static Material WithFade(Material source)
        {
            if (!source || source.shader.name != "Standard") return source;
            if (fading.TryGetValue(source, out var cached) && cached) return cached;
            var material = new Material(Resources.Load<Shader>("CharacterFade"));
            material.CopyPropertiesFromMaterial(source);
            material.hideFlags = HideFlags.HideAndDontSave;
            if (source.IsKeywordEnabled("_ALPHATEST_ON"))
                material.SetOverrideTag("RenderType", "TransparentCutout");
            fading[source] = material;
            return material;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearCache()
        {
            foreach (var material in fading.Values)
                if (material) Destroy(material);
            fading.Clear();
        }

        internal void Initialize(SkinnedMeshRenderer skin, CharacterMeshes.Pair pair)
        {
            near = skin;
            var materials = near.sharedMaterials;
            bool dressed = pair.clothing && (materials[0] == pair.clothing || materials[0] == pair.simpleClothing);
            if (near.sharedMesh != pair.full)
            {
                near.sharedMesh = null;
                near.sharedMesh = pair.full;
            }
            if (pair.body) materials[0] = dressed ? pair.clothing : pair.body;
            for (int i = 0; i < materials.Length; i++) materials[i] = WithFade(materials[i]);
            near.sharedMaterials = materials;

            var child = new GameObject("NPC LOD1") { layer = gameObject.layer };
            child.transform.SetParent(transform, false);
            far = child.AddComponent<SkinnedMeshRenderer>();
            far.sharedMesh = pair.low;
            far.rootBone = near.rootBone;
            far.bones = near.bones;
            far.localBounds = near.localBounds;
            far.quality = near.quality;
            far.shadowCastingMode = near.shadowCastingMode;
            far.receiveShadows = near.receiveShadows;
            far.lightProbeUsage = near.lightProbeUsage;
            far.reflectionProbeUsage = near.reflectionProbeUsage;
            far.probeAnchor = near.probeAnchor;
            far.motionVectorGenerationMode = near.motionVectorGenerationMode;
            if (pair.simple) materials[0] = dressed ? pair.simpleClothing : WithFade(pair.simple);
            far.sharedMaterials = materials;
            if (near.HasPropertyBlock())
            {
                var block = new MaterialPropertyBlock();
                near.GetPropertyBlock(block);
                if (!block.isEmpty) far.SetPropertyBlock(block);
                for (int i = 0; i < materials.Length; i++)
                {
                    near.GetPropertyBlock(block, i);
                    if (!block.isEmpty) far.SetPropertyBlock(block, i);
                }
            }

            group = gameObject.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.CrossFade;
            group.animateCrossFading = true;
            group.SetLODs(new[] {
                new LOD(ScreenFraction, new Renderer[] { near }),
                new LOD(0f, new Renderer[] { far })
            });
            // FBX scale varies from model to model. Keep the threshold in world metres.
            var scale = transform.lossyScale;
            group.size = Height / Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            group.localReferencePoint = transform.InverseTransformPoint(near.bounds.center);
            RefreshMode();
        }

        internal void RefreshMode()
        {
            group.ForceLOD(CharacterMeshes.Mode switch {
                CharacterMeshes.Detail.Auto => -1,
                CharacterMeshes.Detail.Full => 0,
                _ => 1
            });
        }

        // Wire and windup overlays draw outside LODGroup culling.
        internal bool SelectedForCamera(SkinnedMeshRenderer skin, Camera camera)
        {
            bool low = CharacterMeshes.Low;
            if (CharacterMeshes.Mode == CharacterMeshes.Detail.Auto)
            {
                var centre = transform.TransformPoint(group.localReferencePoint);
                float halfHeight = camera.orthographic ? camera.orthographicSize :
                    Vector3.Distance(centre, camera.transform.position) * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
                low = Height * QualitySettings.lodBias < 2f * halfHeight * ScreenFraction;
            }
            return skin == (low ? far : near);
        }
    }
}
