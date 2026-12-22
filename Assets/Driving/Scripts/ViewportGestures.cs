using UnityEngine;
using System.Runtime.InteropServices;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Driving
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct ViewportGestures
    {
        public Vector2 orbit, pan;
        public float pinch;
        public int handledScroll;
        public Vector2 momentum;

        internal static ViewportGestures Current { get; private set; }
        internal bool Active => orbit != Vector2.zero || pan != Vector2.zero || pinch != 0;
        internal Vector2 Look => new(orbit.x * .24f, -orbit.y * .24f);
        internal float Wheel(float scroll) => (handledScroll == 0 ? scroll : 0) + pinch * 15f;

        internal Vector3 Pan(Camera camera, float distance)
        {
            float span = 2 * distance * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            return (camera.transform.up * pan.y - camera.transform.right * pan.x) * (span / 800f);
        }

#if UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
        [DllImport("CityTrackpad")]
        internal static extern void ReadViewportGestures(out ViewportGestures input);
        [DllImport("CityTrackpad")]
        internal static extern void StopViewportGestures();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (Application.isBatchMode) return;
            try { ReadViewportGestures(out _); }
            catch (System.DllNotFoundException e)
            {
                Debug.LogWarning($"Trackpad gestures unavailable: {e.Message}");
                return;
            }
            InputSystem.onAfterUpdate += Poll;
            Application.quitting += Stop;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Stop;
#endif
        }

        static void Stop()
        {
            InputSystem.onAfterUpdate -= Poll;
            Application.quitting -= Stop;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Stop;
#endif
            StopViewportGestures();
            Current = default;
        }

        static void Poll()
        {
            if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            // Drain every frame, even over menus and while outside an editor camera.
            ReadViewportGestures(out var input);
            Current = default;
            if (!Application.isFocused) return;
#if UNITY_EDITOR
            var window = UnityEditor.EditorWindow.mouseOverWindow;
            if (!window || window.GetType().Name != "GameView") return;
#endif
            Current = input;
        }
#endif
    }

    internal struct ViewportMotion
    {
        enum Mode { Idle, Orbit, Pan }
        Mode mode;

        internal ViewportGestures Read(ViewportGestures input, bool overView)
        {
            if (!overView)
            {
                mode = Mode.Idle;
                return default;
            }

            if (input.pinch != 0) mode = Mode.Idle;
            else if (input.pan != Vector2.zero) mode = Mode.Pan;
            else if (input.orbit != Vector2.zero) mode = Mode.Orbit;

            if (mode == Mode.Pan) input.pan += input.momentum;
            if (mode == Mode.Orbit) input.orbit += input.momentum;
            return input;
        }
    }
}
