using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Editor
{
    public static class CourtyardSceneView
    {
        static GameObject preview;

        [MenuItem("Driving/Inspect snowy road")]
        public static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath);
            var source = Object.FindFirstObjectByType<DeformableSnow>();
            // Preview in a separate editor-only scene so generated tiles cannot be saved in the game.
            var previewScene = EditorSceneManager.NewPreviewScene();
            preview = new GameObject("Snow preview");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(preview, previewScene);
            var snow = preview.AddComponent<DeformableSnow>();
            EditorUtility.CopySerialized(source, snow);
            snow.Initialize();
            var view = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
            // A preview scene is isolated from the normal Scene view. Move the transient root
            // into the active scene with save exclusion on every generated object.
            foreach (var t in preview.GetComponentsInChildren<Transform>(true))
                t.gameObject.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(preview, source.gameObject.scene);
            EditorSceneManager.ClosePreviewScene(previewScene);
            view.LookAtDirect(new Vector3(4.5f, 0, -48), Quaternion.Euler(64, 0, 0), 19);
            view.Focus();
            view.Repaint();
            EditorApplication.playModeStateChanged -= OnPlayChange;
            EditorApplication.playModeStateChanged += OnPlayChange;
            AssemblyReloadEvents.beforeAssemblyReload -= Clear;
            AssemblyReloadEvents.beforeAssemblyReload += Clear;
            Debug.Log("Courtyard snow ready in Scene view");
        }

        static void OnPlayChange(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) Clear();
        }

        static void Clear()
        {
            if (preview) Object.DestroyImmediate(preview);
        }
    }
}
