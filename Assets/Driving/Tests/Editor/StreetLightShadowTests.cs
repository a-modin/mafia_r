using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public class StreetLightShadowTests
    {
        GameObject fixture;
        GameObject lampRoot;
        WorldAtmosphere atmosphere;
        StreetLightShadows shadows;
        Light[] lights;

        [SetUp] public void SetUp()
        {
            fixture=new GameObject("Shadow quality tests");
            fixture.SetActive(false);
            atmosphere=fixture.AddComponent<WorldAtmosphere>();
            atmosphere.follow=fixture.AddComponent<TopDownCamera>();
            var camera = fixture.GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 12f;
            camera.aspect = 1f;
            fixture.transform.SetPositionAndRotation(new Vector3(15, 30, 0), Quaternion.Euler(90, 0, 0));
            shadows=fixture.AddComponent<StreetLightShadows>();
            lampRoot=new GameObject("Shadow test lamps");
            lights=new Light[4];
            for(int i=0;i<lights.Length;i++)
            {
                lights[i]=new GameObject("Lamp "+i).AddComponent<Light>();
                lights[i].transform.SetParent(lampRoot.transform);
                lights[i].transform.position=new Vector3(5+i*10,6,0);
                lights[i].intensity=3;
                lights[i].range=2f;
            }
            atmosphere.streetLights=lights;
        }
        [TearDown] public void TearDown()
        {
            Object.DestroyImmediate(fixture);
            Object.DestroyImmediate(lampRoot);
        }

        [Test] public void AllLampsLightingTheFrameGetFullQuality()
        {
            shadows.Refresh();
            Assert.That(lights[0].shadowCustomResolution,Is.EqualTo(1024));
            Assert.That(lights[1].shadowCustomResolution,Is.EqualTo(1024));
            Assert.That(lights[2].shadowCustomResolution,Is.EqualTo(1024));
            Assert.That(lights[3].shadowCustomResolution,Is.EqualTo(256));
            // An offscreen source can still illuminate a visible tree.
            lights[3].range = 12f;
            shadows.Refresh();
            Assert.That(lights[3].shadowCustomResolution,Is.EqualTo(1024));
            atmosphere.follow.transform.position=new Vector3(40,30,0);
            shadows.Refresh();
            Assert.That(lights[0].shadowCustomResolution,Is.EqualTo(256));
            Assert.That(lights[2].shadowCustomResolution,Is.EqualTo(1024));
            Assert.That(shadows.ActiveLights,Is.EqualTo(4));
            foreach(var light in lights) Assert.That(light.shadows,Is.EqualTo(LightShadows.Soft));
        }
        [Test] public void UnlitAndDisabledLampsDoNotConsumeTheQualityBudget()
        {
            lights[0].intensity=0;
            lights[1].enabled=false;
            shadows.Refresh();
            Assert.That(lights[0].shadows,Is.EqualTo(LightShadows.None));
            Assert.That(lights[1].shadows,Is.EqualTo(LightShadows.None));
            Assert.That(lights[2].shadowCustomResolution,Is.EqualTo(1024));
            Assert.That(lights[3].shadowCustomResolution,Is.EqualTo(256));
            shadows.SetEnabled(false);
            foreach(var light in lights) Assert.That(light.shadows,Is.EqualTo(LightShadows.None));
        }
        [Test] public void MissingCameraKeepsAllShadowsAtBaseQuality()
        {
            atmosphere.follow=null;
            shadows.Refresh();
            Assert.That(shadows.ActiveLights,Is.EqualTo(4));
            foreach(var light in lights) Assert.That(light.shadowCustomResolution,Is.EqualTo(256));
        }
    }
}
