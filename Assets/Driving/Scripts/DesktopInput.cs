using UnityEngine;
using UnityEngine.InputSystem;

namespace Driving
{
    internal static class DesktopInput
    {
        public static bool Held(Key key) => Keyboard.current?[key].isPressed == true;
        public static bool Pressed(Key key) => Keyboard.current?[key].wasPressedThisFrame == true;
        internal static bool CityEditorShortcut => Pressed(Key.B) && (Held(Key.LeftShift) || Held(Key.RightShift));
        public static bool AnyHeld => Keyboard.current?.anyKey.isPressed == true || LeftHeld || RightHeld || MiddleHeld;

        public static Vector3 Position => Mouse.current?.position.ReadValue() ?? Vector2.zero;
        public static float Scroll => Mouse.current?.scroll.ReadValue().y ?? 0f;
        // Preserve the previous Mouse X/Y sensitivity of 0.1 units per pixel.
        public static Vector2 LookDelta => (Mouse.current?.delta.ReadValue() ?? Vector2.zero) * .1f;

        public static bool LeftHeld => Mouse.current?.leftButton.isPressed == true;
        public static bool LeftPressed => Mouse.current?.leftButton.wasPressedThisFrame == true;
        public static bool LeftReleased => Mouse.current?.leftButton.wasReleasedThisFrame == true;
        public static bool RightHeld => Mouse.current?.rightButton.isPressed == true;
        public static bool RightPressed => Mouse.current?.rightButton.wasPressedThisFrame == true;
        public static bool MiddleHeld => Mouse.current?.middleButton.isPressed == true;
        public static bool MiddlePressed => Mouse.current?.middleButton.wasPressedThisFrame == true;
    }
}
