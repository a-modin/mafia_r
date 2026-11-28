using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class BenchWorkshopTests
    {
        [Test]
        public void StartupSceneContainsExistingBenchWithItsOriginalSettings()
        {
            const string path = "Assets/Driving/Scenes/BenchWorkshop.unity";
            Assert.That(EditorBuildSettings.scenes.First(s => s.enabled).path, Is.EqualTo(path));
            Assert.That(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene), Is.EqualTo(path));
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var bench = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BenchMetalWear>()).Single();
                var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Bench/Courtyard_Bench.prefab").GetComponent<BenchMetalWear>();
                Assert.That(bench.paintWear, Is.EqualTo(source.paintWear));
                Assert.That(bench.chips, Is.EqualTo(source.chips));
                Assert.That(bench.rust, Is.EqualTo(source.rust));
                Assert.That(bench.variantSeed, Is.EqualTo(source.variantSeed));
                Assert.That(bench.woodTint, Is.EqualTo(source.woodTint));
                bench.paintWear = .83f;
                bench.chips = .61f;
                bench.rust = .49f;
                bench.variantSeed = 125;
                bench.woodTint = Color.red;
                bench.Apply();
                var block = new MaterialPropertyBlock();
                var renderers = bench.GetComponentsInChildren<MeshRenderer>();
                Assert.That(renderers.Count(r => r.name.StartsWith("Iron_")), Is.EqualTo(2));
                Assert.That(renderers.Count(r => r.name.StartsWith("Seat_Board_")), Is.EqualTo(10));
                Assert.That(renderers.Count(r => r.name.StartsWith("Back_Board_")), Is.EqualTo(14));
                Assert.That(renderers.Select(r => r.name), Does.Contain("Back_Board_13"));
                Assert.That(renderers.Select(r => r.name), Does.Contain("Back_Board_14"));
                foreach (var renderer in renderers)
                {
                    bool iron = renderer.name.StartsWith("Iron_");
                    var shader = renderer.sharedMaterial.shader;
                    Assert.That(shader.name, Is.EqualTo(iron ? "Driving/Bench Painted Iron" : "Driving/Bench Painted Wood"));
                    Assert.That(ShaderUtil.ShaderHasError(shader), Is.False);
                    renderer.GetPropertyBlock(block);
                    Assert.That(block.GetFloat("_Wear"), Is.EqualTo(.83f));
                    Assert.That(block.GetFloat("_Chips"), Is.EqualTo(.61f));
                    Assert.That(block.GetFloat("_VariantSeed"), Is.EqualTo(125));
                    if (iron) Assert.That(block.GetFloat("_Rust"), Is.EqualTo(.49f));
                    else Assert.That(block.GetColor("_Color"), Is.EqualTo(Color.red));
                }
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }
    }
}
