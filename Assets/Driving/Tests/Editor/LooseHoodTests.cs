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
