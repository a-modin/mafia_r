using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Driving.Tests
{
    public class DesktopInputTests : InputTestFixture
    {
        [Test]
        public void KeyboardDrivesWalkingAndVehicleAndDistinguishesHeldKeys()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.A, Key.Space));
            InputSystem.Update();
            Assert.AreEqual(new Vector2(-1, 1), WalkingPlayer.KeyboardMovement);
            var drive = VehicleInput.DrivingControls(default);
            Assert.AreEqual(1f, drive.throttle);
            Assert.AreEqual(-1f, drive.steering);
            Assert.IsTrue(drive.handbrake);
            Assert.IsTrue(DesktopInput.Pressed(Key.Space));
            InputSystem.Update();
            Assert.IsFalse(DesktopInput.Pressed(Key.Space));
            Assert.IsTrue(DesktopInput.Held(Key.Space));
        }

        [Test]
        public void MouseReportsClicksPositionZoomAndCameraSensitivity()
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            var state = new MouseState
            {
                position = new Vector2(30, 60), delta = new Vector2(10, -20), scroll = Vector2.up
            };
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
            InputSystem.Update();
            Assert.IsTrue(DesktopInput.LeftPressed && DesktopInput.AnyHeld);
            Assert.AreEqual(new Vector3(30, 60), DesktopInput.Position);
            Assert.AreEqual(new Vector2(1, -2), DesktopInput.LookDelta);
            Assert.AreEqual(1f, DesktopInput.Scroll);
            InputSystem.QueueStateEvent(mouse, new MouseState());
            InputSystem.Update();
            Assert.IsTrue(DesktopInput.LeftReleased);
            Assert.IsFalse(DesktopInput.LeftHeld);
        }

        [Test]
        public void MissingDevicesGiveNeutralInput()
        {
            Assert.AreEqual(Vector2.zero, WalkingPlayer.KeyboardMovement);
            Assert.AreEqual(Vector2.zero, DesktopInput.LookDelta);
            Assert.IsFalse(DesktopInput.AnyHeld);
        }
    }
}
