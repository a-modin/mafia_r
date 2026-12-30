using NUnit.Framework;
using UnityEngine;
using System.IO;
using System.Collections;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class RowanTests
    {
        [Test]
        public void RowanHasItsOwnCatalogPreview()
        {
            var field = typeof(CourtyardObjectEditor).GetField("CatalogItems",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var items = ((CourtyardObjectEditor.Model type, string source, string caption, int image)[])field.GetValue(null);
            var rowan = System.Array.FindAll(items, i => i.type == CourtyardObjectEditor.Model.Rowan);
            Assert.AreEqual(1, rowan.Length);
            Assert.AreEqual("Рябина", rowan[0].caption);
            Assert.AreEqual(1, System.Array.FindAll(items, i => i.image == rowan[0].image).Length);
            Assert.IsTrue(Resources.Load<Texture2D>("RowanPreview"));
        }

        [Test]
        public void FruitAndTriangleBudget()
        {
            var mesh = new Mesh();
            try
            {
                for (int level = 0; level < 3; level++)
                {
                    RowanTree.Build(mesh, 1, 5, 4, 1, 7, 1, level);
                    var fruit = mesh.uv2;
                    Assert.IsTrue(System.Array.Exists(fruit, v => v.x > 0));
                    Assert.AreEqual(mesh.vertexCount, fruit.Length);
                    Assert.AreEqual(1, mesh.subMeshCount);
                    Assert.LessOrEqual(mesh.GetIndexCount(0)/3, new[] {10500,3100,950}[level]);
                    Debug.Log($"Rowan maximum LOD{level}: {mesh.GetIndexCount(0)/3}");
                    RowanTree.Build(mesh, 1, 5, 3, 1, 7, 1, level);
                    Debug.Log($"Rowan default LOD{level}: {mesh.GetIndexCount(0)/3}");
                    var points = mesh.vertices;
                    RowanTree.Build(mesh, 1, 5, 3, 1, 7, 1, level);
                    CollectionAssert.AreEqual(points, mesh.vertices);
                    RowanTree.Build(mesh, 1, 5, 3, 1, 0, 1, level);
                    Assert.IsFalse(System.Array.Exists(mesh.uv2, v => v.x > 0));
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [UnityTest]
        public IEnumerator ViewerAndCityPreserveBerries()
        {
            yield return new EnterPlayMode();
            var key = TestYard.Key;
            PlayerPrefs.DeleteKey(key);
            var files = new System.Collections.Generic.List<string>();
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.ViewerPath);
                yield return null;
                var viewer = Object.FindFirstObjectByType<ModelViewer>();
                int index = System.Array.FindIndex(viewer.entries, e => e.label == RowanTree.Label);
                Assert.GreaterOrEqual(index, 0);
                viewer.Select(index);
                yield return null;
                var tree = Object.FindFirstObjectByType<RowanTree>();
                var material = tree.GetComponent<Renderer>().sharedMaterial;
                Assert.AreEqual(1, material.GetFloat("_Rowan"));
                Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(material.shader));
                Assert.AreEqual(.05f, tree.SnowDepth, .0001f);
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                for (int i = 0; i < 2; i++)
                    editor.Place(CourtyardObjectEditor.Model.Rowan, new Vector3(12+i*6,0,6));
                foreach (var planted in Object.FindObjectsByType<RowanTree>(FindObjectsSortMode.None))
                {
                    Assert.IsFalse(planted.Restored);
                    files.Add(DeciduousTree.FileFor(planted.Seed, true));
                    Assert.IsTrue(File.Exists(files[^1]));
                }
                Assert.AreEqual(2, files.Count);
                Assert.AreNotEqual(files[0], files[1]);
                yield return SceneManager.LoadSceneAsync(SceneModeSwitch.CourtyardPath);
                yield return null;
                var loaded = Object.FindObjectsByType<RowanTree>(FindObjectsSortMode.None);
                Assert.AreEqual(2, loaded.Length);
                var weather = Object.FindFirstObjectByType<WorldAtmosphere>();
                weather.SetHouseSnowAmount(.8f);
                foreach (var restored in loaded)
                {
                    Assert.IsTrue(restored.Restored);
                    Assert.Contains(DeciduousTree.FileFor(restored.Seed, true), files);
                    Assert.AreEqual(3, restored.GetComponent<LODGroup>().lodCount);
                    foreach (var filter in restored.GetComponentsInChildren<MeshFilter>())
                        Assert.IsTrue(System.Array.Exists(filter.sharedMesh.uv2, uv => uv.x > 0));
                }
                loaded[0].Shake(1, DeformableSnow.SpraySurface(loaded[0].gameObject));
                Assert.AreEqual(.056f, loaded[0].SnowDepth, .0001f);
                Assert.AreEqual(.08f, loaded[1].SnowDepth, .0001f);
                weather.SetHouseSnowAmount(0);
                Assert.Zero(loaded[0].SnowDepth);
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
