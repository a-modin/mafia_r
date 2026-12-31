using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace Driving.Tests
{
    public class FrontCrushTests
    {
        [UnityTest]
        public IEnumerator CarImpactsMoveParkedCarsAndBalanceOncomingMomentum()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            yield return new EnterPlayMode();
            var prefab = AssetDatabase.LoadAssetAtPath<VehicleController>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var testOrigin = new Vector3(0f, 100f, 0f);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = testOrigin + Vector3.down * .5f;
            ground.transform.localScale = new Vector3(100f, 1f, 100f);
            var previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            var tick = typeof(VehicleController).GetMethod("FixedUpdate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            try
            {
                for (int scenario = 0; scenario < 4; scenario++)
                {
                    bool parked = scenario == 0;
                    var origin = testOrigin + Vector3.right * (scenario * 15f);
                    var first = Object.Instantiate(prefab, origin + new Vector3(0f, .08f, -2.6f), Quaternion.identity);
                    var second = Object.Instantiate(prefab, origin + new Vector3(0f, .08f, 2.6f),
                        Quaternion.Euler(0f, parked ? 0f : 180f, 0f));
                    var damage = first.GetComponent<VehicleDamage>();
                    damage.wheelBreakChance = second.GetComponent<VehicleDamage>().wheelBreakChance = 0f;
                    first.SetEngineRunning(true);
                    second.SetEngineRunning(!parked);
                    second.SetInput(0f, 0f, parked);
                    Physics.SyncTransforms();
                    void Step()
                    {
                        tick.Invoke(first, null);
                        tick.Invoke(second, null);
                        Physics.Simulate(Time.fixedDeltaTime);
                    }
                    for (int i = 0; i < 40; i++) Step();
                    var (firstSpeed, secondSpeed) = scenario switch
                    {
                        0 => (11f, 0f),   // parked
                        1 => (11f, 11f),  // moderate head-on
                        2 => (14f, 8f),   // unequal momentum
                        _ => (19f, 19f)   // severe head-on
                    };
                    first.body.linearVelocity = Vector3.forward * firstSpeed;
                    second.body.linearVelocity = Vector3.back * secondSpeed;
                    first.SetInput(1f, 0f, false);
                    if (!parked) second.SetInput(1f, 0f, false);
                    for (int i = 0; i < 20 && damage.LastCollisionSpeed < 5f; i++) Step();
                    Assert.That(damage.LastCollisionSpeed, Is.GreaterThan(5f), $"Scenario {scenario} made contact");

                    if (parked)
                    {
                        float start = second.body.position.z;
                        for (int i = 0; i < 20; i++)
                        {
                            Step();
                            Assert.That(second.wheels[2].brakeTorque, Is.GreaterThan(0f), "Handbrake keeps braking after contact");
                        }
                        float travel = second.body.position.z - start;
                        TestContext.WriteLine($"Parked car moved {travel:F2} m in {20 * Time.fixedDeltaTime:F2} s.");
                        Assert.That(travel, Is.InRange(.15f, 1.45f));
                        Assert.That(second.HandbrakeApplied);
                    }
                    else
                    {
                        Assert.That(first.body.linearVelocity.z, Is.EqualTo(second.body.linearVelocity.z).Within(.35f));
                        TestContext.WriteLine($"Closing speed {damage.LastCollisionSpeed:F2} m/s, " +
                            $"engines running: {first.EngineRunning}, {second.EngineRunning}.");
                        if (scenario == 3)
                        {
                            Assert.IsFalse(first.EngineRunning || second.EngineRunning,
                                "A severe head-on impact should stall both engines.");
                        }
                        else if (scenario == 1)
                        {
                            Assert.Greater(damage.LastCollisionSpeed, 15f);
                            Assert.IsTrue(first.EngineRunning && second.EngineRunning,
                                "Two moderate speed changes should not stall either engine.");
                            // A short gap between the noses must not restore power into the other car.
                            second.body.position += Vector3.forward * .45f;
                            var traffic = second.gameObject.AddComponent<TrafficDriver>();
                            traffic.vehicle = second;
                            traffic.waypoints = new[] { origin + Vector3.forward * 30f, origin - Vector3.forward * 30f };
                            Physics.SyncTransforms();
                            float firstStop = first.body.position.z;
                            float secondStop = second.body.position.z;
                            for (int i = 0; i < 125; i++)
                            {
                                traffic.DriveStep();
                                Step();
                            }
                            Assert.That(Mathf.Abs(first.body.linearVelocity.z), Is.LessThan(1f));
                            Assert.That(Mathf.Abs(second.body.linearVelocity.z), Is.LessThan(1f));
                            Assert.That(first.body.position.z - firstStop, Is.LessThan(.4f));
                            Assert.That(second.body.position.z - secondStop, Is.LessThan(.4f));
                            float reverseStart = first.body.position.z;
                            first.SetInput(-1f, 0f, false);
                            for (int i = 0; i < 40; i++) Step();
                            float travel = reverseStart - first.body.position.z;
                            TestContext.WriteLine($"Reverse travel over {40 * Time.fixedDeltaTime:F2} s: {travel:F3} m.");
                            Assert.AreEqual(-1, first.Gear);
                            Assert.Greater(travel, .4f);
                            Assert.That(first.body.position.z, Is.LessThan(firstStop - .4f));
                        }
                        else Assert.That(second.body.linearVelocity.z, Is.InRange(1.5f, 4.5f));
                    }
                }
            }
            finally { Physics.simulationMode = previousMode; }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator HoodAndBumperFollowTheObstacleAcrossTheNose()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            yield return new EnterPlayMode();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var simulation = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                (string obstacle, float speed, float minDent, float maxDent)[] impacts =
                {
                    ("tree", 16f, .26f, .33f),
                    ("offset tree", 16f, .26f, .33f),
                    ("wall", 16f, .26f, .33f),
                    ("wall", 10f, .12f, .16f),
                    ("wall", 24f, .28f, .31f)
                };
                int lane = 0;
                foreach (var (scenario, speed, minDent, maxDent) in impacts)
                {
                    var position = Vector3.up * 100f + Vector3.right * (10f * lane++);
                    var car = Object.Instantiate(prefab, position, Quaternion.identity);
                    var obstacle = new GameObject(scenario);
                    float axis = scenario == "offset tree" ? .45f : 0f;
                    obstacle.transform.position = position + new Vector3(axis, .8f, 4f);
                    if (scenario == "wall") obstacle.AddComponent<BoxCollider>().size = new Vector3(8, 4, .46f);
                    else
                    {
                        var trunk = obstacle.AddComponent<CapsuleCollider>();
                        trunk.radius = .23f;
                        trunk.height = 4f;
                    }
                    var damage = car.GetComponent<VehicleDamage>();
                    damage.wheelBreakChance = 0f;
                    var body = car.GetComponent<Rigidbody>();
                    body.isKinematic = false;
                    body.useGravity = false;
                    body.linearVelocity = Vector3.forward * speed;
                    var hood = car.transform.Find("VAZ2107 Visual/Hood").GetComponent<MeshFilter>();
                    var bumper = car.transform.Find("VAZ2107 Visual/Body").GetComponent<MeshFilter>();
                    var snow = hood.transform.Find("Снег · Hood").GetComponent<MeshFilter>();
                    var snowRest = snow.sharedMesh.vertices;
                    var hoodRest = hood.sharedMesh.vertices;
                    var bumperRest = bumper.sharedMesh.vertices;
                    Physics.SyncTransforms();
                    for (int i = 0; i < 20 && damage.LastCollisionSpeed < 8f; i++) Physics.Simulate(.02f);
                    Assert.That(damage.LastCollisionSpeed, Is.EqualTo(speed).Within(.5f), scenario);
                    float hoodHit = Setback(hood, hoodRest, axis);
                    float bumperHit = Setback(bumper, bumperRest, axis);
                    float left = Setback(hood, hoodRest, -.6f);
                    float right = Setback(hood, hoodRest, .6f);
                    float bumperLeft = Setback(bumper, bumperRest, -.7f);
                    float bumperRight = Setback(bumper, bumperRest, .7f);
                    Debug.Log($"{scenario} at {speed:F0} m/s, hood/bumper {hoodHit:F3}/{bumperHit:F3} m, hood sides {left:F3}/{right:F3}, bumper sides {bumperLeft:F3}/{bumperRight:F3}");
                    Assert.That(Setback(snow, snowRest, axis), Is.EqualTo(hoodHit).Within(.09f), "Snow on hood");
                    Assert.That(hoodHit, Is.InRange(minDent, maxDent), scenario);
                    Assert.That(hoodHit, Is.EqualTo(bumperHit).Within(.065f), scenario);
                    if (scenario == "tree")
                        Assert.That(Mathf.Max(left, right, bumperLeft, bumperRight), Is.LessThan(.5f * hoodHit));
                    else if (scenario == "offset tree")
                        Assert.That(right - left, Is.GreaterThan(.2f));
                    else
                        Assert.That(Mathf.Min(left, right, bumperLeft, bumperRight), Is.GreaterThan(.8f * hoodHit));
                    if (scenario == "wall" && speed >= 16f)
                    {
                        foreach (var lens in car.GetComponentsInChildren<Renderer>())
                            if (lens.name == "Headlight")
                                Assert.That(damage.IsLampBroken(lens) && !lens.enabled, "Both wall-loaded mounts have collapsed");
                        foreach (var beam in car.GetComponentsInChildren<Light>())
                            if (beam.name == "Headlight beam") Assert.That(beam.enabled, Is.False);
                    }
                    damage.Restore();
                    Assert.That(Setback(snow, snowRest, axis), Is.EqualTo(0f).Within(.001f), "Repaired snow cover");
                    Object.Destroy(car);
                    Object.Destroy(obstacle);
                }
            }
            finally { Physics.simulationMode = simulation; }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator StreetPoleIsSolidAndOneStrongFrontalImpactOnlySmokes()
        {
            yield return new EnterPlayMode();
            if (SceneManager.GetActiveScene().path != SceneModeSwitch.GamePath)
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.GamePath);
            yield return null;
            var world = Object.FindFirstObjectByType<WorldAtmosphere>();
            Physics.SyncTransforms();
            foreach (var light in world.streetLights)
            {
                var post = light.transform.parent;
                var collider = post.GetComponent<Collider>();
                Assert.That(collider && collider.enabled && !collider.isTrigger, post.name);
                var ray = new Ray(post.position + Vector3.up*.7f - Vector3.forward, Vector3.forward);
                Assert.That(collider.Raycast(ray, out _, 2f), post.name);
                if (post.Find("Imported lamp visual"))
                {
                    ray.origin += Vector3.right*.14f;
                    Assert.That(collider.Raycast(ray, out _, 2f), "The outer edge of the shaft must also be solid");
                }
                ray.origin += Vector3.right*.25f;
                Assert.That(collider.Raycast(ray, out _, 2f), Is.False, "The lane beside the post stays clear");
            }

            var target = world.transform.Find("Street light");
            var position = target.position + Vector3.up*.08f - Vector3.forward*4f;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = Object.Instantiate(prefab, position, Quaternion.identity);
            var damage = car.GetComponent<VehicleDamage>();
            var simulation = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                Physics.SyncTransforms();
                damage.ApplyImpact(car.transform.TransformPoint(0f,.7f,2f),-car.transform.forward,22f);
                var smoke = car.transform.Find("Smoke from damaged hood");
                var emitter = smoke.GetComponent<ParticleSystem>();
                Assert.That(emitter.isEmitting && emitter.emission.rateOverTime.constant > 0f);
                float impactTime = Time.time;
                while (Time.time - impactTime < 2f)
                {
                    Assert.IsNull(smoke.Find("Engine bay flames"), "Only black smoke should be visible after impact");
                    yield return null;
                }
                for (float until = impactTime + 3.5f; Time.time < until;) yield return null;
                Assert.IsNull(smoke.Find("Engine bay flames"), "One hard impact can keep smoking without igniting");
            }
            finally { Physics.simulationMode = simulation; Object.Destroy(car); }
            yield return new ExitPlayMode();
        }

        static float Setback(MeshFilter panel, Vector3[] rest, float x)
        {
            var after = panel.sharedMesh.vertices;
            int leading = -1;
            for (int i = 0; i < rest.Length; i++)
                if (Mathf.Abs(rest[i].x - x) < .13f && (leading < 0 || rest[i].z > rest[leading].z))
                    leading = i;
            Assert.That(leading, Is.GreaterThanOrEqualTo(0));
            return rest[leading].z - after[leading].z;
        }
    }
}
