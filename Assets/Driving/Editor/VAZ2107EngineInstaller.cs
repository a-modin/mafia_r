using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Driving.Editor
{
    // Import the fitted Blender assembly without replacing the existing vehicle.
    [InitializeOnLoad]
    public static class VAZ2107EngineInstaller
    {
        const string Output = "Artifacts/VAZ2107_EngineFit/";
        const string Folder = "Assets/Driving/Models/VAZ2107/Engine/";
        const string CarPath = "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab";
        const string PartName = "VAZ2107 Engine Assembly";
        [Serializable] sealed class MeshData
        {
            public Vector3[] vertices;
            public Vector3[] normals;
            public Vector2[] uv;
            public int[] triangles;
        }
        static VAZ2107EngineInstaller() => EditorApplication.update += Poll;
        static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(Output + "unity-install.request")) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
            File.Delete(Output + "unity-install.request");
            try { Install(); }
            catch (Exception e) { File.WriteAllText(Output + "unity-result.txt", e.ToString()); Debug.LogException(e); }
        }
        [MenuItem("Driving/Vehicles/Install fitted VAZ-2107 engine")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode first.");
            var data = JsonUtility.FromJson<MeshData>(File.ReadAllText(Output + "unity-mesh.json"));
            if (data.triangles.Length != 6340 * 3) throw new Exception("Unexpected engine triangle count.");
            var mesh = new Mesh { name = "VAZ2107 Engine" };
            mesh.vertices = data.vertices; mesh.normals = data.normals; mesh.uv = data.uv; mesh.triangles = data.triangles;
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            mesh = SaveAsset(mesh, Folder + "VAZ2107 Engine.asset");
            var texturePath = Folder + "VAZ2107 Engine BaseColor.jpg";
            AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.textureType = TextureImporterType.Default; importer.sRGBTexture = true; importer.maxTextureSize = 2048; importer.SaveAndReimport();
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "VAZ2107 Engine.mat");
            if (!material) { material = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(material, Folder + "VAZ2107 Engine.mat"); }
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            material.color = Color.white; material.SetFloat("_Metallic", .05f); material.SetFloat("_Glossiness", .22f);
            EditorUtility.SetDirty(material);
            var car = PrefabUtility.LoadPrefabContents(CarPath);
            int removed = 0;
            try
            {
                var body = Find(car, "Body").GetComponent<MeshFilter>();
                var bodyPath = Folder + "Body Without Old Radiator.asset";
                var cleaned = AssetDatabase.LoadAssetAtPath<Mesh>(bodyPath);
                if (!cleaned)
                {
                    cleaned = Object.Instantiate(body.sharedMesh); cleaned.name = "Body Without Old Radiator";
                    var positions = cleaned.vertices;
                    var region = new Bounds(new Vector3(0, .663f, 1.8135f), new Vector3(.774f, .264f, .069f));
                    for (int sub = 0; sub < cleaned.subMeshCount; sub++)
                    {
                        var ids = cleaned.GetTriangles(sub); var keep = new System.Collections.Generic.List<int>();
                        for (int i = 0; i < ids.Length; i += 3)
                        {
                            bool inside = true;
                            for (int j = 0; j < 3; j++)
                            {
                                var world = body.transform.TransformPoint(positions[ids[i + j]]);
                                if (!region.Contains(car.transform.InverseTransformPoint(world))) inside = false;
                            }
                            if (inside) removed++; else { keep.Add(ids[i]); keep.Add(ids[i + 1]); keep.Add(ids[i + 2]); }
                        }
                        cleaned.SetTriangles(keep, sub);
                    }
                    if (removed == 0) throw new Exception("Original radiator was not found; no body asset replaced.");
                    cleaned.RecalculateBounds(); AssetDatabase.CreateAsset(cleaned, bodyPath);
                }
                body.sharedMesh = cleaned;
                Attach(car, mesh, material);
                PrefabUtility.SaveAsPrefabAsset(car, CarPath);
                Capture(car);
            }
            finally { PrefabUtility.UnloadPrefabContents(car); }
            int instances = 0;
            var cleanMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "Body Without Old Radiator.asset");
            foreach (var vehicle in Object.FindObjectsByType<VehicleController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!Find(vehicle.gameObject, "VAZ2107 Visual")) continue;
                Attach(vehicle.gameObject, mesh, material);
                var body = Find(vehicle.gameObject, "Body").GetComponent<MeshFilter>(); body.sharedMesh = cleanMesh;
                if (PrefabUtility.IsPartOfPrefabInstance(body)) PrefabUtility.RecordPrefabInstancePropertyModifications(body);
                EditorSceneManager.MarkSceneDirty(vehicle.gameObject.scene); instances++;
            }
            EditorSceneManager.SaveOpenScenes(); AssetDatabase.SaveAssets();
            var saved = AssetDatabase.LoadAssetAtPath<GameObject>(CarPath);
            var engine = Find(saved, PartName);
            if (!engine || engine.GetComponent<MeshFilter>().sharedMesh.triangles.Length != 19020) throw new Exception("Saved prefab engine check failed.");
            if (engine.GetComponentsInChildren<Collider>().Length != 0) throw new Exception("Engine unexpectedly changes vehicle collisions.");
            File.WriteAllText(Output + "unity-result.txt", $"PASS\nEngine triangles: {mesh.triangles.Length / 3}\nBounds: {mesh.bounds}\nOld radiator triangles removed: {removed}\nLoaded scene cars updated: {instances}\nTexture and material assigned: {material.mainTexture != null}\nPrefab: {CarPath}\nPreview: {Output}unity-engine-preview.png\n");
            Debug.Log("VAZ-2107 fitted engine installed and verified.");
        }
        static T SaveAsset<T>(T value, string path) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!existing) { AssetDatabase.CreateAsset(value, path); return value; }
            EditorUtility.CopySerialized(value, existing); Object.DestroyImmediate(value); EditorUtility.SetDirty(existing); return existing;
        }
        static Transform Find(GameObject root, string name) => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        static void Attach(GameObject root, Mesh mesh, Material material)
        {
            var visual = Find(root, "VAZ2107 Visual");
            if (!visual) throw new Exception("VAZ2107 Visual root is missing.");
            var part = Find(root, PartName);
            if (!part)
            {
                part = new GameObject(PartName, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                part.SetParent(visual, false);
            }
            part.localPosition = Vector3.zero; part.localRotation = Quaternion.identity; part.localScale = Vector3.one;
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
        static void Capture(GameObject car)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            var stage = new GameObject("Engine preview");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(stage, scene);
            var hood = Find(car, "Hood"); var rotation = hood.localRotation;
            var previous = RenderTexture.active;
            var rt = new RenderTexture(1200, 1000, 24);
            try
            {
                hood.localRotation = rotation * Quaternion.Euler(78, 0, 0);
                foreach (var renderer in car.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!renderer.enabled || renderer.name.Contains("snow") || renderer.name.Contains("Снег")) continue;
                    var filter = renderer.GetComponent<MeshFilter>(); if (!filter || !filter.sharedMesh) continue;
                    var item = new GameObject(renderer.name, typeof(MeshFilter), typeof(MeshRenderer));
                    item.transform.SetParent(stage.transform, false);
                    item.transform.localPosition = car.transform.InverseTransformPoint(renderer.transform.position);
                    item.transform.localRotation = Quaternion.Inverse(car.transform.rotation) * renderer.transform.rotation;
                    item.transform.localScale = renderer.transform.lossyScale;
                    item.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    item.GetComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
                }
                var cameraObject = new GameObject("Preview camera", typeof(Camera));
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraObject, scene);
                var camera = cameraObject.GetComponent<Camera>(); camera.enabled = false; camera.scene = scene;
                camera.transform.position = new Vector3(2.65f, 3.4f, .05f);
                camera.transform.LookAt(new Vector3(0, .65f, 1.28f));
                camera.orthographic = true; camera.orthographicSize = 1.25f; camera.aspect = 1.2f;
                camera.nearClipPlane = .05f; camera.farClipPlane = 50;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.22f, .24f, .27f);
                camera.targetTexture = rt;
                var lightObject = new GameObject("Preview light", typeof(Light));
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightObject, scene);
                var light = lightObject.GetComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.4f;
                light.transform.rotation = Quaternion.Euler(45, 35, 0);
                camera.Render(); RenderTexture.active = rt;
                var image = new Texture2D(1200, 1000, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1200, 1000), 0, 0); image.Apply();
                File.WriteAllBytes(Output + "unity-engine-preview.png", image.EncodeToPNG());
                Object.DestroyImmediate(image);
            }
            finally { hood.localRotation = rotation; RenderTexture.active = previous; rt.Release(); Object.DestroyImmediate(rt); EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
