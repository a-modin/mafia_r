using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class ShrubBendTests
    {
        [Test]
        public void OnlyLilacHasASoftContactVolume()
        {
            var lilac = Resources.Load<GameObject>("WinterLilac");
            Assert.IsNotNull(lilac.GetComponent<ShrubBend>());
            Assert.IsTrue(lilac.GetComponent<CapsuleCollider>().isTrigger);
            var birch = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/WinterBirch/Winter Birch 0.prefab");
            foreach (var tree in new[] { birch, Resources.Load<GameObject>("WinterSpruce") })
            {
                Assert.IsNull(tree.GetComponent<ShrubBend>());
                Assert.IsFalse(tree.GetComponentInChildren<CapsuleCollider>().isTrigger);
            }
        }

        [UnityTest]
        public IEnumerator CompoundChassisBrushesThroughLilacsOnceAndSnowFollowsTheBranches()
        {
            yield return new EnterPlayMode();
            var origin = Vector3.up * 80f;
            var prefab = Resources.Load<GameObject>("WinterLilac");
            var shrub = Object.Instantiate(prefab, origin, Quaternion.Euler(0, 90, 0));
            var flank = Object.Instantiate(prefab, origin + Vector3.right * 1.25f, Quaternion.identity);
            yield return null; // Start builds the snow meshes.

            // Coast backwards without ground friction or engine torque.
            var chassis = new GameObject("Coasting chassis");
            chassis.transform.position = origin + new Vector3(0, .6f, 4);
            chassis.AddComponent<BoxCollider>().size = new Vector3(1.6f, .6f, 4);
            chassis.AddComponent<BoxCollider>().size = new Vector3(1.4f, .8f, 2);
            var body = chassis.AddComponent<VehicleController>().body;
            body.useGravity = false;
            body.linearVelocity = Vector3.back * 10f;

            var block = new MaterialPropertyBlock();
            var branches = shrub.GetComponentInChildren<MeshRenderer>();
            var outerBranches = flank.GetComponentInChildren<MeshRenderer>();
            var parts = shrub.GetComponentsInChildren<MeshRenderer>(true);
            Assert.AreEqual(6, parts.Length);
            var start = Time.time;
            float peak = 0f, sideBend = 0f;
            while (Time.time - start < 2.4f)
            {
                yield return null;
                outerBranches.GetPropertyBlock(block);
                var side = block.GetVector("_ShrubBend");
                sideBend = Mathf.Max(sideBend, side.x);
                Assert.That(side.y, Is.Zero.Within(.001f));
                branches.GetPropertyBlock(block);
                Vector3 bend = block.GetVector("_ShrubBend");
                float amount = Vector3.Dot(shrub.transform.TransformDirection(bend), Vector3.back);
                if (amount <= peak) continue;
                peak = amount;
                foreach (var part in parts)
                {
                    part.GetPropertyBlock(block);
                    Assert.AreEqual(bend, (Vector3)block.GetVector("_ShrubBend"));
                }
            }
            Assert.That(peak, Is.InRange(.4f, 1f));
            Assert.That(sideBend, Is.GreaterThan(.2f));
            Assert.That(body.position.z, Is.LessThan(-4f));
            Assert.That(-body.linearVelocity.z, Is.InRange(9.25f, 9.65f));
            Assert.That(body.linearVelocity.y, Is.Zero.Within(.001f));
            Assert.AreEqual(origin, shrub.transform.position);
            Assert.IsFalse(branches.HasPropertyBlock());
            yield return new ExitPlayMode();
        }
    }
}
