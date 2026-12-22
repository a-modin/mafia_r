using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving.Editor
{
    // Explicit recovery command. It never replaces a layout without a request.
    [InitializeOnLoad]
    public static class NewCourtyardRecovery
    {
        const string Folder = "Artifacts/SpawnRecovery/";
        const string Layout = "SavedLayouts/new-courtyard-recovered-2026-12-22.json";
        const string Pending = "Driving.NewCourtyardRecovery.Validate";
        static double inspectAt;

        static NewCourtyardRecovery() => EditorApplication.update += Poll;

        [MenuItem("Driving/Recovery/Restore recovered new courtyard")]
        public static void RequestRestore()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Folder + "restore-yard.request", Layout);
        }

        static void Poll()
        {
            if (CourtyardObjectEditor.YardKey != CourtyardObjectEditor.LiveYardKey || Application.isBatchMode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (File.Exists(Folder + "restore-yard.request"))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    EditorApplication.isPlaying = false;
                    return;
                }
                string path = File.ReadAllText(Folder + "restore-yard.request").Trim();
                File.Delete(Folder + "restore-yard.request");
                try
                {
                    string json = File.ReadAllText(path);
                    typeof(CourtyardObjectEditor).GetMethod("ReadYard",
                        BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { json });
                    if (PlayerPrefs.HasKey(CourtyardObjectEditor.YardKey))
                        File.WriteAllText(Folder + "new-courtyard-before-restore-" +
                            DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json", PlayerPrefs.GetString(CourtyardObjectEditor.YardKey));
                    var scene = SceneManager.GetActiveScene();
                    if (scene.isDirty && !string.IsNullOrEmpty(scene.path))
                        EditorSceneManager.SaveScene(scene, "Assets/_Recovery/Before-yard-recovery-" +
                            DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".unity", true);
                    PlayerPrefs.SetString(CourtyardObjectEditor.YardKey, json);
                    PlayerPrefs.Save();
                    EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.CourtyardPath);
                    EditorSceneManager.OpenScene(SceneModeSwitch.CourtyardPath);
                    SessionState.SetString(Pending + ".path", path);
                    SessionState.SetBool(Pending, true);
                    EditorApplication.isPlaying = true;
                }
                catch (Exception e)
                {
                    File.WriteAllText(Folder + "restore-yard-result.txt", e.ToString());
                    Debug.LogException(e);
                }
            }

            if (!SessionState.GetBool(Pending, false) || !EditorApplication.isPlaying) return;
            if (inspectAt == 0) { inspectAt = EditorApplication.timeSinceStartup + 8; return; }
            if (EditorApplication.timeSinceStartup < inspectAt) return;
            SessionState.SetBool(Pending, false);
            inspectAt = 0;
            var streets = UnityEngine.Object.FindFirstObjectByType<Streets.StreetWorkshop>();
            var driver = UnityEngine.Object.FindFirstObjectByType<VehicleInput>();
            int buses = UnityEngine.Object.FindObjectsByType<ArticulatedBus>(FindObjectsSortMode.None).Length;
            string restoredPath = SessionState.GetString(Pending + ".path", Layout);
            string result = $"scene={SceneManager.GetActiveScene().path}\nroads={streets?.plan.items.Count}\n" +
                $"buses={buses}\nplayer={driver?.walker.transform.position}\nlayout={restoredPath}\n";
            File.WriteAllText(Folder + "restore-yard-result.txt", result);
            Debug.Log("NEW_COURTYARD_RECOVERED " + result);
        }
    }
}
