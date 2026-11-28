using UnityEditor;
using UnityEngine;
namespace Driving.Editor {
    public sealed class DeepMotionImport : AssetPostprocessor {
        void OnPreprocessModel() {
            if (assetPath != "Assets/Driving/Models/DeepMotion/EnterCar.fbx" && assetPath != "Assets/Driving/Models/DeepMotion/NewCar.fbx") return;
            var importer=(ModelImporter)assetImporter;
            importer.animationType=ModelImporterAnimationType.Human;
            importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation=true;
            importer.importCameras=false;
            importer.importLights=false;
        }
    }
}
