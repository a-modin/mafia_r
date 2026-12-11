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
    public static class SceneRecoveryTools
    {
        const string Output = "Artifacts/SceneRecovery_2026-12-11/";
        const string Backup = "Artifacts/StreetLampImpact/before-parking-spawn.unity";
        static double inspectAfter;
        [Serializable] class SavedItem { public string original; public Vector3 position; public float yaw; }
        [Serializable] class SavedLayout { public SavedItem[] items; }
        static SceneRecoveryTools() => EditorApplication.update += Poll;
        static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (File.Exists(Output + "restore.request"))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
                File.Delete(Output + "restore.request");
                try { Restore(); }
                catch (Exception e) { File.WriteAllText(Output + "restore-result.txt", e.ToString()); Debug.LogException(e); }
            }
            if (File.Exists(Output + "runtime.request") && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.Delete(Output + "runtime.request");
                EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
                SessionState.SetBool("SceneRecoveryRuntime", true);
                EditorApplication.isPlaying = true;
            }
            if (!SessionState.GetBool("SceneRecoveryRuntime", false) || !EditorApplication.isPlaying) return;
            if (inspectAfter == 0) { inspectAfter = EditorApplication.timeSinceStartup + 6; return; }
            if (EditorApplication.timeSinceStartup < inspectAfter) return;
            SessionState.SetBool("SceneRecoveryRuntime", false);
            inspectAfter = 0;
            try { InspectRuntime(); }
            catch (Exception e) { File.WriteAllText(Output + "runtime-result.txt", e.ToString()); Debug.LogException(e); }
        }
        static void Restore()
        {
            Directory.CreateDirectory(Output);
            var before = SceneManager.GetActiveScene();
            if (before.IsValid() && before.isLoaded)
                EditorSceneManager.SaveScene(before, Output + "visible-scene-before-restore.unity", true);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var file in Directory.GetFiles(Output + "original-settings", "*", SearchOption.AllDirectories))
            {
                string destination = file.Substring((Output + "original-settings/").Length);
                File.Copy(file, destination, true);
            }
            File.Copy(Backup, SceneModeSwitch.GamePath, true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var scene = EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            var roots = scene.GetRootGameObjects();
            var editor = roots.SelectMany(r => r.GetComponentsInChildren<CourtyardObjectEditor>(true)).First();
            var serialized = new SerializedObject(editor);
            void Bind(string field, string path)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab) throw new Exception("Missing prefab: " + path);
                serialized.FindProperty(field).objectReferenceValue = prefab;
            }
            Bind("substationPrefab", SubstationInstaller.PrefabPath);
            Bind("ruinedWallPrefab", RuinedBrickWallInstaller.PrefabPath);
            Bind("swingPrefab", "Assets/Driving/Models/PlaygroundSwing/PlaygroundSwing.prefab");
            Bind("kioskPrefab", "Assets/KioskModel/Refined/Продукты.prefab");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var layout = JsonUtility.FromJson<SavedLayout>(PlayerPrefs.GetString("DrivingPlayground.PlacedObjects.v1"));
            void Pose(GameObject instance, string id, Vector3 fallback)
            {
                var item = layout?.items?.FirstOrDefault(i => i.original == id);
                instance.transform.SetPositionAndRotation(item != null ? item.position : fallback,
                    Quaternion.Euler(0, item?.yaw ?? 0f, 0));
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
            }
            GameObject Add(string name, string path)
            {
                var existing = scene.GetRootGameObjects().FirstOrDefault(r => r.name == name);
                if (existing) return existing;
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), scene);
                instance.name = name;
                return instance;
            }
            Pose(Add("Transformer substation · house 12", SubstationInstaller.PrefabPath),
                "substation:house12", new Vector3(-20, .025f, 7));
            Pose(Add("Ruined brick wall · parking", RuinedBrickWallInstaller.PrefabPath),
                "wall:parking", new Vector3(-68.3f, .025f, -132.6f));
            var cube = scene.GetRootGameObjects().FirstOrDefault(r => r.name == "Burning cube · ruined wall");
            if (!cube)
            {
                cube = Object.Instantiate(scene.GetRootGameObjects().First(r => r.name == "Burning parking cube"));
                cube.name = "Burning cube · ruined wall";
                SceneManager.MoveGameObjectToScene(cube, scene);
            }
            Pose(cube, "firecube:Burning cube · ruined wall", new Vector3(-68.3f, .525f, -134.8f));
            var snow = roots.SelectMany(r => r.GetComponentsInChildren<DeformableSnow>(true)).First();
            snow.courtyardRoadSnow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Courtyard Road Snow.mat");
            snow.extendRoads = true;
            if (!snow.courtyardRoadSnow) throw new Exception("Road snow material missing");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            RestoreViewer();
            AssetDatabase.SaveAssets();
            var hero = roots.SelectMany(r => r.GetComponentsInChildren<VehicleInput>(true)).First().walker;
            if (!hero.animator || !hero.animator.isHuman || hero.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length == 0)
                throw new Exception("Imported hero was not restored");
            File.WriteAllText(Output + "restore-result.txt", "PASS: restored imported hero and road material from " + Backup +
                "; reconnected substation, ruined wall, kiosk and swing prefabs; restored missing original props at saved poses. PlayerPrefs layout preserved.\n");
            Selection.activeGameObject = hero.gameObject;
        }
        static void RestoreViewer()
        {
            var scene = EditorSceneManager.OpenScene(SceneModeSwitch.ViewerPath, OpenSceneMode.Additive);
            var viewer = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ModelViewer>(true)).First();
            var entries = viewer.entries.ToList();
            void Add(string label, string path)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var entry = entries.FirstOrDefault(e => e.prefab == prefab);
                if (entry == null) { entry = new ModelViewer.Entry(); entries.Add(entry); }
                entry.category = "Окружение"; entry.label = label; entry.prefab = prefab; entry.supportsPropSnow = true;
            }
            Add("Трансформаторная подстанция", SubstationInstaller.PrefabPath);
            Add("Разрушенная кирпичная стена", RuinedBrickWallInstaller.PrefabPath);
            Add("Ларёк Продукты", "Assets/KioskModel/Refined/Продукты.prefab");
            Add("Качели-лодочка", "Assets/Driving/Models/PlaygroundSwing/PlaygroundSwing.prefab");
            viewer.entries = entries.ToArray();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            EditorSceneManager.CloseScene(scene, true);
        }
        static void InspectRuntime()
        {
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            var hero = driver.walker;
            var snow = DeformableSnow.Active;
            var props = Object.FindObjectsByType<SubstationApron>(FindObjectsSortMode.None);
            int edits = CourtyardObjectEditor.LoadSavedGroundEdits().Count;
            bool imported = hero.animator && hero.animator.isHuman && hero.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length > 0;
            bool roads = snow && snow.CanEditTerrain && edits == 636;
            if (!imported || !roads || props.Length < 2) throw new Exception($"Runtime recovery failed: hero={imported}, roads={roads}, edits={edits}, substations={props.Length}");
            var report = new StringBuilder($"PASS\nImported hero: {hero.animator.name}\nRoad editor active; saved terrain edits: {edits}\nSubstations: {props.Length}\n");
            report.AppendLine("Kiosk: " + !!GameObject.Find("Продукты"));
            report.AppendLine("Original wall: " + !!GameObject.Find("Ruined brick wall · parking"));
            report.AppendLine("Footstep audio: " + !!hero.GetComponent<FootstepAudio>());
            File.WriteAllText(Output + "runtime-result.txt", report.ToString());
            ScreenCapture.CaptureScreenshot(Output + "restored-game.png");
        }
    }
}
