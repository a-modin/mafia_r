using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class SpruceTrunkTests
    {
        [Test]
        public void SnowCapsThickenOnShootsAndFollowRegeneration()
        {
            var tree = SpruceTrunk.Create(24, .84f, 1);
            try
            {
                var caps = tree.NeedleRenderer.transform.parent.Find("Снежные шапки");
                var renderer = caps.GetComponent<MeshRenderer>();
                var mesh = caps.GetComponent<MeshFilter>().sharedMesh;
                Assert.IsFalse(renderer.enabled);
                tree.SetSnow(.04f);
                Assert.IsTrue(renderer.enabled);
                Assert.IsFalse(ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader));
                Assert.Greater(mesh.vertexCount, 0);
                var light = mesh.vertices;
                tree.SetSnow(BenchSnow.MaxDepth);
                var heavy = mesh.vertices;
                Assert.AreEqual(light.Length, heavy.Length);
                float movement = 0;
                for (int i = 0; i < heavy.Length; i++)
                    movement = Mathf.Max(movement, Vector3.Distance(light[i], heavy[i]));
                Assert.Greater(movement, .1f);
                Assert.Greater(mesh.bounds.min.y, 0f);
                tree.ShowFoliage = false;
                Assert.IsFalse(renderer.enabled);
                tree.Generate(8f, .4f, 2, 10, .7f);
                tree.ShowFoliage = true;
                Assert.IsTrue(renderer.enabled);
                Assert.That(mesh.bounds.max.y, Is.InRange(7f, 8.3f));
                tree.SetSnow(0);
                Assert.IsFalse(renderer.enabled);
            }
            finally { Object.DestroyImmediate(tree.gameObject); }
        }

        [Test]
        public void SnowFollowsGeneratedLimbsAndClearsWithoutChangingBark()
        {
            var tree = SpruceTrunk.Create(24, .84f, 1);
            try
            {
                var bark = tree.GetComponent<Renderer>().sharedMaterial;
                var block = new MaterialPropertyBlock();
                tree.SetSnow(.04f);
                var cap = tree.GetComponentInChildren<CourtyardPropSnow>();
                Assert.AreEqual(.04f, cap.VisibleDepth);
                Assert.AreNotSame(tree.transform, cap.transform);
                tree.NeedleRenderer.GetPropertyBlock(block);
                Assert.That(block.GetFloat("_Snow"), Is.EqualTo(.4f).Within(.0001f));
                var shader = tree.NeedleRenderer.sharedMaterial.shader;
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader));

                tree.SetSnow(1f);
                Assert.AreEqual(BenchSnow.MaxDepth, cap.VisibleDepth);
                tree.Generate(8, .4f, 7, 10, .7f);
                Assert.AreEqual(BenchSnow.MaxDepth, cap.VisibleDepth);
                var snowMesh = cap.transform.Find("Снег на объекте").GetComponent<MeshFilter>().sharedMesh;
                Assert.That(snowMesh.bounds.max.y, Is.InRange(7f, 8.15f));
                tree.ShowFoliage = false;
                Assert.IsTrue(cap.gameObject.activeInHierarchy);
                tree.ShowBranches = false;
                Assert.IsFalse(cap.gameObject.activeInHierarchy);
                tree.ShowBranches = tree.ShowFoliage = true;
                tree.SetSnow(0);
                tree.NeedleRenderer.GetPropertyBlock(block);
                Assert.AreEqual(0, block.GetFloat("_Snow"));
                Assert.AreEqual(0, cap.VisibleDepth);
                Assert.AreSame(bark, tree.GetComponent<Renderer>().sharedMaterial);
            }
            finally { Object.DestroyImmediate(tree.gameObject); }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator ViewerShowsBarkAndReleasesGeneratedMesh()
        {
            yield return new UnityEngine.TestTools.EnterPlayMode();
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(SceneModeSwitch.ViewerPath);
            yield return null;
            var viewer = Object.FindFirstObjectByType<ModelViewer>();
            int index = System.Array.FindIndex(viewer.entries, e => e.label == SpruceTrunk.Label);
            Assert.Greater(index, 0);
            Assert.AreEqual("Деревья", viewer.entries[index].category);
            viewer.Select(index);
            yield return null;
            var trunk = Object.FindFirstObjectByType<SpruceTrunk>();
            var mesh = trunk.GetComponent<MeshFilter>().sharedMesh;
            var limbs = trunk.transform.GetChild(0).GetComponent<MeshFilter>().sharedMesh;
            var needles = trunk.NeedleRenderer.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(Resources.Load<Material>("SpruceBark"), trunk.GetComponent<Renderer>().sharedMaterial);
            Assert.IsNull(trunk.GetComponent<CourtyardPropSnow>());
            viewer.FocusBark();
            yield return null;
            Assert.Less(Vector3.Distance(Camera.main.transform.position, Vector3.up * 1.3f), 3f);
            viewer.Select(0);
            yield return null;
            yield return null;
            Assert.IsFalse(mesh);
            Assert.IsFalse(limbs);
            Assert.IsFalse(needles);
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }

        [TestCase(8f, 1.3f, 10, .6f)]
        [TestCase(24f, .84f, 20, 1f)]
        [TestCase(36f, .3f, 28, 1.4f)]
        public void NeedleDensityOnlyChangesShootsAndFoliage(float height, float diameter, int tiers, float spread)
        {
            var tree = SpruceTrunk.Create(height, diameter, 3, tiers, spread, .4f);
            try
            {
                var limbs = tree.transform.GetChild(0).GetComponent<MeshFilter>().sharedMesh;
                var wood = limbs.vertices;
                var needles = tree.NeedleRenderer;
                var mesh = needles.GetComponent<MeshFilter>().sharedMesh;
                Assert.IsTrue(needles.sharedMaterial.mainTexture);
                Assert.IsFalse(ShaderUtil.ShaderHasError(needles.sharedMaterial.shader));
                Assert.IsTrue(tree.ShowFoliage);
                var sparse = mesh.vertices;
                Assert.Greater(sparse.Length, 0);
                tree.Density = 1.6f;
                tree.GenerateFoliage(height, diameter, 3);
                Assert.Greater(mesh.vertexCount, sparse.Length);
                Assert.Greater(mesh.bounds.min.y, 0);
                Assert.AreEqual(mesh.vertexCount, mesh.colors32.Length);
                Assert.AreEqual(mesh.vertexCount, mesh.uv.Length);
                CollectionAssert.AreEqual(wood, limbs.vertices);
                tree.ShowFoliage = false;
                Assert.IsFalse(needles.enabled);
                Assert.IsTrue(tree.ShowBranches);
                tree.Density = .4f;
                tree.GenerateFoliage(height, diameter, 3);
                CollectionAssert.AreEqual(sparse, mesh.vertices);
            }
            finally { Object.DestroyImmediate(tree.gameObject); }
        }

        [TestCase(24f, .84f, 20, 1f)]
        [TestCase(8f, 1.3f, 10, .6f)]
        [TestCase(36f, .3f, 28, 1.4f)]
        public void MainBranchesStartInsideTrunkAndNarrowTowardsTips(float height, float diameter, int tiers, float spread)
        {
            var tree = SpruceTrunk.Create(height, diameter, 1, tiers, spread);
            try
            {
                var child = tree.transform.GetChild(0);
                var mesh = child.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(tree.GetComponent<Renderer>().sharedMaterial, child.GetComponent<Renderer>().sharedMaterial);
                Assert.That(mesh.bounds.min.y, Is.GreaterThan(0));
                Assert.That(mesh.bounds.max.y, Is.LessThan(height));
                const int size = SpruceBranches.VerticesPerBranch;
                Assert.That(mesh.vertexCount / size, Is.InRange(tiers * 4, tiers * 6));
                var vertices = mesh.vertices;
                const int opposite = SpruceBranches.Sides / 2;
                for (int i = 0; i < vertices.Length; i += size)
                {
                    var root = (vertices[i] + vertices[i + opposite]) * .5f;
                    float t = root.y / height;
                    var axis = SpruceTrunk.Axis(height, diameter, 1, t);
                    Assert.Less(Vector3.Distance(root, axis), .5f * diameter * SpruceTrunk.Taper(t));
                    int last = i + size - 1 - SpruceBranches.Stride;
                    Assert.Less(Vector3.Distance(vertices[last], vertices[last + opposite]),
                        Vector3.Distance(vertices[i], vertices[i + opposite]) * .25f);
                    Assert.Greater(vertices[last + SpruceBranches.Stride].y,
                        (vertices[last] + vertices[last + opposite]).y * .5f);
                }
                tree.ShowBranches = false;
                Assert.IsFalse(child.gameObject.activeInHierarchy);
                Assert.IsTrue(tree.GetComponent<Renderer>().enabled);
                tree.ShowBranches = true;
                tree.GenerateBranches(height, diameter, 1, tiers, spread * .8f);
                Assert.AreNotEqual(vertices[size - 1], mesh.vertices[size - 1]);
                tree.GenerateBranches(height, diameter, 1, tiers == 10 ? 28 : 10, spread);
                Assert.AreNotEqual(vertices.Length, mesh.vertexCount);
                tree.GenerateBranches(height, diameter, 1, tiers, spread);
                CollectionAssert.AreEqual(vertices, mesh.vertices);
            }
            finally { Object.DestroyImmediate(tree.gameObject); }
        }

        [TestCase(24f, .84f)]
        [TestCase(8f, 1.3f)]
        [TestCase(36f, .3f)]
        public void TrunkTapersAndHasContinuousBark(float height, float diameter)
        {
            var trunk = SpruceTrunk.Create(height, diameter, 1);
            try
            {
                var mesh = trunk.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.bounds.size.y, Is.EqualTo(height).Within(.0001f));
                var vertices = mesh.vertices;
                var normals = mesh.normals;
                var tangents = mesh.tangents;
                var uv = mesh.uv;
                const int sides = SpruceTrunk.Sides;
                int top = (SpruceTrunk.Rings - 1) * (sides + 1);
                Assert.Greater(Vector3.Distance(vertices[0], vertices[sides / 2]), diameter * 1.2f);
                Assert.Less(Vector3.Distance(vertices[top], vertices[top + sides / 2]), diameter * .03f);
                for (int i = 0; i <= top; i += sides + 1)
                {
                    Assert.AreEqual(vertices[i], vertices[i + sides]);
                    Assert.AreEqual(normals[i], normals[i + sides]);
                    Assert.AreEqual(tangents[i], tangents[i + sides]);
                    Assert.That(uv[i + sides].x - uv[i].x, Is.EqualTo(1f).Within(.00001f));
                    Assert.AreEqual(uv[i].y, uv[i + sides].y);
                    Assert.Greater(normals[i].x, 0f);
                }
                trunk.Generate(height, diameter, 2);
                Assert.AreNotEqual(vertices[0], mesh.vertices[0]);
                trunk.Generate(height, diameter, 1);
                CollectionAssert.AreEqual(vertices, mesh.vertices);
            }
            finally { Object.DestroyImmediate(trunk.gameObject); }
        }

        [Test]
        public void BarkUsesNormalOcclusionAndSmoothness()
        {
            var bark = Resources.Load<Material>("SpruceBark");
            Assert.IsTrue(bark && bark.mainTexture && !ShaderUtil.ShaderHasError(bark.shader));
            Assert.IsTrue(bark.IsKeywordEnabled("_NORMALMAP"));
            Assert.IsTrue(bark.IsKeywordEnabled("_METALLICGLOSSMAP"));
            var normal = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(bark.GetTexture("_BumpMap")));
            Assert.AreEqual(TextureImporterType.NormalMap, normal.textureType);
            Assert.IsTrue(bark.GetTexture("_OcclusionMap"));
            Assert.AreSame(bark.GetTexture("_OcclusionMap"), bark.GetTexture("_MetallicGlossMap"));
        }
    }
}
