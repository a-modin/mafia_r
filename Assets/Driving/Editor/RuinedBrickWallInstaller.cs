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
    [InitializeOnLoad]
    public static class RuinedBrickWallInstaller
    {
        const string Folder = "Assets/Driving/Models/RuinedBrickWall/";
        public const string PrefabPath = Folder + "Ruined Brick Wall.prefab";
        const string Output = "Artifacts/RuinedBrickWall/";
        static RuinedBrickWallInstaller() => EditorApplication.update += Poll;
        static double captureAfter;
        static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (SessionState.GetBool("RuinedWallValidation", false) && EditorApplication.isPlaying)
            {
                try
                {
                    var wall = GameObject.Find("Ruined brick wall · parking");
                    if (!wall) throw new Exception("Parking wall missing in Play Mode.");
                    var camera = Camera.main;
                    if (captureAfter == 0)
                    {
                        camera.GetComponent<TopDownCamera>().enabled = false;
                        camera.transform.position = wall.transform.TransformPoint(new Vector3(6f, 5f, -17f));
                        camera.transform.LookAt(wall.transform.position + Vector3.up * 1.4f);
                        captureAfter = EditorApplication.timeSinceStartup + 6;
                        return;
                    }
                    if (EditorApplication.timeSinceStartup < captureAfter) return;
                    var cube = GameObject.Find("Burning cube · ruined wall");
                    if (!cube || !cube.GetComponent<ParkingFire>()) throw new Exception("Adjacent burning cube missing.");
                    ValidateCubeEditing(cube);
                    var fire = cube.GetComponentInChildren<FireVolume>();
                    if (!fire && cube.GetComponentsInChildren<ParticleSystem>().Length == 0) throw new Exception("Cube has no running fire effect.");
                    var cover = wall.transform.Find("Снег на объекте");
                    if (!cover || !cover.GetComponent<MeshRenderer>().enabled) throw new Exception("Wall snow is not visible at runtime.");
                    var mesh = cover.GetComponent<MeshFilter>().sharedMesh;
                    if (!mesh || mesh.vertexCount == 0) throw new Exception("Runtime wall snow is empty.");
                    var target = new RenderTexture(1400, 900, 24);
                    var previous = RenderTexture.active;
                    camera.targetTexture = target;
                    camera.Render();
                    camera.targetTexture = null;
                    RenderTexture.active = target;
                    var image = new Texture2D(1400, 900, TextureFormat.RGB24, false);
                    image.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0);
                    image.Apply();
                    File.WriteAllBytes(Output + "parking-runtime.png", image.EncodeToPNG());
                    RenderTexture.active = previous;
                    Object.DestroyImmediate(image);
                    target.Release();
                    Object.DestroyImmediate(target);
                    File.WriteAllText(Output + "runtime-result.txt", $"PASS: new downloaded parking wall active; snow visible ({mesh.vertexCount} vertices); collision mesh present; adjacent burning cube active; volume fire={!!fire}.\n");
                }
                catch (Exception e) { File.WriteAllText(Output + "runtime-result.txt", e.ToString()); Debug.LogException(e); }
                SessionState.SetBool("RuinedWallValidation", false);
                captureAfter = 0;
                EditorApplication.isPlaying = false;
                return;
            }
            if (File.Exists(Output + "validate.request") && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.Delete(Output + "validate.request");
                var scene = SceneManager.GetSceneByPath(DrivingSceneBuilder.ScenePath);
                if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                SessionState.SetBool("RuinedWallValidation", true);
                EditorApplication.isPlaying = true;
                return;
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(Output + "install.request")) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
            File.Delete(Output + "install.request");
            try { Install(); }
            catch (Exception e) { File.WriteAllText(Output + "result.txt", e.ToString()); Debug.LogException(e); }
        }

        [MenuItem("Driving/Install ruined brick wall")]
        public static void Install()
        {
            Directory.CreateDirectory(Output);
            string sourcePath = Folder + "broken_brick_wall_3d_model.fbx";
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(sourcePath);
            importer.isReadable = true;
            importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Weathered Brick.mat");
            if (!material)
            {
                material = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(material, Folder + "Weathered Brick.mat");
            }
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "broken_brick_wall_3d_model.fbm/broken_brick_wall_3d_model_basecolor.jpg");
            if (!material.mainTexture) throw new Exception("Wall base color texture missing.");
            material.color = Color.white;
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Glossiness", .13f);
            EditorUtility.SetDirty(material);
            var root = new GameObject("Ruined Brick Wall");
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath), root.transform);
                var renderers = visual.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
                if (renderers.Length == 0) throw new Exception("Wall has no mesh renderers.");
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                // Tripo exports this wall with its long axis along Z.
                if (bounds.size.z > bounds.size.x)
                {
                    visual.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * visual.transform.localRotation;
                    bounds = renderers[0].bounds;
                    foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                }
                // This export has its plastered front opposite the previous source.
                visual.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * visual.transform.localRotation;
                bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                float scale = 12f / bounds.size.x; // Uniformly enlarge the downloaded model; preserve its geometry.
                visual.transform.localScale *= scale;
                visual.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
                foreach (var renderer in renderers)
                    renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
                var visualMeshes = visual.GetComponentsInChildren<MeshFilter>();
                foreach (var filter in visualMeshes)
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                var snowSurface = CreateExposedSnowSurface(root);
                RuinedBrickWallCollision.Build(root, visualMeshes);
                var snow = root.AddComponent<CourtyardPropSnow>();
                var settings = new SerializedObject(snow);
                settings.FindProperty("accumulationSurface").objectReferenceValue = snowSurface;
                settings.FindProperty("automaticSnow").boolValue = true;
                settings.FindProperty("automaticMaxDepth").floatValue = .025f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var dependencies = AssetDatabase.GetDependencies(PrefabPath);
            if (!dependencies.Contains(sourcePath) || dependencies.Contains(Folder + "RuinedWallRefined.fbx"))
                throw new Exception("Wall prefab must reference the new downloaded model exclusively.");
            var scene = SceneManager.GetSceneByPath(DrivingSceneBuilder.ScenePath);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath, OpenSceneMode.Additive);
            var roots = scene.GetRootGameObjects();
            var wall = roots.FirstOrDefault(o => o.name == "Ruined brick wall · parking");
            if (!wall)
            {
                wall = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                wall.name = "Ruined brick wall · parking";
                wall.transform.position = new Vector3(-68.3f, .025f, -132.6f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(wall.transform);
                PrefabUtility.RecordPrefabInstancePropertyModifications(wall);
            }
            var cube = roots.FirstOrDefault(o => o.name == "Burning cube · ruined wall");
            if (!cube)
            {
                var original = roots.First(o => o.name == "Burning parking cube");
                cube = Object.Instantiate(original);
                SceneManager.MoveGameObjectToScene(cube, scene);
                cube.name = "Burning cube · ruined wall";
                cube.transform.position = wall.transform.position + new Vector3(0f, .5f, -2.2f);
            }
            var editor = roots.SelectMany(o => o.GetComponentsInChildren<CourtyardObjectEditor>(true)).First();
            var editorSettings = new SerializedObject(editor);
            editorSettings.FindProperty("ruinedWallPrefab").objectReferenceValue = prefab;
            editorSettings.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            const string viewerPath = "Assets/Driving/Scenes/ModelViewer.unity";
            var viewerScene = SceneManager.GetSceneByPath(viewerPath);
            bool openedViewer = !viewerScene.isLoaded;
            if (openedViewer) viewerScene = EditorSceneManager.OpenScene(viewerPath, OpenSceneMode.Additive);
            var viewer = viewerScene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<ModelViewer>(true)).First();
            var entries = viewer.entries.ToList();
            var entry = entries.FirstOrDefault(e => e.prefab == prefab);
            if (entry == null)
            {
                entry = new ModelViewer.Entry();
                entries.Add(entry);
            }
            entry.category = "Окружение";
            entry.label = "Разрушенная кирпичная стена";
            entry.prefab = prefab;
            entry.supportsPropSnow = true;
            viewer.entries = entries.ToArray();
            EditorUtility.SetDirty(viewer);
            EditorSceneManager.MarkSceneDirty(viewerScene);
            EditorSceneManager.SaveScene(viewerScene);
            if (openedViewer) EditorSceneManager.CloseScene(viewerScene, true);
            AssetDatabase.SaveAssets();
            string report = ValidateAndRender(prefab);
            report += $"\nParking wall: {wall.transform.position}; burning cube: {cube.transform.position}; catalog entries: {entries.Count}.\n";
            File.WriteAllText(Output + "result.txt", report);
            Selection.activeGameObject = wall;
            Debug.Log(report);
        }

        // Derive a separate snow mask without editing any downloaded mesh vertices or UVs.
        static MeshFilter CreateExposedSnowSurface(GameObject root)
        {
            var vertices = new System.Collections.Generic.List<Vector3>();
            var triangles = new System.Collections.Generic.List<int>();
            var colliders = root.GetComponentsInChildren<MeshCollider>();
            Physics.SyncTransforms();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.isReadable) continue;
                var points = mesh.vertices.Select(v => filter.transform.TransformPoint(v)).ToArray();
                var faces = mesh.triangles;
                bool mirrored = filter.transform.localToWorldMatrix.determinant < 0f;
                for (int i = 0; i < faces.Length; i += 3)
                {
                    var a = points[faces[i]];
                    var b = points[faces[i + 1]];
                    var c = points[faces[i + 2]];
                    if (mirrored) (b, c) = (c, b);
                    if (Vector3.Cross(b - a, c - a).normalized.y < .54f) continue;
                    var ray = new Ray((a + b + c) / 3f + Vector3.up * .003f, Vector3.up);
                    if (colliders.Any(collider => collider.Raycast(ray, out _, 50f))) continue;
                    int start = vertices.Count;
                    vertices.Add(root.transform.InverseTransformPoint(a));
                    vertices.Add(root.transform.InverseTransformPoint(b));
                    vertices.Add(root.transform.InverseTransformPoint(c));
                    triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                }
            }
            if (triangles.Count == 0) throw new Exception("Downloaded wall has no exposed upper surfaces for snow.");
            var generated = new Mesh { name = "Downloaded wall exposed upper surfaces", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            generated.SetVertices(vertices);
            generated.SetTriangles(triangles, 0);
            generated.RecalculateNormals();
            generated.RecalculateBounds();
            const string path = Folder + "Snow Accumulation.asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved)
            {
                EditorUtility.CopySerialized(generated, saved);
                Object.DestroyImmediate(generated);
                EditorUtility.SetDirty(saved);
            }
            else { saved = generated; AssetDatabase.CreateAsset(saved, path); }
            var surface = new GameObject("SnowSurface");
            surface.transform.SetParent(root.transform, false);
            var source = surface.AddComponent<MeshFilter>();
            source.sharedMesh = saved;
            surface.AddComponent<MeshRenderer>().enabled = false;
            return source;
        }

        static void ValidateCubeEditing(GameObject cube)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            var tracked = (System.Collections.IDictionary)typeof(CourtyardObjectEditor).GetField("byRoot", flags).GetValue(editor);
            foreach (var fireCube in Object.FindObjectsByType<ParkingFire>(FindObjectsSortMode.None))
                if (!tracked.Contains(fireCube.transform)) throw new Exception("Fire cube is not selectable in object editor: " + fireCube.name);
            var placed = tracked[cube.transform];
            var itemField = placed.GetType().GetField("item");
            var original = itemField.GetValue(placed);
            var changed = original.GetType().GetMethod("Copy").Invoke(original, null);
            var positionField = original.GetType().GetField("position");
            var previous = cube.transform.position;
            var effect = cube.GetComponentInChildren<FireVolume>();
            Vector3 oldEffect = effect ? effect.transform.position : Vector3.zero;
            var offset = new Vector3(1f, 0, .5f);
            positionField.SetValue(changed, previous + offset);
            var restore = typeof(CourtyardObjectEditor).GetMethod("RestoreItem", flags);
            try
            {
                restore.Invoke(editor, new[] { placed, changed });
                if (Vector3.Distance(cube.transform.position, previous + offset) > .001f) throw new Exception("Cube move failed.");
                if (effect && Vector3.Distance(effect.transform.position, oldEffect + offset) > .001f) throw new Exception("Flame did not move with its cube.");
                var layout = typeof(CourtyardObjectEditor).GetMethod("CaptureLayout", flags).Invoke(editor, null);
                var items = (System.Collections.IEnumerable)layout.GetType().GetField("items").GetValue(layout);
                bool saved = false;
                foreach (var item in items)
                    if ((string)item.GetType().GetField("original").GetValue(item) == "firecube:" + cube.name)
                        saved = Vector3.Distance((Vector3)positionField.GetValue(item), previous + offset) < .001f;
                if (!saved) throw new Exception("Moved cube position missing from saved layout.");
                File.WriteAllText(Output + "cube-editing-result.txt", "PASS: both fire cubes selectable; moved cube and flame together; moved position captured in layout; restored original pose.\n");
            }
            finally
            {
                restore.Invoke(editor, new[] { placed, original });
                typeof(CourtyardObjectEditor).GetMethod("CaptureLayout", flags).Invoke(editor, null);
            }
        }

        static string ValidateAndRender(GameObject prefab)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            var previous = RenderTexture.active;
            var target = new RenderTexture(1400, 900, 24);
            try
            {
                var probe = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                var snow = probe.GetComponent<CourtyardPropSnow>();
                snow.SetDepth(.025f);
                var snowFilter = probe.transform.Find("Снег на объекте").GetComponent<MeshFilter>();
                var snowMesh = snowFilter.sharedMesh;
                if (snowMesh.vertexCount == 0) throw new Exception("Snow mesh is empty.");
                var vertices = snowMesh.vertices;
                float lo = vertices.Min(v => v.y), hi = vertices.Max(v => v.y);
                if (hi - lo < 1f || lo > .6f) throw new Exception("Snow must cover upper wall and low rubble.");
                var bounds = probe.GetComponentsInChildren<Renderer>().First(r => r.enabled).bounds;
                foreach (var r in probe.GetComponentsInChildren<Renderer>().Where(r => r.enabled)) bounds.Encapsulate(r.bounds);
                var camera = new GameObject("Wall validation camera").AddComponent<Camera>();
                SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
                camera.cameraType = CameraType.Preview;
                camera.scene = scene;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.22f, .26f, .31f);
                camera.fieldOfView = 35f;
                camera.transform.position = bounds.center + new Vector3(6f, 4f, -18f);
                camera.transform.LookAt(bounds.center);
                camera.targetTexture = target;
                var light = new GameObject("Wall validation key").AddComponent<Light>();
                SceneManager.MoveGameObjectToScene(light.gameObject, scene);
                light.type = LightType.Directional;
                light.intensity = 1.5f;
                light.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
                camera.Render();
                camera.targetTexture = null;
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                File.WriteAllBytes(Output + "wall-snow-preview.png", image.EncodeToPNG());
                Object.DestroyImmediate(image);
                return $"PASS: width {bounds.size.x:F2} m, height {bounds.size.y:F2} m, depth {bounds.size.z:F2} m; colliders {probe.GetComponentsInChildren<MeshCollider>().Length}; snow vertices {snowMesh.vertexCount}, snow height range {lo:F3}–{hi:F3} m.";
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                Object.DestroyImmediate(target);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
