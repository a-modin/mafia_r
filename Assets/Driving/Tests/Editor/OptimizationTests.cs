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
