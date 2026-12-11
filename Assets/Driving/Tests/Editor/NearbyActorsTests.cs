using UnityEditor.SceneManagement;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public class NearbyActorsTests
    {
        [Test] public void MovingCarKeepsSimulatingOutsideTheView()
        {
            var root = new GameObject("Distance suspension test");
            var manager = root.AddComponent<NearbyActors>();
            typeof(NearbyActors).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(manager, null);
            var view = new GameObject("View").AddComponent<Camera>();
            var playerCar = new GameObject("Player car").AddComponent<VehicleController>();
            var car = new GameObject("Distant car").AddComponent<VehicleController>();
            car.body = car.GetComponent<Rigidbody>();
            playerCar.body = playerCar.GetComponent<Rigidbody>();
            var input = root.AddComponent<VehicleInput>();
            input.vehicle = playerCar;
            try
            {
                view.transform.position = new Vector3(0, 20, -10);
                view.transform.rotation = Quaternion.Euler(60, 0, 0);
                car.transform.position = new Vector3(200, 12, 0);
                car.body.linearVelocity = new Vector3(0, -4, 8);
                manager.ScanNow();
                manager.Refresh(view, input);
                Assert.That(playerCar.gameObject.activeSelf, Is.True);
                Assert.That(car.gameObject.activeSelf, Is.True);
                Assert.That(car.body.linearVelocity.y, Is.EqualTo(-4f));
                Assert.That(NearbyActors.IsSleeping(car.gameObject), Is.False);
                playerCar.transform.position = new Vector3(150, 0, 0);
                manager.Refresh(view, input);
                Assert.That(car.gameObject.activeSelf, Is.True);
                Assert.That(car.body.linearVelocity.z, Is.EqualTo(8f).Within(.001f));
                Assert.That(NearbyActors.IsSleeping(car.gameObject), Is.False);
            }
            finally
            {
                NearbyActors.RestoreAll();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(view.gameObject);
                Object.DestroyImmediate(playerCar.gameObject);
                Object.DestroyImmediate(car.gameObject);
            }
        }

        [Test] public void AirborneCarLandsWhileStillOutsideTheView()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                var root = new GameObject("Offscreen traffic test");
                var view = root.AddComponent<Camera>();
                var manager = root.AddComponent<NearbyActors>();
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ground.transform.SetParent(root.transform);
                ground.transform.position = new Vector3(200, -.5f, 0);
                ground.transform.localScale = new Vector3(20, 1, 20);
                var car = GameObject.CreatePrimitive(PrimitiveType.Cube);
                car.transform.SetParent(root.transform);
                car.transform.position = new Vector3(200, 8, 0);
                var body = car.AddComponent<VehicleController>().GetComponent<Rigidbody>();
                Physics.SyncTransforms();
                manager.ScanNow();
                manager.Refresh(view, null);
                for (int i = 0; i < 125; i++) Physics.Simulate(.02f);
                Assert.That(body.position.y, Is.EqualTo(.5f).Within(.05f));
                view.transform.position = new Vector3(190, 0, 0);
                manager.Refresh(view, null);
                Assert.That(body.linearVelocity.y, Is.EqualTo(0f).Within(.05f));
            }
            finally
            {
                Physics.simulationMode = previousMode;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        [Test] public void DistantTrafficCountsTowardPopulationAndCanBePaused()
        {
            var root = new GameObject("Population suspension test");
            var manager = root.AddComponent<NearbyActors>();
            typeof(NearbyActors).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(manager, null);
            var population = root.AddComponent<TrafficPopulation>();
            var view = new GameObject("View").AddComponent<Camera>();
            var car = new GameObject("Traffic car").AddComponent<VehicleController>();
            var ai = car.gameObject.AddComponent<TrafficDriver>();
            ai.vehicle = car;
            var pool = (System.Collections.Generic.List<TrafficDriver>)typeof(TrafficPopulation)
                .GetField("pool", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(population);
            pool.Add(ai);
            try
            {
                car.transform.position = new Vector3(200, 0, 0);
                manager.ScanNow();
                manager.Refresh(view, null);
                Assert.That(population.ActiveCount, Is.EqualTo(1));
                population.SetTrafficPaused(true);
                Assert.That(car.gameObject.activeSelf, Is.False);
                NearbyActors.RestoreAll();
                Assert.That(car.gameObject.activeSelf, Is.False);
                population.SetTrafficPaused(false);
                Assert.That(car.gameObject.activeSelf, Is.True);
                manager.Refresh(view, null);
                typeof(NearbyActors).GetMethod("OnDisable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(manager, null);
                Assert.That(car.gameObject.activeSelf, Is.True);
            }
            finally
            {
                NearbyActors.RestoreAll();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(view.gameObject);
                Object.DestroyImmediate(car.gameObject);
            }
        }
    }
}
