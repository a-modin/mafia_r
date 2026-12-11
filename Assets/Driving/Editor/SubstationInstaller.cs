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
    /// <summary>Additive import and validation; never rebuilds the driving scene.</summary>
    [InitializeOnLoad]
    public static class SubstationInstaller
    {
        const string Folder = "Assets/Driving/Models/Substation/";
        const string Output = "Artifacts/Substation/";
        public const string PrefabPath = Folder + "Courtyard Substation.prefab";
        const string SceneObject = "Transformer substation · house 12";
        static double runtimeAfter;
        static SubstationInstaller() => EditorApplication.update += Poll;

        static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (SessionState.GetBool("SubstationRuntimeCheck", false) && EditorApplication.isPlaying)
            {
                if (runtimeAfter == 0) { runtimeAfter = EditorApplication.timeSinceStartup + 5; return; }
                if (EditorApplication.timeSinceStartup < runtimeAfter) return;
                try { ValidateRuntime(); }
                catch (Exception e) { File.WriteAllText(Output + "runtime-result.txt", e.ToString()); Debug.LogException(e); }
                finally
                {
                    SessionState.SetBool("SubstationRuntimeCheck", false);
                    runtimeAfter = 0;
                    EditorApplication.isPlaying = false;
                }
                return;
            }
            if (File.Exists(Output + "validate.request") && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.Delete(Output + "validate.request");
                var scene = SceneManager.GetSceneByPath(DrivingSceneBuilder.ScenePath);
                if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                SessionState.SetBool("SubstationRuntimeCheck", true);
                EditorApplication.isPlaying = true;
                return;
            }
            if (!File.Exists(Output + "install.request")) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
            File.Delete(Output + "install.request");
            try { Install(); }
            catch (Exception e) { File.WriteAllText(Output + "unity-result.txt", e.ToString()); Debug.LogException(e); }
        }

        [MenuItem("Driving/Environment/Install refined substation")]
        public static void Install()
        {
            Directory.CreateDirectory(Output);
            var source = Folder + "Substation.fbx";
            AssetDatabase.ImportAsset(source, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(source);
            if (!importer) throw new Exception("Refined substation FBX missing.");
            importer.isReadable = true;
            importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.generateSecondaryUV = true;
            importer.SaveAndReimport();
            var material = PrepareMaterial();
            var root = new GameObject("Courtyard Substation");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(source), root.transform);
                // FBX handedness conversion puts Blender's -Y front at Unity +Z.
                model.transform.localRotation = Quaternion.Euler(0, 180, 0);
                PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
                var roof = model.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "SnowSurface");
                roof.GetComponent<Renderer>().enabled = false;
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                    r.sharedMaterial = material;
                var body = model.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Substation");
                if (body.sharedMesh.uv.Length == 0 || body.sharedMesh.uv.Max(v => v.x) - body.sharedMesh.uv.Min(v => v.x) < .8f)
                    throw new Exception("Baked atlas must be the primary UV channel.");
                var bounds = body.GetComponent<Renderer>().bounds;
                if (Mathf.Abs(bounds.size.x - 6.265f) > .08f || Mathf.Abs(bounds.size.y - 2.972f) > .08f || Mathf.Abs(bounds.size.z - 4.298f) > .08f)
                    throw new Exception("FBX scale/axis conversion failed: " + bounds);
                if (Mathf.Abs(bounds.min.y) > .02f) throw new Exception("Model pivot is not at ground level.");
                var collider = root.AddComponent<BoxCollider>();
                collider.center = new Vector3(0, 1.485f, -.03f);
                collider.size = new Vector3(6.265f, 2.97f, 4.30f);
                var snow = root.AddComponent<CourtyardPropSnow>();
                var settings = new SerializedObject(snow);
                settings.FindProperty("accumulationSurface").objectReferenceValue = roof;
                settings.FindProperty("automaticSnow").boolValue = true;
                settings.FindProperty("automaticMaxDepth").floatValue = .12f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                AddApron(root);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var scene = SceneManager.GetSceneByPath(DrivingSceneBuilder.ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath, OpenSceneMode.Additive);
            var roots = scene.GetRootGameObjects();
            var placed = roots.FirstOrDefault(o => o.name == SceneObject);
            if (!placed)
            {
                var house = roots.SelectMany(r => r.GetComponentsInChildren<KhrushchevkaWorkshop>(true))
                    .First(h => h.houseNumber == 12);
                placed = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                placed.name = SceneObject;
                placed.transform.position = house.transform.TransformPoint(-house.HouseLength / 2 - 9, .025f, 0);
                placed.transform.rotation = house.transform.rotation;
                PrefabUtility.RecordPrefabInstancePropertyModifications(placed);
                PrefabUtility.RecordPrefabInstancePropertyModifications(placed.transform);
            }
            var editor = roots.SelectMany(r => r.GetComponentsInChildren<CourtyardObjectEditor>(true)).FirstOrDefault();
            if (editor)
            {
                var settings = new SerializedObject(editor);
                settings.FindProperty("substationPrefab").objectReferenceValue = prefab;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AddToViewer(prefab);
            AssetDatabase.SaveAssets();
            ValidatePreview(prefab);
            File.WriteAllText(Output + "unity-result.txt", $"PASS\nPrefab: {PrefabPath}\nPosition: {placed.transform.position}; rotation: {placed.transform.eulerAngles}\nAtlas: 2048; material: Standard PBR; normal and metallic/smoothness maps assigned.\nCollider: one static box; snow source: dedicated subdivided roof; automatic depth: 0–0.12 m.\nDriving scene and model catalog updated additively.\n");
            Selection.activeGameObject = placed;
            Debug.Log("Refined courtyard substation installed and preview checks passed.");
        }

        internal static void AddApron(GameObject root)
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "Бетонная площадка перед дверями";
            slab.transform.SetParent(root.transform, false);
            slab.transform.localScale = new Vector3(6.15f, .16f, 1.8f);
            slab.transform.localPosition = new Vector3(0f, .07f, -2.92f);
            slab.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Driving/Models/KhrushchevkaWorkshop/Бетон ступеней.mat");
            slab.AddComponent<SubstationApron>();
        }

        static Material PrepareMaterial()
        {
            foreach (var suffix in new[] { "BaseColor", "Normal", "MetallicSmoothness" })
            {
                var path = Folder + "Textures/TP_" + suffix + ".png";
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                ti.textureType = suffix == "Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = suffix == "BaseColor";
                ti.maxTextureSize = 2048;
                ti.mipmapEnabled = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.anisoLevel = 4;
                ti.SaveAndReimport();
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Aged Substation.mat");
            if (!material)
            {
                material = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(material, Folder + "Aged Substation.mat");
            }
            if (ShaderUtil.ShaderHasError(material.shader)) throw new Exception("Material shader has errors.");
            material.color = Color.white;
            material.mainTexture = Texture("BaseColor");
            material.SetTexture("_BumpMap", Texture("Normal"));
            material.SetFloat("_BumpScale", .7f);
            material.SetTexture("_MetallicGlossMap", Texture("MetallicSmoothness"));
            material.SetFloat("_GlossMapScale", 1);
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_METALLICGLOSSMAP");
            EditorUtility.SetDirty(material);
            return material;
        }
        static Texture2D Texture(string suffix) => AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Textures/TP_" + suffix + ".png");

        static void AddToViewer(GameObject prefab)
        {
            const string path = "Assets/Driving/Scenes/ModelViewer.unity";
            var scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            var viewer = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ModelViewer>(true)).First();
            var entries = viewer.entries.ToList();
            var entry = entries.FirstOrDefault(e => e.prefab == prefab);
            if (entry == null) { entry = new ModelViewer.Entry(); entries.Add(entry); }
            entry.category = "Окружение"; entry.label = "Трансформаторная подстанция";
            entry.prefab = prefab; entry.supportsPropSnow = true;
            viewer.entries = entries.ToArray();
            EditorUtility.SetDirty(viewer);
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }

        static void ValidatePreview(GameObject prefab)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                var snow = instance.GetComponent<CourtyardPropSnow>();
                snow.SetDepth(0);
                var cover = instance.transform.Find("Снег на объекте").GetComponent<MeshRenderer>();
                if (cover.enabled) throw new Exception("Snow remains visible at zero coverage.");
                Capture(instance, scene, "unity-dry.png", new Vector3(8, 5, -11));
                Capture(instance, scene, "unity-rear.png", new Vector3(-8, 5, 11));
                snow.SetDepth(.12f);
                if (!cover.enabled) throw new Exception("Full snow is hidden.");
                var mesh = cover.GetComponent<MeshFilter>().sharedMesh;
                if (mesh.vertexCount < 100 || mesh.vertices.Min(v => v.y) < 2.94f)
                    throw new Exception("Snow extends below roof or has insufficient geometry.");
                Capture(instance, scene, "unity-snow.png", new Vector3(8, 5, -11));
                var body = instance.GetComponent<BoxCollider>();
                Physics.SyncTransforms();
                if (!body.Raycast(new Ray(new Vector3(0, 1.3f, -8), Vector3.forward), out _, 12))
                    throw new Exception("Front collider ray failed.");
                File.WriteAllText(Output + "preview-checks.txt", $"PASS: dry and snow previews rendered; zero/full snow toggles; roof-only snow, {mesh.vertexCount} vertices; front collision ray passes.\n");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static void Capture(GameObject instance, Scene scene, string file, Vector3 offset, bool contextual = false)
        {
            var camera = new GameObject("TP validation camera").AddComponent<Camera>();
            SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
            Light key = null;
            var previous = RenderTexture.active;
            var target = new RenderTexture(1400, 1000, 24);
            try
            {
                camera.scene = scene;
                camera.cameraType = CameraType.Preview;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.22f, .25f, .28f);
                camera.fieldOfView = contextual ? 48 : 35;
                camera.nearClipPlane = .1f;camera.farClipPlane = 200;
                camera.transform.position = instance.transform.TransformPoint(offset);
                camera.transform.LookAt(instance.transform.position + Vector3.up * (contextual ? 2.5f : 1.45f));
                if (!contextual)
                {
                    key = new GameObject("TP preview key").AddComponent<Light>();
                    SceneManager.MoveGameObjectToScene(key.gameObject, scene);
                    key.type = LightType.Directional;key.intensity = 1.2f;
                    key.transform.rotation = Quaternion.Euler(45, -35, 0);
                }
                camera.targetTexture = target;camera.Render();camera.targetTexture = null;
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);image.Apply();
                File.WriteAllBytes(Output + file, image.EncodeToPNG());Object.DestroyImmediate(image);
            }
            finally
            {
                RenderTexture.active = previous;target.Release();Object.DestroyImmediate(target);
                if (key) Object.DestroyImmediate(key.gameObject);
                Object.DestroyImmediate(camera.gameObject);
            }
        }

        static void ValidateRuntime()
        {
            var placed = GameObject.Find(SceneObject);
            if (!placed) throw new Exception("TP missing in running scene.");
            var weather = Object.FindFirstObjectByType<WorldAtmosphere>();
            if (!weather) throw new Exception("World atmosphere missing.");
            float previous = weather.HouseSnowAmount;
            float previousHour = weather.hour;
            try
            {
                weather.hour = 12;weather.ApplyLighting();
                weather.SetHouseSnowAmount(0);
                var cover = placed.transform.Find("Снег на объекте").GetComponent<MeshRenderer>();
                if (cover.enabled) throw new Exception("World slider does not clear roof snow.");
                weather.SetHouseSnowAmount(1);
                if (!cover.enabled || cover.GetComponent<MeshFilter>().sharedMesh.vertexCount < 100)
                    throw new Exception("World slider does not fill roof snow.");
                Capture(placed, placed.scene, "in-game-close.png", new Vector3(8, 5, -11), true);
                Capture(placed, placed.scene, "in-game-context.png", new Vector3(19, 21, -26), true);
                var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                if (!editor) throw new Exception("Object editor missing.");
                var field = typeof(CourtyardObjectEditor).GetField("byRoot", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var tracked = (System.Collections.IDictionary)field.GetValue(editor);
                if (!tracked.Contains(placed.transform)) throw new Exception("TP is not selectable in object editor.");
                File.WriteAllText(Output + "runtime-result.txt", "PASS: installed TP present in actual Play Mode; roof snow follows WorldAtmosphere 0/100%; object registered in courtyard editor; close/context screenshots captured.\n");
            }
            finally { weather.hour = previousHour;weather.ApplyLighting();weather.SetHouseSnowAmount(previous); }
        }
    }
}
