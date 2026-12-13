using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class VehicleAntennaTests
    {
        [UnityTest]
        public IEnumerator WhipRespondsToBrakingAndSideImpactThenDisappearsOnExplosion()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneModeSwitch.DamagePath);
            var arena = Object.FindFirstObjectByType<DamagePlayground>();
            var car = arena.driver.vehicle;
            var antenna = car.GetComponentInChildren<VehicleAntenna>();
            Assert.IsNotNull(antenna);
            Assert.AreEqual(1, car.GetComponentsInChildren<VehicleAntenna>().Length);
            var mesh = antenna.GetComponent<MeshFilter>().sharedMesh;
            var basePoint = mesh.vertices[0];
            var mount = antenna.transform.localPosition;
            var panels = car.GetComponent<VehicleInteractions>();
            var lid = panels.panels[5].GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.That(mount.x + .032f, Is.LessThan(lid.min.x));
            Assert.That(mount.z, Is.LessThan(panels.panels[5].localPosition.z));
            panels.SetPanelProgress(5, 1f);
            Assert.AreEqual(mount, antenna.transform.localPosition);
            panels.SetPanelProgress(5, 0f);
            panels.ReleasePanel(5);

            // Brake from steady cruise and let the tip swing past its rest position.
            const float dt = .02f;
            antenna.ResetMotion();
            for (int i = 0; i < 100; i++) antenna.Advance(Vector3.zero, Vector3.forward * 16f, dt);
            Assert.That(antenna.Bend.y, Is.LessThan(-.04f));
            for (int i = 0; i < 6; i++) antenna.Advance(Vector3.back * 8f, Vector3.zero, dt);
            Assert.That(antenna.Bend.y, Is.GreaterThan(.04f));
            for (int i = 0; i < 9; i++) antenna.Advance(Vector3.zero, Vector3.zero, dt);
            Assert.That(antenna.Bend.y, Is.Negative);
            for (int i = 0; i < 100; i++) antenna.Advance(Vector3.zero, Vector3.zero, dt);
            Assert.That(antenna.Bend.magnitude, Is.LessThan(.001f));

            // Drive the second car into the stationary player's left side.
            var other = arena.driver.vehicles[1].body;
            other.position = car.body.position + Vector3.left * 5f;
            other.rotation = Quaternion.LookRotation(Vector3.right);
            other.linearVelocity = Vector3.right * 12f;
            Physics.SyncTransforms();
            var damage = car.GetComponent<VehicleDamage>();
            float until = Time.fixedTime + .8f;
            float peak = 0f, impactSpeed = 0f;
            while (Time.fixedTime < until)
            {
                yield return new WaitForFixedUpdate();
                impactSpeed = Mathf.Max(impactSpeed, damage.LastCollisionSpeed);
                peak = Mathf.Max(peak, -antenna.Bend.x);
            }
            Assert.That(impactSpeed, Is.GreaterThan(3f));
            Assert.That(peak, Is.GreaterThan(.10f));
            Assert.AreEqual(basePoint, mesh.vertices[0]);

            car.ResetVehicle();
            damage.ApplyImpact(car.transform.TransformPoint(-.72f, .7f, -2f), car.transform.forward, 11f);
            Assert.That(antenna.transform.localPosition.z, Is.GreaterThan(mount.z + .01f));
            damage.Explode(0);
            Assert.IsFalse(antenna.gameObject.activeInHierarchy);
            car.ResetVehicle();
            Assert.IsTrue(antenna.gameObject.activeInHierarchy);
            Assert.AreEqual(mount, antenna.transform.localPosition);
            Assert.AreEqual(Vector2.zero, antenna.Bend);
            Assert.That(car.Gear, Is.EqualTo(car.EngineRunning ? 1 : 0));
            yield return new WaitForFixedUpdate();
            yield return new ExitPlayMode();
        }
    }
}
