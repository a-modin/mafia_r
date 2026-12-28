using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Driving
{
    // Standard Gamepad controls also map DualSense over USB and Bluetooth.
    public static class GamepadControls
    {
        public struct Frame
        {
            public Vector2 Move, Look;
            public bool CameraLookHeld;
            internal bool AimHeld => BlockHeld; // L2 blocks with fists and aims with a pistol.
            internal Vector2 PistolLook => CameraLookHeld ? Vector2.zero : Look;
            internal Vector2 CameraLook(bool aimingPistol) => aimingPistol && !CameraLookHeld ? Vector2.zero : Look;
            public float Throttle, Brake;
            public bool FireHeld, FirePressed, ReloadPressed, RestartPressed, AttackPressed, LeaveGuardPressed, BlockHeld;
            public bool Handbrake, EnterPressed, OrbitPressed, ResetPressed, NextCarPressed, RunHeld;
            public bool NextWeaponPressed, PreviousWeaponPressed, PreviousWeaponReleased;
            public bool LightsPressed, HazardsPressed, EnginePressed, CloseAllPressed;
        }

        static bool Available(Gamepad pad) => pad != null && pad.added && pad.enabled;
        const float TriggerDeadzone = .05f;

        static bool InUse(Gamepad pad)
        {
            // Raw HID state includes drift. Read processed sticks and apply the
            // same trigger dead zone used by the vehicle before changing pads.
            if (pad.leftStick.ReadValue() != Vector2.zero || pad.rightStick.ReadValue() != Vector2.zero ||
                pad.leftTrigger.ReadValue() > TriggerDeadzone || pad.rightTrigger.ReadValue() > TriggerDeadzone)
                return true;
            for (var key = GamepadButton.DpadUp; key <= GamepadButton.Select; key++)
                if (pad[key].isPressed || pad[key].wasPressedThisFrame) return true;
            return false;
        }

        // A synthetic device can become current while the physical pad is still held.
        // Prefer Unity's choice when both pads are in use. Never merge their buttons.
        internal static Gamepad Active
        {
            get
            {
                var current = Gamepad.current;
                var pads = Gamepad.all;
                var fallback = Available(current) ? current : null;
                if (fallback != null && (pads.Count == 1 || InUse(fallback)))
                    return fallback;
                for (int i = 0; i < pads.Count; i++)
                {
                    var pad = pads[i];
                    if (pad == current || !Available(pad)) continue;
                    if (InUse(pad)) return pad;
                    fallback ??= pad;
                }
                return fallback;
            }
        }

        public static bool Connected => Active != null;
        public static Frame Current => (Application.isFocused || Application.isBatchMode) ? Read(Active) : default;

        public static Frame Read(Gamepad pad)
        {
            if (!Available(pad)) return default;
            float gas = Mathf.InverseLerp(TriggerDeadzone, 1f, pad.rightTrigger.ReadValue());
            float brake = Mathf.InverseLerp(TriggerDeadzone, 1f, pad.leftTrigger.ReadValue());
            return new Frame
            {
                RestartPressed = pad.buttonSouth.wasPressedThisFrame,
                FireHeld = pad.rightTrigger.isPressed,
                FirePressed = pad.rightTrigger.wasPressedThisFrame,
                ReloadPressed = pad.buttonWest.wasPressedThisFrame,
                AttackPressed = pad.buttonWest.wasPressedThisFrame,
                BlockHeld = pad.leftTrigger.isPressed,
                LeaveGuardPressed = pad.buttonEast.wasPressedThisFrame,
                Move = pad.leftStick.ReadValue(), Look = pad.rightStick.ReadValue(),
                Throttle = gas > 0 ? gas : -brake,
                Brake = gas > 0 ? brake : 0f,
                Handbrake = pad.buttonSouth.isPressed,
                RunHeld = pad.buttonSouth.isPressed,
                EnterPressed = pad.buttonNorth.wasPressedThisFrame,
                CameraLookHeld = pad.leftShoulder.isPressed,
                OrbitPressed = pad.rightStickButton.wasPressedThisFrame,
                ResetPressed = pad.startButton.wasPressedThisFrame,
                NextCarPressed = pad.rightShoulder.wasPressedThisFrame,
                NextWeaponPressed = pad.rightShoulder.wasPressedThisFrame,
                PreviousWeaponPressed = pad.leftShoulder.wasPressedThisFrame,
                PreviousWeaponReleased = pad.leftShoulder.wasReleasedThisFrame,
                LightsPressed = pad.dpad.up.wasPressedThisFrame,
                HazardsPressed = pad.dpad.left.wasPressedThisFrame,
                EnginePressed = pad.dpad.down.wasPressedThisFrame,
                CloseAllPressed = pad.dpad.right.wasPressedThisFrame
            };
        }
    }
}
