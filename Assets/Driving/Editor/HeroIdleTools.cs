using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class HeroIdleTools
    {
        const string Folder = "Assets/Driving/Models/TripoHero/";
        const string Request = "Artifacts/HeroIdle/setup.request";
        static HeroIdleTools() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating
                || EditorApplication.isPlayingOrWillChangePlaymode) return;
            File.Delete(Request);
            try { Setup(); }
            catch (Exception e) { File.WriteAllText("Artifacts/HeroIdle/error.txt", e.ToString()); Debug.LogException(e); }
        }

        [MenuItem("Driving/Animations/Set up hero idle")]
        public static void Setup()
        {
            const string path = Folder + "Weight Shift.fbx";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.SaveAndReimport();
            var clips = importer.defaultClipAnimations;
            if (clips.Length != 1) throw new Exception("Expected one idle animation take.");
            var settings = clips[0];
            settings.name = "Weight Shift Idle";
            settings.loopTime = true;
            settings.loopPose = true;
            settings.lockRootRotation = true;
            settings.keepOriginalOrientation = true;
            settings.lockRootHeightY = true;
            settings.keepOriginalPositionY = true;
            settings.lockRootPositionXZ = true;
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Single(c => !c.name.StartsWith("__preview__"));
            if (!clip.humanMotion || !clip.isLooping) throw new Exception("Idle must be a looping humanoid clip.");
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Folder + "Hero.controller");
            var idle = controller.layers[0].stateMachine.states.Single(s => s.state.name == "Idle").state;
            idle.motion = clip;
            idle.speed = 1f;
            EditorUtility.SetDirty(idle);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Artifacts/HeroIdle");
            File.WriteAllText("Artifacts/HeroIdle/setup.txt", $"PASS {clip.name}, humanoid={clip.humanMotion}, loop={clip.isLooping}, duration={clip.length}, frames={settings.firstFrame}..{settings.lastFrame}");
        }
    }
}
