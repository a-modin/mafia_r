using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class P3BlockoutTools
    {
        const string Folder = "Artifacts/P3Blockout/";
        const string ScenePath = "Assets/Driving/Scenes/DrivingPlayground.unity";
        static double captureAfter;
        static P3BlockoutTools() => EditorApplication.update += Poll;
        static void Poll()
        {
            if (SessionState.GetBool("P3BlockoutCapture", false) && EditorApplication.isPlaying && !EditorApplication.isCompiling)
            {
                if (captureAfter == 0) captureAfter = EditorApplication.timeSinceStartup + 8;
                if (EditorApplication.timeSinceStartup >= captureAfter)
                {
                    SessionState.SetBool("P3BlockoutCapture", false);
                    captureAfter = 0;
                    try { Capture(); } catch (Exception e) { File.WriteAllText(Folder + "result.txt", e.ToString()); }
                }
            }
            var request = Folder + "command.txt";
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(request)) return;
            string command = File.ReadAllText(request).Trim();
            File.Delete(request);
            try
            {
                if (command == "inspect") Inspect();
                else if (command == "install") Install();
                else if (command == "preview")
                {
                    SessionState.SetBool("P3BlockoutCapture", true);
                    EditorApplication.isPlaying = true;
                }
                else if (command == "stop") EditorApplication.isPlaying = false;
                else throw new Exception("Unknown command: " + command);
            }
            catch (Exception e) { File.WriteAllText(Folder + "result.txt", e.ToString()); Debug.LogException(e); }
        }
        [MenuItem("Driving/Buildings/Install P3 scale block")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) throw new InvalidOperationException("Open DrivingPlayground first.");
            const string name = "P3-16 scale block · 2 sections · 53.5 x 15.1 x 48 m";
            var block = scene.GetRootGameObjects().FirstOrDefault(go => go.name == name);
            if (!block) { block = GameObject.CreatePrimitive(PrimitiveType.Cube); Undo.RegisterCreatedObjectUndo(block, "Add P3 scale block"); }
            Undo.RecordObject(block.transform, "Place P3 scale block");
            block.name = name;
            block.transform.SetPositionAndRotation(new Vector3(52, 24, -26), Quaternion.Euler(0, 90, 0));
            block.transform.localScale = new Vector3(53.5f, 48f, 15.1f);
            const string materialPath = "Assets/Driving/Materials/P3 scale block.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material)
            {
                material = new Material(Shader.Find("Standard")) { name = "P3 scale block", color = new Color(.62f, .64f, .63f) };
                material.SetFloat("_Glossiness", .12f);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            block.GetComponent<Renderer>().sharedMaterial = material;
            Selection.activeGameObject = block;
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Scene save failed.");
            var b = block.GetComponent<Renderer>().bounds;
            if (Vector3.Distance(b.size, new Vector3(15.1f, 48, 53.5f)) > .001f || Mathf.Abs(b.min.y) > .001f)
                throw new Exception("Unexpected world dimensions or ground contact: " + b);
            File.WriteAllText(Folder + "result.txt", $"PASS: saved {scene.path}\n{name}\nPosition={block.transform.position:F3}; bounds={b}; bottom={b.min.y:F3}\nOne cube, BoxCollider, no runtime script.\n");
        }
        static void Capture()
        {
            var block = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).First(r => r.name.StartsWith("P3-16 scale block"));
            var houses = Object.FindObjectsByType<KhrushchevkaWorkshop>(FindObjectsSortMode.None);
            var report = new StringBuilder(File.ReadAllText(Folder + "result.txt"));
            report.AppendLine("Runtime bounds: " + block.bounds);
            foreach (var house in houses)
            {
                var rs = house.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.bounds.size.sqrMagnitude > .001f).ToArray();
                if (rs.Length == 0) continue;
                var b = rs[0].bounds;
                foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds);
                report.AppendLine($"{house.name}: {b}; intersects={block.bounds.Intersects(b)}");
                if (block.bounds.Intersects(b)) throw new Exception("Block intersects " + house.name);
            }
            var go = new GameObject("P3 comparison capture");
            var camera = go.AddComponent<Camera>();
            var rt = new RenderTexture(1600, 1100, 24);
            var previous = RenderTexture.active;
            try
            {
                camera.transform.position = new Vector3(119, 45, -121);
                camera.transform.LookAt(new Vector3(22, 20, -26));
                camera.fieldOfView = 58;
                camera.farClipPlane = 1000;
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.targetTexture = rt;
                camera.Render();
                RenderTexture.active = rt;
                var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                image.Apply();
                File.WriteAllBytes(Folder + "comparison.png", image.EncodeToPNG());
                Object.DestroyImmediate(image);
            }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(go); Object.DestroyImmediate(rt); }
            File.WriteAllText(Folder + "runtime.txt", report.ToString());
        }
        static void Inspect()
        {
            var text = new StringBuilder("Playing=" + EditorApplication.isPlaying + "\n");
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                text.AppendLine($"Scene {scene.path}, dirty={scene.isDirty}");
                foreach (var go in scene.GetRootGameObjects())
                {
                    var renderers = go.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
                    if (renderers.Length == 0) continue;
                    var bounds = renderers[0].bounds;
                    foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
                    text.AppendLine($"{go.name}: position={go.transform.position:F3}, bounds center={bounds.center:F3}, size={bounds.size:F3}");
                    if (go.name.Contains("courtyard"))
                        foreach (Transform child in go.transform) text.AppendLine($"  {child.name}: position={child.position:F3}");
                }
            }
            File.WriteAllText(Folder + "inspect.txt", text.ToString());
        }
    }
}
