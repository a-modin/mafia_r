using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Tests
{
    public class HoodContactTests
    {
        [TestCase(12f, 0f, true)]
        [TestCase(18f, 0f, true)]
        [TestCase(4.5f, 0f, false)]
        [TestCase(6f, 0f, false)]
        [TestCase(8f, 0f, false)]
        [TestCase(6f, 90f, false)]
        [TestCase(12f, 90f, false)]
        [TestCase(12f, 0f, true, true)]
        [TestCase(18f, 0f, true, true)]
        public void BodySeparatesFromMovingCar(float speed, float yaw, bool crossesRoof, bool streetNpc = false)
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.RagdollPath);
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var car = Object.FindFirstObjectByType<VehicleController>();
                var body = car.GetComponent<Rigidbody>();
                var walkers = Object.FindObjectsByType<WalkingPlayer>(FindObjectsSortMode.None);
                var target = walkers.OrderBy(w => w.name).First();
                foreach (var walker in walkers) if (walker != target) walker.gameObject.SetActive(false);
                car.transform.rotation = Quaternion.Euler(0, yaw, 0);
                body.rotation = car.transform.rotation;
                var chassis = car.GetComponent<BoxCollider>();
                Physics.SyncTransforms();
                // Street pedestrians don't use the playground's adjustable friction material.
                if (streetNpc) target.transform.SetParent(null);
                target.SetWalking(true, new Vector3(body.position.x, .05f, chassis.bounds.max.z + .32f));
                target.animator.Rebind();
                target.animator.Update(0);
                body.linearVelocity = Vector3.forward * speed;
                Physics.SyncTransforms();
                target.FixedUpdate();
                Assert.That(target.IsFallen, Is.True);
                var hips = target.GetComponentsInChildren<Rigidbody>().Single(b => !b.GetComponent<Joint>());
                float peakAboveRoof = -10;
                bool passedRear = false;
                var headBone = target.animator.GetBoneTransform(HumanBodyBones.Head);
                var head = hips.transform.parent.Find(headBone.name).GetComponent<Rigidbody>();
                var previousAxis = head.worldCenterOfMass - hips.worldCenterOfMass;
                float firstSecondRotation = 0f;
                float initialHeight = hips.worldCenterOfMass.y;
                float firstSecondRise = 0f;
                float finalHeight = hips.position.y;
                Vector3? landing = null;
                float slide = 0f;
                for (int frame = 0; frame < 150; frame++)
                {
                    var v = body.linearVelocity;
                    body.linearVelocity = new Vector3(0, v.y, speed);
                    target.FixedUpdate();
                    if (!target.IsFallen) break;
                    Physics.Simulate(.02f);
                    var p = hips.worldCenterOfMass;
                    if (p.y < .32f) landing ??= p;
                    if (landing.HasValue)
                        slide = Mathf.Max(slide, Vector3.ProjectOnPlane(p - landing.Value, Vector3.up).magnitude);
                    finalHeight = hips.position.y;
                    if (frame < 50)
                    {
                        var axis = head.worldCenterOfMass - p;
                        firstSecondRotation += Vector3.Angle(previousAxis, axis);
                        previousAxis = axis;
                        firstSecondRise = Mathf.Max(firstSecondRise, p.y - initialHeight);
                    }
                    if (Mathf.Abs(p.z - body.position.z) < .85f)
                        peakAboveRoof = Mathf.Max(peakAboveRoof, p.y - car.GetComponents<BoxCollider>()[1].bounds.max.y);
                    if (p.z < chassis.bounds.min.z - .15f) passedRear = true;
                }
                TestContext.WriteLine($"speed {speed}, yaw {yaw}, body tilt {firstSecondRotation:F0} degrees, rise {firstSecondRise:F2} m");
                if (streetNpc)
                {
                    TestContext.WriteLine($"Slide after landing {slide:F2} m");
                    Assert.IsTrue(target.IsDead && landing.HasValue);
                    Assert.Less(firstSecondRise, 1.25f);
                    Assert.Less(slide, 1.5f);
                }
                if (speed <= 8f)
                {
                    Assert.That(firstSecondRotation, Is.LessThan(180f), "Gentle contact should tip the body without a somersault");
                    Assert.That(firstSecondRise, Is.LessThan(.2f));
                }
                if (crossesRoof)
                {
                    Assert.That(peakAboveRoof, Is.GreaterThan(0));
                    Assert.That(passedRear, Is.True);
                    Assert.That(finalHeight, Is.LessThan(.9f));
                }
                else Assert.That(peakAboveRoof, Is.LessThan(.3f));
            }
            finally
            {
                Physics.simulationMode = mode;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            }
        }
    }
}
