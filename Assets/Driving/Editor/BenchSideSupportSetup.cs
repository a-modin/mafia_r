using Driving;
using UnityEditor;
using UnityEngine;

public static class BenchSideSupportSetup
{
    const string Folder = "Assets/Driving/Models/Bench/";

    [MenuItem("Tools/Driving/Bench/Create side support prefab")]
    public static void CreatePrefab()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "bench_side_support_low.fbx");
        var shader = Shader.Find("Driving/Bench Painted Iron");
        if (source == null || shader == null)
        {
            Debug.LogError("Bench side support setup: model or shader is missing.");
            return;
        }

        var materialPath = Folder + "Bench_Painted_Iron.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(shader) { name = "Bench Painted Iron" };
            AssetDatabase.CreateAsset(material, materialPath);
        }
        material.shader = shader;
        EditorUtility.SetDirty(material);

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
        instance.name = "Bench Side Support Low";
        foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            renderer.sharedMaterial = material;
        if (instance.GetComponent<BenchMetalWear>() == null)
            instance.AddComponent<BenchMetalWear>();
        var path = Folder + "Bench_Side_Support_Low.prefab";
        PrefabUtility.SaveAsPrefabAsset(instance, path);
        Object.DestroyImmediate(instance);
        AssetDatabase.SaveAssets();
        Debug.Log("Bench side support prefab ready: " + path);
    }

    [MenuItem("Tools/Driving/Bench/Create complete bench and install")]
    public static void CreateCompleteBench()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "bench_complete.fbx");
        var woodShader = Shader.Find("Driving/Bench Painted Wood");
        var iron = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Bench_Painted_Iron.mat");
        var housePath = "Assets/Driving/Models/KhrushchevkaWorkshop/Courtyard House.prefab";
        if (!source || !woodShader || !iron)
        {
            Debug.LogError("Complete bench setup: model, wood shader or iron material is missing.");
            return;
        }
        var woodPath = Folder + "Bench_Dark_Green_Wood.mat";
        var wood = AssetDatabase.LoadAssetAtPath<Material>(woodPath);
        if (!wood)
        {
            wood = new Material(woodShader) { name = "Bench Dark Green Wood" };
            AssetDatabase.CreateAsset(wood, woodPath);
        }
        wood.shader = woodShader;
        EditorUtility.SetDirty(wood);

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
        instance.name = "Courtyard Bench";
        instance.transform.localScale = Vector3.Scale(instance.transform.localScale, new Vector3(1.3f, 1, 1));
        foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            renderer.sharedMaterial = renderer.name.StartsWith("Iron_") ? iron : wood;
        if (!instance.GetComponent<BenchMetalWear>()) instance.AddComponent<BenchMetalWear>();
        var collider = instance.GetComponent<BoxCollider>();
        if (!collider) collider = instance.AddComponent<BoxCollider>();
        collider.center = new Vector3(0, .48f, 0);
        collider.size = new Vector3(1.75f, .96f, .85f);
        var path = Folder + "Courtyard_Bench.prefab";
        PrefabUtility.SaveAsPrefabAsset(instance, path);
        Object.DestroyImmediate(instance);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);

        var house = PrefabUtility.LoadPrefabContents(housePath);
        try
        {
            house.GetComponent<KhrushchevkaWorkshop>().courtyardBenchPrefab = prefab;
            PrefabUtility.SaveAsPrefabAsset(house, housePath);
        }
        finally { PrefabUtility.UnloadPrefabContents(house); }
        AssetDatabase.SaveAssets();
        Debug.Log("Complete courtyard bench installed: " + path);
    }
}
