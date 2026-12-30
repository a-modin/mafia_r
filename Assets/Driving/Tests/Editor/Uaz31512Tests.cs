using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class Uaz31512Tests
    {
        const string PrefabPath = "Assets/Driving/Models/UAZ31512/UAZ31512Parked.prefab";
        const string AudioFolder = "Assets/Driving/Audio/UAZ31512";

        static GameObject Prefab()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(asset, PrefabPath);
            return asset;
        }

        [Test]
        public void EngineUsesTheUmz4178StarterAndEveryRecordedOperatingPoint()
        {
            var asset = Prefab();
            var car = asset.GetComponent<VehicleController>();
            var audio = asset.GetComponent<VehicleAudio>();
            Assert.IsNotNull(audio);
            Assert.AreSame(car, audio.vehicle);
            Assert.IsNotNull(audio.loadedEngine);
            Assert.IsTrue(audio.loadedEngine.transform.IsChildOf(asset.transform));
            Assert.Greater(audio.engineVolume, 0f);
            Assert.AreEqual($"{AudioFolder}/UMZ4178Start.wav", AssetDatabase.GetAssetPath(audio.ignitionClip));
            Assert.Greater(audio.ignitionClip.samples, 0);

            var bank = audio.engineBank;
            Assert.AreEqual($"{AudioFolder}/UAZ31512 Engine.asset", AssetDatabase.GetAssetPath(bank));
            Assert.AreEqual(700f, bank.Idle);
            Assert.AreEqual(4000f, bank.Limit);
            Assert.AreEqual(bank.Idle, new SerializedObject(car).FindProperty("idleRpm").floatValue);
            int[] rpms = { 700, 850, 1050, 1300, 1600, 1900, 2250, 2600, 2950, 3300, 3650, 4000 };
            int[] loads = { 0, 28, 62, 100 };
            Assert.AreEqual(rpms.Length * loads.Length, bank.Count);
            int slot = 0;
            foreach (var rpm in rpms)
            foreach (var load in loads)
            {
                string path = $"{AudioFolder}/UMZ4178_{rpm:0000}_{load:000}.wav";
                var clip = bank.Loop(slot++);
                Assert.AreEqual(path, AssetDatabase.GetAssetPath(clip));
                Assert.AreEqual(1, clip.channels, path);
                Assert.AreEqual(48000, clip.frequency, path);
                Assert.Greater(clip.samples, 0, path);
            }
        }

        [Test]
        public void BothPatrolLiveriesStayOnTheDoorsAndLeaveTheHoodBlue()
        {
            var instance = Object.Instantiate(Prefab());
            try
            {
                var paint = instance.GetComponent<VehiclePaint>();
                Assert.AreEqual(2, paint.palette.Length);
                var model = instance.transform.Find("UAZ31512");
                var hood = model.Find("Hood").GetComponent<Renderer>().sharedMaterial;
                foreach (var index in new[] { 1, 0 })
                {
                    paint.Apply(index);
                    var mat = paint.palette[index];
                    Assert.IsTrue(mat.IsKeywordEnabled("_SIDE_LIVERY"));
                    Assert.AreEqual(1f, mat.GetFloat("_PaintAtlas"));
                    Assert.AreEqual(index == 0 ? "PatrolWhite" : "PatrolBrown", mat.GetTexture("_SideMask").name);
                    foreach (var key in new[] { "Body", "Door_Front_L", "Door_Front_R", "Door_Rear_L", "Door_Rear_R", "Trunk" })
                        Assert.AreSame(mat, model.Find(key).GetComponent<Renderer>().sharedMaterial, key);
                    Assert.AreSame(hood, model.Find("Hood").GetComponent<Renderer>().sharedMaterial);
                }
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [TestCase(PrefabPath, 0)]
        [TestCase("Assets/Driving/Models/UAZ31512/UAZ31512BrownParked.prefab", 1)]
        public void HoodReinforcementLiftsClearOfTheFixedEngineBay(string path, int colour)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(asset, path);
            var instance = Object.Instantiate(asset);
            try
            {
                var paint = instance.GetComponent<VehiclePaint>();
                Assert.AreEqual(colour, paint.colourIndex);
                var model = instance.transform.Find("UAZ31512");
                Assert.AreSame(paint.palette[colour], model.Find("Body").GetComponent<Renderer>().sharedMaterial);
                var bay = model.Find("EngineBay").GetComponent<MeshRenderer>();
                var frame = model.Find("Hood/Fittings").GetComponent<MeshRenderer>();
                foreach (var part in new[] { bay, frame })
                {
                    var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                    var original = Prefab().transform.Find(part == bay ? "UAZ31512/EngineBay" : "UAZ31512/Hood/Fittings");
                    Assert.AreSame(original.GetComponent<MeshFilter>().sharedMesh, mesh);
                    Assert.AreEqual(mesh.subMeshCount, part.sharedMaterials.Length);
                    Assert.IsTrue(part.sharedMaterials.All(m => m && m.shader.isSupported));
                }
                Assert.IsTrue(frame.sharedMaterials.Any(m => m.name == "ЭМ • Синяя эмаль"));
                Assert.IsTrue(bay.sharedMaterials.Any(m => m.name == "ЭМ • Тосол"));
                var stationary = bay.localToWorldMatrix;
                var latch = frame.GetComponent<MeshFilter>().sharedMesh.vertices
                    .OrderBy(v => (model.InverseTransformPoint(frame.transform.TransformPoint(v))
                                 - new Vector3(0, 1.093f, 1.638f)).sqrMagnitude).First();
                var closed = frame.transform.TransformPoint(latch);
                Assert.Less(Vector3.Distance(closed, model.TransformPoint(0, 1.093f, 1.638f)), .025f);
                var controls = instance.GetComponent<VehicleInteractions>();
                controls.RestoreParkedPanels(1 << 4);
                Assert.IsTrue(controls.IsPanelOpen(4));
                Assert.Greater(frame.transform.TransformPoint(latch).y - closed.y, .85f);
                Assert.AreEqual(62f, Quaternion.Angle(Quaternion.identity, frame.transform.parent.localRotation), .1f);
                Assert.AreEqual(stationary, bay.localToWorldMatrix);
                controls.RestoreParkedPanels(0);
                Assert.Less(Vector3.Distance(frame.transform.TransformPoint(latch), closed), .001f);
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [TestCase(PrefabPath)]
        [TestCase("Assets/Driving/Models/UAZ31512/UAZ31512BrownParked.prefab")]
        public void DirtSnowAndWipersFollowThePatrolPanels(string path)
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var other = Object.Instantiate(Prefab());
            try
            {
                var dirt = car.GetComponent<VehicleGrime>();
                var cover = car.GetComponent<VehicleSnowCover>();
                var controls = car.GetComponent<VehicleInteractions>();
                var model = car.transform.Find("UAZ31512");
                var block = new MaterialPropertyBlock();
                var pane = model.Find("Glass_Windshield").GetComponent<Renderer>();
                var roof = model.Find("Body/Снег · Body").GetComponent<MeshFilter>();
                var cap = model.Find("Hood/Снег · Hood").GetComponent<Renderer>();
                var drift = pane.transform.Find("Снег · Glass_Windshield").GetComponent<Renderer>();
                Assert.AreEqual(50, dirt.Percent);
                Assert.IsFalse(cap.enabled);
                foreach (int percent in new[] { 0, 50, 100 })
                {
                    dirt.Percent = percent;
                    cover.SetInitialPercent(percent);
                    foreach (string part in new[] { "Body", "Hood", "Door_Front_L", "Trunk" })
                    {
                        model.Find(part).GetComponent<Renderer>().GetPropertyBlock(block);
                        Assert.AreEqual(percent * .01f, block.GetFloat("_RoadGrime"), .001f);
                    }
                    pane.GetPropertyBlock(block, 0);
                    Assert.AreEqual(percent * .01f, block.GetFloat("_WindowGrime"), .001f);
                    Assert.AreEqual(percent > 0, cap.enabled);
                }
                Assert.AreEqual(50, other.GetComponent<VehicleGrime>().Percent);
                Assert.IsFalse(other.transform.Find("UAZ31512/Hood/Снег · Hood").GetComponent<Renderer>().enabled);
                Assert.AreEqual(roof.sharedMesh.vertexCount, roof.sharedMesh.uv3.Length);
                Assert.AreEqual(roof.sharedMesh.vertexCount, roof.sharedMesh.uv4.Length);
                float y = cap.bounds.center.y;
                controls.RestoreParkedPanels(17);
                Assert.Greater(cap.bounds.center.y, y + .3f);
                controls.RestoreParkedPanels(0);
                Assert.IsTrue(drift.enabled);
                drift.GetPropertyBlock(block);
                var contact = (Texture2D)block.GetTexture("_WiperContactMap");
                var codes = contact.GetRawTextureData<byte>();
                int cleared = 0;
                foreach (byte value in codes) if (value < 254) cleared++;
                Assert.That(cleared / (float)codes.Length, Is.InRange(.10f, .22f));
                car.GetComponent<VehicleController>().SetEngineRunning(true);
                controls.SetWipersEnabled(true);
                for (int i = 0; i < 90; i++) controls.Advance(.1f);
                drift.GetPropertyBlock(block);
                Assert.Greater(block.GetVector("_WipeProgress").z, .98f);
                cover.SetInitialPercent(25);
                Assert.IsFalse(drift.enabled);
                Assert.IsTrue(cap.enabled);
                cover.SetInitialPercent(0);
                Assert.IsFalse(cap.enabled);
            }
            finally
            {
                Object.DestroyImmediate(car);
                Object.DestroyImmediate(other);
            }
        }

        static System.Collections.IEnumerator WaitForDetail(VehicleLod lod, MeshFilter body, bool low)
        {
            int fullIndices = lod.FullMesh(body).triangles.Length;
            float deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (low ? body.sharedMesh.triangles.Length < fullIndices : body.sharedMesh == lod.FullMesh(body))
                    yield break;
            }
            Assert.Fail("Vehicle body did not reach " + (low ? "low" : "full") + " detail");
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator EngineIsHiddenOnlyAtDistanceWithTheHoodClosed()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new UnityEngine.TestTools.EnterPlayMode();
            // A bootstrap camera can still be active when Play Mode starts.
            foreach (var view in Camera.allCameras)
                if (view.CompareTag("MainCamera")) view.tag = "Untagged";
            var camera = new GameObject("Patrol camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.fieldOfView = 60;
            camera.transform.position = Vector3.back * 3;
            var car = Object.Instantiate(Prefab());
            car.GetComponent<Rigidbody>().isKinematic = true;
            var model = car.transform.Find("UAZ31512");
            var motor = model.Find("EngineBay").GetComponent<MeshRenderer>();
            var hood = model.Find("Hood").GetComponent<MeshRenderer>();
            var roof = model.Find("Body/Снег · Body").GetComponent<MeshFilter>();
            var controls = car.GetComponent<VehicleInteractions>();
            var snow = car.GetComponent<VehicleSnowCover>();
            snow.SetInitialPercent(100);
            int triangles = motor.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
            Assert.That(triangles, Is.InRange(7000, 8000));
            Assert.Contains(motor.GetComponent<MeshFilter>().sharedMesh, Resources.Load<VehicleLodCatalog>("VehicleLodCatalog").underHood);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
            yield return null;
            yield return null;
            Assert.AreSame(camera, Camera.main);
            var lod = car.GetComponent<VehicleLod>();
            Assert.IsFalse(lod.DistantSnow);
            Assert.IsFalse(motor.forceRenderingOff);
            // The test runner resumes realtime waits before LateUpdate during slow frames.
            // Observe the actual end of the body morph, independently of engine visibility.
            var body = model.Find("Body").GetComponent<MeshFilter>();
            int near = roof.sharedMesh.triangles.Length;
            camera.transform.position = Vector3.back * (100 * QualitySettings.lodBias);
            yield return WaitForDetail(lod, body, true);
            Assert.IsTrue(lod.DistantSnow);
            Debug.Log($"UAZ distant roof {near / 3} -> {roof.sharedMesh.triangles.Length / 3} triangles, engine hidden {motor.forceRenderingOff}");
            Assert.IsTrue(motor.forceRenderingOff, "closed at distance");
            Assert.Less(roof.sharedMesh.triangles.Length, near);
            snow.ShedSnow(Vector3.forward * 20, .8f);
            Assert.Less(snow.RemainingPercent, 100);
            controls.SetPanelProgress(4, .25f);
            yield return null;
            Assert.IsFalse(motor.forceRenderingOff, "partly open");
            controls.SetPanelProgress(4, 0);
            yield return null;
            Assert.IsTrue(motor.forceRenderingOff, "closed again");
            hood.enabled = false;
            yield return null;
            Assert.IsFalse(motor.forceRenderingOff, "missing hood");
            hood.enabled = true;
            camera.transform.position = Vector3.back * 3;
            yield return WaitForDetail(lod, body, false);
            Assert.IsFalse(lod.DistantSnow);
            Assert.IsFalse(motor.forceRenderingOff);
            VehicleLod.Mode = VehicleLod.Detail.Low;
            yield return WaitForDetail(lod, body, true);
            Assert.IsTrue(motor.forceRenderingOff);
            VehicleLod.Mode = VehicleLod.Detail.Full;
            yield return WaitForDetail(lod, body, false);
            Assert.IsFalse(motor.forceRenderingOff);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
            camera.transform.position = Vector3.back * 3;
            yield return null;
            Assert.IsFalse(motor.forceRenderingOff);
            Object.Destroy(car);
            Object.Destroy(camera.gameObject);
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }

        [Test]
        public void WheelCollidersMatchTheFourRoadWheelsAndNotTheSpare()
        {
            var asset = Prefab();
            var model = asset.transform.Find("UAZ31512");
            Assert.IsNotNull(model);
            Assert.IsNotNull(model.Find("Body").GetComponent<MeshFilter>().sharedMesh);
            var car = asset.GetComponent<VehicleController>();
            Assert.AreSame(asset.GetComponent<Rigidbody>(), car.body);
            Assert.IsFalse(car.frontWheelDrive);
            Assert.AreEqual(4, car.wheels.Length);
            Assert.AreEqual(4, asset.GetComponentsInChildren<WheelCollider>(true).Length);
            var views = asset.GetComponent<VehicleVisuals>();
            CollectionAssert.AreEqual(car.wheels, views.wheels);
            Assert.AreEqual(4, views.visuals.Length);
            Vector3 Centre(int i) => asset.transform.InverseTransformPoint(
                car.wheels[i].transform.TransformPoint(car.wheels[i].center));
            for (int i = 0; i < 4; i++)
            {
                var wheel = car.wheels[i];
                var mesh = views.visuals[i];
                Assert.IsTrue(wheel.enabled && mesh.IsChildOf(model), wheel.name);
                Assert.AreEqual(.384f, wheel.radius, .001f, wheel.name);
                Assert.IsNotNull(mesh.GetComponentInChildren<MeshFilter>().sharedMesh, mesh.name);
                Vector3 pivot = asset.transform.InverseTransformPoint(mesh.position);
                Assert.AreEqual(Centre(i).x, pivot.x, .005f, mesh.name);
                Assert.AreEqual(Centre(i).z, pivot.z, .005f, mesh.name);
            }
            for (int i = 0; i < 2; i++)
            {
                Assert.AreEqual(2.38f, Centre(i).z - Centre(i + 2).z, .005f, "Wheelbase");
                Assert.AreEqual(1.445f, Centre(i * 2 + 1).x - Centre(i * 2).x, .005f, "Track");
            }
        }

        [Test]
        public void SixPanelsRestoreAndTheRearDoorSwingsOutOnItsRightJamb()
        {
            var instance = Object.Instantiate(Prefab(), new Vector3(3, 0, 8), Quaternion.Euler(0, 41, 0));
            try
            {
                var model = instance.transform.Find("UAZ31512");
                var controls = instance.GetComponent<VehicleInteractions>();
                string[] names = { "Door_Front_L", "Door_Front_R", "Door_Rear_L", "Door_Rear_R", "Hood", "Trunk" };
                CollectionAssert.AreEqual(names.Select(name => model.Find(name)).ToArray(), controls.panels);
                var closed = controls.panels.Select(t => t.rotation).ToArray();
                var rear = controls.panels[5];
                var hinge = rear.position;
                var latch = rear.InverseTransformPoint(hinge - instance.transform.right * .8f);
                Assert.Greater(instance.transform.InverseTransformPoint(hinge).x, .3f);

                controls.RestoreParkedPanels(0x3f);
                for (int i = 0; i < 6; i++)
                {
                    Assert.IsTrue(controls.IsPanelOpen(i), names[i]);
                    Assert.Greater(Quaternion.Angle(closed[i], controls.panels[i].rotation), 45f, names[i]);
                }
                Assert.Less(Vector3.Distance(hinge, rear.position), .001f);
                Assert.AreEqual(96f, Quaternion.Angle(closed[5], rear.rotation), .1f);
                Vector3 travel = rear.TransformPoint(latch) - hinge;
                Assert.AreEqual(0f, Vector3.Dot(travel, instance.transform.up), .001f);
                Assert.Less(Vector3.Dot(travel, instance.transform.forward), -.78f);

                controls.RestoreParkedPanels(0);
                for (int i = 0; i < 6; i++)
                {
                    Assert.IsFalse(controls.IsPanelOpen(i));
                    Assert.Less(Quaternion.Angle(closed[i], controls.panels[i].rotation), .1f, names[i]);
                }
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void SettlesOnAllFourTyresDrivesFromTheRearTurnsAndBrakes()
        {
            var prefab = Prefab();
            var mode = Physics.simulationMode;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var road = new GameObject("Level test road").AddComponent<BoxCollider>();
                road.size = new Vector3(100, 1, 100);
                road.center = Vector3.down * .5f;
                var car = Object.Instantiate(prefab, Vector3.up * .9f, Quaternion.identity)
                    .GetComponent<VehicleController>();
                car.GetComponent<ParkedVehicle>().enabled = false;
                car.SetEngineRunning(true);
                car.CaptureSpawnPose();
                Physics.SyncTransforms();
                var tick = typeof(VehicleController).GetMethod("FixedUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
                void Step(int count)
                {
                    for (int i = 0; i < count; i++)
                    {
                        tick.Invoke(car, null);
                        Physics.Simulate(Time.fixedDeltaTime);
                        Assert.Greater(Vector3.Dot(car.transform.up, Vector3.up), .9f, "Loss of stability");
                    }
                }

                car.SetInput(0, 0, false);
                Step(150);
                Assert.Less(car.SpeedKph, 1f);
                Assert.AreEqual(700f, car.EngineRpm, 5f);
                foreach (var wheel in car.wheels)
                {
                    Assert.IsTrue(wheel.GetGroundHit(out var contact), wheel.name);
                    Assert.AreSame(road, contact.collider, wheel.name);
                }

                var start = car.body.position;
                car.SetInput(1, 0, false);
                Step(12);
                Assert.Zero(car.wheels[0].motorTorque);
                Assert.Zero(car.wheels[1].motorTorque);
                Assert.Greater(car.wheels[2].motorTorque, 0f);
                Assert.Greater(car.wheels[3].motorTorque, 0f);
                Step(88);
                Assert.Greater(car.body.position.z - start.z, 3f);
                Assert.Greater(car.ForwardSpeed, 3f);
                Assert.Greater(car.EngineRpm, 900f);
                Vector3 heading = car.transform.forward;
                car.SetInput(.5f, .4f, false);
                Step(45);
                Assert.Greater(Vector3.SignedAngle(heading, car.transform.forward, Vector3.up), 5f);
                float speed = car.SpeedKph;
                car.SetInput(0, 0, false, serviceBrake: 1f);
                Step(45);
                Assert.Less(car.SpeedKph, speed * .7f);
            }
            finally
            {
                Physics.simulationMode = mode;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
