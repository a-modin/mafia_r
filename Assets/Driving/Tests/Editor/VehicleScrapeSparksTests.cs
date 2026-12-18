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
        public IEnumerator ThrottleSlidesTheNoseAlongACarButNotThroughIt()
        {
            yield return new EnterPlayMode();
            var floor = new GameObject("Scrape test floor");
            floor.transform.position = new Vector3(200,99.5f,0);
            floor.AddComponent<BoxCollider>().size = new Vector3(40,1,40);
            VehicleController Pair(float x, float angle)
            {
                var centre = new Vector3(x,100.6f,0);
                var size = new Vector3(1.78f,.55f,4.35f);
                var parked = new GameObject("Parked");
                parked.transform.SetParent(floor.transform);
                parked.transform.position = centre;
                parked.AddComponent<BoxCollider>().size = size;
                parked.AddComponent<Rigidbody>().isKinematic = true;
                parked.AddComponent<VehicleController>();

                var driver = new GameObject("Driver");
                driver.transform.SetParent(floor.transform);
                var rotation = Quaternion.Euler(0, angle, 0);
                var corner = rotation * (size * .5f);
                driver.transform.SetPositionAndRotation(centre - Vector3.right * (.915f + corner.x), rotation);
                driver.AddComponent<BoxCollider>().size = size;
                driver.AddComponent<Rigidbody>().mass = 1400;
                var car = driver.AddComponent<VehicleController>();
                for (int i = 0; i < 4; i++)
                {
                    var axle = new GameObject("Wheel").transform;
                    axle.SetParent(driver.transform, false);
                    axle.localPosition = new Vector3(i%2 == 0 ? -.93f : .93f,-.12f,i < 2 ? 1.4f : -1.4f);
                    var wheel = car.wheels[i] = axle.gameObject.AddComponent<WheelCollider>();
                    wheel.radius = .34f;
                    wheel.suspensionDistance = .24f;
                    wheel.suspensionSpring = new JointSpring { spring = 34000, damper = 4800, targetPosition = .5f };
                }
                car.SetEngineRunning(true);
                return car;
            }
            try
            {
                var oblique = Pair(195,35);
                var direct = Pair(205,90);
                Physics.SyncTransforms();
                float start = Time.fixedTime;
                while (Time.fixedTime - start < 1f) yield return null;
                oblique.SetInput(1,0,false);
                direct.SetInput(1,0,false);
                start = Time.fixedTime;
                while (Time.fixedTime - start < 2.2f) yield return null;
                Assert.Greater(oblique.body.position.z, 1f);
                Assert.IsNotNull(oblique.transform.Find("Contact sparks"));
                Assert.Less(Mathf.Abs(direct.body.position.z), .15f);
                Assert.Less(direct.body.position.x, 202.1f);
                Assert.IsNull(direct.transform.Find("Contact sparks"));
            }
            finally { Object.Destroy(floor); }
            yield return new ExitPlayMode();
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
                float start = Time.fixedTime;
                while (Time.fixedTime - start < .16f) yield return null;
                Assert.That(car.transform.Find("Contact sparks"), Is.Null);

                Transform emitter = null;
                start = Time.fixedTime;
                while (Time.fixedTime - start < .60f && !emitter)
                {
                    body.linearVelocity = new Vector3(1.5f, 0f, 6f);
                    yield return null;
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
                start = Time.fixedTime;
                while (Time.fixedTime - start < .30f)
                {
                    body.linearVelocity = new Vector3(1.5f, 0f, 6f);
                    yield return null;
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
