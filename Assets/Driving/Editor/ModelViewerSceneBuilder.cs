using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving.Editor
{
    public static class ModelViewerSceneBuilder
    {
        const string ScenePath = "Assets/Driving/Scenes/ModelViewer.unity";
        [MenuItem("Driving/Build model viewer")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("Stop Play mode before building the model viewer."); return; }
            var previous = SceneManager.GetActiveScene();
            var alreadyOpen = SceneManager.GetSceneByPath(ScenePath);
            if (alreadyOpen.IsValid() && alreadyOpen.isDirty) { Debug.LogWarning("Save the open model viewer scene before rebuilding it."); return; }
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.48f,.5f,.54f);
            RenderSettings.fog = false;
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera"; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.10f,.13f,.17f); camera.fieldOfView = 40f;
            var key = new GameObject("Key light").AddComponent<Light>(); key.type = LightType.Directional; key.intensity = 1.3f; key.transform.rotation = Quaternion.Euler(45,-35,0);
            var fill = new GameObject("Fill light").AddComponent<Light>(); fill.type = LightType.Directional; fill.intensity = .5f; fill.color = new Color(.72f,.82f,1f); fill.transform.rotation = Quaternion.Euler(25,145,0);
            var viewer = new GameObject("Model Viewer").AddComponent<ModelViewer>();
            var list = new List<ModelViewer.Entry>();
            Add(list,"Автомобили","Mercedes W140 · пять спиц","Assets/Driving/Models/MercedesW140/MercedesW140 FiveSpoke.prefab");
            Add(list,"Автомобили","Mercedes W140","Assets/Driving/Models/MercedesW140/MercedesW140 Parked.prefab");
            Add(list,"Автомобили","Mercedes W140 · новый кузов","Assets/Driving/Models/MercedesW140/MercedesW140 Clean.prefab");
            Add(list,"Автомобили","ГАЗ-3102 Волга · 1997","Assets/Driving/Models/GAZ3102/GAZ3102 Parked.prefab");
            Add(list,"Автомобили","ГАЗ-3102 Волга · такси","Assets/Driving/Models/GAZ3102/GAZ3102 Taxi.prefab");
            Add(list,"Автомобили","ВАЗ-2107","Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            Add(list,"Автомобили","ВАЗ-2106","Assets/Driving/Models/VAZ2106/VAZ2106 Parked.prefab");
            Add(list,"Автомобили","ЗАЗ-968М «Запорожец»","Assets/Driving/Models/ZAZ968M/ZAZ968M Parked.prefab");
            Add(list,"Автомобили","Toyota Land Cruiser 80 VX","Assets/Driving/Models/LC80/LC80 Parked.prefab");
            Add(list,"Автомобили","Jeep Grand Cherokee ZJ Limited","Assets/Driving/Models/ZJ/ZJ Parked.prefab");
            Add(list,"Автомобили","Audi 80 B3 1.8 S","Assets/Driving/Models/Audi80/Audi80 Parked.prefab");
            Add(list,"Автомобили","ВАЗ-2109","Assets/Driving/Models/VAZ2109/VAZ2109 Parked.prefab");
            Add(list,"Автомобили","BMW 525i E34","Assets/Driving/Models/BMW_E34/BMW E34 Parked.prefab");
            Add(list,"Персонажи","Герой","Assets/Driving/Models/TripoHero/Hero.fbx", "Assets/Driving/Models/TripoHero/Hero_WalkSource.fbx", "Assets/Driving/Models/TripoHero/Fast Run.fbx");
            Add(list,"Персонажи","Бездомная собака","Assets/Driving/Models/StrayDog/StrayDog.prefab",
                "Assets/Driving/Models/StrayDog/StrayDog.fbx");
            Add(list,"Персонажи","Чёрная собака","Assets/Driving/Models/StrayDog/BlackStrayDog.prefab",
                "Assets/Driving/Models/StrayDog/StrayDog.fbx");
            Add(list,"Окружение","Кирпичная хрущёвка","Assets/Driving/Models/BrickKhrushchevka/Brick Khrushchevka.prefab");
            var wall = Add(list,"Окружение","Разрушенная кирпичная стена",RuinedBrickWallInstaller.PrefabPath);
            if (wall != null) wall.supportsPropSnow = true;
            var fence = Add(list,"Окружение","Бетонный забор ПО-2",PO2Builder.PrefabPath);
            if (fence != null) fence.supportsPropSnow = true;
            var sandbox = Add(list,"Окружение","Песочница","Assets/Driving/Models/CourtyardSandbox/CourtyardSandbox.fbx");
            if (sandbox != null) sandbox.supportsSandboxDamage = true;
            var swing = Add(list,"Окружение","Качели-лодочка",CourtyardPlaygroundBuilder.SwingPath);
            if (swing != null) swing.supportsPropSnow = true;
            var signal = Add(list,"Окружение","Светофор Т.1","Assets/Driving/Resources/TrafficLight.prefab");
            if (signal != null) signal.supportsPropSnow = true;
            var kiosk = Add(list,"Окружение","Ларёк Продукты","Assets/KioskModel/Refined/Продукты.prefab");
            if (kiosk != null) kiosk.supportsPropSnow = true;
            var garage = Add(list,"Окружение","Металлический гараж","Assets/Driving/Resources/MetalGarage.prefab");
            if (garage != null) garage.supportsPropSnow = true;
            var shell = Add(list,"Окружение","Гараж-ракушка","Assets/Driving/Resources/ShellGarage.prefab");
            if (shell != null) shell.supportsPropSnow = true;
            for(int i=0;i<3;i++) Add(list,"Деревья","Зимняя берёза " + (i+1),"Assets/Driving/Models/WinterBirch/Winter Birch " + i + ".prefab");
            Add(list,"Деревья","Зимняя сирень","Assets/Driving/Resources/WinterLilac.prefab");
            var spruce = Add(list,"Деревья","Ель","Assets/Driving/Resources/WinterSpruce.prefab");
            if (spruce != null) spruce.supportsPropSnow = true;
            Add(list,"Оружие","Пистолет ТТ","Assets/Driving/Models/TT/TT.prefab");
            Add(list,"Предметы","Горящая сигарета","Assets/Driving/Models/Cigarette/CigaretteLit.prefab");
            Add(list,"Предметы","Бычок","Assets/Driving/Models/Cigarette/CigaretteButt.prefab");
            viewer.entries = list.ToArray();
            viewer.sedanColours = System.Array.ConvertAll(
                AssetDatabase.FindAssets("t:Material", new[] { "Assets/Driving/Materials/Vehicles/Colours" }),
                guid => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)));
            viewer.heroMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Models/TripoHero/Hero.mat");
            viewer.wireShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Driving/Shaders/ModelViewerWire.shader");
            if (alreadyOpen.IsValid() && alreadyOpen.isLoaded) EditorSceneManager.CloseScene(alreadyOpen, true);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) { Debug.LogError("Could not save model viewer scene."); return; }
            AssetDatabase.SaveAssets();
            if (previous.IsValid() && previous.isLoaded) { SceneManager.SetActiveScene(previous); EditorSceneManager.CloseScene(scene, true); }
            Debug.Log("Model viewer saved to " + ScenePath);
        }
        static ModelViewer.Entry Add(List<ModelViewer.Entry> list, string category, string label, string path, params string[] animationPaths)
        {
            foreach (var dependency in AssetDatabase.GetDependencies(path))
            {
                if (AssetImporter.GetAtPath(dependency) is ModelImporter importer && !importer.isReadable)
                { importer.isReadable = true; importer.SaveAndReimport(); }
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) { Debug.LogWarning("Model viewer: missing " + path); return null; }
            var clips = new List<AnimationClip>();
            if (category == "Персонажи") {
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (asset is AnimationClip own && !own.name.StartsWith("__preview__")) clips.Add(own);
                foreach (var animationPath in animationPaths)
                    foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(animationPath))
                        if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__")) clips.Add(clip);
            }
            var entry = new ModelViewer.Entry { category = category, label = label, prefab = prefab, animations = clips.ToArray() };
            list.Add(entry);
            return entry;
        }
    }
}
