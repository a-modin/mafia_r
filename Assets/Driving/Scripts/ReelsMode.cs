using UnityEngine;

namespace Driving
{
    internal static class ReelsMode
    {
        internal static bool Active { get; private set; }
        static bool previousCursor;
        static Vector2Int previousSize;
        static FullScreenMode previousMode;
        static int previousTarget, previousVSync;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        static ReelsOutput output;
        static bool previousBackground;
#endif

        internal static Vector2Int PreviewSize(int width, int height)
        {
            int units = Mathf.Clamp(Mathf.Min(width / 10, height / 18), 1, 120);
            return new Vector2Int(9 * units, 16 * units);
        }

        internal static void Set(bool active)
        {
            if (Active == active) return;
            if (active)
            {
                previousCursor = Cursor.visible || Cursor.lockState == CursorLockMode.Locked;
                previousSize = new Vector2Int(Screen.width, Screen.height);
                previousMode = Screen.fullScreenMode;
                previousTarget = Application.targetFrameRate;
                previousVSync = QualitySettings.vSyncCount;
            }
            Active = active;
            Cursor.visible = !active && previousCursor && Cursor.lockState != CursorLockMode.Locked;
            QualitySettings.vSyncCount = active ? 0 : previousVSync;
            Application.targetFrameRate = active ? 60 : previousTarget;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (!Application.isPlaying) return;
            if (active)
            {
                previousBackground = Application.runInBackground;
                Application.runInBackground = true;
                output = ReelsOutput.Create();
            }
            else
            {
                Application.runInBackground = previousBackground;
                if (output) output.StopOutput();
                output = null;
            }
#if !UNITY_EDITOR
            var resolution = Screen.currentResolution;
            var size = active ? PreviewSize(resolution.width, resolution.height) : previousSize;
            Screen.SetResolution(size.x, size.y, active ? FullScreenMode.Windowed : previousMode);
#endif
#else
            var size = active ? new Vector2Int(1080, 1920) : previousSize;
#if UNITY_EDITOR
            if (Application.isPlaying && !Application.isBatchMode)
                UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)size.x, (uint)size.y,
                    active ? "Reels" : "Before Reels");
#else
            Screen.SetResolution(size.x, size.y, active ? FullScreenMode.Windowed : previousMode);
#endif
#endif
        }
    }
}
