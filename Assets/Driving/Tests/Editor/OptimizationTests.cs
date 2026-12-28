using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class OptimizationTests
    {
        [Test]
        public void EdgeFilterSmoothsDiagonalAndResetsToFxaa()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires graphics device");
            const string key = "Driving.Tests.EdgeFilter";
            var material = new Material(Shader.Find("Hidden/Driving/WinterFinish"));
            var pixels = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);
            var target = RenderTexture.GetTemporary(32, 32, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var previous = RenderTexture.active;
            try
            {
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 32; x++)
                        pixels.SetPixel(x, y, x < y / 2 + 8 ? Color.white : Color.black);
                pixels.Apply();
                foreach (int mode in new[] { 0, 1, 2 })
                {
                    WorldAtmosphere.SelectEdgeFilter(mode, key);
                    WorldAtmosphere.LoadEdgeFilter(key);
                    Assert.That(WorldAtmosphere.EdgeFilter, Is.EqualTo(mode));
                    Assert.That(PlayerPrefs.HasKey(key), Is.EqualTo(mode != 2));
                    Graphics.Blit(pixels, target, material, 0);
                    RenderTexture.active = target;
                    var output = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);
                    try
                    {
                        output.ReadPixels(new Rect(0, 0, 32, 32), 0, 0);
                        Assert.That(output.GetPixel(3, 16).r, Is.GreaterThan(.99f));
                        Assert.That(output.GetPixel(28, 16).r, Is.LessThan(.01f));
                        bool blended = System.Array.Exists(output.GetPixels32(), c => c.r > 2 && c.r < 253);
                        Assert.That(blended, Is.EqualTo(mode != 0), $"Filter {mode}");
                    }
                    finally { Object.DestroyImmediate(output); }
                }
            }
            finally
            {
                PlayerPrefs.DeleteKey(key);
                WorldAtmosphere.LoadEdgeFilter();
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
                Object.DestroyImmediate(material);
            }
        }

        [TestCase(.25f, .25f)]
        [TestCase(.67f, .65f)]
        [TestCase(1f, 1f)]
        public void RenderScaleSurvivesCameraReplacementAndCanReturnToAuto(float selection, float expected)
        {
            const string key = "Driving.Tests.ManualRenderScale";
            var first = new GameObject("First camera").AddComponent<TopDownCamera>();
            var next = new GameObject("Next camera").AddComponent<TopDownCamera>();
            try
            {
                first.SelectRenderScale(selection, key);
                next.LoadRenderScale(key);
                Assert.That(next.ManualScale, Is.EqualTo(expected));
                next.SelectRenderScale(0, key);
                first.LoadRenderScale(key);
                Assert.That(first.ManualScale, Is.Zero);
                Assert.That(PlayerPrefs.HasKey(key), Is.False);
            }
            finally
            {
                PlayerPrefs.DeleteKey(key);
                Object.DestroyImmediate(first.gameObject);
                Object.DestroyImmediate(next.gameObject);
            }
        }

        [Test]
        public void OverridesRestoreOriginalValuesEvenAfterRepeatedRequests()
        {
            var world = new GameObject("Optimization").AddComponent<WorldAtmosphere>();
            var shadows = QualitySettings.shadows;
            var mode = Physics.simulationMode;
            try
            {
                world.SetShadowsOff(true);
                world.SetPhysicsOff(true);
                world.SetShadowsOff(true);
                world.SetPhysicsOff(true);
                Assert.That(QualitySettings.shadows, Is.EqualTo(ShadowQuality.Disable));
                Assert.That(Physics.simulationMode, Is.EqualTo(SimulationMode.Script));
                world.SetShadowsOff(false);
                Assert.That(WorldAtmosphere.PhysicsOff, Is.True);
                Assert.That(QualitySettings.shadows, Is.EqualTo(shadows));
                world.ResetOptimization();
                Assert.That(Physics.simulationMode, Is.EqualTo(mode));
                Assert.That(WorldAtmosphere.PhysicsOff, Is.False);
            }
            finally
            {
                world.ResetOptimization();
                QualitySettings.shadows = shadows;
                Physics.simulationMode = mode;
                Object.DestroyImmediate(world.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator CourtyardSwitchesWorkDuringPlay()
        {
            EditorSceneManager.playModeStartScene =
                UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            yield return null;
            var world = Object.FindFirstObjectByType<WorldAtmosphere>();
            Assert.That(world, Is.Not.Null);
            typeof(WorldAtmosphere).GetField("settingsTab", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).SetValue(world, 7);
            var original = Physics.simulationMode;
            var shadows = QualitySettings.shadows;
            world.SetClearWeather(false);
            world.SetSnowEnabled(true);
            world.SetSnowfallRate(1000);
            world.SetSnowfallOff(true);
            world.SetTrafficOff(true);
            world.SetPhysicsOff(true);
            world.SetShadowsOff(true);
            world.follow.ManualScale = .5f;
            yield return null;
            yield return null;
            Assert.That(world.snow.isPlaying, Is.False);
            Assert.That(world.snowEnabled, Is.True);
            Assert.That(world.TrafficOff, Is.True);
            Assert.That(Time.timeScale, Is.GreaterThan(0));
            Assert.That(QualitySettings.shadows, Is.EqualTo(ShadowQuality.Disable));
            Debug.Log($"Optimization render scale {ScalableBufferManager.widthScaleFactor} on {SystemInfo.graphicsDeviceType}");
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Metal)
                Assert.That(ScalableBufferManager.widthScaleFactor, Is.EqualTo(.5f).Within(.06f));
            world.ResetOptimization();
            yield return null;
            Assert.That(world.follow.ManualScale, Is.Zero);
            Assert.That(world.snow.isPlaying, Is.True);
            Assert.That(world.TrafficOff, Is.False);
            Assert.That(Physics.simulationMode, Is.EqualTo(original));
            Assert.That(QualitySettings.shadows, Is.EqualTo(shadows));
            world.SetPhysicsOff(true);
            world.enabled = false;
            Assert.That(Physics.simulationMode, Is.EqualTo(original));
            yield return new ExitPlayMode();
        }
    }
}
