using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class BusPlacementTests
    {
        static object Call(object target, string name, params object[] args) =>
            target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);


        const string BackupActive = "Driving.BusPlacementTests.BackupActive";
        const string BackupHadValue = "Driving.BusPlacementTests.BackupHadValue";
        const string BackupValue = "Driving.BusPlacementTests.BackupValue";

        [UnityTearDown]
        public IEnumerator RestoreSavedYardAfterPlayMode()
        {
            if (EditorApplication.isPlaying) yield return new ExitPlayMode();
            if (!SessionState.GetBool(BackupActive, false)) yield break;
            if (SessionState.GetBool(BackupHadValue, false))
                PlayerPrefs.SetString(CourtyardObjectEditor.YardKey, SessionState.GetString(BackupValue, ""));
            else PlayerPrefs.DeleteKey(CourtyardObjectEditor.YardKey);
            PlayerPrefs.Save();
            SessionState.EraseBool(BackupActive);
            SessionState.EraseBool(BackupHadValue);
            SessionState.EraseString(BackupValue);
        }

        [UnityTest]
        public IEnumerator PlaceMoveCopySaveBoardDriveAndResetBus()
        {
            const string key = CourtyardObjectEditor.YardKey;
            // EnterPlayMode replays the iterator after reloading the domain.
            // SessionState preserves the original value across those replays.
            if (!SessionState.GetBool(BackupActive, false))
            {
                SessionState.SetBool(BackupHadValue, PlayerPrefs.HasKey(key));
                SessionState.SetString(BackupValue, PlayerPrefs.GetString(key, ""));
                SessionState.SetBool(BackupActive, true);
            }
            PlayerPrefs.DeleteKey(key);
            EditorSceneManager.OpenScene(SceneModeSwitch.CourtyardPath);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            {
                yield return null;
                var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                Assert.IsTrue(editor.enabled);
                var driver = Object.FindFirstObjectByType<VehicleInput>();
                editor.SetPlacement(true);
                editor.Place(CourtyardObjectEditor.Model.Car, new Vector3(30, 0, -30), CourtyardObjectEditor.BusSource);
                yield return null;
                var bus = Object.FindFirstObjectByType<ArticulatedBus>();
                var car = bus.GetComponent<VehicleController>();
                Assert.Contains(car, driver.vehicles);
                Assert.That(car.body, Is.EqualTo(bus.tractor));
                Assert.That(car.HandbrakeApplied);
                editor.SetSelectedYaw(90);
                Assert.That(Quaternion.Angle(bus.tractor.rotation, bus.trailer.rotation), Is.LessThan(.01f));
                Call(editor, "BeginGrab", Vector2.zero, bus.transform.position);
                Call(editor, "MoveGrab", new Vector3(35, 0, -30));
                Assert.IsTrue(bus.tractor.isKinematic && bus.trailer.isKinematic);
                Call(editor, "EndGrab", false);
                Assert.IsFalse(bus.tractor.isKinematic || bus.trailer.isKinematic);
                Assert.That(Vector3.Distance(bus.tractor.position, bus.trailer.position), Is.LessThan(.01f));
                Assert.That(bus.tractor.position.x, Is.EqualTo(35).Within(.01f));

                Call(editor, "CopySelected");
                Assert.IsTrue((bool)Call(editor, "PasteAt", new Vector3(50, 0, -30)));
                var copy = Object.FindObjectsByType<ArticulatedBus>(FindObjectsSortMode.None).Single(b => b != bus);
                Assert.That(copy.tractor.position.y, Is.GreaterThan(.8f));
                Call(editor, "Save");
                string saved = PlayerPrefs.GetString(key);
                Assert.That(saved, Does.Contain(CourtyardObjectEditor.BusSource));
                Object.FindFirstObjectByType<SceneModeSwitch>().RestartGame();
                float until = Time.realtimeSinceStartup + 25;
                while (editor && Time.realtimeSinceStartup < until) yield return null;
                yield return null;
                editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                var buses = Object.FindObjectsByType<ArticulatedBus>(FindObjectsSortMode.None);
                Assert.That(buses.Length, Is.EqualTo(2));
                bus = buses.OrderBy(b => b.tractor.position.x).First();
                car = bus.GetComponent<VehicleController>();
                Assert.That(car.transform.eulerAngles.y, Is.EqualTo(90).Within(2f));
                driver = Object.FindFirstObjectByType<VehicleInput>();
                var camera = Camera.main.GetComponent<TopDownCamera>();
                // The bus pivot is at the bellows. Board beside either section,
                // including a bent trailer, without a seat or a door animation.
                bus.SetPose(bus.tractor.position, bus.tractor.rotation);
                bus.trailer.rotation *= Quaternion.Euler(0, -25, 0);
                Physics.SyncTransforms();
                foreach (var point in new[]
                {
                    bus.tractor.transform.TransformPoint(new Vector3(-2, -.8f, 7)),
                    bus.tractor.transform.TransformPoint(new Vector3(2, -.8f, 7)),
                    bus.trailer.transform.TransformPoint(new Vector3(-2, -.8f, -5)),
                    bus.trailer.transform.TransformPoint(new Vector3(2, -.8f, -5))
                })
                {
                    driver.walker.SetWalking(true, point);
                    Assert.IsTrue(driver.BeginEnterNearestVehicle(), point.ToString());
                    Assert.That(driver.vehicle, Is.EqualTo(car));
                    Assert.IsFalse(driver.IsTransitioning);
                    Assert.IsFalse(driver.walker.IsWalking);
                    Assert.IsFalse(driver.walker.visual.gameObject.activeSelf);
                    Assert.IsFalse(driver.walker.controller.enabled);
                    Assert.That(camera.target, Is.EqualTo(car.transform));
                    Assert.IsTrue(driver.ExitVehicle());
                    Assert.IsTrue(driver.walker.visual.gameObject.activeSelf);
                    Assert.IsTrue(driver.walker.controller.enabled);
                }
                driver.walker.SetWalking(true, car.transform.TransformPoint(new Vector3(-12, -.8f, 7)));
                Assert.IsFalse(driver.BeginEnterNearestVehicle());
                driver.walker.SetWalking(true, car.transform.TransformPoint(new Vector3(-2, -.8f, 7)));
                Assert.IsTrue(driver.BeginEnterNearestVehicle());
                driver.enabled = false;
                Vector3 start = bus.tractor.position;
                car.SetInput(1, .6f, false);
                until = Time.realtimeSinceStartup + 8;
                while (Vector3.Distance(bus.tractor.position, start) < 3 && Time.realtimeSinceStartup < until)
                    yield return null;
                Assert.That(Vector3.Distance(bus.tractor.position, start), Is.GreaterThan(3));
                car.ResetVehicle();
                Assert.That(Vector3.Distance(bus.tractor.position, bus.trailer.position), Is.LessThan(.001f));
                car.ParkWithCurrentSteering();
                yield return new WaitForSeconds(.4f);
                Assert.IsTrue(driver.ExitVehicle());
                Assert.IsTrue(driver.walker.IsWalking);
                Assert.That(driver.vehicle, Is.Null);
                var paths = (string[])typeof(SceneModeSwitch).GetField("Paths", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                Assert.That(paths, Does.Not.Contain(SceneModeSwitch.BusPath));
                Assert.That(paths, Does.Not.Contain(SceneModeSwitch.StreetWorkshopPath));
            }
            yield return new ExitPlayMode();
        }
    }
}
