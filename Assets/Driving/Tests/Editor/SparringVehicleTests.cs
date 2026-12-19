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
        public IEnumerator PatrolCarsStayTogetherAndWalkingUsesCameraDirection()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneModeSwitch.SparringPath);
            yield return null;

            var driver = Object.FindFirstObjectByType<VehicleInput>();
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var camera = Camera.main.GetComponent<TopDownCamera>();
            Assert.That(driver.vehicles, Has.Length.EqualTo(4));
            Assert.That(camera.enabled, Is.False, "Fighting keeps its own camera.");
            var six = driver.vehicles.Single(c => c.name.Contains("2106"));
            var nine = driver.vehicles.Single(c => c.name.Contains("2109"));
            Assert.That(six.transform.position.x, Is.EqualTo(-11f).Within(.1f));
            Assert.That(nine.transform.position.x, Is.EqualTo(-14.5f).Within(.1f));
            Assert.That(six.transform.position.z, Is.EqualTo(nine.transform.position.z).Within(.1f));
            Assert.That(six.GetComponent<VehiclePaint>().Lightbar.Flashing, Is.False);
            Assert.That(nine.GetComponent<VehiclePaint>().Lightbar.Flashing, Is.False);

            arena.StreetLook(30f);
            Assert.That(Camera.main.transform.eulerAngles.y, Is.EqualTo(90f).Within(.1f));
            var start = driver.walker.transform.position;
            driver.walker.MoveWithStick(Vector2.right, Camera.main.transform.rotation, .2f);
            Assert.That(driver.walker.transform.position.z, Is.LessThan(start.z),
                "Right movement must follow the rotated camera.");
            arena.ApplyGamepadCamera(new GamepadControls.Frame { Look = Vector2.right * .5f }, 1f);
            Assert.That(Camera.main.transform.eulerAngles.y, Is.EqualTo(150f).Within(.1f));
            arena.ApplyGamepadCamera(new GamepadControls.Frame { OrbitPressed = true }, .02f);
            Assert.That(arena.CameraDistance, Is.EqualTo(6.5f).Within(.01f));
            arena.ApplyGamepadCamera(new GamepadControls.Frame { Look = Vector2.up }, .3f);
            Assert.That(arena.CameraDistance, Is.LessThan(6.5f));
            arena.ApplyGamepadCamera(new GamepadControls.Frame { OrbitPressed = true }, .02f);
            Assert.That(arena.CameraDistance, Is.EqualTo(10.3f).Within(.01f));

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
