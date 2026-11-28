using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Driving.Editor
{
    internal static class GameViewDensity
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [InitializeOnLoadMethod]
        static void ApplyDefault()
        {
            if (!SessionState.GetBool("Driving.GameViewDensityInitialized", false))
                EditorApplication.delayCall += UseStandardDensity;
        }

        [MenuItem("Driving/Game View/Use standard pixel density")]
        static void UseStandardDensity()
        {
            var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            var view = EditorWindow.GetWindow(type, false, null, false);
            var size = type.GetProperty("targetRenderSize", Flags);
            var before = size.GetValue(view);
            type.GetProperty("selectedSizeIndex", Flags).SetValue(view, 0); // Free Aspect
            type.GetProperty("lowResolutionForAspectRatios", Flags).SetValue(view, true);
            view.Repaint();
            SessionState.SetBool("Driving.GameViewDensityInitialized", true);
            EditorApplication.delayCall += () => Debug.Log($"Game View standard density: {before} -> {size.GetValue(view)}");
        }
    }
}
