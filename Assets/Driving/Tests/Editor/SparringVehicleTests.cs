using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class SparringVehicleTests
    {
        [UnityTest]
        public IEnumerator ZhiguliKeepCentrePillarsAndFrontJambsAfterDoorLoss()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var cars = Object.FindFirstObjectByType<VehicleInput>().vehicles
                .Where(c => c.name.Contains("2106") || c.name.Contains("2107")).ToArray();
            Assert.That(cars, Has.Length.EqualTo(3));
            foreach (var car in cars)
            {
                var panels = car.GetComponent<VehicleInteractions>();
                for (int i = 0; i < 4; i++)
                {
                    panels.BlastDoor(i, true);
                    Assert.IsTrue(panels.IsDoorDetached(i));
                }

                // Probe the visible shell alone, excluding seats, loose doors and physics proxies.
                var meshes = car.GetComponentsInChildren<MeshFilter>();
                var shell = meshes.Single(f => f.name == "Body");
                var liner = meshes.Single(f => f.name == "VAZ2107 Bay Liner");
                Assert.That(liner.sharedMesh.bounds.min.z, Is.GreaterThan(.93f),
                    $"{car.name} engine bay liner protrudes into the front doorway");
                var probe = new GameObject("Body surface probe").AddComponent<MeshCollider>();
                probe.sharedMesh = shell.sharedMesh;
                foreach (int side in new[] { -1, 1 })
                {
                    for (int cm = 35; cm <= 135; cm += 5)
                    {
                        var ray = new Ray(new Vector3(side, cm * .01f, .008f), Vector3.left * side);
                        Assert.IsTrue(probe.Raycast(ray, out _, .49f), $"{car.name}, side {side}, height {cm} cm");
                    }
                    // Look forward from the doorway into the reveal between the fender and the footwell.
                    for (int cm = 36; cm <= 86; cm += 5)
                    {
                        var ray = new Ray(new Vector3(side * .72f, cm * .01f, .8f), Vector3.forward);
                        Assert.IsTrue(probe.Raycast(ray, out _, .17f),
                            $"{car.name} front jamb, side {side}, height {cm} cm");
                    }
                }
                Object.Destroy(probe.gameObject);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator MovingAwayLeavesTheDoorOpenAndAllowsReentry()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            var hero = driver.walker;
            var follow = Camera.main.GetComponent<TopDownCamera>();
            var hips = hero.animator.GetBoneTransform(HumanBodyBones.Hips);
            const float dt = 1f / 60;
            foreach (var car in driver.vehicles)
            {
                if (car.TryGetComponent<ArticulatedBus>(out _)) continue; // Instant boarding, no door animation.
                var panels = car.GetComponent<VehicleInteractions>();
                var door = panels.panels[0];
                float Angle() => Quaternion.Angle(panels.ClosedPanelRotation(0), door.localRotation);
                hero.SetWalking(true, car.transform.TransformPoint(-2.2f, .02f, -.21f));
                hero.transform.rotation = car.transform.rotation * Quaternion.Euler(0, 90, 0);
                hero.animator.Update(0f);
                Physics.SyncTransforms();
                Assert.IsTrue(driver.BeginEnterNearestVehicle(), car.name);
                // Interrupt the 2107 mid-pull, the other cars after opening,
                // and the initially open car as soon as entry begins.
                float threshold = car.name.Contains("2107") ? 12f : 54f;
                for (int i = 0; i < 240 && Angle() < threshold; i++) driver.AdvanceDoorTransition(dt);
                var stick = new GamepadControls.Frame { Move = Vector2.left, RunHeld = true };
                driver.AdvanceBoardingInput(dt, stick, controlsActive: false);
                Assert.IsTrue(driver.IsTransitioning);
                float angle = Angle();
                Assert.GreaterOrEqual(angle, threshold);
                var before = hips.position;
                driver.AdvanceBoardingInput(dt, stick);
                Assert.IsFalse(driver.IsTransitioning, car.name);
                Assert.IsNull(driver.vehicle);
                Assert.IsTrue(hero.IsWalking && hero.controller.enabled && !hero.ControlsLocked);
                Assert.IsTrue(hero.animator.enabled);
                Assert.IsFalse(follow.Boarding);
                Assert.AreSame(hero.transform, follow.target);
                Assert.That(Angle(), Is.EqualTo(angle).Within(.1f), "Door snapped shut on cancellation");
                Assert.Less(Vector3.Distance(hips.position, before), .2f, car.name + " jumped back to the original approach position");
                var start = hero.transform.position;
                for (int i = 0; i < 30; i++)
                {
                    panels.Advance(dt);
                    Assert.GreaterOrEqual(Angle(), angle - .1f, "Door reversed as the hand let go");
                    hero.MoveWithStick(Vector2.left, car.transform.rotation, dt, runHeld: true);
                    panels.StepDoorPhysics(dt);
                }
                Assert.IsTrue(hero.IsRunning);
                Assert.Greater(Vector3.Dot(start - hero.transform.position, car.transform.right), .25f);
                Assert.IsTrue(panels.IsPanelOpen(0));
                Assert.Greater(Angle(), 50f);

                hero.SetWalking(true, car.transform.TransformPoint(-1.35f, .02f, -.15f));
                Assert.IsTrue(driver.BeginEnterNearestVehicle());
                Assert.Greater(Angle(), 50f);
                var motion = hero.animator.GetComponent<MixamoCarEntry>();
                for (int i = 0; i < 240 && !motion.SeatContact; i++) driver.AdvanceDoorTransition(dt);
                Assert.IsTrue(motion.SeatContact);
                driver.AdvanceBoardingInput(8f, stick);
                Assert.AreSame(car, driver.vehicle);
                Assert.IsFalse(panels.IsPanelOpen(0));
                Assert.IsTrue(driver.ExitVehicle());
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator BoardingKeepsTheWalkingViewAndSmoothlyFollowsTheCar()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            var view = Camera.main;
            var follow = view.GetComponent<TopDownCamera>();
            var car = driver.vehicles.Single(c => c.TryGetComponent<VehicleInteractions>(out var doors) && doors.IsPanelOpen(0));
            driver.walker.SetWalking(true, car.transform.TransformPoint(-1.35f, .02f, -.15f));
            follow.ApplyMouseLook(Vector2.right * 8, 3f, wheelDrag: true);
            for (int i = 0; i < 80; i++) follow.FollowStep(.02f);
            float walkingScale = follow.HeightScale;
            var position = view.transform.position;
            var rotation = view.transform.rotation;
            float lens = view.fieldOfView;
            Assert.IsTrue(driver.BeginEnterNearestVehicle());
            Assert.That(follow.target, Is.SameAs(car.transform));
            Assert.IsTrue(follow.Boarding);
            follow.FollowStep(1f / 60f);
            Assert.That(Vector3.Distance(view.transform.position, position), Is.LessThan(.25f));
            Assert.That(Quaternion.Angle(view.transform.rotation, rotation), Is.LessThan(1f));
            Assert.That(view.fieldOfView, Is.EqualTo(lens).Within(1f));
            Assert.That(follow.HeightScale, Is.EqualTo(walkingScale));
            yield return null;
            Assert.That(Camera.main, Is.SameAs(view));
            Assert.That(follow.isActiveAndEnabled, Is.True);
            driver.AdvanceDoorTransition(8f);
            Assert.That(driver.vehicle, Is.SameAs(car));
            Assert.IsFalse(follow.Boarding);
            Assert.IsTrue(driver.BeginExitVehicle());
            driver.AdvanceDoorTransition(8f);
            yield return null;
            Assert.That(Camera.main, Is.SameAs(view));
            Assert.IsTrue(follow.isActiveAndEnabled);
            Assert.That(follow.target, Is.SameAs(driver.walker.transform));
            Assert.That(follow.HeightScale, Is.EqualTo(walkingScale));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator OpenDriverDoorStaysStillUntilTheDriverSitsAndPullsItShut()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            var car = driver.vehicles.Single(c => c.TryGetComponent<VehicleInteractions>(out var doors) && doors.IsPanelOpen(0));
            Assert.That(car.name, Does.Contain("2107"));
            var panels = car.GetComponent<VehicleInteractions>();
            var door = panels.panels[0];
            float Angle() => Quaternion.Angle(panels.ClosedPanelRotation(0), door.localRotation);
            float initial = Angle(), previous = initial;
            Assert.That(initial, Is.EqualTo(58f).Within(.1f));
            var hero = driver.walker;
            hero.SetWalking(true, car.transform.TransformPoint(-1.22f, 0f, -.15f));
            hero.transform.rotation = car.transform.rotation * Quaternion.Euler(0, 90, 0);
            yield return null;
            var hip = hero.animator.GetBoneTransform(HumanBodyBones.Hips);
            var wrist = hero.animator.GetBoneTransform(HumanBodyBones.LeftHand);
            float HipX() => car.transform.InverseTransformPoint(hip.position).x;
            float standing = HipX();
            Assert.IsTrue(driver.BeginEnterNearestVehicle());
            bool pulling = false, reachedHandle = false;
            for (int i = 0; i < 300 && driver.IsTransitioning; i++)
            {
                driver.AdvanceDoorTransition(1f / 60f);
                float angle = Angle();
                float wristX = car.transform.InverseTransformPoint(wrist.position).x;
                Assert.That(HipX(), Is.GreaterThanOrEqualTo(standing - .05f), "No step away from the open doorway");
                if (HipX() < -.5f)
                {
                    Assert.That(angle, Is.EqualTo(initial).Within(.1f), "Door moved before seat contact");
                    if (HipX() > -.8f) Assert.That(wristX, Is.GreaterThan(HipX() - .35f), "Reached out before sitting");
                }
                else if (wristX < -1f) reachedHandle = true;
                Assert.That(angle, Is.LessThanOrEqualTo(previous + .05f), "Door opened again");
                if (angle > 5 && angle < 50) pulling = true;
                previous = angle;
            }
            Assert.That(reachedHandle, Is.True);
            Assert.That(pulling, Is.True);
            Assert.That(driver.vehicle, Is.SameAs(car));
            Assert.That(panels.IsPanelOpen(0), Is.False);
            Assert.That(Angle(), Is.LessThan(.1f));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PatrolCarsStayTogetherAndWalkingUsesCameraDirection()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneModeSwitch.SparringPath);
            yield return null;

            var driver = Object.FindFirstObjectByType<VehicleInput>();
            var camera = Camera.main.GetComponent<TopDownCamera>();
            Assert.That(driver.vehicles, Has.Length.EqualTo(11));
            var uaz = driver.vehicles.Single(c => c.transform.Find("UAZ31512"));
            Assert.That(uaz.transform.position.x, Is.EqualTo(-18.5f).Within(.1f));
            Assert.IsTrue(uaz.HandbrakeApplied);
            Assert.IsFalse(uaz.EngineRunning);
            Assert.IsFalse(uaz.GetComponent<VehiclePaint>().Lightbar.Flashing);
            var bmw = driver.vehicles.Single(c => c.transform.Find("BMW_E34"));
            Assert.That(bmw.GetComponent<VehiclePaint>().ColourName, Is.EqualTo("086 Schwarz"));
            Assert.That(bmw.transform.position.x, Is.EqualTo(7f).Within(.1f));
            var bus = driver.vehicles.Single(c => c.TryGetComponent<ArticulatedBus>(out _));
            var roofSnow = bus.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.name is "Снег · Body" or "Снег · Bellows").ToArray();
            Assert.That(roofSnow, Has.Length.EqualTo(3));
            Assert.IsFalse(roofSnow.Any(r => r.enabled));
            Assert.IsTrue(bus.HandbrakeApplied);
            Assert.IsFalse(bus.EngineRunning);
            Assert.That(bus.transform.position.x, Is.EqualTo(11f).Within(.1f));
            Assert.That(camera.isActiveAndEnabled, Is.True);
            Assert.That(camera.target, Is.SameAs(driver.walker.transform));
            Assert.That(camera.Driver, Is.SameAs(driver));
            Assert.That(camera.OverheadView, Is.True);
            var six = driver.vehicles.Single(c => c.name.Contains("2106"));
            var nine = driver.vehicles.Single(c => c.name.Contains("2109"));
            Assert.That(six.transform.position.x, Is.EqualTo(-11f).Within(.1f));
            Assert.That(nine.transform.position.x, Is.EqualTo(-14.5f).Within(.1f));
            Assert.That(uaz.transform.position.z, Is.EqualTo(nine.transform.position.z).Within(.1f));
            Assert.That(six.transform.position.z, Is.EqualTo(nine.transform.position.z).Within(.1f));
            Assert.That(six.GetComponent<VehiclePaint>().Lightbar.Flashing, Is.False);
            Assert.That(nine.GetComponent<VehiclePaint>().Lightbar.Flashing, Is.False);

            camera.FollowStep(.02f);
            float yaw = camera.transform.eulerAngles.y;
            Assert.That(yaw, Is.EqualTo(TopDownCamera.StartingOnFootYaw).Within(.1f));
            camera.ApplyMouseLook(new Vector2(30, 2), 0);
            camera.FollowStep(.02f);
            Assert.That(camera.transform.eulerAngles.y, Is.EqualTo(yaw).Within(.1f));
            camera.ApplyMouseLook(Vector2.right * ((90f - yaw) / camera.orbitSensitivity), 0, wheelDrag: true);
            camera.FollowStep(.02f);
            Assert.That(camera.transform.eulerAngles.y, Is.EqualTo(90f).Within(.1f));
            var start = driver.walker.transform.position;
            driver.walker.MoveWithStick(Vector2.right, Camera.main.transform.rotation, .2f);
            Assert.That(driver.walker.transform.position.z, Is.LessThan(start.z),
                "Right movement must follow the rotated camera.");
            camera.SetOrbitMode(true);
            Assert.That(camera.OrbitMode, Is.True);
            camera.SetOrbitMode(false);

            var enter = typeof(VehicleInput).GetMethod("Enter", BindingFlags.Instance | BindingFlags.NonPublic);
            enter.Invoke(driver, new object[] { six });
            yield return null;
            Assert.That(camera.enabled, Is.True);
            Assert.That(camera.OverheadView, Is.True);
            Assert.That(camera.target, Is.SameAs(driver.vehicle.transform));
            Assert.That(Object.FindFirstObjectByType<DrivingHUD>().enabled, Is.True);
            camera.SetThirdPersonMode(true);
            Assert.That(camera.ThirdPersonMode, Is.True);
            driver.SwitchVehicle();
            Assert.That(camera.target, Is.SameAs(driver.vehicle.transform));
            Assert.That(camera.ThirdPersonMode, Is.True, "Camera choice persists between cars.");
            yield return new ExitPlayMode();
        }
    }
}
