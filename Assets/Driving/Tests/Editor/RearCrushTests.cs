using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class RearCrushTests
    {
        [UnityTest]
        public IEnumerator RearEndCollisionFoldsTrunkAndKeepsBothLampHousings()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            yield return new EnterPlayMode();
            var sim = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
                var target = Object.Instantiate(prefab, Vector3.up * 100f, Quaternion.identity);
                var striker = Object.Instantiate(prefab, target.transform.position - Vector3.forward * 6f, Quaternion.identity);
                var damage = target.GetComponent<VehicleDamage>();
                var visual = target.transform.Find("VAZ2107 Visual");
                var trunk = visual.Find("Trunk").GetComponent<MeshFilter>();
                var snow = trunk.transform.Find("Снег · Trunk").GetComponent<MeshFilter>();
                var rear = visual.Find("Body").GetComponent<MeshFilter>();
                var trunkRest = trunk.sharedMesh.vertices;
                var rearRest = rear.sharedMesh.vertices;
                var snowRest = snow.sharedMesh.vertices;
                target.GetComponent<Rigidbody>().useGravity = false;
                var strikerBody = striker.GetComponent<Rigidbody>();
                strikerBody.useGravity = false;
                strikerBody.linearVelocity = Vector3.forward * 16f;
                Physics.SyncTransforms();
                for (int i = 0; i < 20 && damage.LastCollisionSpeed < 8f; i++) Physics.Simulate(.02f);
                Assert.That(damage.LastCollisionSpeed, Is.GreaterThan(10f));
                float lidShift = RearSetback(trunk,trunkRest);
                float bumperShift = RearSetback(rear,rearRest);
                Debug.Log($"Rear impact: trunk {lidShift:F3} m, bumper {bumperShift:F3} m");
                Assert.That(lidShift, Is.GreaterThan(.21f));
                Assert.That(bumperShift, Is.EqualTo(lidShift).Within(.06f));
                Assert.That(RearSetback(snow,snowRest), Is.EqualTo(lidShift).Within(.09f));
                foreach (var side in new[] { "TailLight_L", "TailLight_R" })
                {
                    var housing = visual.Find(side);
                    Assert.That(housing, Is.Not.Null, side);
                    var frame = housing.GetComponent<Renderer>();
                    Assert.That(frame.enabled && frame.sharedMaterial.name.Contains("Rubber"), side);
                    Assert.That(damage.IsLampBroken(housing.Find("Tail light").GetComponent<Renderer>()), side);
                    Assert.That(frame.bounds.center.z - target.GetComponent<Rigidbody>().position.z, Is.GreaterThan(-1.85f), side);
                }
                damage.Restore();
                Assert.That(RearSetback(trunk,trunkRest), Is.EqualTo(0f).Within(.001f));
            }
            finally { Physics.simulationMode = sim; }
            yield return new ExitPlayMode();
        }

        static float RearSetback(MeshFilter panel, Vector3[] rest)
        {
            int edge = 0;
            for (int i = 1; i < rest.Length; i++) if (rest[i].z < rest[edge].z) edge = i;
            return panel.sharedMesh.vertices[edge].z - rest[edge].z;
        }
    }
}
