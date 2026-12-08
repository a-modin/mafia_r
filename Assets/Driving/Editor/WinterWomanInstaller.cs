using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Driving.Editor
{
    public static class WinterWomanInstaller
    {
        public const string Folder = "Assets/Driving/Models/WinterWoman/";
        public const string ModelPath = Folder + "WinterWoman.fbx";
        public const string PrefabPath = Folder + "Winter Woman.prefab";
        public const string SceneName = "Winter woman · courtyard walk";
        public static readonly Vector3 PatrolCenter = new(10.9f, .08f, 42f);
        public static readonly Vector3 PlayerSpawn = new(13.5f, .08f, 36f);
        public static Vector3[] PatrolRoute => new[] { new Vector3(12.7f, .08f, 68f), new Vector3(12.7f, .08f, -52f) };

        [MenuItem("Driving/Characters/Update winter woman route")]
        public static void UpdatePatrol()
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var walker = root.GetComponent<WalkingPlayer>();
                walker.patrolOffset = Vector2.zero;
                walker.patrolWaypoints = PatrolRoute;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            Debug.Log("WINTER_WOMAN_ROUTE_UPDATED: 120 metres, both courtyard houses");
        }

        [MenuItem("Driving/Characters/Install winter woman by playground")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before installing the pedestrian.");
            AssetDatabase.Refresh();
            ConfigureModel();
            CreatePrefab();
            var scene = EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath);
            PlaceInScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Artifacts/WinterPedestrian");
            File.WriteAllText("Artifacts/WinterPedestrian/install.txt",
                $"Model: {ModelPath}\nPrefab: {PrefabPath}\nPatrol: Z -52..68, X 12.7\nPlayer: {PlayerSpawn}\n");
            Debug.Log("WINTER_WOMAN_INSTALLED");
        }

        static void ConfigureModel()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (!importer) throw new InvalidOperationException("Downloaded winter woman FBX is missing.");
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.motionNodeName = "Hips";
            importer.importAnimation = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.optimizeGameObjects = false;
            importer.SaveAndReimport();
            var clips = importer.defaultClipAnimations;
            if (clips.Length == 0) throw new InvalidOperationException("Downloaded FBX has no walk animation.");
            foreach (var clip in clips)
            {
                clip.name = "Walk";
                clip.loopTime = true;
                clip.loopPose = true;
                clip.lockRootRotation = true;
                clip.lockRootHeightY = true;
                clip.lockRootPositionXZ = true;
                clip.keepOriginalOrientation = true;
                clip.keepOriginalPositionXZ = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        static void CreatePrefab()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Textures/WinterWoman_BaseColor.jpg");
            if (!model || !texture) throw new InvalidOperationException("Model or supplied texture is missing.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "WinterWoman.mat");
            if (!material)
            {
                material = new Material(Shader.Find("Standard")) { name = "Winter woman · original texture" };
                AssetDatabase.CreateAsset(material, Folder + "WinterWoman.mat");
            }
            material.mainTexture = texture;
            material.color = Color.white;
            material.SetFloat("_Glossiness", .12f);
            material.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(material);
            string controllerPath = Folder + "WinterWoman.controller";
            var animation = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>()
                .First(c => !c.name.StartsWith("__preview__"));
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (!controller)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
                controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
                controller.AddParameter("RunBlend", AnimatorControllerParameterType.Float);
                controller.AddParameter("Running", AnimatorControllerParameterType.Bool);
                var state = controller.layers[0].stateMachine.AddState("Walk");
                state.motion = animation;
                controller.layers[0].stateMachine.defaultState = state;
            }
            var root = new GameObject(SceneName);
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                visual.name = "Winter woman visual";
                var skin = visual.GetComponentInChildren<SkinnedMeshRenderer>();
                visual.transform.localScale = Vector3.one * (1.68f / skin.bounds.size.y);
                foreach (var renderer in visual.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
                    renderer.updateWhenOffscreen = true;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
                var animator = visual.GetComponent<Animator>();
                if (!animator) animator = visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                PrefabUtility.RecordPrefabInstancePropertyModifications(visual.transform);
                var capsule = root.AddComponent<CharacterController>();
                capsule.height = 1.68f;
                capsule.center = Vector3.up * .84f;
                capsule.radius = .27f;
                capsule.skinWidth = .025f;
                capsule.stepOffset = .25f;
                capsule.slopeLimit = 45f;
                var walker = root.AddComponent<WalkingPlayer>();
                walker.controller = capsule;
                walker.visual = visual.transform;
                walker.animator = animator;
                walker.walkSpeed = .95f;
                walker.patrolWaypoints = PatrolRoute;
                root.AddComponent<SnowFootprints>();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"WINTER_WOMAN_PREFAB height={skin.bounds.size.y:F3} scale={visual.transform.localScale} clip={animation.name} seconds={animation.length:F3}");
            }
            finally { Object.DestroyImmediate(root); }
        }

        public static void PlaceInScene()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (!prefab) throw new InvalidOperationException("Install the winter woman assets first.");
            var existing = GameObject.Find(SceneName);
            if (existing) Object.DestroyImmediate(existing);
            var npc = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            npc.name = SceneName;
            npc.transform.SetPositionAndRotation(PatrolCenter, Quaternion.identity);
            PrefabUtility.RecordPrefabInstancePropertyModifications(npc.transform);
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            driver.startOnFoot = true;
            driver.useSceneWalkingSpawn = true;
            var player = driver.walker;
            player.transform.SetPositionAndRotation(PlayerSpawn,
                Quaternion.LookRotation(Vector3.ProjectOnPlane(PatrolCenter - PlayerSpawn, Vector3.up)));
            PrefabUtility.RecordPrefabInstancePropertyModifications(player.transform);
            EditorUtility.SetDirty(driver);
            var follow = Object.FindFirstObjectByType<TopDownCamera>();
            if (follow)
            {
                follow.target = player.transform;
                follow.targetBody = null;
                follow.transform.rotation = Quaternion.Euler(60, TopDownCamera.StartingOnFootYaw, 0);
                follow.transform.position = PlayerSpawn - follow.transform.forward * follow.heightDistance;
                EditorUtility.SetDirty(follow);
            }
        }
    }
}
