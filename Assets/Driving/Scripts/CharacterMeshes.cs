using UnityEngine;

namespace Driving
{
    internal sealed class CharacterMeshes : ScriptableObject
    {
        [System.Serializable]
        internal struct Pair
        {
            public Mesh full, low;
            public Material body, imported, simple, clothing, simpleClothing;
        }

        [SerializeField] internal Pair[] models;
        static CharacterMeshes catalog;
        internal enum Detail { Auto, Full, Low }
        internal static Detail Mode { get; private set; }
        internal static bool Low => Mode == Detail.Low;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetMode() => Mode = Detail.Auto;

        internal static void SetMode(Detail mode)
        {
            if (Mode == mode) return;
            if (!catalog) catalog = Resources.Load<CharacterMeshes>(nameof(CharacterMeshes));
            if (!catalog) return;
            Mode = mode;
            foreach (var lod in FindObjectsByType<CharacterLod>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                lod.RefreshMode();
            foreach (var camera in FindObjectsByType<TopDownCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                camera.RefreshBodyDetail(catalog);
            foreach (var skin in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                catalog.Apply(skin);
        }

        internal static void RegisterNpc(GameObject root)
        {
            if (!catalog) catalog = Resources.Load<CharacterMeshes>(nameof(CharacterMeshes));
            if (!catalog || !root) return;
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // A separate skinned part (the coat hem) can be a child of the body.
                var group = skin.GetComponentInParent<LODGroup>(true);
                if (group && (!group.TryGetComponent<CharacterLod>(out var owner) ||
                    owner.gameObject == skin.gameObject || owner.Far == skin)) continue;
                foreach (var pair in catalog.models)
                {
                    if (skin.sharedMesh != pair.full && skin.sharedMesh != pair.low) continue;
                    skin.gameObject.AddComponent<CharacterLod>().Initialize(skin, pair);
                    break;
                }
            }
        }

        internal static void OnSpawn(GameObject root)
        {
            if (!Low || !root) return;
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                catalog.Apply(skin);
        }

        internal static Material ForDetail(Material material)
        {
            if (!catalog || !material) return material;
            foreach (var pair in catalog.models)
            {
                if (pair.clothing && (material == pair.clothing || material == pair.simpleClothing))
                    return Low ? pair.simpleClothing : pair.clothing;
                if (material == pair.body || material == pair.simple)
                    return Low ? pair.simple : pair.body;
            }
            return material;
        }

        internal void Apply(SkinnedMeshRenderer skin)
        {
            // Cloth coefficients belong to the full mesh. Its LODGroup swaps renderers.
            if (skin.GetComponentInParent<CharacterLod>(true) || skin.TryGetComponent<Cloth>(out _)) return;
            foreach (var pair in models)
                if (skin.sharedMesh == (Low ? pair.full : pair.low))
                {
                    var first = skin.sharedMaterial;
                    skin.sharedMaterial = Low && first == pair.imported ? pair.simple : ForDetail(first);
                    // Release the previous skinned vertex buffer before changing vertex counts.
                    skin.sharedMesh = null;
                    skin.sharedMesh = Low ? pair.low : pair.full;
                    return;
                }
        }
    }
}
