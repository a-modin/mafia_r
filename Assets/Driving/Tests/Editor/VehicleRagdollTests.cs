using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class VehicleRagdollTests
    {
        [TestCase(8f, 0f, true)]
        [TestCase(8f, 2f, false)]
        [TestCase(.5f, 0f, false)]
        [TestCase(3.5f, 0f, false)]
        [TestCase(0f, 0f, false)]
        [TestCase(-8f, 0f, false)]
        public void BumperContactUsesApproachingCarSpeed(float carSpeed, float lateralOffset, bool falls)
        {
            var player = new GameObject("Walker");
            var car = new GameObject("Test car");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var previousMode = Physics.simulationMode;
            try
            {
                var walker = player.AddComponent<WalkingPlayer>();
                Physics.simulationMode = SimulationMode.Script;
                floor.transform.position = Vector3.up * 99.5f;
                floor.transform.localScale = new Vector3(50, 1, 50);
                var controller = player.GetComponent<CharacterController>();
                controller.height = 1.8f;
                controller.radius = .29f;
                controller.center = Vector3.up * .9f;
                const string folder = "Assets/Driving/Models/TripoHero/";
                var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"), player.transform);
                hero.transform.localScale = Vector3.one * 1.8f;
                walker.animator = hero.GetComponent<Animator>();
                walker.animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                walker.animator.Rebind();
                walker.SetWalking(true, Vector3.up * 100);
                walker.Move(Vector2.down, .02f, true);
                var box = car.AddComponent<BoxCollider>();
                box.size = new Vector3(2, 1, 3);
                car.transform.position = walker.controller.bounds.center + Vector3.right * lateralOffset - Vector3.forward * (1.5f + walker.controller.radius - .01f);
                car.AddComponent<VehicleController>();
                car.GetComponent<Rigidbody>().mass = 1300;
                car.GetComponent<Rigidbody>().useGravity = false;
                car.GetComponent<Rigidbody>().linearVelocity = Vector3.forward * carSpeed;
                Physics.SyncTransforms();
                walker.FixedUpdate();
                Assert.That(walker.controller.enabled, Is.EqualTo(!falls));
                Assert.That(walker.animator.enabled, Is.EqualTo(!falls));
                if (falls)
                {
                    var rb = car.GetComponent<Rigidbody>();
                    float speedLoss = -rb.GetAccumulatedForce().z * Time.fixedDeltaTime / rb.mass;
                    Assert.That(speedLoss, Is.InRange(.25f, 1.5f));
                    var bodies = player.GetComponentsInChildren<Rigidbody>();
                    Assert.That(bodies.Length, Is.GreaterThanOrEqualTo(10));
                    Assert.That(player.GetComponentsInChildren<Joint>().Length, Is.EqualTo(bodies.Length - 1));
                    var hinges = player.GetComponentsInChildren<HingeJoint>();
                    Assert.That(hinges.Length, Is.EqualTo(4));
                    foreach (var hinge in hinges)
                    {
                        Assert.That(hinge.useLimits);
                        Assert.That(hinge.limits.max - hinge.limits.min, Is.InRange(134f, 146f));
                    }
                    var pelvis = walker.animator.GetBoneTransform(HumanBodyBones.Hips);
                    var before = pelvis.position;
                    for (int step = 0; step < 100; step++) Physics.Simulate(.02f);
                    walker.LateUpdate();
                    Assert.That(pelvis.position.z - before.z, Is.GreaterThan(.3f));
                    Assert.That(pelvis.position.y, Is.InRange(100.03f, before.y - .12f));
                    walker.ReturnToSafeGround();
                    Assert.That(walker.controller.enabled && walker.animator.enabled, Is.True);
                }
            }
            finally
            {
                Physics.simulationMode = previousMode;
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(car);
            }
        }
    }
}
