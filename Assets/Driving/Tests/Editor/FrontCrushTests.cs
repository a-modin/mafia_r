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
                    ("wall", 24f, .54f, .60f)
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
        public IEnumerator StreetPoleStopsAndIgnitesAFrontalImpact()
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
            var body = car.GetComponent<Rigidbody>();
            var simulation = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                body.isKinematic = false;
                body.linearVelocity = Vector3.forward*22f;
                Physics.SyncTransforms();
                for (int i = 0; i < 20; i++) Physics.Simulate(.02f);
                Assert.That(damage.LastCollisionSpeed, Is.GreaterThan(15f));
                Assert.That(car.transform.position.z, Is.LessThan(target.position.z-1f));
                var smoke = car.transform.Find("Smoke from damaged hood");
                var emitter = smoke.GetComponent<ParticleSystem>();
                Assert.That(emitter.isEmitting && emitter.particleCount > 0);
                float impactTime = Time.time;
                while (Time.time - impactTime < 2f)
                {
                    Assert.IsNull(smoke.Find("Engine bay flames"), "Only black smoke should be visible after impact");
                    yield return null;
                }
                for (float until = impactTime + 2.5f; !smoke.Find("Engine bay flames") && Time.time < until;)
                    yield return null;
                Assert.IsNotNull(smoke.Find("Engine bay flames"));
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
