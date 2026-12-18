using UnityEditor;
using UnityEngine;

namespace Driving.Editor
{
    public sealed class HeroSkinImport : AssetPostprocessor
    {
        void OnPostprocessModel(GameObject model)
        {
            if (assetPath != "Assets/Driving/Models/TripoHero/Hero.fbx") return;

            // The High preset keeps only two weights, pinching the jacket at full reach.
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                skin.quality = SkinQuality.Bone4;
        }
    }
}
