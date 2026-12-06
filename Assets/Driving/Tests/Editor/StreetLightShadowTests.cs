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
            shadows=fixture.AddComponent<StreetLightShadows>();
            lampRoot=new GameObject("Shadow test lamps");
            lights=new Light[4];
            for(int i=0;i<lights.Length;i++)
            {
                lights[i]=new GameObject("Lamp "+i).AddComponent<Light>();
                lights[i].transform.SetParent(lampRoot.transform);
                lights[i].transform.position=new Vector3(5+i*10,6,0);
                lights[i].intensity=3;
            }
            atmosphere.streetLights=lights;
        }
        [TearDown] public void TearDown()
        {
            Object.DestroyImmediate(fixture);
            Object.DestroyImmediate(lampRoot);
        }

        [Test] public void CameraMovementTransfersQualityToTheNearestTwoLamps()
        {
            shadows.Refresh();
            Assert.That(lights[0].shadowCustomResolution,Is.EqualTo(512));
            Assert.That(lights[1].shadowCustomResolution,Is.EqualTo(512));
            Assert.That(lights[2].shadowCustomResolution,Is.EqualTo(256));
            Assert.That(lights[3].shadowCustomResolution,Is.EqualTo(256));
            // Move the camera without moving the lamps.
            atmosphere.follow.transform.position=new Vector3(40,0,0);
            for(int i=0;i<lights.Length;i++) lights[i].transform.position=new Vector3(5+i*10,6,0);
            shadows.Refresh();
            Assert.That(lights[0].shadowCustomResolution,Is.EqualTo(256));
            Assert.That(lights[1].shadowCustomResolution,Is.EqualTo(256));
            Assert.That(lights[2].shadowCustomResolution,Is.EqualTo(512));
            Assert.That(lights[3].shadowCustomResolution,Is.EqualTo(512));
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
            Assert.That(lights[2].shadowCustomResolution,Is.EqualTo(512));
            Assert.That(lights[3].shadowCustomResolution,Is.EqualTo(512));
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
