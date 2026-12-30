using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class LooseHoodTests
    {
        static readonly bool[] Faces = { false, true };

        [UnityTest]
        public IEnumerator E34CanReverseFromLampWithFoldedHood()
        {
            yield return new EnterPlayMode();
            yield return DriveIntoLamp();
            yield return new ExitPlayMode();
        }

        static IEnumerator DriveIntoLamp()
        {
            // Keep the test road clear of the active play-mode scene's ground.
            var origin = Vector3.up * 100f;
            var road = new GameObject("Road").AddComponent<BoxCollider>();
            road.size = new Vector3(20, 1, 40);
            road.transform.position = origin + Vector3.down * .5f;
            var post = new GameObject("Lamp").AddComponent<CapsuleCollider>();
            post.radius = .105f;
            post.height = 4;
            post.transform.position = origin + new Vector3(0, 1, 4.2f);
            post.gameObject.AddComponent<StreetLampImpact>().Configure(null, null);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/BMW_E34/BMW E34 Parked.prefab");
            var car = Object.Instantiate(prefab, origin + Vector3.up * .04f, Quaternion.identity).GetComponent<VehicleController>();
            car.GetComponent<ParkedVehicle>().enabled = false;
            car.GetComponent<VehicleDamage>().wheelBreakChance = 0f;
            car.SpawnWithRunningEngine();
            car.SetInput(0, 0, false);
            float until = Time.fixedTime + 1.2f;
            while (Time.fixedTime < until) yield return null;
            car.body.linearVelocity = Vector3.forward * 14f;
            until = Time.fixedTime + 1.6f;
            while (Time.fixedTime < until) yield return null;

            var hood = System.Array.Find(Object.FindObjectsByType<HingeJoint>(FindObjectsSortMode.None),
                joint => joint.connectedBody == car.body && joint.name == "Damaged hood");
            Assert.IsNotNull(hood, "The collision must fold the hood and leave it hinged.");
            Assert.IsTrue(car.EngineRunning);
            void CheckSupport()
            {
                foreach (var wheel in car.wheels)
                {
                    Assert.IsTrue(wheel.GetGroundHit(out var hit), wheel.name);
                    Assert.AreSame(road, hit.collider, wheel.name);
                    wheel.GetWorldPose(out var hub, out _);
                    Assert.Greater(hub.y - wheel.radius, hit.point.y - .02f, wheel.name);
                }
            }
            CheckSupport();
            var start = car.body.position;
            car.SetInput(-1, 0, false);
            until = Time.fixedTime + 2f;
            while (Time.fixedTime < until) yield return null;
            CheckSupport();
            Assert.Greater(start.z - car.body.position.z, 3f);
        }

        [UnityTest]
        public IEnumerator TornHoodSlidesOffTheStoppedCarAtAWall()
        {
            yield return new EnterPlayMode();
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var floor = new GameObject("Test road").AddComponent<BoxCollider>();
                floor.size = new Vector3(20, 1, 20);
                floor.transform.position = Vector3.up * 99.5f;
                var wall = new GameObject("Test wall").AddComponent<BoxCollider>();
                wall.size = new Vector3(8, 3, .2f);
                wall.transform.position = new Vector3(0, 101.5f, 2.17f);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
                var car = Object.Instantiate(prefab, Vector3.up * 100.08f, Quaternion.identity);
                var damage = car.GetComponent<VehicleDamage>();
                damage.ApplyImpact(car.transform.TransformPoint(0,.7f,2), Vector3.back, 24f);
                yield return null;
                var hood = GameObject.Find("Damaged hood").GetComponent<Rigidbody>();
                Assert.IsNull(hood.GetComponent<HingeJoint>());
                float initialHeight = hood.worldCenterOfMass.y;
                float peak = initialHeight;
                Physics.SyncTransforms();
                for (int i = 0; i < 175; i++)
                {
                    Physics.Simulate(.02f);
                    peak = Mathf.Max(peak, hood.worldCenterOfMass.y);
                }
                float roadClearance = hood.GetComponent<BoxCollider>().bounds.min.y - floor.bounds.max.y;
                Debug.Log($"Released hood at {car.transform.InverseTransformPoint(hood.worldCenterOfMass)}, road clearance {roadClearance:F3} m, rise {peak-initialHeight:F3} m");
                Assert.That(roadClearance, Is.InRange(-.03f, .04f), "The folded sheet must reach the road");
                Assert.That(peak - initialHeight, Is.LessThan(.45f), "No upward launch");
                Assert.That(Mathf.Abs(car.transform.InverseTransformPoint(hood.worldCenterOfMass).x), Is.GreaterThan(.8f));
                damage.Restore();
                yield return null;
                Assert.That(hood == null);
                Assert.That(car.transform.Find("VAZ2107 Visual/Hood").gameObject.activeInHierarchy);
            }
            finally { Physics.simulationMode = mode; }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator WheelsPressAFallenHoodFlat([ValueSource(nameof(Faces))] bool upsideDown)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            yield return new EnterPlayMode();
            var mode = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var floor = new GameObject("Test road").AddComponent<BoxCollider>();
                floor.size = new Vector3(40f, 1f, 60f);
                floor.transform.position = new Vector3(0f, 99.5f, 0f);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
                var donor = Object.Instantiate(prefab, new Vector3(12, 100, 0), Quaternion.identity);
                var damage = donor.GetComponent<VehicleDamage>();
                damage.ApplyImpact(donor.transform.TransformPoint(new Vector3(0, .7f, 2)), Vector3.back, 24f);
                yield return null; // Unity removes the broken hinge at the end of the frame.
                var sheet = GameObject.Find("Damaged hood").GetComponent<Rigidbody>();
                var hull = sheet.GetComponent<BoxCollider>();
                var hoodMesh = sheet.GetComponent<MeshFilter>();
                var folded = hoodMesh.sharedMesh.bounds.size.y * Mathf.Abs(sheet.transform.lossyScale.y);
                var crossing = Object.Instantiate(prefab, new Vector3(0, 100.1f, -5), Quaternion.identity).GetComponent<VehicleController>();
                var reference = Object.Instantiate(prefab, new Vector3(5, 100.1f, -5), Quaternion.identity).GetComponent<VehicleController>();
                float wheelX = crossing.wheels[0].transform.position.x;
                sheet.rotation = Quaternion.Euler(0, 0, upsideDown ? 180f : 0f);
                sheet.position = new Vector3(wheelX, 100.6f, 0);
                sheet.linearVelocity = sheet.angularVelocity = Vector3.zero;
                Physics.SyncTransforms();
                for (int i = 0; i < 100; i++) Physics.Simulate(.02f);
                Assert.That(hull.bounds.size.y, Is.GreaterThan(.12f), "The folds survive the fall onto the road.");
                crossing.body.linearVelocity = reference.body.linearVelocity = Vector3.forward * 8f;
                float lift = 0f;
                for (int i = 0; i < 60; i++)
                {
                    Physics.Simulate(.02f);
                    lift = Mathf.Max(lift, crossing.body.position.y - reference.body.position.y);
                }
                float thickness = hoodMesh.sharedMesh.bounds.size.y * Mathf.Abs(sheet.transform.lossyScale.y);
                Debug.Log($"Hood run-over (inverted={upsideDown}): {folded:F3} to {thickness:F3} m, chassis lift {lift:F3} m");
                Assert.That(crossing.body.position.z, Is.GreaterThan(2f), "The rear wheels passed the sheet.");
                Assert.That(thickness, Is.LessThan(.04f));
                Assert.That(lift, Is.LessThan(.035f), "Chassis rise above the clear-road run");
                Assert.That(sheet.isKinematic, Is.False);
            }
            finally { Physics.simulationMode = mode; }
            yield return new ExitPlayMode();
        }
    }
}
