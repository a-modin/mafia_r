using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class VehicleScrapeSparksTests
    {
        [TestCase("Pole", true)]
        [TestCase("Metal fence", true)]
        [TestCase("Стальной забор", true)]
        [TestCase("Металлическое ограждение", true)]
        [TestCase("Wooden fence", false)]
        [TestCase("Fence", false)]
        [TestCase("Brick wall", false)]
        [TestCase("Metal bin", false)]
        public void OnlyEligibleObstaclesSpark(string name, bool expected)
        {
            var obstacle = new GameObject(name);
            try
            {
                var collider = new GameObject("Collider").AddComponent<BoxCollider>();
                collider.transform.SetParent(obstacle.transform);
                Assert.That(VehicleController.IsSparkSurface(collider), Is.EqualTo(expected));
            }
            finally { Object.DestroyImmediate(obstacle); }
        }

        [UnityTest]
        public IEnumerator SlidingAgainstAnotherCarProducesRepeatedLongerBursts()
        {
            yield return new EnterPlayMode();
            var car = new GameObject("Scraping car");
            var parked = new GameObject("Parked car");
            try
            {
                var origin = new Vector3(200f, 100f, 0f);
                parked.transform.position = origin;
                parked.AddComponent<BoxCollider>().size = new Vector3(1f, 2f, 20f);
                parked.AddComponent<Rigidbody>().isKinematic = true;
                parked.AddComponent<VehicleController>();
                car.transform.position = origin - Vector3.right * 1.2f;
                car.AddComponent<BoxCollider>();
                var body = car.AddComponent<Rigidbody>();
                body.useGravity = false;
                body.constraints = RigidbodyConstraints.FreezeRotation;
                car.AddComponent<VehicleController>();
                Physics.SyncTransforms();

                // A normal-only hit has no sideways slip.
                body.linearVelocity = Vector3.right * 4f;
                for (int i = 0; i < 8; i++) yield return new WaitForFixedUpdate();
                Assert.That(car.transform.Find("Contact sparks"), Is.Null);

                Transform emitter = null;
                for (int i = 0; i < 30 && !emitter; i++)
                {
                    body.linearVelocity = new Vector3(1.5f, 0f, 6f);
                    yield return new WaitForFixedUpdate();
                    emitter = car.transform.Find("Contact sparks");
                }
                Assert.That(emitter, Is.Not.Null);
                var sparks = emitter.GetComponent<ParticleSystem>();
                Assert.That(sparks.particleCount, Is.EqualTo(3));
                var particles = new ParticleSystem.Particle[32];
                int count = sparks.GetParticles(particles);
                for (int i = 0; i < count; i++)
                    Assert.That(particles[i].startLifetime, Is.InRange(.3f, .5f));
                // Particle rendering uses frame time. Clear the first spark so this test
                // can check repeated emission independently of the render rate.
                sparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                sparks.Play();
                for (int i = 0; i < 15; i++)
                {
                    body.linearVelocity = new Vector3(1.5f, 0f, 6f);
                    yield return new WaitForFixedUpdate();
                }
                Assert.That(sparks.particleCount, Is.GreaterThanOrEqualTo(3),
                    "Sustained contact must emit another burst within 0.3 seconds.");
            }
            finally
            {
                Object.Destroy(car);
                Object.Destroy(parked);
            }
            yield return new ExitPlayMode();
        }
    }
}
