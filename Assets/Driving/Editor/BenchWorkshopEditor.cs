using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class BenchWorkshopEditor
    {
        const string PrefabPath = "Assets/Driving/Models/Bench/Courtyard_Bench.prefab";
        static BenchWorkshopEditor()
        {
            EditorApplication.delayCall += () =>
            {
                if (!File.Exists(SceneModeSwitch.BenchWorkshopPath) || EditorApplication.isPlayingOrWillChangePlaymode) return;
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.BenchWorkshopPath);
            };
        }

        [MenuItem("Driving/Benches/Open Bench Workshop")]
        public static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(SceneModeSwitch.BenchWorkshopPath)) CreateScene();
            else EditorSceneManager.OpenScene(SceneModeSwitch.BenchWorkshopPath);
            SceneView.lastActiveSceneView?.LookAt(new Vector3(0, .55f, 0), Quaternion.Euler(15, 215, 0), 2f);
        }

        [MenuItem("Driving/Benches/Create Bench Workshop")]
        public static void CreateScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (!source) throw new System.InvalidOperationException("Missing bench prefab: " + PrefabPath);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.54f, .51f, .48f);
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            var bench = (GameObject)PrefabUtility.InstantiatePrefab(source, scene);
            bench.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.27f, .23f, .20f);
            camera.fieldOfView = 38;
            camera.nearClipPlane = .02f;
            camera.farClipPlane = 100;
            camera.transform.position = new Vector3(-1.76f, 1.80f, 2.46f);
            camera.transform.LookAt(new Vector3(0, .55f, 0));
            camera.gameObject.AddComponent<AudioListener>();
            var sun = new GameObject("Workshop light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.30f;
            sun.color = new Color(1f, .95f, .88f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(53, 152, 0);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Площадка предпросмотра";
            ground.transform.localScale = new Vector3(8, 1, 8);
            ground.transform.position = new Vector3(0, -.015f, 0);
            var materialPath = "Assets/Driving/Models/Bench/Workshop_Ground.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material)
            {
                material = new Material(Shader.Find("Standard"));
                material.SetFloat("_Glossiness", .05f);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.color = new Color(.31f, .265f, .23f);
            EditorUtility.SetDirty(material);
            ground.GetComponent<Renderer>().sharedMaterial = material;
            var workshop = new GameObject("Мастерская скамеек").AddComponent<BenchWorkshop>();
            workshop.bench = bench.GetComponent<BenchMetalWear>();
            workshop.defaults = source.GetComponent<BenchMetalWear>();
            workshop.previewCamera = camera;
            EditorSceneManager.SaveScene(scene, SceneModeSwitch.BenchWorkshopPath);
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != SceneModeSwitch.BenchWorkshopPath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(SceneModeSwitch.BenchWorkshopPath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.BenchWorkshopPath);
            AssetDatabase.SaveAssets();
        }
    }
}
