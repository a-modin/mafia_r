using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class LightRunTools
    {
        const string Folder = "Assets/Driving/Models/TripoHero/";
        const string Output = "Artifacts/LightRun/";
        static LightRunTools() { EditorApplication.update += Poll; TestRunnerApi.RegisterTestCallback(new Results()); }
        static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(Output + "command.txt")) return;
            string command = File.ReadAllText(Output + "command.txt").Trim();
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
            File.Delete(Output + "command.txt");
            try
            {
                if (command == "preview")
                {
                    EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
                    EditorApplication.isPlaying = true;
                }
                else if (command == "setup") Setup();
                else ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
                    testMode = TestMode.EditMode,
                    testNames = command == "all" ? null : new[] { "Driving.Tests.HeroAnimationTests" }
                }));
            }
            catch (Exception e) { File.WriteAllText(Output + "error.txt", e.ToString()); Debug.LogException(e); }
        }
        [MenuItem("Driving/Animations/Set up light run")]
        public static void Setup()
        {
            AssetDatabase.ImportAsset(Folder + "Running.fbx", ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(Folder + "Running.fbx");
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.SaveAndReimport();
            var clips = importer.defaultClipAnimations;
            if (clips.Length != 1) throw new Exception("Expected one running take, got " + clips.Length);
            var settings = clips[0];
            settings.name = "Jog - Running";
            settings.loopTime = true;
            settings.loopPose = true;
            settings.lockRootRotation = true;
            settings.keepOriginalOrientation = true;
            settings.lockRootHeightY = true;
            settings.keepOriginalPositionY = true;
            settings.lockRootPositionXZ = true;
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            var jog = AssetDatabase.LoadAllAssetsAtPath(Folder + "Running.fbx").OfType<AnimationClip>()
                .Single(c => !c.name.StartsWith("__preview__"));
            if (!jog.humanMotion) throw new Exception("Jog is not humanoid");
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Folder + "Hero.controller");
            if (!controller.parameters.Any(p => p.name == "RunBlend")) controller.AddParameter("RunBlend", AnimatorControllerParameterType.Float);
            var states = controller.layers[0].stateMachine.states;
            var run = states.Single(s => s.state.name == "Run").state;
            var fast = AssetDatabase.LoadAllAssetsAtPath(Folder + "Fast Run.fbx").OfType<AnimationClip>()
                .Single(c => !c.name.StartsWith("__preview__"));
            var tree = run.motion as BlendTree;
            if (!tree) { tree = new BlendTree { name = "Light to fast run" }; AssetDatabase.AddObjectToAsset(tree, controller); }
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "RunBlend";
            tree.useAutomaticThresholds = false;
            tree.children = new[] { new ChildMotion { motion = jog, threshold = 0, timeScale = 1 },
                new ChildMotion { motion = fast, threshold = 1, timeScale = 1 } };
            run.motion = tree;
            foreach (var state in states)
                foreach (var transition in state.state.transitions)
                {
                    if (transition.destinationState == run || (state.state == run && transition.destinationState?.name == "Walk"))
                    {
                        transition.duration = .25f;
                        // Allow a stop from the destination without restarting the active blend.
                        transition.interruptionSource = TransitionInterruptionSource.Destination;
                        transition.orderedInterruption = false;
                    }
                }
            EditorUtility.SetDirty(tree); EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            File.WriteAllText(Output + "setup.txt", $"PASS: {jog.name}, humanoid={jog.humanMotion}, looping={jog.isLooping}, length={jog.length}, frames={settings.firstFrame}..{settings.lastFrame}");
        }
        sealed class Results : ICallbacks
        {
            public void RunStarted(ITestAdaptor tests) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                Directory.CreateDirectory(Output);
                File.WriteAllText(Output + "tests.txt", $"{result.TestStatus}: passed={result.PassCount} failed={result.FailCount}");
                TestRunnerApi.SaveResultToFile(result, Output + "tests.xml");
            }
        }
    }
}
