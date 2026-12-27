using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public class CitySpruceTests
    {
        static DeformableSnow SpraySurface(GameObject host)
        {
            var ground = host.AddComponent<DeformableSnow>();
            ground.material = Resources.Load<Material>("Bench Snow");
            typeof(DeformableSnow).GetField("streetPowder", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(ground, ground.material);
            return ground;
        }

        static void AssertFalling(Transform host, string name, int count)
        {
            var system = host.Find(name).GetComponent<ParticleSystem>();
            Assert.AreEqual(count, system.particleCount, name);
            var particles = new ParticleSystem.Particle[count];
            Assert.AreEqual(count, system.GetParticles(particles));
            Assert.IsTrue(System.Array.TrueForAll(particles, p => p.velocity.y < 0f), name);
        }

        [Test]
        public void SmallSpruceDropsClodsAndPowderEvenOnBareGround()
        {
            var tree = Object.Instantiate(Resources.Load<GameObject>("WinterSpruce"));
            var host = new GameObject("Spray test");
            try
            {
                var ground = SpraySurface(host);
                var snow = tree.GetComponent<CourtyardPropSnow>();
                snow.SetDepth(.025f);
                tree.AddComponent<SpruceImpact>().Shake(0f, ground);
                Assert.That(snow.VisibleDepth, Is.EqualTo(.0175f).Within(.00001f));
                Assert.Greater(host.transform.Find("Spruce snow clods").GetComponent<ParticleSystem>().particleCount, 0);
                Assert.Greater(host.transform.Find("Spruce snow powder").GetComponent<ParticleSystem>().particleCount, 0);
                Assert.Greater(host.transform.Find("Spruce snow dust").GetComponent<ParticleSystem>().particleCount, 0);
            }
            finally
            {
                Object.DestroyImmediate(tree);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void SpruceDustFallsFromBranchesExpandsAndFades()
        {
            var host = new GameObject("Spruce dust test");
            var point = new Vector3(1f, 5f, 0f);
            var cover = new Mesh { vertices = new[] { point } };
            try
            {
                var ground = SpraySurface(host);
                ground.DropSpruceSnow(host.transform, cover, 1f);
                var dust = host.transform.Find("Spruce snow dust").GetComponent<ParticleSystem>();
                var sample = new ParticleSystem.Particle[1];
                Assert.AreEqual(1, dust.GetParticles(sample));
                Assert.AreEqual(point, sample[0].position);
                float size = sample[0].GetCurrentSize(dust);
                var alpha = sample[0].GetCurrentColor(dust).a;
                dust.Simulate(.7f, false, false, true);
                Assert.AreEqual(1, dust.GetParticles(sample));
                Assert.Less(sample[0].position.y, point.y - .5f);
                Assert.Greater(sample[0].GetCurrentSize(dust), size);
                Assert.Less(sample[0].GetCurrentColor(dust).a, alpha);
                dust.Simulate(2f, false, false, true);
                Assert.Zero(dust.particleCount);
            }
            finally
            {
                Object.DestroyImmediate(cover);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void LargeSpruceRoundTripsWithSharedMeshesAndCitySnow()
        {
            // Exercise the real city JSON without changing the player's active layout.
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
            var type = typeof(CourtyardObjectEditor);
            var host = new GameObject("Test city editor");
            host.SetActive(false);
            var yard = new GameObject("Test planting area");
            try
            {
                var editor = host.AddComponent<CourtyardObjectEditor>();
                var streets = host.AddComponent<Streets.StreetWorkshop>();
                streets.plan = new Streets.StreetPlan();
                type.GetField("streets", flags).SetValue(editor, streets);
                type.GetField("courtyard", flags).SetValue(editor, yard.transform);
                object Call(string method, params object[] args) => type.GetMethod(method, flags).Invoke(editor, args);

                Assert.AreEqual(21, (int)CourtyardObjectEditor.Model.Spruce);
                Assert.IsTrue(Resources.Load<Texture2D>("LargeSprucePreview"));
                var item = JsonUtility.FromJson("{\"model\":23,\"position\":{\"x\":18,\"z\":12},\"yaw\":92}", type.GetNestedType("Item", flags));
                Call("SetSnowAmount", 0f);
                var placed = Call("Spawn", item, false);
                var first = yard.transform.GetChild(0);
                var trunk = first.Find("Ствол ели").GetComponent<MeshRenderer>();
                Assert.That(trunk.bounds.size.y, Is.EqualTo(9f).Within(.01f));
                Assert.That(trunk.bounds.min.y, Is.EqualTo(0f).Within(.01f));
                var original = item.GetType().GetMethod("Copy").Invoke(item, null);
                item.GetType().GetField("spruceHeight").SetValue(item, 6.5f);
                Call("ApplySpruceHeight", placed);
                Assert.That(trunk.bounds.size.y, Is.EqualTo(6.5f).Within(.01f));
                var json = JsonUtility.ToJson(Call("CaptureLayout"));
                Call("RestoreItem", placed, original);
                Assert.That(trunk.bounds.size.y, Is.EqualTo(9f).Within(.01f));
                var saved = Call("ReadYard", json);
                var items = (IList)saved.GetType().GetField("items").GetValue(saved);
                Assert.AreEqual(1, items.Count);
                Assert.IsTrue((bool)Call("CanSpawn", items[0]));
                Call("Spawn", items[0], false);

                var tree = yard.transform.GetChild(1);
                Assert.AreEqual("Большая ель", tree.name);
                Assert.AreEqual(new Vector3(18, 0, 12), tree.position);
                Assert.That(tree.eulerAngles.y, Is.EqualTo(92).Within(.01f));
                Physics.SyncTransforms();
                Assert.That(tree.GetComponent<CapsuleCollider>().bounds.size.y, Is.EqualTo(6.5f).Within(.01f));
                Assert.That(tree.Find("Ствол ели").GetComponent<MeshRenderer>().bounds.size.y, Is.EqualTo(6.5f).Within(.01f));
                var crown = tree.Find("Хвоя").GetComponent<MeshFilter>();
                Assert.AreSame(yard.transform.GetChild(0).Find("Хвоя").GetComponent<MeshFilter>().sharedMesh, crown.sharedMesh);
                var caps = tree.Find("Снежные шапки").GetComponent<MeshRenderer>();
                Assert.IsFalse(caps.enabled);
                Call("RebindSpruce");
                Call("SetSnowAmount", 1f);
                Assert.IsTrue(caps.enabled);
                Assert.That(caps.bounds.size.y, Is.InRange(4f, 6.6f));
                Assert.That(trunk.bounds.size.y, Is.EqualTo(9f).Within(.01f));
                var block = new MaterialPropertyBlock();
                crown.GetComponent<MeshRenderer>().GetPropertyBlock(block);
                Assert.AreEqual(1f, block.GetFloat("_Snow"));
                var impact = tree.GetComponent<SpruceImpact>();
                var ground = SpraySurface(yard);
                impact.Shake(0f, ground);
                impact.Shake(.1f, ground);
                AssertFalling(yard.transform, "Spruce snow clods", 190);
                AssertFalling(yard.transform, "Spruce snow powder", 1140);
                AssertFalling(yard.transform, "Spruce snow dust", 38);
                crown.GetComponent<MeshRenderer>().GetPropertyBlock(block);
                Assert.That(block.GetFloat("_Snow"), Is.EqualTo(.7f).Within(.001f));
                first.Find("Хвоя").GetComponent<MeshRenderer>().GetPropertyBlock(block);
                Assert.AreEqual(1f, block.GetFloat("_Snow"));
                Assert.AreNotSame(first.Find("Снежные шапки").GetComponent<MeshFilter>().sharedMesh,
                    caps.GetComponent<MeshFilter>().sharedMesh);
                impact.Shake(1f, ground);
                AssertFalling(yard.transform, "Spruce snow clods", 190 + 135);
                AssertFalling(yard.transform, "Spruce snow powder", 1140 + 810);
                AssertFalling(yard.transform, "Spruce snow dust", 38 + 27);
                crown.GetComponent<MeshRenderer>().GetPropertyBlock(block);
                Assert.That(block.GetFloat("_Snow"), Is.EqualTo(.49f).Within(.001f));
                Call("SetSnowAmount", 0f);
                Assert.IsFalse(caps.enabled);
            }
            finally
            {
                Object.DestroyImmediate(yard);
                Object.DestroyImmediate(host);
            }
        }
    }
}
