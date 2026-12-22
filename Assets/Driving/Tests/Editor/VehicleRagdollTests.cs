using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class VehicleRagdollTests
    {
        [TestCase(20, 0, 2, 1, 20, 18, true)]
        [TestCase(14, 0, 2, 1, 25, 16, false)]
        [TestCase(-20, 0, 2, 1, 20, 18, false)]
        [TestCase(20, 0, -2, 1, 20, 18, false)]
        [TestCase(20, 0, 2, .5f, 20, 18, false)]
        [TestCase(20, 18, 2, 1, 20, 18, false)]
        [TestCase(20, 0, 2, 1, 20, 2, false)]
        [TestCase(20, 0, 2, 1, 5, 15, false)]
        public void EjectionRequiresSevereFrontalDeceleration(float speed, float sideways, float z,
            float alignment, float closing, float loss, bool expected)
        {
            Assert.That(VehicleController.ShouldEjectDriver(new Vector3(sideways, 0, speed),
                z, alignment, closing, loss), Is.EqualTo(expected));
        }

        [TestCase(0f, 0f)]
        [TestCase(9f, 63f)]
        [TestCase(-9f, -120f)]
        public void SeatedDriverBreaksGlassAndClearsCarAsRagdoll(float sideways, float yaw)
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab"), Vector3.up * 100, Quaternion.Euler(0, yaw, 0));
            var player = new GameObject("Driver");
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var input = player.AddComponent<VehicleInput>();
                var walker = input.walker = player.AddComponent<WalkingPlayer>();
                var vehicle = input.vehicle = car.GetComponent<VehicleController>();
                car.GetComponent<Rigidbody>().isKinematic = true;
                const string folder = "Assets/Driving/Models/TripoHero/";
                walker.visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                    folder + "Hero.fbx"), player.transform).transform;
                walker.visual.localScale = Vector3.one * 1.8f;
                walker.animator = walker.visual.GetComponent<Animator>();
                walker.animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                    folder + "Hero.controller");
                walker.animator.Rebind();
                walker.SetWalking(true, car.transform.position + Vector3.left * 2);
                walker.SitIn(vehicle, null);
                var velocity = car.transform.forward * 20 + car.transform.right * sideways;
                input.EjectDriver(velocity);
                Assert.That(input.vehicle, Is.SameAs(vehicle));
                Assert.That(player.transform.parent, Is.SameAs(car.transform));
                Assert.That(walker.IsFallen, Is.False);

                input.ejectOnFrontalImpact = true;
                input.EjectDriver(velocity);
                Assert.That(input.vehicle, Is.Null);
                Assert.That(car.GetComponent<VehicleDamage>().WindshieldBroken, Is.True);
                Assert.That(walker.IsWalking && walker.IsFallen && !walker.IsDead, Is.True);
                Assert.That(player.transform.parent, Is.Null);
                var pelvis = walker.CurrentRagdoll.Pelvis.GetComponent<Rigidbody>();
                var start = pelvis.position;
                var chassis = car.GetComponent<BoxCollider>();
                var shape = pelvis.GetComponent<Collider>();
                Assert.That(Physics.GetIgnoreCollision(shape, chassis), Is.True);
                for (int i = 0; i < 12; i++)
                {
                    Physics.Simulate(.02f);
                    walker.FixedUpdate();
                }
                var travel = car.transform.InverseTransformDirection(pelvis.position - start);
                Assert.That(travel.z, Is.GreaterThan(3f));
                Assert.That(travel.x, Is.EqualTo(0f).Within(.15f), "Driver should clear the hood straight ahead");
                Assert.That(Physics.GetIgnoreCollision(shape, chassis), Is.False);
                walker.ReturnToSafeGround();
                Assert.That(walker.controller.enabled && !walker.ControlsLocked, Is.True);
            }
            finally
            {
                Physics.simulationMode = mode;
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(car);
            }
        }

        [Test]
        public void SlowCarMovesStandingWalkerAside()
        {
            var person = new GameObject("Walker");
            var car = new GameObject("Slow car");
            try
            {
                var walker = person.AddComponent<WalkingPlayer>();
                walker.SetWalking(true, Vector3.up * 130);
                var capsule = walker.controller;
                car.AddComponent<BoxCollider>().size = new Vector3(2, 1, 3);
                car.transform.position = capsule.bounds.center - Vector3.forward * (1.5f + capsule.radius);
                car.AddComponent<VehicleController>();
                var body = car.GetComponent<Rigidbody>();
                body.useGravity = false;
                body.linearVelocity = Vector3.forward;
                Physics.SyncTransforms();
                walker.FixedUpdate();
                Assert.IsFalse(walker.IsFallen);
                Assert.Greater(Mathf.Abs(person.transform.position.x), .001f);
                Assert.Greater(person.transform.position.z, 0);
                Assert.AreEqual(Vector3.zero, body.GetAccumulatedForce());
            }
            finally
            {
                Object.DestroyImmediate(person);
                Object.DestroyImmediate(car);
            }
        }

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
