using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class DamagePlaygroundBuilder
    {
        const string Output = "Artifacts/DamagePlayground/";
        const string Materials = "Assets/Driving/Materials/DamagePlayground";
        static double started;
        static DamagePlaygroundBuilder() => EditorApplication.update += Poll;

        static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (File.Exists(Output + "command.txt"))
            {
                // Never interrupt a running session for an editor command.
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    File.Delete(Output + "command.txt");
                    Debug.LogWarning("Crash-test editor command ignored while the game is running.");
                    return;
                }
                string command = File.ReadAllText(Output + "command.txt").Trim();
                File.Delete(Output + "command.txt");
                try
                {
                    if (command == "build")
                    {
                        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                        Build();
                    }
                    EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.DamagePath);
                    SessionState.SetBool("Driving.DamagePlayground.Validate", true);
                    EditorApplication.isPlaying = true;
                }
                catch (Exception e) { File.WriteAllText(Output + "result.txt", e.ToString()); Debug.LogException(e); }
            }
            if (!SessionState.GetBool("Driving.DamagePlayground.Validate", false)) return;
            if (!EditorApplication.isPlaying) { started = 0; return; }
            if (started == 0) { started = EditorApplication.timeSinceStartup; return; }
            if (EditorApplication.timeSinceStartup - started < 4) return;
            SessionState.SetBool("Driving.DamagePlayground.Validate", false);
            try { ValidatePlaying(); }
            catch (Exception e) { File.WriteAllText(Output + "result.txt", e.ToString()); Debug.LogException(e); }
            finally { EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.StartupPath); }
        }

        [MenuItem("Driving/Damage/Build crash test playground")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode first.");
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                if (!AssetDatabase.IsValidFolder(Materials)) AssetDatabase.CreateFolder("Assets/Driving/Materials", "DamagePlayground");
                RenderSettings.ambientMode = AmbientMode.Skybox;
                RenderSettings.fog = false;
                var sun = new GameObject("Daylight sun").AddComponent<Light>();
                sun.type = LightType.Directional; sun.intensity = 1.15f;
                sun.color = Color.white; sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(55, -35, 0);
                var floor = Box("Dry test ground", new Vector3(0, -.25f, 55), new Vector3(120, .5f, 190),
                    Resources.Load<Material>("ArenaFloor"));
                var paint = Material("Lane paint", "Standard", new Color(.85f, .83f, .7f));
                foreach (float x in new[] { -5f, 5f })
                    Box("Lane edge", new Vector3(x, .006f, 50), new Vector3(.12f, .012f, 130), paint, false);
                for (int z = 10; z <= 90; z += 10)
                    Box("Distance mark " + z + " m", new Vector3(0, .008f, z), new Vector3(10, .016f, .12f), paint, false);

                var player = Car("ВАЗ-2107 · игрок", Vector3.up * .08f);
                var target = Car("ВАЗ-2107 · мишень · 50 м", new Vector3(0, .08f, 50));
                var patrolSix = PatrolCar("ВАЗ-2106 · милиция", "Assets/Driving/Models/VAZ2106/VAZ2106 Parked.prefab", new Vector3(-12, .08f, 0));
                var patrolNine = PatrolCar("ВАЗ-2109 · милиция", "Assets/Driving/Models/VAZ2109/VAZ2109 Parked.prefab", new Vector3(-17, .08f, 0));
                Object.DestroyImmediate(player.GetComponent<ParkedVehicle>());
                var input = player.gameObject.AddComponent<VehicleInput>();
                input.vehicle = player; input.vehicles = new[] { player, target, patrolSix, patrolNine }; input.startOnFoot = false;
                input.walker = Walker();
                var setup = new GameObject("Crash test setup").AddComponent<DamagePlayground>(); setup.driver = input;

                var brick = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Models/BrickKhrushchevka/Beige silicate brick.mat");
                if (!brick) throw new InvalidOperationException("Brick material missing.");
                var wallPosition = new Vector3(0, 1.5f, 100);
                var wallSize = new Vector3(24, 3, .65f);
                var wall = Box("Brick crash wall · 100 m", wallPosition, wallSize, brick);
                BrickKhrushchevkaBuilder.ApplyBrickUVs(wall, wallPosition, wallSize);

                var camera = new GameObject("Main Camera").AddComponent<Camera>();
                camera.tag = "MainCamera"; camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.075f, .085f, .095f);
                camera.gameObject.AddComponent<ArenaFloorReflection>().floorRenderer = floor.GetComponent<Renderer>();
                camera.nearClipPlane = .1f; camera.farClipPlane = 500;
                camera.gameObject.AddComponent<AudioListener>();
                var follow = camera.gameObject.AddComponent<TopDownCamera>(); follow.target = player.transform; follow.targetBody = player.body;
                camera.transform.SetPositionAndRotation(new Vector3(0, 18, -15), Quaternion.Euler(50, 0, 0));
                var hud = new GameObject("Driving HUD").AddComponent<DrivingHUD>(); hud.vehicle = player; hud.driver = input;
                EditorSceneManager.SaveScene(scene, SceneModeSwitch.DamagePath);
                var scenes = EditorBuildSettings.scenes.ToList();
                scenes.RemoveAll(s => s.path == SceneModeSwitch.DamagePath);
                scenes.Insert(Mathf.Min(1, scenes.Count), new EditorBuildSettingsScene(SceneModeSwitch.DamagePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        static VehicleController Car(string name, Vector3 position)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = name; instance.transform.SetPositionAndRotation(position, Quaternion.identity);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var snow = instance.GetComponent<VehicleSnowCover>();
            if (snow) snow.covered = false;
            var panels = new SerializedObject(instance.GetComponent<VehicleInteractions>());
            panels.FindProperty("startEngineOff").boolValue = name.Contains("мишень"); panels.ApplyModifiedPropertiesWithoutUndo();
            if (!instance.GetComponent<VehicleDamage>()) instance.AddComponent<VehicleDamage>();
            return instance.GetComponent<VehicleController>();
        }

        static VehicleController PatrolCar(string name, string path, Vector3 position)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) throw new InvalidOperationException("Patrol prefab missing: " + path);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = name;
            instance.transform.SetPositionAndRotation(position, Quaternion.identity);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var snow = instance.GetComponent<VehicleSnowCover>();
            if (snow) snow.covered = false;
            if (instance.TryGetComponent<ParkedVehicle>(out var parked)) Object.DestroyImmediate(parked);
            var paint = instance.GetComponent<VehiclePaint>();
            if (!paint || !instance.GetComponentInChildren<VehicleLightbar>(true))
                throw new InvalidOperationException("Patrol lightbar missing: " + path);
            paint.ApplyLightbarPaint();
            if (!instance.GetComponent<VehicleDamage>()) instance.AddComponent<VehicleDamage>();
            return instance.GetComponent<VehicleController>();
        }

        static WalkingPlayer Walker()
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var root = new GameObject("Driver");
            var controller = root.AddComponent<CharacterController>();
            controller.height = 1.8f; controller.radius = .29f; controller.center = Vector3.up * .9f; controller.enabled = false;
            controller.stepOffset = .22f; controller.skinWidth = .025f;
            var walker = root.AddComponent<WalkingPlayer>(); walker.controller = controller;
            walker.walkSpeed = 1.5f; walker.runSpeed = 5f;
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"), root.transform);
            hero.transform.localScale = Vector3.one * 1.8f;
            walker.visual = hero.transform; walker.animator = hero.GetComponent<Animator>();
            walker.animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
            walker.animator.applyRootMotion = false; walker.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return walker;
        }

        static Material Material(string name, string shader, Color color)
        {
            string path = Materials + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(Shader.Find(shader) ?? Shader.Find("Standard")); AssetDatabase.CreateAsset(material, path); }
            material.color = color; EditorUtility.SetDirty(material); return material;
        }

        static GameObject Box(string name, Vector3 position, Vector3 size, Material material, bool collision = true)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.name = name;
            box.transform.position = position; box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
            if (!collision) Object.DestroyImmediate(box.GetComponent<Collider>());
            return box;
        }

        static void ValidatePlaying()
        {
            var cars = Object.FindObjectsByType<VehicleController>(FindObjectsSortMode.None);
            var setup = Object.FindFirstObjectByType<DamagePlayground>();
            Require(cars.Length == 4, "Exactly four cars required.");
            Require(setup && setup.driver.vehicle && !setup.driver.startOnFoot, "Player must start in car.");
            var input = setup.driver;
            Require(!input.walker.IsWalking && input.walker.transform.parent == input.vehicle.transform && !input.walker.controller.enabled, "Driver must be seated.");
            Require(input.vehicle.EngineRunning, "Player engine must be running.");
            Require(cars.Any(c => c.name.Contains("мишень")), "Crash target missing.");
            Require(cars.All(c => c.GetComponent<VehicleDamage>() && !c.GetComponent<VehicleSnowCover>().covered), "Cars need damage and no snow.");
            foreach (var name in new[] { "ВАЗ-2106", "ВАЗ-2109" })
            {
                var patrol = cars.Single(c => c.name.StartsWith(name));
                Require(input.vehicles.Contains(patrol) && patrol.transform.position.x < -8f, name + " must be parked beside the lane and switchable.");
                Require(patrol.GetComponent<VehiclePaint>().Lightbar.Flashing, name + " lightbar must flash.");
            }
            Require(!Object.FindFirstObjectByType<DeformableSnow>() && !Object.FindFirstObjectByType<WorldAtmosphere>(), "No winter environment.");
            Require(RenderSettings.sun && RenderSettings.sun.intensity > 1 && !RenderSettings.fog, "Daylight required.");
            Require(Physics.Raycast(new Vector3(0, 1.5f, 90), Vector3.forward, out var hit, 15) && hit.collider.name == "Brick crash wall · 100 m", "Wall must block a car at 100 m.");
            Require(Camera.main.GetComponent<TopDownCamera>().target == input.vehicle.transform, "Camera must follow player car.");
            Require(Camera.main.GetComponent<TopDownCamera>().OverheadView && !Camera.main.orthographic, "Camera must start in the street-style overhead view.");
            Directory.CreateDirectory(Output);
            ScreenCapture.CaptureScreenshot(Output + "playground.png");
            File.WriteAllText(Output + "result.txt", "PASS: 2 VAZ-2107 and 2 flashing patrol cars; seated driver; wall 100 m ahead; daylight; no snow; overhead camera follows player.");
        }
        static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    }
}
