using System;
using System.Collections.Generic;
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
    [CustomEditor(typeof(KhrushchevkaWorkshop))]
    internal sealed class KhrushchevkaWorkshopInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var settings = (KhrushchevkaWorkshop)target;
            if (!settings.placedInWorld)
            {
                var family = (KhrushchevkaWorkshop.Family)GUILayout.Toolbar((int)settings.CurrentFamily, KhrushchevkaWorkshop.Families);
                if (family != settings.CurrentFamily)
                {
                    Undo.RecordObject(settings, "Сменить тип дома");
                    settings.SwitchFamily(family);
                    serializedObject.Update();
                    EditorUtility.SetDirty(settings);
                    KhrushchevkaWorkshopEditor.Refresh(settings);
                    KhrushchevkaWorkshopEditor.FrameHouse(settings);
                }
            }
            if (settings.IsSchool)
            {
                EditorGUILayout.LabelField(settings.SchoolDescription);
                EditorGUILayout.IntSlider(serializedObject.FindProperty("schoolFloors"), KhrushchevkaWorkshop.SchoolMinFloors,
                    KhrushchevkaWorkshop.SchoolMaxFloors, new GUIContent("Этажей"));
                EditorGUILayout.IntSlider(serializedObject.FindProperty("schoolBays"), KhrushchevkaWorkshop.SchoolMin,
                    KhrushchevkaWorkshop.SchoolMax, new GUIContent("Окон в ряду"));
            }
            else if (settings.gazoprovod) EditorGUILayout.LabelField("Газопровод, 9к1 · I-515-178/9М");
            else
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("panelFacade"), new GUIContent("Панельная хрущёвка", "Выключено — кирпичная"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("flatRoof"), new GUIContent("Плоская крыша из рубероида", "Выключено — скатная металлическая"));
                var windowsAboveEntrance = serializedObject.FindProperty("tripleLandingWindows");
                windowsAboveEntrance.boolValue = EditorGUILayout.Popup("Окна над подъездами",
                    windowsAboveEntrance.boolValue ? 1 : 0, KhrushchevkaWorkshop.LandingWindowLabels) == 1;
                EditorGUILayout.IntSlider(serializedObject.FindProperty("entrances"), 3, 8, new GUIContent("Подъезды"));
                var pipeWear = serializedObject.FindProperty("downpipeWear");
                pipeWear.floatValue = EditorGUILayout.IntSlider("Износ водостоков (%)", Mathf.RoundToInt(pipeWear.floatValue * 100), 0, 100) / 100f;
            }
            EditorGUILayout.PropertyField(serializedObject.FindProperty("seed"), new GUIContent("Seed"));
            if (!settings.IsSchool) EditorGUILayout.Slider(serializedObject.FindProperty("glazing"), 0, 1, new GUIContent("Остекление балконов"));
            if (!settings.IsSchool) EditorGUILayout.Slider(serializedObject.FindProperty("grilles"), 0, 1, new GUIContent("Решётки на окнах"));
            EditorGUILayout.Slider(serializedObject.FindProperty("roofWear"), 0, 1, new GUIContent("Износ крыши"));
            EditorGUILayout.Slider(serializedObject.FindProperty("snowAmount"), 0, 1, new GUIContent("Снег"));
            if (!settings.IsSchool) EditorGUILayout.Slider(serializedObject.FindProperty("icicleAmount"), 0, 1, new GUIContent("Сосульки"));
            var wear = serializedObject.FindProperty("wear");
            wear.floatValue = EditorGUILayout.IntSlider("Износ фасада (%)", Mathf.RoundToInt(wear.floatValue * 100), 0, 100) / 100f;
            var lit = serializedObject.FindProperty("litWindows");
            lit.floatValue = EditorGUILayout.IntSlider("Свет в окнах (%)", Mathf.RoundToInt(lit.floatValue * 100), 0, 100) / 100f;
            EditorGUILayout.Slider(serializedObject.FindProperty("night"), 0, 1, new GUIContent("День / ночь"));
            if (serializedObject.ApplyModifiedProperties()) KhrushchevkaWorkshopEditor.Refresh(settings);

            var balconies = Mathf.RoundToInt(settings.BalconyCount * settings.glazing);
            var windows = Mathf.RoundToInt(settings.EligibleWindowCount * settings.grilles);
            if (!settings.IsSchool) EditorGUILayout.LabelField($"{(settings.gazoprovod ? 9 : 5)} этажей · Подъезды {settings.Sections} · Балконы {balconies}/{settings.BalconyCount} · Решётки {windows}/{settings.EligibleWindowCount}");
            if (GUILayout.Button("Новый вариант"))
            {
                Undo.RecordObject(settings, "Новый вариант дома");
                settings.seed = Guid.NewGuid().GetHashCode();
                EditorUtility.SetDirty(settings);
                KhrushchevkaWorkshopEditor.Refresh(settings);
            }
            if (GUILayout.Button("Навести камеру Scene на дом")) KhrushchevkaWorkshopEditor.FrameHouse(settings);
            if (settings.IsSchool && GUILayout.Button("Навести камеру Scene на крышу"))
                KhrushchevkaWorkshopEditor.FrameHouse(settings, true);
            if (GUILayout.Button("Сохранить prefab"))
                KhrushchevkaWorkshopEditor.Export(settings);
        }
    }

    [InitializeOnLoad]
    public static class KhrushchevkaWorkshopEditor
    {
        public const string ScenePath = SceneModeSwitch.WorkshopPath;
        const HideFlags PreviewFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
        static readonly Dictionary<int, GameObject> previews = new();
        static readonly Dictionary<int, WorkshopMaterials> previewPalettes = new();

        static KhrushchevkaWorkshopEditor()
        {
            EditorSceneManager.sceneOpened += (scene, _) => RefreshScene(scene);
            EditorSceneManager.sceneClosing += (scene, _) =>
            {
                foreach (var key in previews.Where(p => !p.Value || p.Value.scene == scene).Select(p => p.Key).ToArray())
                    Clear(key);
            };
            EditorSceneManager.activeSceneChangedInEditMode += (_, scene) => RefreshScene(scene);
            AssemblyReloadEvents.beforeAssemblyReload += ClearAll;
            Undo.undoRedoPerformed += () => RefreshScene(SceneManager.GetActiveScene());
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.ExitingEditMode) ClearAll();
                if (change == PlayModeStateChange.EnteredEditMode) RefreshLoadedScenes();
            };
            EditorApplication.delayCall += RefreshLoadedScenes;
        }

        [MenuItem("Driving/Buildings/Open Khrushchevka Workshop")]
        public static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = File.Exists(ScenePath) ? EditorSceneManager.OpenScene(ScenePath) : CreateScene();
            var settings = FindSettings(scene);
            Selection.activeGameObject = settings.gameObject;
            FrameHouse(settings);
        }

        static KhrushchevkaWorkshop FindSettings(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || (scene.path != ScenePath && scene.path != SceneModeSwitch.GamePath)) return null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var settings = root.GetComponentInChildren<KhrushchevkaWorkshop>(true);
                if (settings) return settings;
            }
            return null;
        }

        static void RefreshLoadedScenes()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                RefreshScene(SceneManager.GetSceneAt(i));
        }

        static void RefreshScene(Scene scene)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!scene.isLoaded || (scene.path != ScenePath && scene.path != SceneModeSwitch.GamePath)) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var settings in root.GetComponentsInChildren<KhrushchevkaWorkshop>(true))
                    Refresh(settings);
        }

        internal static void Refresh(KhrushchevkaWorkshop settings)
        {
            var scene = settings.gameObject.scene;
            if (!settings.placedInWorld && scene.path != ScenePath) return;
            if (Application.isPlaying)
            {
                settings.RefreshRuntime();
                return;
            }
            Clear(settings.GetInstanceID());
            if (!settings.placedInWorld) settings.ResizeWalkway();
            var materials = PreviewMaterials(settings);
            var preview = new KhrushchevkaWorkshopModel(settings, materials).Build();
            previewPalettes[settings.GetInstanceID()] = materials;
            SceneManager.MoveGameObjectToScene(preview, scene);
            preview.transform.SetParent(settings.transform, false);
            foreach (var child in preview.GetComponentsInChildren<Transform>())
            {
                child.gameObject.hideFlags = PreviewFlags | HideFlags.NotEditable;
                if (child.TryGetComponent(out MeshFilter mesh) && !child.GetComponentInParent<BenchMetalWear>())
                    mesh.sharedMesh.hideFlags = PreviewFlags;
            }
            previews[settings.GetInstanceID()] = preview;
            if (!settings.placedInWorld) KhrushchevkaWorkshop.SetLighting(scene, settings.night);
            SceneView.RepaintAll();
        }

        static void Clear(int handle)
        {
            if (previews.Remove(handle, out var preview)) KhrushchevkaWorkshopModel.DestroyPreview(preview);
            if (previewPalettes.Remove(handle, out var palette))
                foreach (var material in palette.PreviewInstances()) Object.DestroyImmediate(material);
        }

        static void ClearAll()
        {
            foreach (int handle in previews.Keys.ToArray()) Clear(handle);
        }

        static WorkshopMaterials PreviewMaterials(KhrushchevkaWorkshop settings)
        {
            var palette = settings.palette?.windowGlass ? settings.palette : WorkshopMaterialAssets.Load();
            return palette.CreatePreview(settings.wear, settings.night, settings.roofWear, settings.snowAmount, settings.icicleAmount, settings.downpipeWear, settings.houseNumber);
        }

        internal static void FrameHouse(KhrushchevkaWorkshop settings, bool roof = false)
        {
            var target = settings.transform.TransformPoint(0, roof ? settings.SchoolRoofY + .7f : settings.ViewHeight, 0);
            var angles = roof ? Quaternion.Euler(43, 16, 0) : Quaternion.LookRotation(new Vector3(.40f, -.14f, 1));
            float size = settings.IsSchool ? Mathf.Max(settings.HouseLength * .5f, roof ? 6 : settings.ViewHeight) + 4 :
                settings.gazoprovod ? 38f : 29f;
            SceneView.lastActiveSceneView?.LookAt(target, settings.transform.rotation * angles, size, false, true);
        }

        internal static void Export(KhrushchevkaWorkshop settings)
        {
            var path = EditorUtility.SaveFilePanelInProject("Сохранить вариант", settings.IsSchool ? $"School {settings.seed}" : settings.gazoprovod ? $"Gazoprovod 9k1 {settings.seed}" : $"{(settings.panelFacade ? "Panel" : "Brick")} Khrushchevka {settings.seed}",
                "prefab", "Выбери место для нового prefab.");
            if (!string.IsNullOrEmpty(path)) SavePrefab(settings, AssetDatabase.GenerateUniqueAssetPath(path));
        }

        static void SavePrefab(KhrushchevkaWorkshop settings, string prefabPath)
        {
            var materials = PreviewMaterials(settings);
            var root = new KhrushchevkaWorkshopModel(settings, materials).Build();
            var meshPath = AssetDatabase.GenerateUniqueAssetPath(Path.ChangeExtension(prefabPath, ".asset"));
            try
            {
                var meshes = root.GetComponentsInChildren<MeshFilter>().Select(filter => filter.sharedMesh).ToArray();
                AssetDatabase.CreateAsset(meshes[0], meshPath);
                foreach (var mesh in meshes.Skip(1)) AssetDatabase.AddObjectToAsset(mesh, meshPath);
                foreach (var material in root.GetComponentsInChildren<MeshRenderer>()
                    .Select(renderer => renderer.sharedMaterial).Distinct()
                    .Where(material => (material.hideFlags & HideFlags.DontSaveInEditor) != 0))
                {
                    material.hideFlags = HideFlags.None;
                    AssetDatabase.AddObjectToAsset(material, meshPath);
                }
                if (!PrefabUtility.SaveAsPrefabAsset(root, prefabPath)) throw new InvalidOperationException("Prefab could not be saved.");
                AssetDatabase.SaveAssets();
            }
            catch
            {
                AssetDatabase.DeleteAsset(prefabPath);
                AssetDatabase.DeleteAsset(meshPath);
                throw;
            }
            finally
            {
                Object.DestroyImmediate(root);
                foreach (var material in materials.PreviewInstances())
                    if (material && !AssetDatabase.Contains(material)) Object.DestroyImmediate(material);
            }
        }

        static Scene CreateScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var controls = new GameObject("Настройки хрущёвки").AddComponent<KhrushchevkaWorkshop>();
            var camera = new GameObject("Камера двора", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.fieldOfView = 40;
            camera.transform.position = new Vector3(-31, 9.3f, -49);
            camera.transform.LookAt(new Vector3(0, 7.3f, 0));

            var sun = new GameObject("Свет предпросмотра", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(35, -34, 0);
            KhrushchevkaWorkshop.SetLighting(scene, controls.night);

            var palette = WorkshopMaterialAssets.Load();
            controls.palette = palette;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Площадка предпросмотра";
            ground.transform.localPosition = new Vector3(0, -.18f, 0);
            ground.transform.localScale = new Vector3(145, .36f, 145);
            ground.GetComponent<MeshRenderer>().sharedMaterial = palette.ground;
            var walkway = GameObject.CreatePrimitive(PrimitiveType.Cube);
            walkway.name = "Дорожка перед подъездами";
            walkway.transform.localPosition = new Vector3(0, -.07f, -8.15f);
            walkway.transform.localScale = new Vector3(49, .18f, 2.8f);
            walkway.GetComponent<MeshRenderer>().sharedMaterial = palette.concrete;
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Workshop scene could not be saved.");
            Refresh(controls);
            return scene;
        }

        public static void BakeRuntimePalette()
        {
            if (!File.Exists(ScenePath)) CreateScene();
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var settings = FindSettings(scene);
            Require(settings, "Missing workshop controls.");
            settings.palette = WorkshopMaterialAssets.Load();
            var camera = scene.GetRootGameObjects().Select(root => root.GetComponent<Camera>()).First(value => value);
            if (!camera.TryGetComponent<AudioListener>(out _)) camera.gameObject.AddComponent<AudioListener>();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the runtime palette.");
        }

        public static void GenerateAndVerify()
        {
            if (!File.Exists(ScenePath)) CreateScene();
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var settings = FindSettings(scene);
            Require(settings, "Missing saved workshop controls.");
            Require(previews.TryGetValue(settings.GetInstanceID(), out var initial) && initial,
                "Opening the scene must automatically generate the preview.");
            var glass = initial.GetComponentsInChildren<MeshRenderer>()
                .Where(renderer => renderer.sharedMaterial.renderQueue == (int)RenderQueue.Transparent).ToArray();
            Require(glass.Length == Mathf.RoundToInt(settings.glazing * settings.BalconyCount), "Unexpected glazed balcony count.");
            var windows = initial.GetComponentsInChildren<MeshRenderer>()
                .Single(renderer => renderer.sharedMaterial == previewPalettes[settings.GetInstanceID()].windowGlass);
            Require(!ShaderUtil.ShaderHasError(windows.sharedMaterial.shader) &&
                windows.GetComponent<MeshFilter>().sharedMesh.vertexCount > 117 * 3 * 4 &&
                windows.sharedMaterial.renderQueue < glass[0].sharedMaterial.renderQueue,
                "Each apartment and stair window needs separate reflective panes behind balcony glass.");
            var roof = initial.GetComponentsInChildren<MeshRenderer>()
                .Single(renderer => renderer.sharedMaterial == previewPalettes[settings.GetInstanceID()].roof).sharedMaterial;
            Require(roof.mainTexture && roof.GetTexture("_BumpMap") && roof.GetTexture("_MetallicGlossMap") && roof.HasProperty("_Wear") && !ShaderUtil.ShaderHasError(roof.shader),
                "Zinc roof needs color, normals and a metallic/smoothness map.");
            Require(initial.GetComponentsInChildren<Light>(true).Count(light => !light.enabled) == settings.Sections,
                "All entrance lights should be off by day.");
            var brick = initial.GetComponentsInChildren<MeshRenderer>()
                .Single(renderer => renderer.name == "Силикатный кирпич").sharedMaterial;
            Require(brick.mainTexture && brick.GetTexture("_BumpMap") && brick.HasProperty("_Wear") && !ShaderUtil.ShaderHasError(brick.shader),
                "Brick must have both color and relief textures.");
            Require(glass.All(renderer => !renderer.sharedMaterial.IsKeywordEnabled("_EMISSION") &&
                renderer.sharedMaterial.color.a < 1f), "Exterior glass must be transparent and non-emissive.");
            var initialGlazing = glass.Select(renderer => renderer.name).ToArray();
            var grille = initial.GetComponentsInChildren<MeshFilter>().Single(filter => filter.name == "Решётки первого этажа");
            Require(grille.sharedMesh.vertexCount == Mathf.RoundToInt(settings.EligibleWindowCount * settings.grilles) * 16 * 24, "Unexpected grille count.");
            var doors = initial.GetComponentsInChildren<EntranceDoor>();
            Require(doors.Length == settings.Sections && doors.Count(door =>
                Quaternion.Angle(door.transform.localRotation, Quaternion.identity) > 1f) ==
                Mathf.RoundToInt(settings.Sections * .2f), "Unexpected entrance door count or initial angle.");
            float initialLitWindows = settings.litWindows;
            foreach (float fraction in new[] { 0f, initialLitWindows, .5f, 1f })
            {
                settings.litWindows = fraction;
                Refresh(settings);
                var tones = previewPalettes[settings.GetInstanceID()].roomLights;
                var litBays = previews[settings.GetInstanceID()].GetComponentsInChildren<MeshRenderer>()
                    .Where(renderer => tones.Contains(renderer.sharedMaterial))
                    .SelectMany(renderer => renderer.GetComponent<MeshFilter>().sharedMesh.vertices
                        .Select(v => v + renderer.transform.localPosition))
                    .Select(v => (Mathf.Abs(v.z) < 4 ? (v.x < 0 ? -2 : 40) : Mathf.FloorToInt((v.x + settings.HouseLength / 2) / 3.5f),
                        Mathf.FloorToInt((v.y - .91f) / 2.75f), Mathf.Sign(v.z))).Distinct().Count();
                Require(litBays == Mathf.RoundToInt(fraction * settings.ApartmentWindowCount), "Unexpected number of illuminated apartment openings.");
            }
            settings.litWindows = initialLitWindows;
            int originalSections = settings.Sections;
            for (int sections = 3; sections <= 8; sections++)
            {
                settings.entrances = sections;
                Refresh(settings);
                var house = previews[settings.GetInstanceID()];
                Require(house.GetComponentsInChildren<EntranceLamp>().Length == sections &&
                    house.GetComponent<BoxCollider>().size.x == settings.HouseLength, "Section count and footprint must match.");
                var clearPanes = house.GetComponentsInChildren<MeshRenderer>().Single(r =>
                    r.sharedMaterial == previewPalettes[settings.GetInstanceID()].windowGlass);
                var ends = clearPanes.GetComponent<MeshFilter>().sharedMesh.vertices
                    .Select(v => v + clearPanes.transform.localPosition).Where(v => Mathf.Abs(v.z) < 4f)
                    .Select(v => (Mathf.Sign(v.x), Mathf.Sign(v.z), Mathf.FloorToInt((v.y - .91f) / 2.75f))).Distinct();
                Require(ends.Count() == 20, "Expected two glazed openings per floor on both ends.");
                if (sections == 8 && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                    Capture(scene, "/tmp/khr-workshop/eight-entrances.png", new Vector3(-40,30,-104), new Vector3(0,7,0));
            }
            settings.entrances = originalSections;
            Refresh(settings);
            int initialSeed = settings.seed;
            var firstOffset = previewPalettes[settings.GetInstanceID()].roof.GetVector("_WeatherOffset");
            settings.seed++;
            Refresh(settings);
            Require(!previews[settings.GetInstanceID()].GetComponentsInChildren<MeshRenderer>()
                .Where(renderer => renderer.sharedMaterial.renderQueue == (int)RenderQueue.Transparent)
                .Select(renderer => renderer.name).SequenceEqual(initialGlazing), "A new seed must move the glazing.");
            var nextPalette = previewPalettes[settings.GetInstanceID()];
            Require(nextPalette.roof.GetVector("_WeatherOffset") != firstOffset &&
                nextPalette.roofPatch.GetVector("_WeatherOffset") == nextPalette.roof.GetVector("_WeatherOffset"),
                "Roof weathering should vary by house and match the flashing.");
            settings.seed = initialSeed;
            settings.glazing = 0;
            settings.grilles = 0;
            Refresh(settings);
            Require(!previews[settings.GetInstanceID()].GetComponentsInChildren<MeshRenderer>()
                .Any(renderer => renderer.sharedMaterial.renderQueue == (int)RenderQueue.Transparent ||
                    renderer.name == "Решётки первого этажа"), "Zero percentages must remove optional details.");
            var parapetVertices = previews[settings.GetInstanceID()].GetComponentsInChildren<MeshFilter>()
                .Where(filter => filter.name == KhrushchevkaWorkshopModel.BalconyPanelsGroup)
                .Sum(filter => filter.sharedMesh.vertexCount);
            Require(parapetVertices == settings.BalconyCount * 3 * 24,
                "Every open balcony must retain solid panels across its front and both sides.");
            settings.glazing = .25f;
            settings.grilles = .9f;
            settings.night = 1;
            Refresh(settings);
            Require(previews[settings.GetInstanceID()].GetComponentsInChildren<MeshRenderer>()
                .Select(renderer => renderer.sharedMaterial).Distinct()
                .Count(material => material.IsKeywordEnabled("_EMISSION") &&
                    material.GetColor("_EmissionColor").maxColorComponent > 0) > 4,
                "Only the apartment windows and entrance light fixtures should emit.");
            Require(previews[settings.GetInstanceID()].GetComponentsInChildren<Light>(true)
                .Count(light => light.enabled && light.intensity > 0f && light.type == LightType.Spot &&
                    Vector3.Angle(light.transform.forward, Vector3.down) + light.spotAngle * .5f < 90f) == settings.Sections,
                "Each entrance should have one dim light at night.");
            const string testPrefab = "Assets/Driving/Scenes/Workshop verification.prefab";
            string prefabPath = AssetDatabase.GenerateUniqueAssetPath(testPrefab);
            string meshPath = AssetDatabase.GenerateUniqueAssetPath(Path.ChangeExtension(prefabPath, ".asset"));
            try
            {
                SavePrefab(settings, prefabPath);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                Require(prefab && prefab.GetComponentsInChildren<MeshFilter>()
                    .All(filter => AssetDatabase.Contains(filter.sharedMesh)), "Export must hold durable mesh references.");
                Require(prefab.GetComponentsInChildren<MeshRenderer>()
                    .Any(renderer => renderer.sharedMaterial.IsKeywordEnabled("_EMISSION") &&
                        AssetDatabase.Contains(renderer.sharedMaterial)), "Export must hold the selected lighting material.");
            }
            finally
            {
                AssetDatabase.DeleteAsset(prefabPath);
                AssetDatabase.DeleteAsset(meshPath);
            }
            settings.night = 0;
            Refresh(settings);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                Capture(scene, "/tmp/khr-workshop/day.png");
                Capture(scene, "/tmp/khr-workshop/rear-balconies.png",
                    new Vector3(23, 13, 44), new Vector3(0, 7, 0));
                Capture(scene, "/tmp/khr-workshop/facade-detail.png",
                    new Vector3(-16f, 3.7f, -14f), new Vector3(-15.3f, 3.2f, -5.5f));
                Capture(scene, "/tmp/khr-workshop/balconies.png",
                    new Vector3(-21f, 9f, -19f), new Vector3(-11.6f, 8.1f, -6.21f));
                Capture(scene, "/tmp/khr-workshop/windows-day.png",
                    new Vector3(4f, 7.5f, -21f), new Vector3(4f, 7.5f, 0f));
                Capture(scene, "/tmp/khr-workshop/entrance-day.png",
                    new Vector3(-17.8f, 4.1f, -12f), new Vector3(-15.75f, 1.85f, -5.9f));
                Capture(scene, "/tmp/khr-workshop/roof-wear.png",
                    new Vector3(-11.7f, 18.7f, -8.1f), new Vector3(-10.7f, 15f, -2f));
                var palette = previewPalettes[settings.GetInstanceID()];
                foreach (int wearPercent in new[] { 0, 60, 100 })
                {
                    palette.Apply(wearPercent / 100f, settings.night, settings.roofWear);
                    Capture(scene, $"/tmp/khr-workshop/facade-{wearPercent}.png",
                        new Vector3(-12, 7, -25), new Vector3(-9, 7, 0));
                }
                foreach (int percent in new[] { 0, 100 })
                {
                    palette.Apply(settings.wear, settings.night, percent / 100f);
                    Capture(scene, $"/tmp/khr-workshop/roof-wear-{percent}.png",
                        new Vector3(-11.7f, 18.7f, -8.1f), new Vector3(-10.7f, 15f, -2f));
                }
                Capture(scene, "/tmp/khr-workshop/roof-overhead-100.png",
                    new Vector3(-4f, 48f, -9f), new Vector3(0f, 14f, 0f));
                palette.Apply(settings.wear, settings.night, settings.roofWear);
                Capture(scene, "/tmp/khr-workshop/roof-overhead.png",
                    new Vector3(-4f, 48f, -9f), new Vector3(0f, 14f, 0f));
                Capture(scene, "/tmp/khr-workshop/roof.png",
                    new Vector3(-32f, 25f, -37f), new Vector3(0f, 13.7f, 0f));
                settings.night = 1;
                Refresh(settings);
                Capture(scene, "/tmp/khr-workshop/windows-night.png",
                    new Vector3(4f, 7.5f, -21f), new Vector3(4f, 7.5f, 0f));
                Capture(scene, "/tmp/khr-workshop/night.png");
                Capture(scene, "/tmp/khr-workshop/entrance-night.png",
                    new Vector3(-17f, 2.9f, -13f), new Vector3(-15.75f, 2.05f, -5.9f));
                foreach (var lamp in previews[settings.GetInstanceID()].GetComponentsInChildren<Light>()) lamp.enabled = false;
                Capture(scene, "/tmp/khr-workshop/entrance-night-off.png",
                    new Vector3(-17f, 2.9f, -13f), new Vector3(-15.75f, 2.05f, -5.9f));
                settings.night = 0;
                Refresh(settings);
            }
            Debug.Log("WORKSHOP PASS: fixed entrances, seeded selections, slider boundaries, separate exterior glazing, apartment emission, persistent prefab export.");
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static void Capture(Scene scene, string path, Vector3? position = null, Vector3? lookAt = null)
        {
            var camera = scene.GetRootGameObjects().Select(root => root.GetComponent<Camera>()).First(value => value);
            var originalPosition = camera.transform.position;
            var originalRotation = camera.transform.rotation;
            var target = new RenderTexture(1440, 900, 24) { antiAliasing = 4 };
            var previous = RenderTexture.active;
            var output = new Texture2D(1440, 900, TextureFormat.RGB24, false);
            try
            {
                if (position.HasValue) camera.transform.position = position.Value;
                if (lookAt.HasValue) camera.transform.LookAt(lookAt.Value);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                output.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                output.Apply();
                File.WriteAllBytes(path, output.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                camera.transform.SetPositionAndRotation(originalPosition, originalRotation);
                RenderTexture.active = previous;
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(output);
            }
        }
    }
}
