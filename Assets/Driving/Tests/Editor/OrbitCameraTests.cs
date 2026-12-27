using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class OrbitCameraTests
    {
        [Test]
        public void CloseViewKeepsCameraOutsideTrunkAtSteepAngles()
        {
            var camera = new GameObject("Bark camera").AddComponent<Camera>();
            try
            {
                var orbit = new OrbitCamera();
                orbit.SetTarget(Vector3.up, 2.25f, .8f);
                orbit.SetAngles(45, 70);
                orbit.Move(camera, Vector2.zero, Vector2.zero, 100, .1f, float.NegativeInfinity);
                var position = camera.transform.position;
                Assert.That(new Vector2(position.x, position.z).magnitude, Is.EqualTo(.8f).Within(.001f));
            }
            finally { Object.DestroyImmediate(camera.gameObject); }
        }

        [Test]
        public void OrbitKeepsSubjectCenteredAndRespectsWorkshopFloor()
        {
            var camera = new GameObject("Orbit test camera").AddComponent<Camera>();
            try
            {
                var pivot = new Vector3(0f, 7.3f, 0f);
                var orbit = new OrbitCamera();
                orbit.SetTarget(pivot, 50f);
                orbit.SetAngles(180f, 10f);
                orbit.Move(camera, Vector2.zero, Vector2.zero, 0f, .1f, .25f);
                var initial = camera.transform.position;

                orbit.Move(camera, new Vector2(5f, 0f), Vector2.zero, 0f, .1f, .25f);
                var afterMouse = camera.transform.position;
                Assert.That(Vector3.Distance(initial, afterMouse), Is.GreaterThan(1f));
                Assert.That(Vector3.Distance(afterMouse, pivot), Is.EqualTo(50f).Within(.01f));

                orbit.Move(camera, Vector2.zero, Vector2.right, 0f, .1f, .25f);
                Assert.That(Vector3.Distance(afterMouse, camera.transform.position), Is.GreaterThan(1f));
                orbit.Move(camera, new Vector2(0f, 100f), Vector2.zero, 5f, .1f, .25f);
                Assert.That(Vector3.Distance(camera.transform.position, pivot), Is.LessThan(50f));
                Assert.That(camera.transform.position.y, Is.GreaterThanOrEqualTo(.249f));
                Assert.That(Vector3.Angle(camera.transform.forward, pivot - camera.transform.position), Is.LessThan(.05f));
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
            }
        }
    }
}
