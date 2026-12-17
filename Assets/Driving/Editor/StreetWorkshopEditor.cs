using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class StreetWorkshopEditor
    {
        public const string Path = SceneModeSwitch.StreetWorkshopPath;
        const string Previous = "Driving.Streets.PreviousStartScene";

        static StreetWorkshopEditor()
        {
            if (UnityEngine.Application.isBatchMode) return;
            EditorSceneManager.activeSceneChangedInEditMode += (_, next) => Configure(next);
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode) Configure(SceneManager.GetActiveScene());
            };
            // The project's first-open callback sets the default start scene on its first delay.
            EditorApplication.delayCall += () => EditorApplication.delayCall += () => Configure(SceneManager.GetActiveScene());
        }

        [MenuItem("Driving/Streets/Open Street Workshop")]
        static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Configure(EditorSceneManager.OpenScene(Path));
        }

        static void Configure(Scene scene)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var current = EditorSceneManager.playModeStartScene;
            string saved = SessionState.GetString(Previous, "unset");
            if (scene.path == Path)
            {
                if (saved == "unset") SessionState.SetString(Previous, current ? AssetDatabase.GetAssetPath(current) : "");
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(Path);
            }
            else if (saved != "unset")
            {
                if (current && AssetDatabase.GetAssetPath(current) == Path)
                    EditorSceneManager.playModeStartScene = saved.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(saved);
                SessionState.EraseString(Previous);
            }
        }
    }
}
