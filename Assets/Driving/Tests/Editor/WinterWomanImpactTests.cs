using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class WinterWomanImpactTests
    {
        const string PrefabPath = "Assets/Driving/Models/WinterWoman/Winter Woman.prefab";

        [Test]
        public void WomanRouteConnectsBothCourtyardHousesWhileStartingNearPlayer()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var walker = prefab.GetComponent<WalkingPlayer>();
            var route = new SerializedObject(walker).FindProperty("patrolWaypoints");
            Assert.That(route, Is.Not.Null, "The woman needs a route spanning more than one house");
            Assert.That(route.arraySize, Is.EqualTo(2));
            var north = route.GetArrayElementAtIndex(0).vector3Value;
            var south = route.GetArrayElementAtIndex(1).vector3Value;
            Assert.That(north.x, Is.EqualTo(12.7f).Within(.01f));
            Assert.That(south.x, Is.EqualTo(north.x));
            Assert.That(north.z, Is.GreaterThan(60f));
            Assert.That(south.z, Is.LessThan(-40f));
        }

        [TestCase(8f, true, 0f)]
        [TestCase(8f, true, 90f)]
        [TestCase(3f, false, 0f)]
        [TestCase(-8f, false, 0f)]
        public void ImportedGenericWomanUsesArticulatedRagdollWhenStruck(float speed, bool shouldFall, float yaw)
        {
            var woman = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            var car = new GameObject("Winter woman impact vehicle");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var previous = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                floor.transform.position = Vector3.up * 99.5f;
                floor.transform.localScale = new Vector3(50, 1, 50);
                var walker = woman.GetComponent<WalkingPlayer>();
                walker.patrolOffset = Vector2.zero;
                walker.animator.Rebind();
                walker.animator.Update(0f);
                walker.SetWalking(true, Vector3.up * 100);
                var box = car.AddComponent<BoxCollider>();
                box.size = new Vector3(2, 1, 3);
                car.transform.rotation = Quaternion.Euler(0, yaw, 0);
                var direction = car.transform.forward;
                car.transform.position = walker.controller.bounds.center - direction * (1.5f + walker.controller.radius - .01f);
                var vehicle = car.AddComponent<VehicleController>();
                var body = car.GetComponent<Rigidbody>();
                body.mass = 1300;
                body.useGravity = false;
                body.linearVelocity = direction * speed;
                Physics.SyncTransforms();
                walker.FixedUpdate();
                Assert.That(walker.IsFallen, Is.EqualTo(shouldFall));
                Assert.That(walker.controller.enabled, Is.EqualTo(!shouldFall));
                Assert.That(walker.animator.enabled, Is.EqualTo(!shouldFall));
                if (!shouldFall) return;
                var parts = woman.GetComponentsInChildren<Rigidbody>();
                Assert.That(parts.Length, Is.GreaterThanOrEqualTo(10));
                Assert.That(woman.GetComponentsInChildren<Joint>().Length, Is.EqualTo(parts.Length - 1));
                Assert.That(woman.GetComponentsInChildren<HingeJoint>().Length, Is.EqualTo(4));
                var pelvis = walker.CurrentRagdoll.Pelvis;
                var before = pelvis.position;
                for (int i = 0; i < 25; i++) Physics.Simulate(.02f);
                walker.LateUpdate();
                Assert.That(Vector3.Dot(pelvis.position - before, direction), Is.GreaterThan(.4f), "The impact must throw the body, not leave a solid capsule blocking the car");
                foreach (var part in parts)
                    Assert.That(float.IsNaN(part.position.y), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(woman);
                Object.DestroyImmediate(car);
                Object.DestroyImmediate(floor);
                Physics.simulationMode = previous;
            }
        }
    }
}
