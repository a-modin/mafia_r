using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class CrashReboundTests
    {
        [UnityTest]
        public IEnumerator SedanDoesNotReboundFromCrashWall()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.DamagePath);
            yield return new EnterPlayMode();
            var arena = Object.FindFirstObjectByType<DamagePlayground>();
            var car = arena.driver.vehicle;
            var wall = GameObject.Find("Brick crash wall · 100 m").GetComponent<Collider>();
            var simulation = Physics.simulationMode;
            // Even a high-restitution obstacle should not throw the sedan backwards.
            var surface = new PhysicsMaterial { bounciness = 1, bounceCombine = PhysicsMaterialCombine.Maximum,
                dynamicFriction = 0, staticFriction = 0, frictionCombine = PhysicsMaterialCombine.Minimum };
            wall.sharedMaterial = surface;
            try
            {
                Physics.simulationMode = SimulationMode.FixedUpdate;
                car.body.position = new Vector3(0, .08f, wall.bounds.min.z - 4f);
                car.body.linearVelocity = Vector3.forward * 20f + Vector3.right * 4f;
                Physics.SyncTransforms();
                float rebound = 0f;
                bool hit = false;
                float until = Time.fixedTime + .8f;
                while (Time.fixedTime < until)
                {
                    yield return new WaitForFixedUpdate();
                    if (!hit && car.body.position.z > wall.bounds.min.z - 2.35f && car.body.linearVelocity.z < 5f)
                        Assert.That(car.body.linearVelocity.x, Is.GreaterThan(1f), "Sliding along the wall");
                    hit |= car.body.position.z > wall.bounds.min.z - 2.35f && car.body.linearVelocity.z < 5f;
                    if (hit) rebound = Mathf.Max(rebound, -car.body.linearVelocity.z);
                }
                Assert.That(hit, Is.True, "The car must hit the wall.");
                Assert.That(rebound, Is.LessThan(.08f), "Peak reverse speed after impact (m/s)");
            }
            finally { Physics.simulationMode = simulation; wall.sharedMaterial = null; Object.Destroy(surface); }
            yield return new ExitPlayMode();
        }
    }
}
