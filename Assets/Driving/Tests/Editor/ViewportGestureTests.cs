using NUnit.Framework;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving.Tests
{
    public class ViewportGestureTests
    {
#if UNITY_EDITOR_OSX
        [Test]
        public void NativeMonitorCanStartAndStop()
        {
            try
            {
                ViewportGestures.ReadViewportGestures(out var input);
                Assert.IsFalse(input.Active);
            }
            finally { ViewportGestures.StopViewportGestures(); }
        }
#endif

        [Test]
        public void ViewMenuUsesBlenderPieDigitsOnlyWhileOpen()
        {
            var root = new GameObject("View shortcuts");
            root.SetActive(false);
            try
            {
                var camera = root.AddComponent<Camera>();
                var flight = root.AddComponent<TopDownCamera>();
                var menu = new CityViewMenu();
                foreach (var (key, forward) in new[] {
                    (Key.Digit8, Vector3.down), (Key.Digit4, Vector3.right), (Key.Digit6, Vector3.left),
                    (Key.Numpad8, Vector3.down), (Key.Numpad4, Vector3.right), (Key.Numpad6, Vector3.left) })
                {
                    Assert.IsFalse(menu.TryShortcut(k => k == key));
                    menu.Open(flight, camera, Vector2.zero);
                    Assert.IsFalse(menu.TryShortcut(k => k == Key.Digit7));
                    Assert.IsTrue(menu.TryShortcut(k => k == key));
                    Assert.Less(Vector3.Distance(root.transform.forward, forward), .001f);
                    Assert.IsFalse(menu.TryShortcut(k => k == key));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ViewMenuDirectionsMatchScreenCoordinates()
        {
            Assert.AreEqual(CityView.Top, CityViewMenu.Direction(new Vector2(8, -80)));
            Assert.AreEqual(CityView.Left, CityViewMenu.Direction(new Vector2(-85, 10)));
            Assert.AreEqual(CityView.Right, CityViewMenu.Direction(new Vector2(85, -12)));
            Assert.IsNull(CityViewMenu.Direction(new Vector2(3, -1)));
            Assert.IsNull(CityViewMenu.Direction(new Vector2(0, 60)));
        }

        [Test]
        public void ViewMenuAcceptsClickOrHoldAndConsumesTheSelectionFrame()
        {
            var root = new GameObject("View menu");
            root.SetActive(false);
            try
            {
                var camera = root.AddComponent<Camera>();
                var flight = root.AddComponent<TopDownCamera>();
                var menu = new CityViewMenu();
                var centre = new Vector2(Screen.width, Screen.height) * .5f;
                menu.Open(flight, camera, centre);
                menu.Track(centre, false, false);
                Assert.IsTrue(menu.Blocking);
                Assert.IsFalse(camera.orthographic);
                menu.Track(menu.Button(CityView.Left).center, false, true);
                Assert.IsTrue(menu.Blocking);
                Assert.Less(Vector3.Distance(root.transform.forward, Vector3.right), .001f);
                menu.Open(flight, camera, centre);
                menu.Track(centre + Vector2.down * 80, false, false);
                Assert.Less(Vector3.Distance(root.transform.forward, Vector3.down), .001f);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(0, 1)]
        [TestCase(0, -1)]
        [TestCase(-1, 0)]
        [TestCase(1, 0)]
        public void TopViewPansAcrossGroundUntilLookInput(int x, int z)
        {
            var root = new GameObject("Map camera");
            root.SetActive(false);
            try
            {
                var camera = root.AddComponent<Camera>();
                var flight = root.AddComponent<TopDownCamera>();
                root.transform.position = new Vector3(1000, 1000, 1000);
                flight.AlignViewport(camera, CityView.Top);
                var start = root.transform.position;
                var size = camera.orthographicSize;
                var input = new GamepadControls.Frame { Move = new Vector2(x, z) };
                flight.MoveFreeCamera(root.transform, input, .25f, false);
                Assert.IsTrue(camera.orthographic);
                Assert.AreEqual(size, camera.orthographicSize);
                Assert.Less(Vector3.Distance(root.transform.forward, Vector3.down), .001f);
                Assert.Less(Vector3.Distance(root.transform.position, start + new Vector3(x, 0, z) * 3), .001f);

                input = new GamepadControls.Frame { Look = Vector2.up };
                flight.MoveFreeCamera(root.transform, input, .1f, false);
                Assert.IsFalse(camera.orthographic);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void AxisViewsSharePivotAndZoomUntilOrbitResumes()
        {
            var root = new GameObject("City views");
            root.SetActive(false);
            try
            {
                var camera = root.AddComponent<Camera>();
                var flight = root.AddComponent<TopDownCamera>();
                var rig = root.transform;
                rig.position = new Vector3(1000, 1000, 1000);
                rig.rotation = Quaternion.Euler(35, 40, 0);
                var pivot = rig.position + rig.forward * 12;
                foreach (var (side, forward) in new[] { (CityView.Top, Vector3.down),
                    (CityView.Left, Vector3.right), (CityView.Right, Vector3.left) })
                {
                    flight.AlignViewport(camera, side);
                    Assert.IsTrue(camera.orthographic);
                    Assert.Less(Vector3.Distance(forward, rig.forward), .001f);
                    Assert.Less(Vector3.Distance(pivot, rig.position + rig.forward * 12), .001f);
                }
                var size = camera.orthographicSize;
                flight.NavigateViewport(camera, new ViewportGestures { pinch = .15f, pan = Vector2.up * 50 });
                Assert.IsTrue(camera.orthographic);
                Assert.Less(camera.orthographicSize, size);
                Assert.Greater(rig.position.y, pivot.y);
                flight.NavigateViewport(camera, new ViewportGestures { orbit = Vector2.right * 30 });
                Assert.IsFalse(camera.orthographic);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(1, false)]
        [TestCase(2, false)]
        [TestCase(2, true)]
        public void FrameFitsSelectionBetweenPanelsAndKeepsItsPivot(int count, bool ortho)
        {
            var root = new GameObject("Frame selection");
            root.SetActive(false);
            try
            {
                var camera = root.AddComponent<Camera>();
                camera.aspect = 1.6f;
                camera.orthographic = ortho;
                var flight = root.AddComponent<TopDownCamera>();
                var rig = root.transform;
                rig.rotation = Quaternion.Euler(32, 54, 0);
                var corners = new System.Collections.Generic.List<Vector3>();
                var centre = new Vector3(1000, 1000, 1000);
                for (int j = 0; j < count; j++)
                for (int i = 0; i < 8; i++)
                    corners.Add(centre + Vector3.right * (j * 16) +
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -2 : 2, (i & 4) == 0 ? -3 : 3));
                centre += Vector3.right * ((count - 1) * 8);
                flight.FrameViewport(camera, corners, new Vector2(.5f, .7f));
                float fill = 0;
                foreach (var corner in corners)
                {
                    var screen = camera.WorldToViewportPoint(corner);
                    Assert.Greater(screen.z, camera.nearClipPlane);
                    fill = Mathf.Max(fill, Mathf.Abs(screen.x - .5f) / .25f, Mathf.Abs(screen.y - .5f) / .35f);
                }
                Assert.That(fill, Is.EqualTo(1).Within(.001f));
                float distance = Vector3.Distance(rig.position, centre);
                flight.NavigateViewport(camera, new ViewportGestures { orbit = new Vector2(-60, 35) });
                Assert.Less(Vector3.Distance(centre, rig.position + rig.forward * distance), .002f);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void MomentumKeepsTheLastGestureUntilAnotherInputTakesOver()
        {
            var motion = new ViewportMotion();
            var coast = new ViewportGestures { momentum = new Vector2(4, -2), handledScroll = 1 };
            Assert.IsFalse(motion.Read(coast, true).Active);
            motion.Read(new ViewportGestures { pan = coast.momentum * 2 }, true);
            var pan = motion.Read(coast, true);
            Assert.AreEqual(coast.momentum, pan.pan);
            Assert.AreEqual(Vector2.zero, pan.orbit);
            Assert.Zero(pan.Wheel(5));
            motion.Read(new ViewportGestures { orbit = coast.momentum * 2 }, true);
            var orbit = motion.Read(coast, true);
            Assert.AreEqual(coast.momentum, orbit.orbit);
            Assert.AreEqual(Vector2.zero, orbit.pan);
            Assert.IsFalse(motion.Read(coast, false).Active);
            Assert.IsFalse(motion.Read(coast, true).Active);
        }

        [Test]
        public void TrackpadScrollDoesNotDoubleAsWheelZoom()
        {
            Assert.AreEqual(1f, default(ViewportGestures).Wheel(1));
            var input = new ViewportGestures { handledScroll = 1, orbit = Vector2.up };
            Assert.Zero(input.Wheel(5));
            input.pinch = .1f;
            Assert.Positive(input.Wheel(-5));
        }

        [Test]
        public void OrbitPreservesPivotPinchChangesDistanceAndPanUsesScreenAxes()
        {
            var root = new GameObject("Viewport test");
            root.SetActive(false);
            try
            {
                var camera = root.AddComponent<Camera>();
                var flight = root.AddComponent<TopDownCamera>();
                var rig = root.transform;
                rig.position = new Vector3(10000, 10000, 10000);
                var pivot = rig.position + rig.forward * 12;
                flight.NavigateViewport(camera, new ViewportGestures { orbit = new Vector2(100, -80) });
                Assert.Positive(rig.forward.x);
                Assert.Positive(rig.forward.y);
                Assert.Less(Vector3.Distance(pivot, rig.position + rig.forward * 12), .003f);
                var rotation = rig.rotation;
                var start = rig.position;
                flight.NavigateViewport(camera, new ViewportGestures { pinch = .25f });
                Assert.Positive(Vector3.Dot(rig.position - start, rig.forward));
                flight.NavigateViewport(camera, new ViewportGestures { pinch = -.25f });
                Assert.Less(Vector3.Distance(start, rig.position), .003f);
                flight.NavigateViewport(camera, new ViewportGestures { pan = new Vector2(70, 50) });
                var offset = rig.InverseTransformDirection(rig.position - start);
                Assert.Negative(offset.x);
                Assert.Positive(offset.y);
                Assert.That(offset.z, Is.EqualTo(0).Within(.003f));
                Assert.Less(Quaternion.Angle(rotation, rig.rotation), .05f);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
