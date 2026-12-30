using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class HolidayOutfitTests
    {
        [UnityTest]
        public IEnumerator CityHeroWearsHatAndLightsTheSceneOnlyWithAFreeHand()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            yield return null;
            yield return null;
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            var hero = driver.walker;
            var holiday = driver.Holiday;
            Assert.IsFalse(holiday.enabled);
            var head = hero.animator.GetBoneTransform(HumanBodyBones.Head);
            var hand = hero.animator.GetBoneTransform(HumanBodyBones.RightHand);
            Assert.IsNull(head.GetComponentInChildren<MeshRenderer>());
            Assert.IsNull(hero.transform.Find("Бенгальский огонь"));
            var normalCulling = hero.animator.cullingMode;
            var house = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/KhrushchevkaWorkshop/Courtyard House.prefab"), Vector3.right * 500, Quaternion.identity);
            yield return null;
            var windows = System.Array.Find(house.GetComponentsInChildren<Transform>(),
                t => t.name == ApartmentLights.InteriorGroup);
            Assert.IsNotNull(windows);
            Assert.IsNull(windows.Find("Гирлянды в окнах"));
            holiday.enabled = true;
            yield return null;
            yield return null;
            var garlands = windows.Find("Гирлянды в окнах");
            Assert.IsTrue(garlands && garlands.gameObject.activeInHierarchy);
            var hat = head.GetComponentInChildren<MeshRenderer>();
            Assert.IsNotNull(hat);
            Assert.AreEqual("SantaHat", hat.GetComponent<MeshFilter>().sharedMesh.name);
            Assert.That(hat.bounds.center.y - head.position.y, Is.InRange(.1f, .29f));

            var stick = hero.transform.Find("Бенгальский огонь");
            var light = stick.GetComponentInChildren<Light>();
            var sparks = light.GetComponentInChildren<ParticleSystem>();
            Assert.AreEqual(LightType.Point, light.type);
            Assert.Greater(light.intensity, 0f);
            Assert.Greater(light.range, light.transform.position.y - hero.transform.position.y);
            Assert.That(Vector3.Distance(hand.position, stick.position), Is.InRange(.06f, .12f));
            Assert.Greater(light.transform.position.y - hand.position.y, .2f);
            Assert.AreEqual(ParticleSystemSimulationSpace.World, sparks.main.simulationSpace);
            Assert.IsTrue(sparks.isPlaying);

            var view = Camera.main.GetComponent<TopDownCamera>();
            view.SetFirstPersonMode(true);
            yield return null;
            Assert.IsTrue(garlands.gameObject.activeInHierarchy);
            Assert.IsTrue(hat.forceRenderingOff);
            view.SetFirstPersonMode(false);
            Assert.IsFalse(hat.forceRenderingOff);

            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            modes.SetPaused(true);
            float brightness = light.intensity;
            yield return null;
            yield return null;
            Assert.AreEqual(brightness, light.intensity);
            modes.SetPaused(false);

            hero.Gun.SelectPistol(true);
            yield return SparringArenaTests.WaitForWeapon(hero.Gun);
            Assert.IsTrue(hero.Gun.HoldingPistol);
            Assert.IsFalse(light.isActiveAndEnabled);
            Assert.IsTrue(hat.gameObject.activeInHierarchy);
            hero.Gun.SelectPistol(false);
            yield return SparringArenaTests.WaitForWeapon(hero.Gun);
            Assert.IsTrue(light.isActiveAndEnabled);

            hero.MaintainGuard();
            yield return null;
            Assert.IsFalse(stick.gameObject.activeInHierarchy);
            hero.SetControlsLocked(true);
            yield return null;
            Assert.IsFalse(hat.gameObject.activeInHierarchy);
            Assert.IsFalse(light.isActiveAndEnabled);
            hero.SetControlsLocked(false);
            yield return null;
            Assert.IsTrue(hat.gameObject.activeInHierarchy);
            Assert.IsTrue(light.isActiveAndEnabled);
            var holding = hand.localRotation;
            holiday.enabled = false;
            Assert.IsFalse(hat.gameObject.activeInHierarchy);
            Assert.IsFalse(stick.gameObject.activeInHierarchy);
            Assert.IsFalse(light.isActiveAndEnabled);
            Assert.AreEqual(0, sparks.particleCount);
            Assert.AreEqual(normalCulling, hero.animator.cullingMode);
            yield return null;
            yield return null;
            Assert.IsFalse(garlands.gameObject.activeInHierarchy);
            Assert.Greater(Quaternion.Angle(holding, hand.localRotation), 5f);
            view.SetFirstPersonMode(true);
            holiday.enabled = true;
            yield return null;
            Assert.IsTrue(garlands.gameObject.activeInHierarchy);
            Assert.IsTrue(hat.forceRenderingOff);
            Assert.IsTrue(light.isActiveAndEnabled);
            view.SetFirstPersonMode(false);
            Assert.IsFalse(hat.forceRenderingOff);
            yield return new ExitPlayMode();
        }
    }
}
