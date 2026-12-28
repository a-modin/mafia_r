using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class BusBrakeSoundTests
    {
        [Test]
        public void PressureReleasesOnceAndReflectsBrakeDuration()
        {
            float pressure = 0;
            float Step(float brake) => ArticulatedBus.Vent(ref pressure, brake, .02f);
            Assert.Zero(Step(0));
            for (int i = 0; i < 4; i++) Assert.Zero(Step(1));
            Assert.That(Step(0), Is.InRange(.2f, .3f));
            Assert.Zero(Step(0));
            for (int i = 0; i < 60; i++) Assert.Zero(Step(1));
            Assert.AreEqual(1f, Step(0));
            Assert.Zero(Step(0));
            for (int i = 0; i < 60; i++) Assert.Zero(Step(.35f));
            Assert.AreEqual(.35f, Step(0));
        }
    }

    public sealed class ArticulatedBusTests
    {
        ArticulatedBus bus;
        SimulationMode previous;

        [SetUp]
        public void SetUp()
        {
            previous = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            EditorSceneManager.OpenScene(SceneModeSwitch.BusPath);
            bus = Object.FindFirstObjectByType<BusPlayground>().bus;
            bus.ConfigureSuspension();
            Physics.SyncTransforms();
            Step(100, 0);
        }

        [TearDown]
        public void Cleanup()
        {
            Physics.simulationMode = previous;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        void Step(int count, float pedal, float turn = 0)
        {
            for (int i = 0; i < count; i++)
            {
                bus.Drive(pedal, turn, false, 0, Time.fixedDeltaTime);
                Physics.Simulate(Time.fixedDeltaTime);
            }
        }

        [Test]
        public void DriveBrakeReverse()
        {
            foreach (var wheel in bus.wheels) Assert.IsTrue(wheel.isGrounded, wheel.name);
            Assert.That(bus.Speed, Is.EqualTo(0).Within(.1));
            Step(150, 1);
            Assert.That(bus.Speed, Is.InRange(3f, 7f));
            Assert.That(bus.wheels[2].motorTorque, Is.Positive);
            Assert.That(bus.wheels[4].motorTorque, Is.Zero);
            Step(25, -1);
            Assert.That(bus.wheels[4].brakeTorque, Is.Positive);
            Step(150, -1);
            Assert.That(bus.Speed, Is.LessThan(-1));
            Assert.That(Mathf.Abs(bus.Fold), Is.LessThan(1));
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void TrailerTracksTurnThenStraightens(int sign)
        {
            Step(220, .6f, sign);
            Assert.That(bus.Fold * sign, Is.InRange(10f, ArticulatedBus.MaxFold + 1));
            Assert.That(bus.wheels[4].steerAngle * sign, Is.Negative);
            Assert.That(Vector3.Distance(bus.tractor.position, bus.trailer.position), Is.LessThan(.03f));
            Step(300, .25f);
            Assert.That(Mathf.Abs(bus.Fold), Is.LessThan(3));
        }

        [Test]
        public void RampLetsSectionsPitchIndependently()
        {
            bus.transform.position += Vector3.right * 18;
            Physics.SyncTransforms();
            float maxPitch = 0, maxGap = 0;
            for (int i = 0; i < 520; i++)
            {
                Step(1, .65f);
                var direction = Quaternion.Inverse(bus.tractor.rotation) * bus.trailer.rotation * Vector3.forward;
                maxPitch = Mathf.Max(maxPitch, Mathf.Abs(Mathf.Asin(direction.y) * Mathf.Rad2Deg));
                maxGap = Mathf.Max(maxGap, Vector3.Distance(bus.tractor.position, bus.trailer.position));
            }
            Assert.That(bus.tractor.position.z, Is.GreaterThan(12));
            Assert.That(maxPitch, Is.InRange(2f, 10f));
            Assert.That(maxGap, Is.LessThan(.04f));
        }

        [Test]
        public void ReversingAtFullLockCannotFoldThroughTheBody()
        {
            Step(450, -1, 1);
            Assert.That(Mathf.Abs(bus.Fold), Is.InRange(35f, ArticulatedBus.MaxFold + 1));
            Assert.That(Vector3.Distance(bus.tractor.position, bus.trailer.position), Is.LessThan(.04f));
        }

        [TestCase(0)]
        [TestCase(ArticulatedBus.MaxFold)]
        [TestCase(-ArticulatedBus.MaxFold)]
        public void BellowsReachTheBodySillOnBothSides(float yaw)
        {
            var bellows = bus.GetComponentInChildren<BusBellows>();
            bellows.Shape(Vector3.zero, Quaternion.Euler(0, yaw, 0));
            foreach (bool rear in new[] { false, true })
            for (int ring = 0; ring <= BusBellows.HalfPanels; ring++)
            {
                for (int corner = 6; corner <= 7; corner++)
                    Assert.That(bellows.Point(rear, ring, corner).y, Is.EqualTo(-.60f).Within(.001f));
                Assert.That(bellows.Point(rear, ring, 0).y, Is.LessThan(-.55f));
                Assert.That(bellows.Point(rear, ring, 5).y, Is.LessThan(-.55f));
            }
        }

        [TestCase(0, 0, 0)]
        [TestCase(6, -40, 2)]
        [TestCase(-6, 40, -2)]
        [TestCase(0, ArticulatedBus.MaxFold, 0)]
        public void PleatsStayAttachedToBodiesAndRigidCentreFrame(float pitch, float yaw, float roll)
        {
            var bellows = bus.GetComponentInChildren<BusBellows>();
            var rotation = Quaternion.Euler(pitch, yaw, roll);
            var middle = Quaternion.Slerp(Quaternion.identity, rotation, .5f);
            var offset = new Vector3(.01f, -.012f, .005f);
            bellows.Shape(offset, rotation);
            const int end = BusBellows.HalfPanels;
            foreach (bool rear in new[] { false, true })
            {
                float Width(int j) => Vector3.Distance(bellows.Point(rear, 0, j), bellows.Point(rear, 2, j));
                if (yaw != 0)
                    Assert.That(Width(yaw < 0 ? 0 : 5), Is.LessThan(Width(yaw < 0 ? 5 : 0)));
                for (int j = 0; j < 8; j++)
                {
                    Vector3 profile = bellows.Point(false, 0, j) - Vector3.forward * BusBellows.HalfGap;
                    Vector3 seat = profile + Vector3.forward * (rear ? -1 : 1) * BusBellows.FrameHalfWidth;
                    Assert.That(Vector3.Distance(bellows.Point(rear, rear ? 0 : end, j),
                        offset * .5f + middle * seat), Is.LessThan(.001f));
                    if (rear)
                        Assert.That(Vector3.Distance(bellows.Point(true, end, j),
                            offset + rotation * (profile - Vector3.forward * BusBellows.HalfGap)), Is.LessThan(.001f));
                    for (int i = 0; i < end; i++)
                        Assert.That(Vector3.Distance(bellows.Point(rear, i, j), bellows.Point(rear, i+1, j)),
                            Is.EqualTo(.111f).Within(.001f));
                }
            }
        }
    }
}
