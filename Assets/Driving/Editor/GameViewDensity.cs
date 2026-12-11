using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Driving.Editor
{
    internal static class GameViewDensity
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static double nextCheck;

        [InitializeOnLoadMethod]
        static void ApplyDefault()
        {
            if (Application.isBatchMode) return;

            EditorApplication.delayCall += UseStandardDensity;
            // Floating Game Views and restored layouts can appear after initialization.
            EditorApplication.update += MaintainStandardDensity;

            // Play Mode may restore a separate maximized Game View layout.
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode)
                    EditorApplication.delayCall += UseStandardDensity;
            };
        }

        static void MaintainStandardDensity()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 1;
            UseStandardDensity();
        }

        [MenuItem("Driving/Game View/Use standard pixel density")]
        internal static void UseStandardDensity()
        {
            var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            var density = type?.GetProperty("lowResolutionForAspectRatios", Flags);
            var resize = type?.GetMethod("OnResized", Flags);
            var renderSize = type?.GetProperty("targetRenderSize", Flags);
            if (density == null || resize == null)
            {
                EditorApplication.update -= MaintainStandardDensity;
                Debug.LogWarning("Driving: Unity Game View density settings are unavailable.");
                return;
            }

            foreach (var window in Resources.FindObjectsOfTypeAll(type))
            {
                var view = (EditorWindow)window;
                if ((bool)density.GetValue(view)) continue;

                // Preserve the user's aspect ratio or recording resolution.
                density.SetValue(view, true);
                // The density setter updates zoom, but not the cached target size.
                resize.Invoke(view, null);
                view.Repaint();
                Debug.Log($"Driving: Game View standard pixel density, render size {renderSize?.GetValue(view)}.");
            }
        }
    }
}
