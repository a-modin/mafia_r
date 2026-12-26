using UnityEditor.SceneManagement;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public class NearbyActorsTests
    {
        static readonly string[] Maps = { SceneModeSwitch.CourtyardPath, SceneModeSwitch.GamePath };

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator DeadPedestrianIsRemovedDuringPlay([ValueSource(nameof(Maps))] string scene)
        {
            EditorSceneManager.OpenScene(scene);
            EditorSceneManager.playModeStartScene = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(scene);
            yield return new UnityEngine.TestTools.EnterPlayMode();
            yield return null;
            var player = Object.FindFirstObjectByType<VehicleInput>();
            var manager = Object.FindFirstObjectByType<NearbyActors>();
            Assert.IsTrue(manager);
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Gopnik/Gopnik.prefab");
            var point = player.walker.transform.position + Vector3.right * 200;
            var npc = Object.Instantiate(prefab, point, Quaternion.identity).GetComponent<WalkingPlayer>();
            npc.GetComponent<GopnikResident>().enabled = false;
            npc.animator.Rebind();
            npc.animator.Update(0);
            npc.SetWalking(true, point);
            npc.ApplyBlast(Vector3.zero);
            npc.RunOver();
            Assert.IsTrue(npc.IsDead);
            var deadline = Time.unscaledTime + 3f;
            while (npc && Time.unscaledTime < deadline) yield return null;
            Assert.IsFalse(npc);
            Assert.IsTrue(player.walker);
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }

        [Test]
        public void DeadResidentOnlyDisappearsOnceTheBodyLeavesBothPlayerAndCamera()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var root = new GameObject("Cleanup");
            try
            {
                var manager = root.AddComponent<NearbyActors>();
                var view = root.AddComponent<Camera>();
                view.orthographic = true;
                view.orthographicSize = 15;
                view.transform.SetPositionAndRotation(Vector3.up * 30, Quaternion.Euler(90, 0, 0));
                var driver = root.AddComponent<VehicleInput>();
                driver.walker = new GameObject("Hero").AddComponent<WalkingPlayer>();
                driver.walker.transform.SetParent(root.transform, true);
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Gopnik/Gopnik.prefab");
                var npc = Object.Instantiate(prefab, root.transform).GetComponent<WalkingPlayer>();
                npc.animator.Rebind();
                npc.animator.Update(0);
                npc.SetWalking(true, Vector3.zero);
                npc.ApplyBlast(Vector3.zero);
                Assert.IsTrue(npc.IsFallen);
                var pelvis = npc.CurrentRagdoll.Pelvis;
                var neighbour = Object.Instantiate(prefab, root.transform).GetComponent<WalkingPlayer>();
                neighbour.transform.position = Vector3.zero;
                npc.RunOver();
                Assert.IsTrue(npc.IsDead);
                driver.opponent = npc.GetComponent<BoxingOpponent>();
                manager.ScanNow();
                manager.Refresh(view, driver);
                Assert.IsTrue(npc);
                driver.walker.transform.position = Vector3.right * 200;
                manager.Refresh(view, driver);
                Assert.IsTrue(npc, "Still visible");
                view.transform.position += Vector3.right * 200;
                pelvis.position = driver.walker.transform.position;
                manager.Refresh(view, driver);
                Assert.IsTrue(npc, "Body moved away from its original transform");
                pelvis.position = Vector3.zero;
                manager.Refresh(view, driver);
                Assert.IsFalse(npc);
                Assert.IsFalse(pelvis);
                Assert.IsTrue(driver.walker);
                Assert.IsTrue(neighbour);
                driver.walker.transform.position = Vector3.zero;
                view.transform.position = Vector3.up * 30;
                manager.Refresh(view, driver);
                Assert.IsTrue(neighbour.gameObject.activeSelf);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void GroundBloodKeepsOnlyNearbyOrVisibleStainsAndPreservesFlyingDrops()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var root = new GameObject("Ground cleanup");
            bool show = FightSettings.ShowBlood;
            int entry = FightSettings.EntryDrops.Value;
            var state = Random.state;
            try
            {
                Random.InitState(42);
                FightSettings.ShowBlood = true;
                FightSettings.EntryDrops.Value = 8;
                var view = root.AddComponent<Camera>();
                view.orthographic = true;
                view.orthographicSize = 15;
                var blood = new GameObject("Blood").AddComponent<BoxingBlood>();
                blood.transform.SetParent(root.transform);
                var floor = new GameObject("Floor").AddComponent<BoxCollider>();
                floor.transform.SetParent(root.transform);
                floor.center = Vector3.down * .5f;
                floor.size = new Vector3(500, 1, 100);
                Physics.SyncTransforms();
                var far = Vector3.right * 200;
                blood.EmitVehicleSplash(far + Vector3.up, Vector3.forward);
                blood.Advance(2f);
                int distant = blood.Stains;
                Assert.Positive(distant);
                blood.EmitShot(Vector3.up, Vector3.down, Vector3.up, 1f, false);
                blood.Advance(2f);
                Assert.AreEqual(distant + 8, blood.Stains);
                void Trim(Vector3 focus, Vector3 eye)
                {
                    view.transform.SetPositionAndRotation(eye, Quaternion.Euler(90, 0, 0));
                    blood.TrimGroundStains(focus, eye, GeometryUtility.CalculateFrustumPlanes(view));
                }
                Trim(Vector3.zero, far + Vector3.up * 100);
                Assert.AreEqual(distant + 8, blood.Stains, "Distant but still visible");
                Trim(Vector3.zero, far + Vector3.up * 20 + Vector3.forward * 40);
                Assert.AreEqual(distant + 8, blood.Stains, "Off screen but close to camera");
                blood.Emit(Vector3.up, Vector3.forward);
                int flying = blood.Airborne;
                Trim(Vector3.zero, Vector3.up * 30);
                Assert.AreEqual(8, blood.Stains);
                Assert.AreEqual(flying, blood.Airborne);
                blood.RefreshStains();
                var mesh = blood.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(8 * 4 + flying * 8, mesh.vertexCount);
                Assert.Less(mesh.bounds.max.x, 10f);
                blood.Advance(2f);
                Assert.AreEqual(8 + flying, blood.Stains);
                Trim(far, far + Vector3.up * 30);
                Assert.Zero(blood.Stains);
                Assert.Zero(mesh.vertexCount);
            }
            finally
            {
                FightSettings.ShowBlood = show;
                FightSettings.EntryDrops.Value = entry;
                Random.state = state;
                Object.DestroyImmediate(root);
            }
        }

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
