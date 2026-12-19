using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class MilitiaPursuitTests
    {
        static readonly MethodInfo Tick = typeof(VehicleController).GetMethod("FixedUpdate",
            BindingFlags.Instance | BindingFlags.NonPublic);

        [TearDown]
        public void Cleanup()
        {
            if (!Application.isPlaying) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        }

        [Test]
        public void SpawnAvoidsParkedCarsAndRequiresGround()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var driver = new GameObject().AddComponent<VehicleInput>();
            driver.walker = new GameObject().AddComponent<WalkingPlayer>();
            Assert.IsFalse(MilitiaPursuit.TryFindSpawn(driver, out _));
            var floor = new GameObject().AddComponent<BoxCollider>();
            floor.center = Vector3.down * .5f;
            floor.size = new Vector3(80, 1, 80);
            Assert.IsTrue(MilitiaPursuit.TryFindSpawn(driver, out var behind));
            Assert.That(behind.position.z, Is.LessThan(-8));
            var obstacle = new GameObject().AddComponent<BoxCollider>();
            obstacle.center = behind.position + Vector3.up;
            obstacle.size = new Vector3(4, 2, 5);
            Assert.IsTrue(MilitiaPursuit.TryFindSpawn(driver, out var beside));
            Assert.Greater(Mathf.Abs(beside.position.x), 3);
            Assert.Greater(Vector3.Dot(beside.rotation * Vector3.forward, -beside.position.normalized), .99f);
        }

        static VehicleInput StartPatrol(out MilitiaPursuit patrol)
        {
            if (!Application.isPlaying) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var floor = new GameObject().AddComponent<BoxCollider>();
            floor.center = Vector3.down * .5f;
            floor.size = new Vector3(1200, 1, 1200);
            var editor = new GameObject().AddComponent<CourtyardObjectEditor>();
            if (Application.isPlaying) editor.gameObject.AddComponent<AudioListener>();
            editor.ConfigureCars(null,
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2106/VAZ2106 Parked.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2109/VAZ2109 Parked.prefab"), null);
            var driver = new GameObject().AddComponent<VehicleInput>();
            driver.walker = new GameObject().AddComponent<WalkingPlayer>();
            var hud = driver.gameObject.AddComponent<DrivingHUD>();
            hud.driver = driver;
            Assert.IsTrue(hud.TogglePursuit(editor));
            patrol = System.Array.Find(Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None),
                p => !p.Interceptor);
            Assert.IsTrue(patrol.Partner.Interceptor);
            return driver;
        }

        static void Simulate(MilitiaPursuit patrol, int steps, Rigidbody movingTarget = null)
        {
            var car = patrol.GetComponent<VehicleController>();
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                for (int i = 0; i < steps; i++)
                {
                    patrol.DriveStep(.02f);
                    Tick.Invoke(car, null);
                    Physics.Simulate(.02f);
                    if (!movingTarget) Assert.Greater(car.body.position.magnitude, 3f);
                    else
                    {
                        // A car can pass alongside at less than one car length.
                        // Check the actual chassis separation during a turn.
                        var box = movingTarget.GetComponent<BoxCollider>();
                        var nearest = box.ClosestPoint(car.body.position);
                        Assert.Greater(Vector3.Distance(car.body.position, nearest), .8f);
                    }
                }
            }
            finally { Physics.simulationMode = mode; }
        }

        static void SetMovingTarget(VehicleInput driver)
        {
            driver.walker.gameObject.SetActive(false);
            driver.vehicle = new GameObject().AddComponent<VehicleController>();
            driver.vehicle.body = driver.vehicle.GetComponent<Rigidbody>();
            driver.vehicle.body.useGravity = false;
            driver.vehicle.body.mass = 1200;
            driver.vehicle.body.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
            var chassis = driver.vehicle.gameObject.AddComponent<BoxCollider>();
            chassis.center = Vector3.up * .6f;
            chassis.size = new Vector3(1.7f, .8f, 4.2f);
        }

        static void RunPair(MilitiaPursuit rear, int steps, System.Action<int> afterStep = null)
        {
            var lead = rear.Partner;
            var a = rear.GetComponent<VehicleController>();
            var b = lead.GetComponent<VehicleController>();
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                for (int i = 1; i <= steps; i++)
                {
                    rear.DriveStep(.02f);
                    lead.DriveStep(.02f);
                    Tick.Invoke(a, null);
                    Tick.Invoke(b, null);
                    Physics.Simulate(.02f);
                    afterStep?.Invoke(i);
                }
            }
            finally { Physics.simulationMode = mode; }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ClosesBothExitsWhenPlayerWaits(bool hitWall)
        {
            var driver = StartPatrol(out var rear);
            SetMovingTarget(driver);
            driver.vehicle.body.constraints = RigidbodyConstraints.FreezeAll;
            var lead = rear.Partner;
            if (hitWall)
            {
                // A glancing turn left the 2109 nose-first against a long wall.
                var wall = new GameObject().AddComponent<BoxCollider>();
                wall.center = new Vector3(-9, 1, -12);
                wall.size = new Vector3(1, 2, 100);
                lead.transform.SetPositionAndRotation(new Vector3(-6.4f, .08f, -16), Quaternion.LookRotation(Vector3.left));
            }
            var front = hitWall ? rear : lead;
            var back = hitWall ? lead : rear;
            int closed = 0;
            RunPair(rear, 500, i =>
            {
                var p = front.transform.position;
                if (p.z > 2.8f && p.z < 5.2f && Mathf.Abs(p.x) < 1.1f && closed == 0) closed = i;
            });
            TestContext.WriteLine($"Exit closed at {closed * .02f:F2}s, front {front.transform.position}, rear {back.transform.position}");
            Assert.IsTrue(front.Interceptor);
            Assert.That(closed, Is.InRange(1, hitWall ? 300 : 220), "No close block before the player could accelerate");
            Assert.That(front.transform.position.z, Is.InRange(2.8f, 5.2f));
            Assert.Less(Mathf.Abs(front.transform.position.x), 1.1f);
            Assert.Less(front.GetComponent<VehicleController>().SpeedKph, 1f);
            Assert.That(back.transform.position.z, Is.InRange(-5.5f, -3f), "Second car never returned to close the rear");
            Assert.Less(Mathf.Abs(back.transform.position.x), 1.5f);
        }

        [Test]
        public void SecondUnitPassesWhenLeaderIsStranded()
        {
            var driver = StartPatrol(out var rear);
            SetMovingTarget(driver);
            driver.vehicle.body.linearVelocity = Vector3.forward * 12;
            var lead = rear.Partner;
            lead.transform.position = new Vector3(-8, .08f, -28);
            // Wheels wedged, engine still running.
            lead.GetComponent<Rigidbody>().constraints = RigidbodyConstraints.FreezeAll;
            int passed = 0;
            RunPair(rear, 350, i =>
            {
                var p = rear.transform.position - driver.vehicle.transform.position;
                if (passed == 0 && p.z > 3f && Mathf.Abs(p.x) < 1.25f &&
                    rear.GetComponent<VehicleController>().BrakeAmount > .5f) passed = i;
            });
            TestContext.WriteLine($"Replacement blocked at {passed * .02f:F2}s");
            Assert.That(passed, Is.InRange(1, 320), "Working patrol failed to pass and brake in front");
        }

        [Test]
        public void TakesOverForCarPinnedBesideTheExit()
        {
            var driver = StartPatrol(out var rear);
            SetMovingTarget(driver);
            var lead = rear.Partner;
            lead.transform.position = new Vector3(-8, .08f, 4);
            lead.GetComponent<Rigidbody>().constraints = RigidbodyConstraints.FreezeAll;
            RunPair(rear, 300);
            Assert.IsTrue(rear.Interceptor);
            Assert.That(rear.transform.position.z, Is.InRange(2.8f, 5.25f));
            Assert.Less(Mathf.Abs(rear.transform.position.x), 1.3f);
        }

        [Test]
        public void ClosesGapAfterOvershoot()
        {
            var driver = StartPatrol(out var rear);
            SetMovingTarget(driver);
            var lead = rear.Partner;
            lead.transform.position = new Vector3(0, .08f, 11);
            RunPair(rear, 175);
            Assert.That(lead.transform.position.z, Is.InRange(3.7f, 5.2f));
            Assert.Less(lead.GetComponent<VehicleController>().SpeedKph, 1f);
        }

        static Camera Overhead(float size)
        {
            var view = new GameObject().AddComponent<Camera>();
            view.tag = "MainCamera";
            view.orthographic = true;
            view.orthographicSize = size;
            view.aspect = 1.6f;
            view.transform.SetPositionAndRotation(Vector3.up * 35, Quaternion.Euler(90, 0, 0));
            return view;
        }

        [TestCase(10f)]
        [TestCase(35f)]
        public void RejoinJustPastCameraEdgeAtSpeed(float zoom)
        {
            var driver = StartPatrol(out var rear);
            SetMovingTarget(driver);
            var view = Overhead(zoom);
            var unit = rear.Partner;
            driver.vehicle.body.linearVelocity = Vector3.forward * 18;
            unit.transform.position = Vector3.back * 90;
            var body = unit.GetComponent<Rigidbody>();
            body.linearVelocity = Vector3.forward * 23;
            Physics.SyncTransforms();
            for (int i = 0; i < 100; i++) unit.DriveStep(.02f);
            var position = unit.transform.position;
            TestContext.WriteLine($"Zoom {zoom}, position {position}, velocity {body.linearVelocity}");
            Assert.That(-position.z, Is.InRange(zoom + 3f, zoom + 8f));
            Assert.IsFalse(GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(view),
                new Bounds(position + Vector3.up, new Vector3(5f, 3f, 5f))));
            Assert.Greater(body.linearVelocity.z, driver.vehicle.body.linearVelocity.z);
        }

        [Test]
        public void RejoinKeepsNearbyAndVisibleCarsInPlace()
        {
            var driver = StartPatrol(out var rear);
            SetMovingTarget(driver);
            var view = Overhead(12);
            var unit = rear.Partner;
            unit.transform.position = Vector3.back * 32;
            unit.GetComponent<Rigidbody>().linearVelocity = Vector3.forward * 9;
            for (int i = 0; i < 320; i++) unit.DriveStep(.02f);
            Assert.AreEqual(-32f, unit.transform.position.z);
            unit.transform.position = Vector3.back * 78;
            view.transform.position = unit.transform.position + Vector3.up * 35;
            for (int i = 0; i < 320; i++) unit.DriveStep(.02f);
            Assert.AreEqual(-78f, unit.transform.position.z);
            view.transform.position = Vector3.up * 35;
            for (int i = 0; i < 40; i++) unit.DriveStep(.02f);
            Assert.That(-unit.transform.position.z, Is.InRange(15f, 20f));
        }

        [Test]
        public void RejoinWholePatrolBehindMovingPlayerInSeparateSpots()
        {
            var driver = StartPatrol(out _);
            var hud = driver.GetComponent<DrivingHUD>();
            Assert.IsTrue(hud.SetPursuitCount(Object.FindFirstObjectByType<CourtyardObjectEditor>(), 5));
            SetMovingTarget(driver);
            driver.vehicle.body.linearVelocity = Vector3.right * 22;
            var view = Overhead(11);
            view.transform.rotation = Quaternion.Euler(90, 90, 0);
            var units = Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None);
            Assert.AreEqual(5, units.Length);
            for (int i = 0; i < units.Length; i++)
                units[i].transform.position = Vector3.left * (80 + 6 * i);
            Physics.SyncTransforms();
            for (int i = 0; i < 150; i++)
                foreach (var unit in units) unit.DriveStep(.02f);
            foreach (var unit in units)
            {
                var p = unit.transform.position;
                TestContext.WriteLine($"Rejoined {p}");
                Assert.That(-p.x, Is.InRange(14f, 32f));
                Assert.IsTrue(unit.GetComponent<VehiclePaint>().Lightbar.Flashing);
                foreach (var other in units)
                    if (unit != other) Assert.Greater((p - other.transform.position).magnitude, 2.5f);
            }
        }

        [Test]
        public void RejoinClosesGapWithoutPoppingIntoMovingCamera()
        {
            var driver = StartPatrol(out var rear);
            var unit = rear.Partner;
            var hud = driver.GetComponent<DrivingHUD>();
            Assert.IsTrue(hud.SetPursuitCount(Object.FindFirstObjectByType<CourtyardObjectEditor>(), 1));
            SetMovingTarget(driver);
            var view = new GameObject().AddComponent<Camera>();
            view.tag = "MainCamera";
            view.aspect = 16f / 9f;
            view.fieldOfView = 48f;
            view.transform.rotation = Quaternion.Euler(60, 0, 0);
            var car = unit.GetComponent<VehicleController>();
            driver.vehicle.body.linearVelocity = Vector3.forward * 18f;
            unit.transform.position = new Vector3(0, .08f, -80);
            var mode = Physics.simulationMode;
            bool returned = false;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                for (int i = 0; i < 250; i++)
                {
                    view.transform.position = driver.vehicle.body.position + Vector3.forward * 5 - view.transform.forward * 32;
                    var before = car.body.position;
                    unit.DriveStep(.02f);
                    Tick.Invoke(car, null);
                    Physics.Simulate(.02f);
                    if (Vector3.Distance(before, car.body.position) > 5f)
                    {
                        Assert.IsFalse(returned, "Repeated relocation");
                        returned = true;
                        var planes = GeometryUtility.CalculateFrustumPlanes(view);
                        foreach (var point in new[] { before, car.body.position })
                            Assert.IsFalse(GeometryUtility.TestPlanesAABB(planes,
                                new Bounds(point + Vector3.up, new Vector3(5f, 2.5f, 5f))));
                        TestContext.WriteLine($"Gap after return: {driver.vehicle.body.position.z - car.body.position.z:F1} m");
                    }
                    float gap = Vector3.Distance(driver.vehicle.body.position, car.body.position);
                    if (returned && gap < 6f)
                    {
                        TestContext.WriteLine($"Caught up at {(i + 1) * .02f:F2} s");
                        return;
                    }
                }
                Assert.Fail("Patrol failed to get back alongside the moving player");
            }
            finally { Physics.simulationMode = mode; }
        }

        [Test]
        public void ReplacesWreckOutsideViewOnly()
        {
            var driver = StartPatrol(out var rear);
            SetMovingTarget(driver);
            var camera = new GameObject().AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.orthographic = true;
            camera.orthographicSize = 18;
            camera.transform.SetPositionAndRotation(new Vector3(0, 30, -66), Quaternion.Euler(90, 0, 0));
            var lead = rear.Partner;
            lead.transform.position = new Vector3(-5, .08f, -66);
            var car = lead.GetComponent<VehicleController>();
            car.ApplyEngineDamage(.8f);
            car.SetEngineRunning(false);
            Physics.SyncTransforms();
            for (int i = 0; i < 350; i++) lead.DriveStep(.02f);
            Assert.AreEqual(-66f, lead.transform.position.z, "Visible wreck moved");
            camera.transform.position = Vector3.up * 30;
            for (int i = 0; i < 350; i++) lead.DriveStep(.02f);
            Assert.IsTrue(car.EngineRunning);
            Assert.That(lead.transform.position.z, Is.InRange(-46f, -21f));
            Assert.IsTrue(lead.GetComponent<VehiclePaint>().Lightbar.Flashing);
        }

        [Test]
        public void RejoinsEvenWhenTheStraightApproachIsBlocked()
        {
            var driver = StartPatrol(out var rear);
            SetMovingTarget(driver);
            var camera = new GameObject().AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.orthographic = true;
            camera.orthographicSize = 16;
            camera.transform.SetPositionAndRotation(Vector3.up * 30f, Quaternion.Euler(90, 0, 0));
            var fence = new GameObject().AddComponent<BoxCollider>();
            fence.center = new Vector3(0, 1, -20);
            fence.size = new Vector3(28, 2, 1);
            var unit = rear.Partner;
            unit.transform.position = Vector3.back * 80;
            Physics.SyncTransforms();
            for (int i = 0; i < 320; i++) unit.DriveStep(.02f);
            Assert.That(unit.transform.position.magnitude, Is.InRange(20f, 50.5f));
            Assert.Greater(Mathf.Abs(unit.transform.position.x), 14f);
        }

        [Test]
        public void SliderResizesLivePatrolWithoutRestartingExistingCars()
        {
            var driver = StartPatrol(out var rear);
            var first = rear.Partner;
            var hud = driver.GetComponent<DrivingHUD>();
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            var body = first.GetComponent<Rigidbody>();
            var position = body.position;
            body.linearVelocity = Vector3.forward * 10f;
            Assert.AreEqual(2, hud.PursuitCount);
            foreach (int requested in new[] { 3, 4, 5, 1, 2, 5, 0, 8 })
            {
                int count = Mathf.Clamp(requested, 1, 5);
                Assert.IsTrue(hud.SetPursuitCount(editor, requested));
                Assert.AreEqual(count, hud.PursuitCount);
                var units = Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None);
                Assert.AreEqual(count, units.Length);
                Assert.AreEqual((count + 1) / 2, System.Array.FindAll(units, u => u.name.Contains("2109")).Length);
                Assert.AreEqual(1, System.Array.FindAll(units, u => u.Interceptor).Length);
                Assert.IsTrue(first.gameObject.activeSelf);
                Assert.AreEqual(position, body.position);
                Assert.AreEqual(10f, body.linearVelocity.z);
                foreach (var unit in units)
                {
                    Assert.IsTrue(unit.GetComponent<VehiclePaint>().Lightbar.Flashing);
                    foreach (var other in units)
                        if (other != unit) Assert.GreaterOrEqual(Vector3.Distance(unit.transform.position, other.transform.position), 5f);
                }
            }
            Assert.IsTrue(hud.TogglePursuit(editor));
            Assert.IsEmpty(Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None));
            Assert.IsTrue(hud.SetPursuitCount(editor, 1));
            Assert.IsEmpty(Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None));
            Assert.IsTrue(hud.TogglePursuit(editor));
            Assert.IsNull(first.Partner);
            Assert.IsTrue(first.Interceptor);
            Assert.AreEqual(5, Object.FindObjectsByType<MilitiaPursuit>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
        }

        [TestCase(1)]
        [TestCase(5)]
        public void SelectedPatrolBlocksExit(int count)
        {
            var driver = StartPatrol(out var rear);
            var hud = driver.GetComponent<DrivingHUD>();
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            Assert.IsTrue(hud.TogglePursuit(editor));
            SetMovingTarget(driver);
            driver.vehicle.body.constraints = RigidbodyConstraints.FreezeAll;
            Assert.IsTrue(hud.SetPursuitCount(editor, count));
            Assert.IsTrue(hud.TogglePursuit(editor));
            var units = Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None);
            var cars = System.Array.ConvertAll(units, unit => unit.GetComponent<VehicleController>());
            Assert.AreEqual(count, units.Length);
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                for (int i = 0; i < 400; i++)
                {
                    foreach (var unit in units) unit.DriveStep(.02f);
                    foreach (var car in cars) Tick.Invoke(car, null);
                    Physics.Simulate(.02f);
                }
                foreach (var car in cars) TestContext.WriteLine($"{car.name} {car.body.position} {car.SpeedKph:F1}");
                Assert.IsTrue(System.Array.Exists(cars, c => c.body.position.z > 2f && c.body.position.z < 5.5f &&
                    Mathf.Abs(c.body.position.x) < 1.5f && c.SpeedKph < 2f));
                if (count == 5)
                {
                    Assert.IsTrue(System.Array.Exists(cars, c => c.body.position.x > 2f && Mathf.Abs(c.body.position.z) < 4f));
                    Assert.IsTrue(System.Array.Exists(cars, c => c.body.position.x < -2f && Mathf.Abs(c.body.position.z) < 4f));
                    Assert.IsTrue(System.Array.Exists(cars, c => c.body.position.z < -3f && c.body.position.z > -6f));
                }
            }
            finally { Physics.simulationMode = mode; }
        }

        public enum Launch { Immediate, AfterFiveSeconds, RollingAt90Kph }
        static readonly Launch[] Starts = { Launch.Immediate, Launch.AfterFiveSeconds, Launch.RollingAt90Kph };

        [UnityTest]
        public IEnumerator PartnerBlocksAndDamagedCarReturnsAfterCrash([ValueSource(nameof(Starts))] Launch start)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            EditorSceneManager.playModeStartScene = null;
            yield return new EnterPlayMode();
            var driver = StartPatrol(out var rear);
            driver.walker.gameObject.SetActive(false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var target = Object.Instantiate(prefab, Vector3.up * .08f, Quaternion.identity).GetComponent<VehicleController>();
            driver.vehicle = target;
            var wall = new GameObject().AddComponent<BoxCollider>();
            wall.center = new Vector3(-9, 1, -12);
            wall.size = new Vector3(1, 2, 100);
            var lead = rear.Partner;
            var replacement = rear.GetComponent<VehicleController>();
            var damaged = lead.GetComponent<VehicleController>();
            yield return null;
            target.SetEngineRunning(true);
            lead.transform.SetPositionAndRotation(new Vector3(-5, .08f, -16), Quaternion.LookRotation(Vector3.left));
            damaged.body.linearVelocity = Vector3.left * 11f;
            int launch = start == Launch.AfterFiveSeconds ? 250 : 0;
            if (start == Launch.RollingAt90Kph)
            {
                target.body.linearVelocity = Vector3.forward * 25f;
                replacement.body.linearVelocity = Vector3.forward * 27f;
            }
            var cam = new GameObject().AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.orthographic = true;
            cam.orthographicSize = 15;
            cam.transform.rotation = Quaternion.Euler(90, 0, 0);
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                for (int i = 1; i <= 1100; i++)
                {
                    cam.transform.position = target.transform.position + Vector3.up * 32;
                    target.SetInput(i < launch ? 0 : 1, 0, i < launch);
                    rear.DriveStep(.02f);
                    lead.DriveStep(.02f);
                    Tick.Invoke(target, null);
                    Tick.Invoke(replacement, null);
                    Tick.Invoke(damaged, null);
                    Physics.Simulate(.02f);
                }
                var front = target.transform.InverseTransformPoint(replacement.body.position);
                var back = target.transform.InverseTransformPoint(damaged.body.position);
                TestContext.WriteLine($"After impact: {target.SpeedKph:F1} km/h, front {front}, rear {back}");
                Assert.Less(target.SpeedKph, 5f);
                Assert.That(front.z, Is.InRange(2f, 6f));
                Assert.That(back.z, Is.InRange(-6f, -2.5f));
                Assert.Less(damaged.SpeedKph, 5f);
            }
            finally { Physics.simulationMode = mode; }
            yield return new ExitPlayMode();
        }

        [Test]
        public void InterceptorUsesFreeSideAndHandsOffAfterMissedBlock()
        {
            var driver = StartPatrol(out var patrol);
            var hud = driver.GetComponent<DrivingHUD>();
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            Assert.IsTrue(hud.TogglePursuit(editor));
            SetMovingTarget(driver);
            var wall = new GameObject().AddComponent<BoxCollider>();
            wall.center = new Vector3(-3.3f, 1, 0);
            wall.size = new Vector3(1f, 2, 80);
            driver.vehicle.body.linearVelocity = Vector3.forward * 15;
            Assert.IsTrue(hud.TogglePursuit(editor));
            var interceptor = patrol.Partner;
            Assert.Greater(interceptor.transform.position.x, 2f);
            // The player swerves past the first block on the open side.
            interceptor.transform.position = new Vector3(0, .08f, 11);
            Physics.SyncTransforms();
            interceptor.DriveStep(.02f);
            driver.vehicle.transform.position = new Vector3(4, 0, 15);
            Physics.SyncTransforms();
            interceptor.DriveStep(.02f);
            Assert.IsTrue(patrol.Interceptor);
            Assert.IsFalse(interceptor.Interceptor);
        }

        [Test]
        public void CannotCallHalfAPairOnASingleParkingSpot()
        {
            var driver = StartPatrol(out var patrol);
            var hud = driver.GetComponent<DrivingHUD>();
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            Assert.IsTrue(hud.TogglePursuit(editor));
            var floor = System.Array.Find(Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None),
                c => c.size.x > 1000);
            floor.center = new Vector3(0, -.5f, -14);
            floor.size = new Vector3(3, 1, 5);
            Assert.IsTrue(MilitiaPursuit.TryFindSpawn(driver, out _));
            Assert.IsFalse(hud.TogglePursuit(editor));
            Assert.IsFalse(patrol.gameObject.activeSelf || patrol.Partner.gameObject.activeSelf);

            Assert.IsTrue(hud.SetPursuitCount(editor, 1));
            Assert.IsTrue(hud.TogglePursuit(editor));
            var single = Object.FindFirstObjectByType<MilitiaPursuit>();
            Assert.IsFalse(hud.SetPursuitCount(editor, 5));
            Assert.AreEqual(1, hud.PursuitCount);
            Assert.IsTrue(single.isActiveAndEnabled && single.Interceptor);
            Assert.IsTrue(hud.TogglePursuit(editor));
        }

        [Test]
        public void BothCarsGetAroundGopniksAndResumePursuit()
        {
            var driver = StartPatrol(out var rear);
            SetMovingTarget(driver);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Gopnik/Gopnik.prefab");
            var lead = rear.Partner;
            var chaser = rear.GetComponent<VehicleController>();
            var blocker = lead.GetComponent<VehicleController>();
            var first = Object.Instantiate(prefab, rear.transform.position + Vector3.forward * 2.6f, Quaternion.identity);
            var second = Object.Instantiate(prefab, lead.transform.position + Vector3.forward * 2.6f, Quaternion.identity);
            var wall = new GameObject().AddComponent<BoxCollider>();
            wall.center = new Vector3(5, 1, 0);
            wall.size = new Vector3(1, 2, 80);
            float separation = float.PositiveInfinity;
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                for (int i = 0; i < 600; i++)
                {
                    rear.DriveStep(.02f);
                    lead.DriveStep(.02f);
                    Tick.Invoke(chaser, null);
                    Tick.Invoke(blocker, null);
                    Physics.Simulate(.02f);
                    CheckSpace(chaser, first);
                    CheckSpace(chaser, second);
                    CheckSpace(blocker, first);
                    CheckSpace(blocker, second);
                }
                Assert.Greater(separation, 1.12f);
                Assert.Greater(chaser.body.position.z, -8f);
                Assert.Greater(blocker.body.position.z, 3f);
            }
            finally { Physics.simulationMode = mode; }

            void CheckSpace(VehicleController unit, GameObject actor)
            {
                var local = unit.transform.InverseTransformPoint(actor.transform.position);
                if (Mathf.Abs(local.z) < 2f) separation = Mathf.Min(separation, Mathf.Abs(local.x));
            }
        }

        [Test]
        public void GoesAroundPedestrianAtBumper()
        {
            var driver = StartPatrol(out var patrol);
            var body = patrol.GetComponent<Rigidbody>();
            var npc = new GameObject("Gopnik").AddComponent<CharacterController>();
            npc.height = 1.8f;
            npc.radius = .29f;
            npc.center = Vector3.up * .9f;
            npc.transform.position = new Vector3(0, 0, -11.4f);
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                float space = 100f;
                for (int i = 0; i < 500; i++)
                {
                    patrol.DriveStep(.02f);
                    Tick.Invoke(patrol.GetComponent<VehicleController>(), null);
                    Physics.Simulate(.02f);
                    var side = patrol.transform.InverseTransformPoint(npc.transform.position);
                    if (Mathf.Abs(side.z) < 2) space = Mathf.Min(space, Mathf.Abs(side.x));
                }
                Assert.Greater(space, 1.13f);
                Assert.Greater(body.position.z, -6f);
            }
            finally { Physics.simulationMode = mode; }
        }

        [Test]
        public void RearCarTakesOverWhenInterceptorStalls()
        {
            var driver = StartPatrol(out var rear);
            SetMovingTarget(driver);
            var lead = rear.Partner;
            var engine = lead.GetComponent<VehicleController>();
            engine.SetEngineRunning(false);
            rear.DriveStep(.02f);
            Assert.IsTrue(rear.Interceptor);
            Assert.IsFalse(lead.Interceptor);
            for (int i = 0; i < 40; i++) lead.DriveStep(.02f);
            Assert.IsTrue(engine.EngineRunning || engine.EngineStarting);
        }

        [Test]
        public void CatchUpPowerFadesOutBesidePlayer()
        {
            var driver = StartPatrol(out var patrol);
            SetMovingTarget(driver);
            var car = patrol.GetComponent<VehicleController>();
            float normal = car.rearWheelTorque;
            driver.vehicle.body.linearVelocity = Vector3.forward * 22;
            patrol.transform.position = new Vector3(0, 0, -26);
            for (int i = 0; i < 25; i++) patrol.DriveStep(.02f);
            Assert.Greater(car.rearWheelTorque, normal * 1.5f);
            patrol.transform.position = new Vector3(3, 0, -1);
            for (int i = 0; i < 25; i++) patrol.DriveStep(.02f);
            Assert.AreEqual(normal, car.rearWheelTorque);
        }

        [TestCase(0f)]
        [TestCase(1.5f)]
        [TestCase(10f)]
        public void PeelsOffFromBumperAndBlocksEvenAtWalkingSpeed(float speed)
        {
            var driver = StartPatrol(out var rear);
            SetMovingTarget(driver);
            var lead = rear.Partner;
            var blocker = lead.GetComponent<VehicleController>();
            var chaser = rear.GetComponent<VehicleController>();
            // Both cars have fallen in line after a narrow passage or a bump.
            lead.transform.position = new Vector3(0, .08f, -4.2f);
            rear.transform.position = new Vector3(0, .08f, -12);
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                bool passed = false, blocked = false;
                for (int i = 0; i < 650; i++)
                {
                    driver.vehicle.body.linearVelocity = Vector3.forward * speed;
                    rear.DriveStep(.02f);
                    lead.DriveStep(.02f);
                    Tick.Invoke(chaser, null);
                    Tick.Invoke(blocker, null);
                    Physics.Simulate(.02f);
                    var p = blocker.body.position - driver.vehicle.body.position;
                    if (p.z > 2f && Mathf.Abs(p.x) > 2f) passed = true;
                    if (passed && p.z > 3f && Mathf.Abs(p.x) < 1.3f && blocker.ForwardSpeed < speed + .5f)
                    {
                        blocked = true;
                        break;
                    }
                }
                Assert.IsTrue(passed, "Did not pass after contact");
                Assert.IsTrue(blocked, "Did not cut across the player's lane");
            }
            finally { Physics.simulationMode = mode; }
        }

        // Accelerate halfway through the cut-in, then in a separate run after the block.
        static readonly int[] SnowLaunch = { 140, 300 };

        [UnityTest]
        public IEnumerator PassOnCourtyardSnow([ValueSource(nameof(SnowLaunch))] int launch)
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.CourtyardPath);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            yield return null;
            var hud = Object.FindFirstObjectByType<DrivingHUD>();
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            var street = Object.FindFirstObjectByType<Driving.Streets.StreetWorkshop>();
            var driver = hud.driver;
            driver.walker.gameObject.SetActive(false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var pos = new Vector3(0, 0, -37);
            bool clear = false;
            for (int i = 0; i < 28; i++)
            {
                pos.x = (i % 2 == 0 ? -1 : 1) * (i / 2 * 4);
                pos.y = street.HeightAt(pos);
                clear = !Physics.CheckBox(new Vector3(pos.x, pos.y + 1, 0), new Vector3(4.6f, .6f, 54f),
                    Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                if (clear) break;
            }
            if (!clear)
            {
                yield return new ExitPlayMode();
                Assert.Ignore("No clear test lane on this courtyard layout.");
            }
            var target = Object.Instantiate(prefab, pos + Vector3.up * .08f, Quaternion.identity).GetComponent<VehicleController>();
            editor.RegisterVehicle(target);
            driver.vehicle = target;
            yield return null;
            Assert.IsTrue(hud.TogglePursuit(editor));
            var rear = System.Array.Find(Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None), c => !c.Interceptor);
            var lead = rear.Partner;
            var blocker = lead.GetComponent<VehicleController>();
            var chaser = rear.GetComponent<VehicleController>();
            yield return null;
            target.SetEngineRunning(true);
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                bool passed = false, blocked = false;
                for (int i = 0; i < 650; i++)
                {
                    target.SetInput(i < launch ? 0 : 1, 0, i < launch);
                    rear.DriveStep(.02f);
                    lead.DriveStep(.02f);
                    Tick.Invoke(target, null);
                    Tick.Invoke(chaser, null);
                    Tick.Invoke(blocker, null);
                    Physics.Simulate(.02f);
                    var p = target.transform.InverseTransformPoint(blocker.body.position);
                    if (p.z > 2f && Mathf.Abs(p.x) > 1.9f) passed = true;
                    if (passed && p.z > 3f && Mathf.Abs(p.x) < 1.4f && blocker.ForwardSpeed < target.ForwardSpeed + .5f)
                    {
                        blocked = true;
                    }
                }
                Assert.IsTrue(passed);
                TestContext.WriteLine($"Snow final {target.SpeedKph:F1} km/h, lead {blocker.body.position - target.body.position}");
                Assert.Less(target.SpeedKph, 5f);
                var stop = target.transform.InverseTransformPoint(blocker.body.position);
                Assert.That(stop.z, Is.InRange(2f, 7f));
                Assert.Less(Mathf.Abs(stop.x), 1.5f);
                Assert.IsTrue(target.EngineRunning);
                Assert.IsTrue(blocked);
            }
            finally { Physics.simulationMode = mode; }
            yield return new ExitPlayMode();
        }

        public enum RunUp { Rolling, Returning, Behind }

        [TestCase(20f, RunUp.Rolling, 1)]
        [TestCase(30f, RunUp.Rolling, 1)]
        [TestCase(30f, RunUp.Rolling, -1)]
        [TestCase(30f, RunUp.Returning, 1)]
        [TestCase(30f, RunUp.Returning, -1)]
        [TestCase(30f, RunUp.Behind, 1)]
        [TestCase(35f, RunUp.Behind, -1)]
        public void TwoCarsPassAndBlockAgainAfterDodge(float speed, RunUp start, int side)
        {
            var driver = StartPatrol(out _);
            var hud = driver.GetComponent<DrivingHUD>();
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            Assert.IsTrue(hud.TogglePursuit(editor));
            SetMovingTarget(driver);
            var target = driver.vehicle.body;
            target.linearVelocity = Vector3.forward * speed;
            Assert.IsTrue(hud.SetPursuitCount(editor, 3));
            Assert.IsTrue(hud.TogglePursuit(editor));
            var units = Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None);
            var cars = System.Array.ConvertAll(units, u => u.GetComponent<VehicleController>());
            var view = Overhead(12);
            if (start == RunUp.Returning)
            {
                for (int j = 0; j < cars.Length; j++)
                    units[j].transform.position = new Vector3(0, .08f, -85 - 7 * j);
            }
            else if (start == RunUp.Behind)
            {
                for (int j = 0; j < cars.Length; j++)
                {
                    units[j].transform.position += Vector3.back * 8;
                    cars[j].body.linearVelocity = Vector3.forward * (speed - 2f);
                }
            }
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                int first = -1, dodge = -1, second = -1;
                bool left = false, right = false;
                // The dummy holds road speed, then changes lanes by 3.5 m in half a second.
                for (int i = 0; i < 425; i++)
                {
                    view.transform.position = target.position + Vector3.up * 35;
                    target.linearVelocity = Vector3.forward * speed;
                    if (dodge >= 0 && i - dodge <= 25) target.linearVelocity += Vector3.right * (7f * side);
                    foreach (var unit in units) unit.DriveStep(.02f);
                    foreach (var car in cars) Tick.Invoke(car, null);
                    Physics.Simulate(.02f);
                    for (int j = 0; j < units.Length; j++)
                    {
                        var car = cars[j];
                        var d = car.body.position - target.position;
                        if (d.z > 2f && dodge < 0)
                        {
                            if (d.x < -1.9f) left = true;
                            if (d.x > 1.9f) right = true;
                        }
                        if (d.z < 3f || d.z > 20f || Mathf.Abs(d.x) > 1.4f || car.BrakeAmount < .35f) continue;
                        if (first < 0) { first = j; dodge = i; }
                        else if (j != first && i - dodge >= 25) second = i;
                    }
                    if (second >= 0) break;
                }
                TestContext.WriteLine($"First block at {dodge * .02f:F2}s, next after {(second - dodge) * .02f:F2}s");
                Assert.IsTrue(left && right, "Both flanks must pass before the first roadblock");
                Assert.That(dodge, Is.InRange(1, start == RunUp.Rolling ? 240 : 290));
                Assert.That(second - dodge, Is.InRange(25, 125), "No second car blocking the new line within 2.5 s");
            }
            finally { Physics.simulationMode = mode; }
        }

        static readonly int[] ReturningCounts = { 1, 2, 3, 4, 5 };

        [UnityTest]
        public IEnumerator RejoinAttacksAtFullThrottle([ValueSource(nameof(ReturningCounts))] int count)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            EditorSceneManager.playModeStartScene = null;
            yield return new EnterPlayMode();
            var driver = StartPatrol(out _);
            driver.walker.gameObject.SetActive(false);
            driver.walker = null;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/{Models[0]}.prefab");
            var target = Object.Instantiate(prefab, Vector3.up * .08f, Quaternion.identity).GetComponent<VehicleController>();
            driver.vehicle = target;
            var hud = driver.GetComponent<DrivingHUD>();
            Assert.IsTrue(hud.SetPursuitCount(Object.FindFirstObjectByType<CourtyardObjectEditor>(), count));
            var units = Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None);
            Assert.AreEqual(count, units.Length);
            var view = Overhead(12);
            yield return null;
            target.SetEngineRunning(true);
            target.SetInput(1, 0, false);
            target.body.linearVelocity = Vector3.forward * (count == 3 || count == 4 ? 18f : 30f);
            for (int j = 0; j < units.Length; j++)
                units[j].transform.position = new Vector3(0, .08f, -85 - 7 * j);
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                bool returned = false, passed = false, blocked = false, hitQuarter = false, spun = false;
                for (int i = 1; i <= 400; i++)
                {
                    view.transform.position = target.body.position + Vector3.up * 35;
                    foreach (var unit in units)
                    {
                        unit.DriveStep(.02f);
                        Tick.Invoke(unit.GetComponent<VehicleController>(), null);
                    }
                    Tick.Invoke(target, null);
                    Physics.Simulate(.02f);
                    foreach (var unit in units)
                    {
                        var car = unit.GetComponent<VehicleController>();
                        var d = target.transform.InverseTransformPoint(car.body.position);
                        if (unit.Interceptor)
                        {
                            if (d.z > -25f) returned = true;
                            if (count == 1 && returned && !passed)
                                Assert.Less(car.BrakeAmount, .1f, $"Braking on an open straight at {d}");
                            if (d.z > 4f && Mathf.Abs(d.x) > 2f) passed = true;
                            if (passed && d.z > 3f && Mathf.Abs(d.x) < 1.25f &&
                                car.BrakeAmount > .5f && car.ForwardSpeed < target.ForwardSpeed) blocked = true;
                        }
                        else if (unit.Partner && d.z > -3.8f && d.z < -.5f && Mathf.Abs(d.x) < 2.3f &&
                            Mathf.Abs(target.body.angularVelocity.y) > .25f) hitQuarter = true;
                    }
                    if (hitQuarter && Vector3.Angle(target.transform.forward, Vector3.forward) > 25f) spun = true;
                    if (count == 1 ? blocked : spun)
                    {
                        TestContext.WriteLine($"{count} car(s), block={blocked}, spin={spun} at {i*.02f:F2}s");
                        break;
                    }
                }
                Assert.IsTrue(returned);
                if (count == 1) Assert.IsTrue(blocked, "Solo car never overtook and braked in the player's lane");
                else Assert.IsTrue(spun, "Second attacker never turned the player with a rear-quarter hit");
            }
            finally { Physics.simulationMode = mode; }
            yield return new ExitPlayMode();
        }

        static readonly string[] Models = {
            "VAZ2107/VAZ2107 Parked", "VAZ2109/VAZ2109 Parked", "MercedesW140/MercedesW140 Parked"
        };

        [UnityTest]
        public IEnumerator PairPressesFromBehindAndBlocksFullThrottleCar([ValueSource(nameof(Models))] string model)
            => BlockFullThrottleCar(model, 2);

        [UnityTest]
        public IEnumerator FiveCarsBlockFullThrottleCar() => BlockFullThrottleCar(Models[0], 5);

        static IEnumerator BlockFullThrottleCar(string model, int count)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            EditorSceneManager.playModeStartScene = null;
            yield return new EnterPlayMode();
            var driver = StartPatrol(out var patrol);
            driver.walker.gameObject.SetActive(false);
            driver.walker = null;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/{model}.prefab");
            var target = Object.Instantiate(prefab, Vector3.up * .08f, Quaternion.identity).GetComponent<VehicleController>();
            driver.vehicle = target;
            var hud = driver.GetComponent<DrivingHUD>();
            Assert.IsTrue(hud.SetPursuitCount(Object.FindFirstObjectByType<CourtyardObjectEditor>(), count));
            var support = new System.Collections.Generic.List<MilitiaPursuit>(
                Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None));
            support.Remove(patrol);
            support.Remove(patrol.Partner);
            Assert.AreEqual(count - 2, support.Count);
            yield return null;
            target.SetEngineRunning(true);
            target.SetInput(1, 0, false);
            var car = patrol.GetComponent<VehicleController>();
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                var interceptor = patrol.Partner;
                var blocker = interceptor.GetComponent<VehicleController>();
                bool pressed = false, passed = false, blocked = false;
                float peakWhileHeld = 0;
                for (int i = 1; i <= 800; i++)
                {
                    patrol.DriveStep(.02f);
                    interceptor.DriveStep(.02f);
                    foreach (var unit in support)
                    {
                        unit.DriveStep(.02f);
                        Tick.Invoke(unit.GetComponent<VehicleController>(), null);
                    }
                    Tick.Invoke(target, null);
                    Tick.Invoke(car, null);
                    Tick.Invoke(blocker, null);
                    Physics.Simulate(.02f);
                    var relative = target.transform.InverseTransformPoint(blocker.body.position);
                    float distance = Vector3.Distance(target.body.position, car.body.position);
                    if (i > 700) peakWhileHeld = Mathf.Max(peakWhileHeld, target.SpeedKph);
                    if (distance < 5f) pressed = true;
                    if (relative.z > 4.5f && Mathf.Abs(relative.x) > 2f) passed = true;
                    if (!blocked && passed && relative.z > 4f && Mathf.Abs(relative.x) < 1.25f &&
                        blocker.BrakeAmount > .5f && blocker.ForwardSpeed < target.ForwardSpeed)
                    {
                        TestContext.WriteLine($"Blocked at {i * .02f:F2}s, lead {relative.z:F1}m");
                        blocked = true;
                    }
                }
                foreach (var unit in support)
                    TestContext.WriteLine($"{unit.name} {target.transform.InverseTransformPoint(unit.transform.position)}");
                Assert.IsTrue(passed, "Interceptor never overtook");
                Assert.IsTrue(blocked, "Interceptor never braked in front");
                TestContext.WriteLine($"Final {target.SpeedKph:F1} km/h, rear {car.body.position - target.body.position}");
                Assert.IsTrue(pressed, "Rear car never closed the gap");
                Assert.Less(peakWhileHeld, 5f, "Hold the player at a near stop for at least two seconds under full throttle");
            }
            finally { Physics.simulationMode = mode; }
            yield return new ExitPlayMode();
        }

        [TestCase(16f, 150)]
        [TestCase(30f, 250)]
        public void CalledAtSpeedPatrolStartsBehindTheMovingCar(float speed, int steps)
        {
            var driver = StartPatrol(out var patrol);
            var hud = driver.GetComponent<DrivingHUD>();
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            Assert.IsTrue(hud.TogglePursuit(editor));
            SetMovingTarget(driver);
            driver.vehicle.body.linearVelocity = Vector3.forward * speed;
            Assert.IsTrue(hud.TogglePursuit(editor));
            var car = patrol.GetComponent<VehicleController>();
            Assert.That(car.ForwardSpeed, Is.InRange(speed, speed + 3f));
            Simulate(patrol, steps, driver.vehicle.body);
            Assert.That(driver.vehicle.body.position.z - car.body.position.z, Is.InRange(4f, 7f));
        }

        [Test]
        public void PatrolDrivesAroundNewObstacle()
        {
            StartPatrol(out var patrol);
            var block = new GameObject().AddComponent<BoxCollider>();
            block.center = new Vector3(0, 1, -6f);
            block.size = new Vector3(2, 2, 2);
            Simulate(patrol, 300);
            Assert.Less(patrol.transform.position.magnitude, 5.5f);
            Assert.Greater(Mathf.Abs(patrol.transform.position.x), 1.5f);
        }

        [Test]
        public void PatrolBrakesForWalkerThenFollowsMovingCarAroundCorner()
        {
            var driver = StartPatrol(out var patrol);
            var car = patrol.GetComponent<VehicleController>();
            Simulate(patrol, 300);
            Assert.Greater(car.body.position.z, -5.5f);
            Assert.Less(car.SpeedKph, 1f);
            SetMovingTarget(driver);
            driver.vehicle.body.linearVelocity = Vector3.forward * 7;
            Simulate(patrol, 200, driver.vehicle.body);
            driver.vehicle.body.linearVelocity = Vector3.right * 6;
            Simulate(patrol, 220, driver.vehicle.body);
            Assert.Greater(car.body.position.x, 10f, car.body.position.ToString());
            Assert.Less(Vector3.Distance(car.body.position, driver.vehicle.body.position), 14f);
        }

        static readonly string[] Scenes = { SceneModeSwitch.CourtyardPath, SceneModeSwitch.GamePath };

        [UnityTest]
        public IEnumerator PatrolFlashesApproachesAndCanBeRecalled(
            [ValueSource(nameof(Scenes))] string scene)
        {
            EditorSceneManager.OpenScene(scene);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(scene);
            yield return new EnterPlayMode();
            Assert.AreEqual(scene, UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
            yield return null;
            var hud = Object.FindFirstObjectByType<DrivingHUD>();
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            var cars = hud.driver.vehicles.Length;
            Assert.IsTrue(hud.TogglePursuit(editor));
            var pair = Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None);
            Assert.AreEqual(2, pair.Length);
            Assert.AreNotEqual(pair[0].Interceptor, pair[1].Interceptor);
            CollectionAssert.AreEquivalent(new[] { "ВАЗ-2106 · Милиция", "ВАЗ-2109 · Милиция" },
                new[] { pair[0].name, pair[1].name });
            Assert.Greater(Vector3.Distance(pair[0].transform.position, pair[1].transform.position), 5f);
            var walker = hud.driver.walker.transform;
            var initial = new float[pair.Length];
            for (int i = 0; i < pair.Length; i++)
                initial[i] = Vector3.Distance(pair[i].transform.position, walker.position);
            foreach (var patrol in pair)
            {
                var paint = patrol.GetComponent<VehiclePaint>();
                Assert.AreEqual("Милиция", paint.ColourName);
                Assert.IsTrue(paint.Lightbar.Flashing);
                Assert.IsTrue(paint.Lightbar.GetComponent<AudioSource>().isPlaying);
                Assert.IsFalse(patrol.GetComponent<ParkedVehicle>().enabled);
            }
            Assert.AreEqual(cars, hud.driver.vehicles.Length);
            float start = Time.time;
            float deadline = Time.realtimeSinceStartup + 20f;
            while (Time.time < start + 3f && Time.realtimeSinceStartup < deadline) yield return null;
            for (int i = 0; i < pair.Length; i++)
                Assert.Less(Vector3.Distance(pair[i].transform.position, walker.position), initial[i] - 2f);
            Assert.IsTrue(hud.TogglePursuit(editor));
            foreach (var patrol in pair)
            {
                Assert.IsFalse(patrol.gameObject.activeSelf);
                Assert.IsFalse(patrol.GetComponent<VehiclePaint>().Lightbar.Flashing);
                Assert.IsFalse(patrol.GetComponent<VehiclePaint>().Lightbar.GetComponent<AudioSource>().isPlaying);
            }
            Assert.IsTrue(hud.TogglePursuit(editor));
            CollectionAssert.AreEquivalent(pair, Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None));
            foreach (var patrol in pair)
            {
                Assert.Greater(Vector3.Distance(patrol.transform.position, walker.position), 8f);
                Assert.IsTrue(patrol.GetComponent<VehiclePaint>().Lightbar.Flashing);
                Assert.IsTrue(patrol.GetComponent<VehiclePaint>().Lightbar.GetComponent<AudioSource>().isPlaying);
            }
            Assert.IsTrue(hud.SetPursuitCount(editor, 5));
            yield return null;
            Assert.AreEqual(5, Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None).Length);
            Assert.IsTrue(hud.SetPursuitCount(editor, 1));
            Assert.AreEqual(1, Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None).Length);
            Assert.IsTrue(hud.TogglePursuit(editor));
            Assert.IsEmpty(Object.FindObjectsByType<MilitiaPursuit>(FindObjectsSortMode.None));
            Assert.AreEqual(cars, hud.driver.vehicles.Length);
            yield return new ExitPlayMode();
        }
    }
}
