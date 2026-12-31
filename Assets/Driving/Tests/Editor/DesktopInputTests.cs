using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Driving.Tests
{
    public class DesktopInputTests : InputTestFixture
    {
        // SendMessage asserts on inactive MonoBehaviours during Edit Mode tests.
        static void InvokeModeEvent(SceneModeSwitch modes, string method) =>
            typeof(SceneModeSwitch).GetMethod(method, System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(modes, null);

        [TestCase(1920,1080)]
        [TestCase(1366,768)]
        [TestCase(1080,1920)]
        [TestCase(3840,2160)]
        public void ReelsPreviewFitsDesktop(int width, int height)
        {
            var size = ReelsMode.PreviewSize(width, height);
            Assert.Less(size.x, width);
            Assert.Less(size.y, height);
            Assert.AreEqual(9 * size.y, 16 * size.x);
        }

#if UNITY_EDITOR_WIN
        [Test]
        public void ReelsRendersPortraitAndRestoresCamera()
        {
            var cam = new GameObject("Test camera").AddComponent<Camera>();
            var output = ReelsOutput.Create();
            try
            {
                cam.allowDynamicResolution = true;
                output.Bind(cam);
                Assert.AreEqual(1080, cam.targetTexture.width);
                Assert.AreEqual(1920, cam.targetTexture.height);
                Assert.AreEqual(9f/16, cam.aspect);
                Assert.IsFalse(cam.allowDynamicResolution);
                Assert.IsTrue(cam.targetTexture.IsCreated());
                Assert.IsNotNull(Resources.Load("SpoutResources"));
                output.Bind(null);
                Assert.IsNull(cam.targetTexture);
                Assert.IsTrue(cam.allowDynamicResolution);
            }
            finally
            {
                output.StopOutput();
                Object.DestroyImmediate(cam.gameObject);
            }
        }
#endif

        [TestCase(true)]
        [TestCase(false)]
        public void ReelsKeepsHudHiddenUntilF12AndRestoresFrameSettings(bool visible)
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var root = new GameObject("Reels controls");
            var modes = root.AddComponent<SceneModeSwitch>();
            bool previous = SceneModeSwitch.InterfaceVisible;
            int fps = Application.targetFrameRate, sync = QualitySettings.vSyncCount;
            void Press(Key key)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                InputSystem.Update();
                InvokeModeEvent(modes, "Update");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
            }
            try
            {
                SceneModeSwitch.InterfaceVisible = visible;
                Press(Key.F12);
                Assert.IsTrue(ReelsMode.Active);
                Assert.IsFalse(SceneModeSwitch.InterfaceVisible);
                Assert.AreEqual(60, Application.targetFrameRate);
                Assert.AreEqual(0, QualitySettings.vSyncCount);
                Press(Key.H);
                Press(Key.M);
                Assert.IsFalse(modes.Map.Open);
                Assert.IsFalse(SceneModeSwitch.InterfaceVisible);
                Assert.IsFalse(modes.PointerOverControls(SceneModeSwitch.SlowRect.center));
                Press(Key.F12);
                Assert.IsFalse(ReelsMode.Active);
                Assert.AreEqual(visible, SceneModeSwitch.InterfaceVisible);
                Assert.AreEqual(fps, Application.targetFrameRate);
                Assert.AreEqual(sync, QualitySettings.vSyncCount);
            }
            finally
            {
                ReelsMode.Set(false);
                SceneModeSwitch.InterfaceVisible = previous;
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void PauseKeyTogglesAfterScriptReloadRestoresEmptyScenePaths()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var root = new GameObject("Pause after script reload");
            var controls = root.AddComponent<SceneModeSwitch>();
            try
            {
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic;
                foreach (string field in new[] { "loadingPath", "requestedPath" })
                    typeof(SceneModeSwitch).GetField(field, flags).SetValue(controls, string.Empty);
                InvokeModeEvent(controls, "OnEnable");
                foreach (bool paused in new[] { true, false })
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.P));
                    InputSystem.Update();
                    InvokeModeEvent(controls, "Update");
                    Assert.AreEqual(paused, SceneModeSwitch.IsPaused);
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    InputSystem.Update();
                }
            }
            finally
            {
                InvokeModeEvent(controls, "OnDisable");
                Object.DestroyImmediate(root);
            }
        }

        [TestCase(Key.LeftCtrl)]
        [TestCase(Key.RightCtrl)]
        [TestCase(Key.LeftCommand)]
        [TestCase(Key.RightCommand)]
        public void FrameSelectionDoesNotInterceptUndo(Key modifier)
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(modifier, Key.Z));
            InputSystem.Update();
            Assert.IsFalse(CourtyardObjectEditor.FrameSelectionPressed);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z));
            InputSystem.Update();
            Assert.IsTrue(CourtyardObjectEditor.FrameSelectionPressed);
            InputSystem.Update();
            Assert.IsFalse(CourtyardObjectEditor.FrameSelectionPressed);
        }

        [TestCase(Key.LeftShift)]
        [TestCase(Key.RightShift)]
        public void RotationSnapsToFiveDegreesOnlyWhileShiftIsHeld(Key shift)
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            Assert.AreEqual(63, CourtyardObjectEditor.SnapYaw(63));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(shift));
            InputSystem.Update();
            Assert.AreEqual(65, CourtyardObjectEditor.SnapYaw(63));
            Assert.AreEqual(60, CourtyardObjectEditor.SnapYaw(62));
            Assert.AreEqual(355, CourtyardObjectEditor.SnapYaw(-4));
            Assert.AreEqual(0, CourtyardObjectEditor.SnapYaw(359));
            Assert.AreEqual(5, CourtyardObjectEditor.SnapYaw(364));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
            Assert.AreEqual(359, CourtyardObjectEditor.SnapYaw(-1));
        }

        [TestCase(Key.LeftShift)]
        [TestCase(Key.RightShift)]
        public void CityEditorShortcutRequiresShiftAndANewPress(Key shift)
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.B));
            InputSystem.Update();
            Assert.IsFalse(DesktopInput.CityEditorShortcut);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(shift));
            InputSystem.Update();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(shift, Key.B));
            InputSystem.Update();
            Assert.IsTrue(DesktopInput.CityEditorShortcut);
            InputSystem.Update();
            Assert.IsFalse(DesktopInput.CityEditorShortcut);
        }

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
