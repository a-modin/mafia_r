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
            var size = active ? new Vector2Int(1080, 1920) : previousSize;
#if UNITY_EDITOR
            if (Application.isPlaying && !Application.isBatchMode)
                UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)size.x, (uint)size.y,
                    active ? "Reels" : "Before Reels");
#else
            Screen.SetResolution(size.x, size.y, active ? FullScreenMode.Windowed : previousMode);
#endif
        }
    }
}
