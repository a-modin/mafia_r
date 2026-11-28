using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Driving.Editor;
namespace Driving.Tests
{
    public class EnvironmentTests
    {
        [TearDown] public void Cleanup() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        [Test] public void SavedSceneIncludesWorkingWeatherAndReflectionRig()
        {
            DrivingSceneBuilder.Build(); EditorSceneManager.OpenScene(DrivingSceneBuilder.ScenePath);
            var type=typeof(VehicleController).Assembly.GetType("Driving.WorldAtmosphere");
            Assert.That(type,Is.Not.Null,"The scene needs an atmosphere controller.");
            var atmosphere=Object.FindFirstObjectByType(type);
            Assert.That(atmosphere,Is.Not.Null);
            var hour=type.GetField("hour"); var apply=type.GetMethod("ApplyLighting");
            var sun=(Light)type.GetField("sun").GetValue(atmosphere);
            var lamps=(Light[])type.GetField("streetLights").GetValue(atmosphere);
            var headlights=(Light[])type.GetField("headlights").GetValue(atmosphere);
            Assert.That(lamps.Length,Is.GreaterThan(15)); Assert.That(headlights.Length,Is.EqualTo(22));
            hour.SetValue(atmosphere,12f); apply.Invoke(atmosphere,null); float day=sun.intensity;
            Assert.That(lamps[0].intensity,Is.LessThan(0.05f));
            hour.SetValue(atmosphere,0f); apply.Invoke(atmosphere,null);
            Assert.That(sun.intensity,Is.LessThan(day*0.1f)); Assert.That(lamps[0].intensity,Is.GreaterThan(2f));
            Assert.That(headlights[0].intensity,Is.GreaterThan(1f)); Assert.That(RenderSettings.ambientSkyColor.maxColorComponent,Is.GreaterThan(0.08f));
            hour.SetValue(atmosphere,18f); apply.Invoke(atmosphere,null);
            Assert.That(sun.color.r,Is.GreaterThan(sun.color.b));
            var snow=(ParticleSystem)type.GetField("snow").GetValue(atmosphere);
            Assert.That(snow.main.simulationSpace,Is.EqualTo(ParticleSystemSimulationSpace.World));
            Assert.That(snow.emission.rateOverTime.constant,Is.EqualTo(3000f));
            var probe=Object.FindFirstObjectByType<ReflectionProbe>(); Assert.That(probe,Is.Not.Null);
            Assert.That(probe.mode,Is.EqualTo(ReflectionProbeMode.Realtime));
            var vehicle=Object.FindFirstObjectByType<VehicleInput>().vehicle;
            var glass=vehicle.GetComponentsInChildren<Renderer>().Single(r=>r.name=="Glass_Windshield").sharedMaterial;
            Assert.That(glass.color.a,Is.LessThan(0.7f)); Assert.That(glass.GetFloat("_Glossiness"),Is.GreaterThan(0.85f));
        }
        [Test] public void SnowFollowsCameraTargetAfterWalkingOrSwitchingCars()
        {
            DrivingSceneBuilder.Build();
            var type=typeof(VehicleController).Assembly.GetType("Driving.WorldAtmosphere");
            Assert.That(type,Is.Not.Null);
            var atmosphere=Object.FindFirstObjectByType(type);
            var camera=Object.FindFirstObjectByType<TopDownCamera>();
            var snow=(ParticleSystem)type.GetField("snow").GetValue(atmosphere);
            var step=type.GetMethod("FollowWeather");
            var target=new GameObject("Camera test target").transform; target.position=new Vector3(120,0,80); camera.target=target;
            step.Invoke(atmosphere,null);
            Assert.That(Vector3.Distance(snow.transform.position,target.position+Vector3.up*22),Is.LessThan(0.1f));
        }
    }
}
