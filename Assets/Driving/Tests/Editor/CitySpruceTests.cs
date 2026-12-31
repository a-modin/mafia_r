using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Detail = Driving.SpruceLod.Detail;

namespace Driving.Tests
{
    public class CitySpruceTests
    {
        [Test]
        public void StarEmitsRedOnBothSidesAndHasASteadyHalo()
        {
            var decorations = Resources.Load<GameObject>("SpruceDecorations").transform;
            var glass = decorations.Find("SpruceGlass").GetComponent<MeshFilter>().sharedMesh;
            var colors = glass.colors;
            var points = glass.vertices;
            var center = SpruceTrunk.Axis(24, .84f, 1, 1) + Vector3.up * .51f;
            int faces = 0;
            for (int i = 0; i < points.Length; i++)
            {
                if (Mathf.Abs(Mathf.Abs(points[i].z - center.z) - .18f) > .001f ||
                    Mathf.Abs(points[i].y - center.y) > .001f) continue;
                faces++;
                float a = Vector3.Distance(points[i+1], center);
                float b = Vector3.Distance(points[i+2], center);
                Assert.That(Mathf.Max(a,b), Is.EqualTo(.575f).Within(.001f));
                Assert.That(Mathf.Min(a,b), Is.EqualTo(.26f).Within(.001f));
                Assert.Greater(colors[i].a, .7f);
                for (int k = i; k < i + 3; k++)
                {
                    Assert.Greater(colors[k].a, .2f);
                    Assert.Greater(colors[k].r, 10 * colors[k].g);
                }
            }
            Assert.AreEqual(20, faces);
            var glow = decorations.Find("SpruceGlow");
            var halo = glow.GetComponent<MeshFilter>().sharedMesh;
            int index = System.Array.IndexOf(halo.vertices, center);
            Assert.GreaterOrEqual(index, 0);
            var offsets = new System.Collections.Generic.List<Vector3>();
            halo.GetUVs(0, offsets);
            Assert.That(offsets[index].z, Is.EqualTo(1.225f).Within(.001f));
            Assert.IsFalse(glow.GetComponent<MeshRenderer>().sharedMaterial.IsKeywordEnabled("WINDOW_BLINK"));
        }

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
                var count = snow.CoverMesh.GetIndexCount(0);
                snow.ShowTopOnly(true);
                Assert.Less(snow.CoverMesh.GetIndexCount(0), count / 2);
                tree.AddComponent<SpruceImpact>().Shake(0f, ground);
                Assert.Less(snow.CoverMesh.GetIndexCount(0), count / 2);
                snow.ShowTopOnly(false);
                Assert.AreEqual(count, snow.CoverMesh.GetIndexCount(0));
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
        public void SpruceZoomHasThreeLevelsAndDoesNotFlickerAtTransitions()
        {
            Assert.AreEqual(Detail.Near, SpruceImpact.SelectDetail(.44f, 1, Detail.Near));
            Assert.AreEqual(Detail.Middle, SpruceImpact.SelectDetail(.5f, 1, Detail.Near));
            Assert.AreEqual(Detail.Middle, SpruceImpact.SelectDetail(.44f, 1, Detail.Middle));
            Assert.AreEqual(Detail.Far, SpruceImpact.SelectDetail(.66f, 1, Detail.Middle));
            Assert.AreEqual(Detail.Far, SpruceImpact.SelectDetail(.59f, 1, Detail.Far));
            Assert.AreEqual(Detail.Middle, SpruceImpact.SelectDetail(.59f, 1, Detail.Middle));
            Assert.AreEqual(Detail.Near, SpruceImpact.SelectDetail(.25f, 1, Detail.Far));
        }

        [TestCase(23, "Большая ель")]
        [TestCase(39, "Новогодняя ель")]
        public void LargeSpruceRoundTripsWithSharedMeshesAndCitySnow(int model, string name)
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
                item.GetType().GetField("model").SetValue(item, model);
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
                Assert.AreEqual(name, tree.name);
                var lamps = tree.GetComponentsInChildren<Light>();
                Assert.AreEqual(model == 39 ? 3 : 0, lamps.Length);
                if (model == 39)
                {
                    Assert.That(lamps[0].range, Is.EqualTo(6.5f * .32f).Within(.001f));
                    foreach (var part in new[] { "SpruceGlass", "SpruceGlow" })
                    {
                        var mesh = tree.Find("SpruceDecorations(Clone)/" + part);
                        Assert.IsTrue(mesh.GetComponent<MeshRenderer>().sharedMaterial.shader.isSupported);
                        if (part == "SpruceGlow")
                            Assert.IsFalse(mesh.GetComponent<MeshRenderer>().sharedMaterial.IsKeywordEnabled("WINDOW_BLINK"));
                        Assert.Greater(mesh.GetComponent<MeshFilter>().sharedMesh.vertexCount, 100);
                    }
                }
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
                var capFilter = caps.GetComponent<MeshFilter>();
                var full = capFilter.sharedMesh;
                var shadow = caps.transform.Find("Тень снега").GetComponent<MeshFilter>();
                Assert.AreEqual(ShadowCastingMode.Off, caps.shadowCastingMode);
                Assert.AreEqual(ShadowCastingMode.ShadowsOnly, shadow.GetComponent<MeshRenderer>().shadowCastingMode);
                var sharedShadow = shadow.sharedMesh;
                var needles = crown.sharedMesh;
                int TrianglesWithOneShadow()
                {
                    int visible = 0, shadowCount = 0;
                    foreach (var part in tree.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (!part.enabled || part.forceRenderingOff) continue;
                        var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                        int triangles = (int)mesh.GetIndexCount(0) / 3;
                        if (part.shadowCastingMode != ShadowCastingMode.ShadowsOnly) visible += triangles;
                        if (part.shadowCastingMode != ShadowCastingMode.Off) shadowCount += triangles;
                    }
                    TestContext.WriteLine($"Spruce model={model} visible={visible} shadow={shadowCount} " +
                        $"caps={capFilter.sharedMesh.GetIndexCount(0) / 3} capShadow={shadow.sharedMesh.GetIndexCount(0) / 3}");
                    return visible + shadowCount;
                }
                Assert.AreSame(full, first.Find("Снежные шапки").GetComponent<MeshFilter>().sharedMesh);
                Assert.Less(full.GetIndexCount(0) / 3, 200000);
                int nearCount = TrianglesWithOneShadow();
                Assert.That(nearCount, Is.InRange(1, 500000));
                impact.SetDetail(Detail.Middle);
                int middleCount = TrianglesWithOneShadow();
                Assert.Less(middleCount, nearCount);
                var middle = capFilter.sharedMesh;
                Assert.Less(middle.GetIndexCount(0), full.GetIndexCount(0));
                Assert.AreSame(needles, crown.sharedMesh);
                impact.SetDetail(Detail.Far);
                Assert.Less(TrianglesWithOneShadow(), middleCount);
                Assert.Less(capFilter.sharedMesh.GetIndexCount(0), middle.GetIndexCount(0));
                Assert.Less(crown.sharedMesh.GetIndexCount(0), needles.GetIndexCount(0));
                Assert.AreSame(sharedShadow, capFilter.sharedMesh);
                Assert.IsTrue(tree.Find("Побеги").GetComponent<MeshRenderer>().forceRenderingOff);
                impact.Shake(0f, ground);
                Assert.AreNotSame(sharedShadow, shadow.sharedMesh);
                Assert.AreSame(capFilter.sharedMesh, shadow.sharedMesh);
                Assert.AreSame(sharedShadow, first.Find("Снежные шапки/Тень снега").GetComponent<MeshFilter>().sharedMesh);
                impact.SetDetail(Detail.Middle);
                Assert.AreNotSame(middle, capFilter.sharedMesh);
                Assert.AreEqual(middle.GetIndexCount(0), capFilter.sharedMesh.GetIndexCount(0));
                impact.SetDetail(Detail.Near);
                Assert.AreSame(needles, crown.sharedMesh);
                Assert.AreEqual(full.GetIndexCount(0), capFilter.sharedMesh.GetIndexCount(0));
                Assert.IsFalse(tree.Find("Побеги").GetComponent<MeshRenderer>().forceRenderingOff);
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
                Assert.IsFalse(shadow.GetComponent<MeshRenderer>().enabled);
                Call("SetSnowAmount", 1f);
                Assert.IsTrue(shadow.GetComponent<MeshRenderer>().enabled);
                Assert.AreEqual(full.bounds.size, capFilter.sharedMesh.bounds.size);
            }
            finally
            {
                Object.DestroyImmediate(yard);
                Object.DestroyImmediate(host);
            }
        }
    }
}
