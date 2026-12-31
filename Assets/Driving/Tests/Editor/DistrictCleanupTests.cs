using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Model = Driving.CourtyardObjectEditor.Model;

namespace Driving.Tests
{
    public sealed class DistrictCleanupTests
    {
        [Test]
        public void SurfaceBloodFollowsItsHostAndExpiresAwayFromView()
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var view = new GameObject().AddComponent<Camera>();
            var blood = new BloodSurfaces();
            try
            {
                view.transform.position = Vector3.up * 10;
                view.transform.rotation = Quaternion.Euler(90, 0, 0);
                blood.Add(obj.GetComponent<MeshRenderer>(), 0, Vector3.up * .5f,
                    Vector3.up, Vector3.forward, .05f, .01f, 1);
                var planes = GeometryUtility.CalculateFrustumPlanes(view);
                blood.Trim(Vector3.right * 200, planes);
                Assert.AreEqual(1, blood.Count);
                obj.transform.position = Vector3.right * 200;
                blood.Trim(obj.transform.position, planes);
                Assert.AreEqual(1, blood.Count);
                blood.Trim(Vector3.zero, planes);
                Assert.AreEqual(0, blood.Count);
            }
            finally
            {
                blood.Dispose();
                Object.DestroyImmediate(view.gameObject);
                Object.DestroyImmediate(obj);
            }
        }

        [UnityTest]
        public IEnumerator DisplacedCopiesAreReleasedAndReturnAtEditorPositions()
        {
            PlayerPrefs.SetString(TestYard.Key, CourtyardObjectEditor.EmptyCity());
            EditorSceneManager.OpenScene(SceneModeSwitch.CourtyardPath);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            yield return null;
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            editor.SetPlacement(true);
            editor.Place(Model.Gopnik, new Vector3(15,0,6));
            editor.Place(Model.Car, new Vector3(6,0,6), "catalog:vaz2107");
            editor.Place(Model.Crate, new Vector3(10,0,6));
            editor.Place(Model.PhoneBooth, new Vector3(12,0,6));
            editor.SetSelectedBoothOpening(.375f);
            var booth = Object.FindFirstObjectByType<PhoneBooth>();
            var box = Object.FindFirstObjectByType<CrateImpact>();
            var car = driver.vehicles.Single(c => c && Vector3.Distance(c.transform.position, new Vector3(6,0,6)) < 1);
            Assert.IsTrue(car && booth && box);
            static bool CarReturned(VehicleInput input) => input.vehicles.Any(c => c &&
                Vector3.Distance(c.transform.position, new Vector3(6,0,6)) < 1);
            editor.SetPlacement(false);
            yield return null;
            var resident = Object.FindObjectsByType<WalkingPlayer>(FindObjectsSortMode.None)
                .Single(w => w.stationaryPedestrian && Mathf.Abs(w.transform.position.x - 15) < .1f);
            resident.SetWalking(true, Vector3.right * 200);
            resident.ApplyBlast(Vector3.zero);
            Assert.IsTrue(resident.IsFallen);
            var cleanup = Object.FindFirstObjectByType<NearbyActors>();
            cleanup.ScanNow();
            cleanup.Refresh(editor.GetComponent<Camera>(), driver);
            booth.SetOpen(true);
            box.Release(null);
            foreach (var root in new[]{car.transform, box.transform, booth.transform})
                root.position += Vector3.right * 200;
            Physics.SyncTransforms();
            // The very same car must survive a district pass while the player drives it.
            var previous = driver.vehicle;
            driver.vehicle = car;
            typeof(CourtyardObjectEditor).GetMethod("RefreshDistricts",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(editor, new object[] { null });
            driver.vehicle = previous;
            Assert.IsTrue(car.gameObject.activeSelf);
            float deadline = Time.realtimeSinceStartup + 15;
            while (Time.realtimeSinceStartup < deadline && (car || box || booth ||
                !Object.FindFirstObjectByType<CrateImpact>() || !Object.FindFirstObjectByType<PhoneBooth>() ||
                !CarReturned(driver)))
                yield return null;
            Assert.IsFalse(resident, "Fallen pedestrian was retained");
            Assert.IsFalse(car, "Parked copy was retained");
            Assert.IsFalse(box, "Loose crate was retained");
            Assert.IsFalse(booth, "Displaced booth was retained");
            Assert.IsTrue(CarReturned(driver));
            Assert.AreEqual(10, Object.FindFirstObjectByType<CrateImpact>().transform.position.x, .1f);
            var restored = Object.FindFirstObjectByType<PhoneBooth>();
            Assert.AreEqual(12, restored.transform.position.x, .1f);
            Assert.AreEqual(.375f, restored.Opening, .001f);
            Assert.IsTrue(Object.FindObjectsByType<WalkingPlayer>(FindObjectsSortMode.None)
                .Any(w => w.stationaryPedestrian && !w.IsFallen && Mathf.Abs(w.transform.position.x - 15) < .1f));
            PlayerPrefs.DeleteKey(TestYard.Key);
            yield return new ExitPlayMode();
        }
    }
}
