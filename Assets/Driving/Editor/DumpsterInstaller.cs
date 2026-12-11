using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Driving.Editor
{
    // Additive scene edit: existing scene objects and saved layouts stay in place.
    [InitializeOnLoad]
    public static class DumpsterInstaller
    {
        const string Folder = "Assets/Driving/Models/Dumpster/";
        const string Output = "Artifacts/Dumpster/";
        public const string PrefabPath = Folder + "Courtyard Dumpster.prefab";
        static double runtimeAfter;
        [Serializable] sealed class SavedItem { public string original; public int model; public Vector3 position; public float yaw; }
        [Serializable] sealed class SavedLayout { public SavedItem[] items; }
        static DumpsterInstaller() => EditorApplication.update += Poll;

        static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (File.Exists(Output + "install.request"))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
                File.Delete(Output + "install.request");
                try { Install(); }
                catch (Exception e) { File.WriteAllText(Output + "install-result.txt", e.ToString()); Debug.LogException(e); }
            }
            if (File.Exists(Output + "validate.request") && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.Delete(Output + "validate.request");
                EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath);
                SessionState.SetBool("DumpsterRuntimeCheck", true);
                EditorApplication.isPlaying = true;
                return;
            }
            if (!SessionState.GetBool("DumpsterRuntimeCheck", false) || !EditorApplication.isPlaying) return;
            if (runtimeAfter == 0) { runtimeAfter = EditorApplication.timeSinceStartup + 6; return; }
            if (EditorApplication.timeSinceStartup < runtimeAfter) return;
            try { ValidateRuntime(); }
            catch (Exception e) { File.WriteAllText(Output + "runtime-result.txt", e.ToString()); Debug.LogException(e); }
            finally
            {
                SessionState.SetBool("DumpsterRuntimeCheck", false);
                runtimeAfter = 0;
                EditorApplication.isPlaying = false;
            }
        }

        [MenuItem("Driving/Environment/Install courtyard dumpsters")]
        public static void Install()
        {
            Directory.CreateDirectory(Output);
            var layout = JsonUtility.FromJson<SavedLayout>(PlayerPrefs.GetString("DrivingPlayground.PlacedObjects.v1", "{}"));
            // The courtyard wall is a placed copy, not the original wall:parking.
            var wallPose = layout?.items?.Where(i => i.model == 10 && i.original != "wall:parking")
                .OrderBy(i => new Vector2(i.position.x, i.position.z).sqrMagnitude).FirstOrDefault();
            if (wallPose == null) throw new Exception("No saved courtyard wall found; refusing to place at the parking wall.");
            File.WriteAllText(Output + "wall-pose.json", JsonUtility.ToJson(wallPose, true));
            string source = Folder + "Dumpster_With_Garbage.fbx";
            AssetDatabase.ImportAsset(source, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(source);
            importer.isReadable = true; importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();
            var metal = Material("Dumpster Metal", "Dumpster_BaseColor.jpg", .14f);
            var garbage = Material("Garbage", "Garbage_BaseColor.png", .18f);
            var root = new GameObject("Courtyard Dumpster");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(source), root.transform);
                foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.sharedMaterial = renderer.name == "Dumpster_Main" ? metal : garbage;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
                var body = model.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Dumpster_Main");
                var bounds = body.GetComponent<Renderer>().bounds;
                if (bounds.size.y < 1.1f || bounds.size.y > 1.4f) throw new Exception("Unexpected FBX units: " + bounds);
                body.gameObject.AddComponent<MeshCollider>().sharedMesh = body.sharedMesh;
                var snow = root.AddComponent<CourtyardPropSnow>();
                var settings = new SerializedObject(snow);
                settings.FindProperty("automaticSnow").boolValue = true;
                settings.FindProperty("automaticMaxDepth").floatValue = .045f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                // Covers horizontal rim and upward-facing garbage with the same snow
                // mesh/material/weather events as the other courtyard props.
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var scene = SceneManager.GetSceneByPath(DrivingSceneBuilder.ScenePath);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath, OpenSceneMode.Additive);
            if (!File.Exists(Output + "before-dumpsters.unity"))
                EditorSceneManager.SaveScene(scene, Output + "before-dumpsters.unity", true);
            var roots = scene.GetRootGameObjects();
            var playground = roots.First(r => r.name == CourtyardHouseLayout.PlaygroundName);
            var rotation = Quaternion.Euler(0, wallPose.yaw, 0);
            var normal = rotation * Vector3.forward;
            var towardCourtyard = playground.transform.position - wallPose.position;
            if (Vector3.Dot(normal, towardCourtyard) < 0) normal = -normal;
            float wallDepth;
            var wallProbe = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RuinedBrickWallInstaller.PrefabPath));
            try
            {
                var renderers = wallProbe.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                wallDepth = b.size.z;
            }
            finally { Object.DestroyImmediate(wallProbe); }
            for (int i = 0; i < 3; i++)
            {
                string name = "Courtyard dumpster " + (i + 1);
                var placed = roots.FirstOrDefault(r => r.name == name);
                if (placed) continue; // Re-running the installer never duplicates or moves a placed bin.
                placed = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                placed.name = name;
                var position = wallPose.position + rotation * (Vector3.right * ((i - 1) * 1.6f)) + normal * (wallDepth * .5f + .80f);
                position.y = wallPose.position.y;
                placed.transform.SetPositionAndRotation(position, rotation);
                PrefabUtility.RecordPrefabInstancePropertyModifications(placed);
                PrefabUtility.RecordPrefabInstancePropertyModifications(placed.transform);
            }
            var editor = roots.SelectMany(r => r.GetComponentsInChildren<CourtyardObjectEditor>(true)).First();
            var editorSettings = new SerializedObject(editor);
            editorSettings.FindProperty("dumpsterPrefab").objectReferenceValue = prefab;
            editorSettings.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            ValidatePrefab(prefab);
            var bins = scene.GetRootGameObjects().Where(r => r.name.StartsWith("Courtyard dumpster ")).OrderBy(r => r.name).ToArray();
            if (bins.Length != 3) throw new Exception("Expected exactly three courtyard bins.");
            File.WriteAllText(Output + "install-result.txt", "PASS: three containers placed beside saved COURTYARD wall, not parking.\nWall: " + wallPose.position + "; yaw: " + wallPose.yaw + "\n" +
                string.Join("\n", bins.Select(b => b.name + ": " + b.transform.position)) + "\nShared snow depth 0–0.045 m; source textures and collision mesh assigned; prefab and scene saved.\n");
            Selection.activeGameObject = bins[1];
        }

        static Material Material(string name, string texture, float gloss)
        {
            string path = Folder + "Textures/" + texture;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Folder + name + ".mat");
            if (!mat) { mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, Folder + name + ".mat"); }
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!mat.mainTexture) throw new Exception("Missing texture: " + path);
            mat.color = Color.white; mat.SetFloat("_Glossiness", gloss); mat.SetFloat("_Metallic", 0);
            EditorUtility.SetDirty(mat); return mat;
        }

        static void ValidatePrefab(GameObject prefab)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                var snow = instance.GetComponent<CourtyardPropSnow>();
                snow.SetDepth(0);
                var cover = instance.transform.Find("Снег на объекте").GetComponent<MeshRenderer>();
                if (cover.enabled) throw new Exception("Snow visible at zero.");
                snow.SetDepth(.045f);
                if (!cover.enabled || !cover.sharedMaterial || cover.GetComponent<MeshFilter>().sharedMesh.vertexCount < 100)
                    throw new Exception("Missing snow surface/material.");
                if (ShaderUtil.ShaderHasError(cover.sharedMaterial.shader)) throw new Exception("Snow shader error.");
                if (instance.GetComponentsInChildren<MeshCollider>().Length != 1) throw new Exception("Container collider missing.");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static void ValidateRuntime()
        {
            var bins = SceneManager.GetActiveScene().GetRootGameObjects().Where(r => r.name.StartsWith("Courtyard dumpster ")).OrderBy(r => r.name).ToArray();
            if (bins.Length != 3) throw new Exception("Three containers missing in Play Mode.");
            var weather = Object.FindFirstObjectByType<WorldAtmosphere>();
            if (!weather) throw new Exception("World atmosphere missing.");
            float previous = weather.HouseSnowAmount, hour = weather.hour;
            try
            {
                weather.SetHouseSnowAmount(0);
                foreach (var bin in bins)
                    if (bin.transform.Find("Снег на объекте").GetComponent<Renderer>().enabled) throw new Exception("Snow not cleared: " + bin.name);
                weather.SetHouseSnowAmount(1);
                foreach (var bin in bins)
                    if (!bin.transform.Find("Снег на объекте").GetComponent<Renderer>().enabled) throw new Exception("Snow not restored: " + bin.name);
                var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                var tracked = (System.Collections.IDictionary)typeof(CourtyardObjectEditor).GetField("byRoot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(editor);
                foreach (var bin in bins) if (!tracked.Contains(bin.transform)) throw new Exception("Bin not selectable: " + bin.name);
                var colliders = bins.SelectMany(b => b.GetComponentsInChildren<MeshCollider>()).ToArray();
                Physics.SyncTransforms();
                if (colliders.Any(c => !c.sharedMesh || !c.enabled)) throw new Exception("Runtime collision missing.");
                weather.hour = 12;weather.ApplyLighting();
                Capture(bins[1], 8.5f, "courtyard-snow.png");
                Capture(bins[1], 15f, "courtyard-context.png");
                File.WriteAllText(Output + "runtime-result.txt", "PASS: three courtyard containers present in Play Mode, selectable in object editor, colliders active. All three follow world snow slider at 0% and 100%; screenshots captured.\n");
            }
            finally { weather.hour = hour;weather.ApplyLighting();weather.SetHouseSnowAmount(previous); }
        }

        static void Capture(GameObject middle, float distance, string filename)
        {
            var camera = new GameObject("Dumpster validation camera").AddComponent<Camera>();
            var target = new RenderTexture(1500, 1000, 24);
            var previous = RenderTexture.active;
            try
            {
                var layout = JsonUtility.FromJson<SavedLayout>(PlayerPrefs.GetString("DrivingPlayground.PlacedObjects.v1"));
                var pose = layout.items.First(i => i.model == 10 && i.original != "wall:parking");
                var normal = middle.transform.position - pose.position;normal.y = 0;normal.Normalize();
                camera.transform.position = middle.transform.position + normal * distance + middle.transform.right * (distance * .28f) + Vector3.up * (distance * .52f);
                camera.transform.LookAt(middle.transform.position + Vector3.up * .8f);
                camera.fieldOfView = 48;camera.nearClipPlane = .1f;camera.farClipPlane = 350;
                camera.targetTexture = target;camera.Render();camera.targetTexture = null;
                RenderTexture.active = target;
                var image = new Texture2D(1500,1000,TextureFormat.RGB24,false);
                image.ReadPixels(new Rect(0,0,1500,1000),0,0);image.Apply();
                File.WriteAllBytes(Output + filename,image.EncodeToPNG());Object.DestroyImmediate(image);
            }
            finally { RenderTexture.active = previous;target.Release();Object.DestroyImmediate(target);Object.DestroyImmediate(camera.gameObject); }
        }
    }
}
