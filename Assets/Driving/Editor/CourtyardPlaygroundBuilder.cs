using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Driving.Editor
{
    internal static class CourtyardPlaygroundBuilder
    {
        const string SlidePath = "Assets/Driving/Models/PlaygroundSlide/PlaygroundSlide.prefab";
        internal const string SwingPath = "Assets/Driving/Models/PlaygroundSwing/PlaygroundSwing.prefab";
        const string BenchPath = "Assets/Driving/Models/Bench/Courtyard_Bench.prefab";
        const string DomeFolder = "Assets/Driving/Models/ClimbingDome/";
        const string SandboxFolder = "Assets/Driving/Models/CourtyardSandbox/";

        internal static void InstallObjectEditor(Camera camera)
        {
            var editor = camera.GetComponent<CourtyardObjectEditor>();
            if (!editor) editor = camera.gameObject.AddComponent<CourtyardObjectEditor>();
            editor.ConfigureGopnik(AssetDatabase.LoadAssetAtPath<GameObject>(GopnikInstaller.PrefabPath));
            editor.ConfigureTrafficMercedes(
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/MercedesW140/MercedesW140 Parked.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/MercedesW140/MercedesW140 Clean.prefab"));
            editor.ConfigureBus(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Ikarus/Ikarus 280.prefab"));
            editor.ConfigureCars(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2106/VAZ2106 Parked.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2109/VAZ2109 Parked.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/MercedesW140/MercedesW140 FiveSpoke.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/GAZ3102/GAZ3102 Parked.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/GAZ3102/GAZ3102 Taxi.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/BMW_E34/BMW E34 Parked.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/UAZ31512/UAZ31512Parked.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/ZAZ968M/ZAZ968M Parked.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/LC80/LC80 Parked.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/ZJ/ZJ Parked.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Audi80/Audi80 Parked.prefab"));
            editor.Configure(
                AssetDatabase.LoadAssetAtPath<GameObject>(BenchPath),
                AssetDatabase.LoadAssetAtPath<GameObject>(DomeFolder + "ClimbingDome.fbx"),
                AssetDatabase.LoadAssetAtPath<GameObject>(SandboxFolder + "CourtyardSandbox.fbx"),
                AssetDatabase.LoadAssetAtPath<Material>(DomeFolder + "DomePaint.mat"),
                AssetDatabase.LoadAssetAtPath<GameObject>(SlidePath),
                AssetDatabase.LoadAssetAtPath<GameObject>(SwingPath),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/KioskModel/Refined/Продукты.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>(RuinedBrickWallInstaller.PrefabPath));
        }

        internal static void Create()
        {
            var dome = AssetDatabase.LoadAssetAtPath<GameObject>(DomeFolder + "ClimbingDome.fbx");
            var sandboxMesh = AssetDatabase.LoadAssetAtPath<Mesh>(SandboxFolder + "Half-broken sandbox.asset");
            var domeMaterial = AssetDatabase.LoadAssetAtPath<Material>(DomeFolder + "DomePaint.mat");
            var sandboxMaterial = AssetDatabase.LoadAssetAtPath<Material>(SandboxFolder + "SandboxWood.mat");
            if (!dome || !sandboxMesh || !domeMaterial || !sandboxMaterial)
                throw new InvalidOperationException("Courtyard playground models or materials are missing.");

            var previous = GameObject.Find(CourtyardHouseLayout.PlaygroundName);
            if (previous) Object.DestroyImmediate(previous);
            var root = new GameObject(CourtyardHouseLayout.PlaygroundName).transform;
            root.position = CourtyardHouseLayout.PlaygroundCenter;

            var frame = (GameObject)PrefabUtility.InstantiatePrefab(dome, root);
            frame.name = "Climbing dome";
            frame.transform.localPosition = new Vector3(0, .02f, -4.5f);
            foreach (var part in frame.GetComponentsInChildren<MeshFilter>())
            {
                var renderer = part.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = domeMaterial;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                part.gameObject.AddComponent<MeshCollider>().sharedMesh = part.sharedMesh;
            }

            var sandbox = new GameObject("Half-broken sandbox");
            sandbox.transform.SetParent(root, false);
            sandbox.transform.localPosition = new Vector3(2.3f, .02f, 3.2f);
            sandbox.AddComponent<MeshFilter>().sharedMesh = sandboxMesh;
            sandbox.AddComponent<MeshRenderer>().sharedMaterial = sandboxMaterial;
            sandbox.AddComponent<MeshCollider>().sharedMesh = sandboxMesh;

            AddBenches(root);
            AddSlide(root);
        }

        internal static void AddSlide(Transform root)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SlidePath);
            if (!prefab)
                throw new InvalidOperationException("Playground slide prefab is missing.");
            var slide = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
            slide.name = "Playground slide";
            slide.transform.localPosition = new Vector3(2.6f, .02f, -.8f);
        }

        internal static void AddBenches(Transform root)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BenchPath);
            if (!prefab)
                throw new InvalidOperationException("Courtyard bench prefab is missing.");

            Place("Bench by climbing dome", new Vector3(-3.25f, .02f, -4.5f), 431);
            Place("Bench by sandbox", new Vector3(-1.7f, .02f, 3.2f), 684);

            void Place(string name, Vector3 position, int seed)
            {
                var bench = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                bench.name = name;
                bench.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0, 90, 0));
                var finish = bench.GetComponent<BenchMetalWear>();
                finish.variantSeed = seed;
                PrefabUtility.RecordPrefabInstancePropertyModifications(finish);
            }
        }
    }
}
