using NUnit.Framework;
using UnityEngine;
using System.IO;
using System.Collections;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class LindenTests
    {
        [UnityTest]
        public IEnumerator ViewerShowsGenerator()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneModeSwitch.ViewerPath);
            yield return null;
            var viewer = Object.FindFirstObjectByType<ModelViewer>();
            int index = System.Array.FindIndex(viewer.entries, e => e.label == LindenTree.Label);
            Assert.GreaterOrEqual(index, 0);
            viewer.Select(index);
            yield return null;
            var tree = Object.FindFirstObjectByType<LindenTree>();
            var bark = tree.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.IsTrue(bark.HasProperty("_SnowDepth"));
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(bark.shader));
            Assert.AreEqual(.05f, tree.SnowDepth, .0001f);
            Assert.AreEqual(tree.Generate(7, 18, .8f, 1, 4, 1), tree.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0)/3);
            Assert.AreEqual(18, tree.GetComponent<MeshRenderer>().bounds.max.y, .05);
            yield return new ExitPlayMode();
        }

        [Test]
        public void GeometryIsStableAndBounded()
        {
            var mesh = new Mesh();
            try
            {
                LindenTree.Build(mesh, 1, 14, .92f, 1, 4, 0);
                var first = mesh.vertices;
                LindenTree.Build(mesh, 2, 14, .92f, 1, 4, 0);
                Assert.AreNotEqual(first[20], mesh.vertices[20]);
                foreach (int i in new[] {0,1,2})
                {
                    LindenTree.Build(mesh, 1, 14, .92f, 1, 4, i);
                    if (i == 0) CollectionAssert.AreEqual(first, mesh.vertices);
                    var triangles = mesh.GetIndexCount(0)/3;
                    Debug.Log($"Linden LOD{i}: {triangles}, {mesh.bounds}");
                    Assert.LessOrEqual(triangles, new[] {20000,5000,1500}[i]);
                    Assert.AreEqual(14, mesh.bounds.max.y,.05);
                    Assert.IsTrue(System.Array.TrueForAll(mesh.normals, n => n.sqrMagnitude > .99f));
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [UnityTest]
        public IEnumerator CityReloadReadsBothTreesFromDisk()
        {
            yield return new EnterPlayMode();
            var key = TestYard.Key;
            PlayerPrefs.DeleteKey(key);
            var files = new System.Collections.Generic.List<string>();
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                Assert.IsTrue(Resources.Load<Texture2D>("LindenPreview"));
                var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                for (int i = 0; i < 2; i++)
                    editor.Place(CourtyardObjectEditor.Model.Linden, new Vector3(12+i*9,0,6));
                var planted = Object.FindObjectsByType<LindenTree>(FindObjectsSortMode.None);
                Assert.AreEqual(2, planted.Length);
                foreach (var tree in planted)
                {
                    Assert.IsFalse(tree.Restored);
                    files.Add(LindenTree.FileFor(tree.Seed));
                    Assert.IsTrue(File.Exists(files[^1]));
                }
                Assert.AreNotEqual(files[0],files[1]);
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                var loaded = Object.FindObjectsByType<LindenTree>(FindObjectsSortMode.None);
                Assert.AreEqual(2, loaded.Length);
                foreach (var tree in loaded)
                {
                    Assert.IsTrue(tree.Restored);
                    Assert.Contains(LindenTree.FileFor(tree.Seed), files);
                    Assert.AreEqual(3,tree.GetComponent<LODGroup>().lodCount);
                    Assert.IsTrue(tree.GetComponent<CapsuleCollider>());
                }
                var weather = Object.FindFirstObjectByType<WorldAtmosphere>();
                weather.SetHouseSnowAmount(.8f);
                AssertSnow(loaded[0], .08f);
                var ground = DeformableSnow.SpraySurface(loaded[0].gameObject);
                Assert.IsTrue(ground);
                loaded[0].Shake(1, ground);
                var clods = ground.transform.Find("Spruce snow clods").GetComponent<ParticleSystem>();
                Assert.Greater(clods.particleCount, 0);
                loaded[0].Shake(1.1f, null);
                AssertSnow(loaded[0], .056f);
                AssertSnow(loaded[1], .08f);
                weather.SetHouseSnowAmount(0);
                AssertSnow(loaded[0], 0);
                void AssertSnow(LindenTree tree, float depth)
                {
                    var block = new MaterialPropertyBlock();
                    foreach (var level in tree.GetComponent<LODGroup>().GetLODs())
                    {
                        level.renderers[0].GetPropertyBlock(block);
                        Assert.AreEqual(depth, block.GetFloat("_SnowDepth"), .0001f);
                    }
                }
            }
            finally
            {
                PlayerPrefs.DeleteKey(key);
                foreach (var file in files) File.Delete(file);
            }
            yield return new ExitPlayMode();
        }
    }
}
