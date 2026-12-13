using UnityEngine;
using UnityEngine.InputSystem;

namespace Driving
{
    // Standard Gamepad controls also map DualSense over USB and Bluetooth.
    public static class GamepadControls
    {
        public struct Frame
        {
            public Vector2 Move, Look;
            public float Throttle, Brake;
            public bool FireHeld, ReloadPressed, RestartPressed, PunchPressed, KickPressed, LeaveGuardPressed, BlockHeld;
            public bool Handbrake, EnterPressed, OrbitPressed, ResetPressed, NextCarPressed, RunHeld;
            public bool LightsPressed, HazardsPressed, EnginePressed, CloseAllPressed;
        }

        public static bool Connected => Gamepad.current != null && Gamepad.current.added && Gamepad.current.enabled;
        public static Frame Current => Application.isFocused ? Read(Gamepad.current) : default;

        public static Frame Read(Gamepad pad)
        {
            if (pad == null || !pad.added || !pad.enabled) return default;
            float gas = Mathf.InverseLerp(.05f, 1f, pad.rightTrigger.ReadValue());
            float brake = Mathf.InverseLerp(.05f, 1f, pad.leftTrigger.ReadValue());
            return new Frame
            {
                RestartPressed = pad.buttonSouth.wasPressedThisFrame,
                FireHeld = pad.rightTrigger.isPressed,
                ReloadPressed = pad.buttonWest.wasPressedThisFrame,
                PunchPressed = pad.buttonWest.wasPressedThisFrame,
                KickPressed = pad.leftShoulder.wasPressedThisFrame,
                BlockHeld = pad.leftTrigger.isPressed,
                LeaveGuardPressed = pad.buttonEast.wasPressedThisFrame,
                Move = pad.leftStick.ReadValue(), Look = pad.rightStick.ReadValue(),
                Throttle = gas > 0 ? gas : -brake,
                Brake = gas > 0 ? brake : 0f,
                Handbrake = pad.buttonSouth.isPressed,
                RunHeld = pad.buttonSouth.isPressed,
                EnterPressed = pad.buttonNorth.wasPressedThisFrame,
                OrbitPressed = pad.rightStickButton.wasPressedThisFrame,
                ResetPressed = pad.startButton.wasPressedThisFrame,
                NextCarPressed = pad.rightShoulder.wasPressedThisFrame,
                LightsPressed = pad.dpad.up.wasPressedThisFrame,
                HazardsPressed = pad.dpad.left.wasPressedThisFrame,
                EnginePressed = pad.dpad.down.wasPressedThisFrame,
                CloseAllPressed = pad.dpad.right.wasPressedThisFrame
            };
        }
    }
}
