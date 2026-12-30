using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class TyrePunctureTests
    {
        VehicleController car;
        VehicleVisuals views;
        GameObject shooter;
        readonly BulletTrace trace = new();

        [SetUp]
        public void Setup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var road = GameObject.CreatePrimitive(PrimitiveType.Cube);
            road.transform.position = Vector3.down * .5f;
            road.transform.localScale = new Vector3(100, 1, 100);
            shooter = new GameObject("Shooter");
        }

        [TearDown]
        public void Cleanup()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static void Tick(MonoBehaviour target, string method) =>
            target.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target, null);

        void Park(string model)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/" + model + ".prefab");
            var root = Object.Instantiate(prefab, Vector3.up * .08f, Quaternion.Euler(0, 27, 0));
            car = root.GetComponent<VehicleController>();
            car.CaptureSpawnPose();
            car.SetInput(0, 0, true);
            views = root.GetComponent<VehicleVisuals>();
            Tick(views, "Awake");
            Physics.SyncTransforms();
            Step(2f);
        }

        void Step(float seconds)
        {
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                for (int i = 0; i < Mathf.RoundToInt(seconds / Time.fixedDeltaTime); i++)
                {
                    Tick(car, "FixedUpdate");
                    Tick(views, "FixedUpdate");
                    Physics.Simulate(Time.fixedDeltaTime);
                }
                Tick(views, "LateUpdate");
            }
            finally { Physics.simulationMode = mode; }
        }

        BulletTrace.Contact Shoot(int index, float offset)
        {
            var wheel = views.visuals[index];
            var direction = car.transform.right * (index % 2 == 0 ? 1 : -1);
            var ray = new Ray(wheel.position - direction + car.transform.forward * offset, direction);
            var impacts = trace.Sweep(ray, 1.5f, shooter.transform);
            Assert.IsNotEmpty(impacts);
            Assert.AreEqual(wheel, impacts[0].Target);
            return impacts[0];
        }

        (float speed, float deviation) AccelerateStraight()
        {
            var start = car.transform.position;
            var right = car.transform.right;
            car.SetInput(1f, 0f, false);
            Step(3f);
            return (car.SpeedKph, Vector3.Dot(car.transform.position - start, right));
        }

        [TestCase("VAZ2106/VAZ2106 Parked")]
        [TestCase("VAZ2107/VAZ2107 Parked")]
        [TestCase("VAZ2109/VAZ2109 Parked")]
        [TestCase("GAZ3102/GAZ3102 Parked")]
        [TestCase("GAZ3102/GAZ3102 Taxi")]
        [TestCase("BMW_E34/BMW E34 Parked")]
        [TestCase("MercedesW140/MercedesW140 Parked")]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke")]
        [TestCase("Ikarus/Ikarus 280")]
        public void TyresPackSnowSeparatelyAndKeepItAcrossBarePatches(string model)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/" + model + ".prefab");
            var root = Object.Instantiate(prefab);
            var tracks = root.GetComponent<SnowWheelTracks>();
            Tick(tracks, "Awake");
            var wheels = root.GetComponent<VehicleVisuals>().visuals;
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < wheels.Length; i++)
            {
                var wheel = wheels[i].GetComponent<MeshRenderer>();
                Assert.IsTrue(wheel.sharedMaterials.Any(m => m.HasProperty("_TreadSnow")), wheel.name);
                float Snow()
                {
                    wheel.GetPropertyBlock(block);
                    return block.GetFloat("_TreadSnow");
                }
                Assert.Zero(Snow());
                tracks.UpdateTreadSnow(i, true, 10, .3f);
                Assert.AreEqual(1, Snow());
                Assert.That(block.GetFloat("_TreadRadius"), Is.InRange(.27f,.52f));
                tracks.UpdateTreadSnow(i, false, 25, 2);
                Assert.AreEqual(1, Snow());
                tracks.UpdateTreadSnow(i, false, 10, 2.1f);
                Assert.That(Snow(), Is.EqualTo(.5f).Within(.001f));
            }
            for (int i = 0; i < wheels.Length; i++)
            {
                tracks.UpdateTreadSnow(i, false, 10, 3);
                wheels[i].GetComponent<MeshRenderer>().GetPropertyBlock(block);
                Assert.Zero(block.GetFloat("_TreadSnow"));
            }
        }

        [TestCase("VAZ2107/VAZ2107 Parked", 0)]
        [TestCase("VAZ2107/VAZ2107 Parked", 3)]
        [TestCase("VAZ2109/VAZ2109 Parked", 1)]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke", 2)]
        public void FlatSlowsAccelerationAndPullsTowardsTheHitSideUntilRepaired(string model, int index)
        {
            Park(model);
            var wheel = car.wheels[index];
            var grip = wheel.sidewaysFriction.stiffness;
            Assert.IsTrue(Shoot(index, wheel.radius * .87f).TryPunctureTyre());
            Step(3f);
            Assert.Less(car.SpeedKph, .5f);
            Assert.Less(wheel.sidewaysFriction.stiffness, grip);
            var flat = AccelerateStraight();
            float side = index % 2 == 0 ? -1f : 1f;
            Assert.Greater(side * flat.deviation, .65f);

            car.ResetVehicle();
            car.SetInput(0, 0, true);
            Step(2f);
            Assert.That(wheel.sidewaysFriction.stiffness, Is.EqualTo(grip).Within(.001f));
            var repaired = AccelerateStraight();
            Assert.That(repaired.deviation, Is.Zero.Within(.1f));
            Assert.That(flat.speed, Is.InRange(repaired.speed * .45f, repaired.speed * .85f));
        }

        [Test]
        public void FlapsFollowDistanceInEitherDirectionAndStopOffTheRoad()
        {
            Park("VAZ2107/VAZ2107 Parked");
            Assert.IsTrue(Shoot(0, .25f).TryPunctureTyre());
            Step(3f);
            var tyre = views.PunctureAt(0);
            Assert.Zero(tyre.FlapCount);
            car.SetInput(0, 0, false);
            int CountAt(float speed)
            {
                int start = tyre.FlapCount;
                for (int i = 0; i < 50; i++)
                {
                    car.body.linearVelocity = car.transform.forward * speed;
                    Step(.02f);
                }
                return tyre.FlapCount - start;
            }
            int slow = CountAt(4f);
            int fast = CountAt(12f);
            int reverse = CountAt(-4f);
            Assert.That(slow, Is.InRange(2, 4));
            Assert.That(fast, Is.InRange(8, 10));
            Assert.That(reverse, Is.InRange(2, 4));
            car.body.position += Vector3.up * 10f;
            Step(.06f);
            Assert.Zero(CountAt(12f));
            car.ResetVehicle();
        }

        [Test]
        public void WearCountsOnlyGroundTravelAfterDeflationAndIsLocalToTheWheel()
        {
            Park("VAZ2107/VAZ2107 Parked");
            Assert.IsTrue(Shoot(0, .25f).TryPunctureTyre());
            Assert.IsTrue(Shoot(1, .25f).TryPunctureTyre());
            var tyre = views.PunctureAt(0);
            Assert.IsTrue(car.wheels[0].GetGroundHit(out var hit));
            tyre.Contact(hit, hit.forwardDir * 60, 2f);
            Step(4f);
            Assert.IsFalse(tyre.OnRim);
            tyre.Contact(hit, -hit.forwardDir * 10, (PuncturedTyre.SeparationDistance - 1f) / 10f);
            Step(3f);
            Assert.IsFalse(tyre.OnRim);
            car.body.position += Vector3.up * 10f;
            Step(.06f);
            car.body.linearVelocity = car.transform.forward * 10f;
            Step(.3f);
            Assert.IsFalse(tyre.OnRim);
            car.body.position = Vector3.up * .08f;
            car.body.linearVelocity = Vector3.zero;
            Step(1f);
            AccelerateStraight();
            Assert.IsTrue(tyre.OnRim);
            Assert.IsFalse(views.PunctureAt(1).OnRim);
            car.ResetVehicle();
        }

        [TestCase("VAZ2107/VAZ2107 Parked", 0)]
        [TestCase("VAZ2109/VAZ2109 Parked", 3)]
        [TestCase("MercedesW140/MercedesW140 Parked", 1)]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke", 2)]
        public void TyreDisappearsWithoutDebrisAndRepairRestoresRubber(string model, int index)
        {
            Park(model);
            var wheel = car.wheels[index];
            var filter = views.visuals[index].GetComponent<MeshFilter>();
            var original = filter.sharedMesh;
            var radius = wheel.radius;
            var shot = Shoot(index, radius * .87f);
            Assert.IsTrue(shot.TryPunctureTyre());
            Step(3f);
            var tyre = views.PunctureAt(index);
            var flatRadius = wheel.radius;
            var grip = wheel.sidewaysFriction.stiffness;
            Assert.IsTrue(wheel.GetGroundHit(out var hit));
            int roots = car.gameObject.scene.rootCount;
            tyre.Contact(hit, hit.forwardDir * 12f, 11f);
            int flaps = tyre.FlapCount;
            Assert.IsTrue(car.OnRim(index));
            Assert.IsFalse(shot.TryPunctureTyre());
            Assert.IsTrue(wheel.enabled);
            Assert.Less(wheel.radius, flatRadius);
            Assert.Zero(filter.sharedMesh.GetIndexCount(shot.slot));
            Assert.AreEqual(roots, car.gameObject.scene.rootCount, "Tyre spawned debris");
            Step(.5f);
            Assert.IsTrue(wheel.isGrounded);
            Assert.That(views.visuals[index].position.y, Is.EqualTo(wheel.radius).Within(.02f));
            Assert.Less(wheel.sidewaysFriction.stiffness, grip);
            Assert.Greater(AccelerateStraight().speed, 3f);
            Assert.AreEqual(flaps, tyre.FlapCount);
            car.ResetVehicle();
            Assert.AreSame(original, filter.sharedMesh);
            Assert.AreEqual(radius, wheel.radius);
            Assert.IsFalse(car.OnRim(index));
        }

        [Test]
        public void MatchingFlatsOnBothSidesCancelThePull()
        {
            Park("VAZ2107/VAZ2107 Parked");
            Assert.IsTrue(Shoot(0, .25f).TryPunctureTyre());
            Assert.IsTrue(Shoot(1, .25f).TryPunctureTyre());
            Step(3f);
            var result = AccelerateStraight();
            Assert.That(result.deviation, Is.Zero.Within(.15f));
            car.ResetVehicle();
        }

        [Test]
        public void TreadAndSidewallHitsDeflateIndependently()
        {
            Park("VAZ2107/VAZ2107 Parked");
            var front = car.wheels[0];
            var rear = car.wheels[2];
            var radius = front.radius;
            var axis = car.transform.forward;
            var ray = new Ray(views.visuals[0].position + axis - .12f * Vector3.up, -axis);
            var contact = trace.Sweep(ray, 1f, shooter.transform).First();
            Assert.AreEqual(views.visuals[0], contact.Target);
            Assert.IsTrue(contact.TryPunctureTyre());
            Step(1f);
            Assert.IsTrue(Shoot(2, .25f).TryPunctureTyre());
            Step(1f);
            Assert.Less(front.radius, rear.radius);
            Assert.Less(rear.radius, radius);
            car.GetComponent<VehicleDamage>().Restore();
            Assert.AreEqual(radius, front.radius);
            Assert.AreEqual(radius, rear.radius);
        }

        [Test]
        public void FlatSpotStaysOnTheRoadWhileTheTyreTurns()
        {
            Park("VAZ2106/VAZ2106 Parked");
            var pivot = views.visuals[0];
            Assert.IsTrue(Shoot(0, .25f).TryPunctureTyre());
            Step(3f);
            var mesh = pivot.GetComponent<MeshFilter>().sharedMesh;
            var parked = pivot.rotation;
            car.SetInput(.65f, .25f, false);
            float rotation = 0;
            for (int i = 0; i < 12; i++)
            {
                Step(.08f);
                rotation = Mathf.Max(rotation, Quaternion.Angle(parked, pivot.rotation));
                var points = mesh.vertices;
                Assert.That(points.Min(p => pivot.TransformPoint(p).y), Is.EqualTo(0f).Within(.015f));
                Assert.Greater(points.Max(p => pivot.TransformPoint(p).y) - pivot.position.y, .26f);
            }
            Assert.Greater(rotation, 90f);
            car.ResetVehicle();
        }

        [TestCase("VAZ2107/VAZ2107 Parked", 0)]
        [TestCase("VAZ2109/VAZ2109 Parked", 3)]
        [TestCase("MercedesW140/MercedesW140 Parked", 1)]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke", 2)]
        [TestCase("BMW_E34/BMW E34 Parked", 0)]
        public void OnlyTheShotCornerDeflatesAndRepairRestoresIt(string model, int index)
        {
            Park(model);
            var wheel = car.wheels[index];
            var pivot = views.visuals[index];
            var filter = pivot.GetComponent<MeshFilter>();
            var original = filter.sharedMesh;
            var radius = wheel.radius;
            var heights = car.wheels.Select(w => w.transform.position.y).ToArray();
            Assert.IsFalse(Shoot(index, .03f).TryPunctureTyre(), "Hub hit");
            Assert.AreSame(original, filter.sharedMesh);
            car.body.Sleep();
            var hit = Shoot(index, radius * .87f);
            Assert.IsTrue(hit.TryPunctureTyre());
            Assert.AreEqual(radius, wheel.radius);
            Step(1.25f);
            float halfway = wheel.radius;
            Assert.That(radius - halfway, Is.InRange(.02f, .05f));
            var deformed = filter.sharedMesh;
            Assert.AreNotSame(original, deformed);
            Assert.IsTrue(Shoot(index, radius * .87f).TryPunctureTyre());
            Assert.AreSame(deformed, filter.sharedMesh);
            Step(1.75f);
            float drop = heights[index] - wheel.transform.position.y;
            TestContext.WriteLine($"Radius {radius:F3} -> {halfway:F3} -> {wheel.radius:F3}, corner drop {drop:F3}");
            Assert.That(radius - wheel.radius, Is.InRange(.055f, .095f));
            Assert.That(drop, Is.GreaterThan(.03f));
            for (int i = 0; i < 4; i++)
            {
                if (i == index) continue;
                Assert.That(car.wheels[i].radius, Is.EqualTo(radius).Within(.0001f));
                Assert.Less(heights[i] - car.wheels[i].transform.position.y, drop - .01f);
            }
            var before = original.vertices;
            var after = deformed.vertices;
            for (int slot = 0; slot < original.subMeshCount; slot++)
                if (slot != hit.slot)
                    foreach (var vertex in original.GetTriangles(slot).Distinct())
                        Assert.AreEqual(before[vertex], after[vertex], "Rim moved");
            Assert.Greater(deformed.bounds.size.x, original.bounds.size.x + .02f);
            Assert.That(after.Min(p => pivot.TransformPoint(p).y), Is.EqualTo(0f).Within(.012f));
            car.ResetVehicle();
            Assert.AreSame(original, filter.sharedMesh);
            Assert.AreEqual(radius, wheel.radius);
        }
    }

    public class TyreLeakAudioTests
    {
        [UnityTest]
        public System.Collections.IEnumerator RimScrapesAndSparksOnlyWhileMovingOnTheGround()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            yield return null;
            var car = Object.FindObjectsByType<ParkedVehicle>(FindObjectsSortMode.None)
                .First(v => v.name.Contains("Mercedes")).GetComponent<VehicleController>();
            var views = car.GetComponent<VehicleVisuals>();
            var wheel = car.wheels[0];
            var direction = car.transform.right;
            var ray = new Ray(views.visuals[0].position - direction + car.transform.forward * (.87f * wheel.radius), direction);
            Assert.IsTrue(new BulletTrace().Sweep(ray, 1.5f, Camera.main.transform).First().TryPunctureTyre());
            var tyre = views.PunctureAt(0);
            tyre.Advance(3f);
            Assert.IsTrue(wheel.GetGroundHit(out var hit));
            tyre.Contact(hit, hit.forwardDir * 10f, (PuncturedTyre.SeparationDistance - 2f) / 10f);
            car.SetEngineRunning(true);
            car.SetInput(1f, 0, false);
            car.body.linearVelocity = car.transform.forward * 7f;
            float until = Time.time + 2f;
            while (!tyre.OnRim && Time.time < until) yield return null;
            Assert.IsTrue(tyre.OnRim);
            yield return null;
            Assert.IsFalse(wheel.transform.Find("Tyre flap"));
            Assert.IsFalse(GameObject.Find("Shed tyre"));
            var scrape = wheel.transform.Find("Rim scrape").GetComponent<AudioSource>();
            Assert.IsTrue(scrape.isPlaying && scrape.loop);
            Assert.AreEqual("RimScrape", scrape.clip.name);
            Assert.AreEqual(1, scrape.clip.channels);
            Assert.AreEqual(1f, scrape.spatialBlend);
            Assert.AreEqual("Impacts", scrape.outputAudioMixerGroup.name);
            var sparks = car.transform.Find("Contact sparks").GetComponent<ParticleSystem>();
            Assert.Greater(sparks.particleCount, 0);

            car.SetInput(0, 0, true);
            car.body.linearVelocity = car.body.angularVelocity = Vector3.zero;
            car.body.Sleep();
            until = Time.time + .6f;
            while (Time.time < until) yield return null;
            Assert.IsFalse(scrape.isPlaying);
            Assert.Zero(sparks.particleCount);

            car.SetInput(0, 0, false);
            car.body.linearVelocity = -car.transform.forward * 5f;
            until = Time.time + .5f;
            while (!scrape.isPlaying && Time.time < until) yield return null;
            Assert.IsTrue(scrape.isPlaying);
            car.body.position += Vector3.up * 10f;
            until = Time.time + .5f;
            while (Time.time < until) yield return null;
            Assert.IsFalse(scrape.isPlaying);
            Assert.Zero(sparks.particleCount);
            car.GetComponent<VehicleDamage>().Restore();
            yield return null;
            Assert.IsFalse(scrape);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public System.Collections.IEnumerator DrivingOnAFlatPlaysAtTheWheelAndRepairClearsTheSound()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            yield return null;
            var car = Object.FindObjectsByType<ParkedVehicle>(FindObjectsSortMode.None)
                .First(v => v.name.Contains("Mercedes")).GetComponent<VehicleController>();
            var views = car.GetComponent<VehicleVisuals>();
            var wheel = car.wheels[0];
            var direction = car.transform.right;
            var ray = new Ray(views.visuals[0].position - direction + car.transform.forward * (.87f * wheel.radius), direction);
            var hit = new BulletTrace().Sweep(ray, 1.5f, Camera.main.transform).First();
            Assert.IsTrue(hit.TryPunctureTyre());
            float until = Time.time + 3f;
            while (Time.time < until) yield return null;
            Assert.IsNull(wheel.transform.Find("Tyre flap"));
            car.SetEngineRunning(true);
            car.SetInput(1f, 0, false);
            until = Time.time + 2f;
            while (Time.time < until && !wheel.transform.Find("Tyre flap")) yield return null;
            var emitter = wheel.transform.Find("Tyre flap");
            Assert.IsTrue(emitter);
            var source = emitter.GetComponent<AudioSource>();
            Assert.IsTrue(source.isPlaying);
            Assert.That(source.volume, Is.EqualTo(.65f).Within(.001f));
            Assert.AreEqual("Impacts", source.outputAudioMixerGroup.name);
            VehicleAudio.SetPerspective(source, car.GetComponent<VehicleAudio>(), true);
            Assert.AreEqual(1f, source.spatialBlend);
            car.GetComponent<VehicleDamage>().Restore();
            Assert.IsFalse(source.isPlaying);
            yield return null;
            Assert.IsFalse(source);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public System.Collections.IEnumerator ShotStartsOneSpatialHissAndRepairStopsIt()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return SparringArenaTests.EquipAndAim(arena);
            var car = Object.FindObjectsByType<ParkedVehicle>(FindObjectsSortMode.None)
                .First(v => v.name.Contains("Mercedes"));
            // In the parking row the bus blocks both the camera ray and the shot.
            // Keep the original aiming angle and distance on an empty part of the arena.
            car.transform.position = new Vector3(30f, car.transform.position.y, -30f);
            var views = car.GetComponent<VehicleVisuals>();
            var wheel = views.wheels[0];
            var target = views.visuals[0].position + car.transform.forward * (.87f * wheel.radius)
                - car.transform.right * .125f;
            var start = target - car.transform.right * 4f;
            start.y = .015f;
            arena.GetComponent<VehicleInput>().walker.SetWalking(true, start);
            Physics.SyncTransforms();
            var camera = Camera.main;
            var direction = car.transform.right * 7f - Vector3.up * 3f;
            camera.transform.SetPositionAndRotation(target - direction, Quaternion.LookRotation(direction));
            var aim = arena.Pistol;
            aim.Aim(camera, Vector2.zero, camera.pixelRect.center, true, true, .02f);
            aim.Pose();
            arena.Shots.Fire();
            arena.Shots.Advance(.2f);
            var source = wheel.GetComponentInChildren<AudioSource>();
            Assert.IsTrue(source && source.isPlaying);
            Assert.AreEqual("TyreLeak", source.clip.name);
            Assert.IsTrue(source.GetComponent<CourtyardReflections>());
            Assert.AreEqual(1, source.clip.channels);
            Assert.That(source.clip.length, Is.EqualTo(2.5f).Within(.002f));
            Assert.AreEqual("Impacts", source.outputAudioMixerGroup.name);
            Assert.AreEqual(1f, source.spatialBlend);
            var shot = new Ray(aim.Muzzle, aim.ShotDirection);
            var hit = new BulletTrace().Sweep(shot, 6f, aim.Shooter).First();
            Assert.IsTrue(hit.TryPunctureTyre());
            Assert.AreEqual(1, wheel.GetComponentsInChildren<AudioSource>().Length);
            car.GetComponent<VehicleDamage>().Restore();
            Assert.IsFalse(source.isPlaying);
            yield return null;
            Assert.IsFalse(source);
            yield return new ExitPlayMode();
        }
    }
}
