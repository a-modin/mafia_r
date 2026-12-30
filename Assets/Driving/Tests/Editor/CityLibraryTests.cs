using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Driving.Tests
{
    public sealed class CityLibraryTests
    {
        [Test]
        public void NamesAndLayoutsSurviveRestartIndependently()
        {
            string key = TestYard.Key + ".Library";
            string folder = Path.Combine(Application.temporaryCachePath, key);
            try
            {
                PlayerPrefs.SetString(key, "old layout");
                var cities = new CityLibrary(key, folder);
                Assert.AreEqual("old layout", cities.Read(cities.Active));
                Assert.Throws<ArgumentException>(() => cities.Create("  "));
                var second = cities.Create("  Омск  ");
                Assert.Throws<ArgumentException>(() => cities.Create("омск"));
                Assert.Throws<ArgumentException>(() => cities.Delete(cities.Find(cities.Active)));
                cities.Rename(second, "Томск");
                cities.Select(second.id);
                cities.Write(second.id, "new layout");
                cities = new CityLibrary(key, folder);
                Assert.AreEqual("Томск", cities.Find(cities.Active).name);
                Assert.AreEqual("new layout", cities.Read(second.id));
                Assert.AreEqual("old layout", cities.Read(CityLibrary.Original));
                cities.Select(CityLibrary.Original);
                cities.Delete(cities.Find(second.id));
                Assert.IsEmpty(Directory.GetFiles(folder));
                Assert.AreEqual(1, new CityLibrary(key, folder).Cities.Count);
            }
            finally
            {
                PlayerPrefs.DeleteKey(key);
                PlayerPrefs.DeleteKey(key + ".Cities");
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [UnityTest]
        public IEnumerator ReplacingCityReleasesSceneAndRestoresSeparatePlans()
        {
            PlayerPrefs.DeleteKey(TestYard.Key);
            EditorSceneManager.OpenScene(SceneModeSwitch.CourtyardPath);
            EditorSceneManager.playModeStartScene = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            yield return null;
            var first = Object.FindFirstObjectByType<CourtyardObjectEditor>();
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            var original = first.gameObject.scene;
            var city = first.library.Create("Тест");
            try
            {
                var workshop = Object.FindFirstObjectByType<Streets.StreetWorkshop>();
                workshop.plan.groundSnowCm = 21;
                workshop.plan.items.Add(new Streets.Street(Streets.Feature.Road, new Vector2(0, -35), new Vector2(0, 14)));
                first.SetPlacement(true);
                first.Place(CourtyardObjectEditor.Model.StreetLamp, new Vector3(-6, .02f, 2));
                var lamp = Object.FindFirstObjectByType<WorldAtmosphere>();
                yield return null;
                Assert.AreEqual(1, lamp.streetLights.Length);
                first.OpenCity(city.id);
                yield return Ready(modes);
                Assert.IsTrue(first == null);
                Assert.IsTrue(lamp == null);
                Assert.IsEmpty(Object.FindFirstObjectByType<WorldAtmosphere>().streetLights);
                Assert.IsFalse(original.isLoaded);
                var second = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                Assert.IsTrue(second.MenuOpen);
                var plan = Object.FindFirstObjectByType<Streets.StreetWorkshop>().plan;
                Assert.IsEmpty(plan.items);
                Assert.AreEqual(45, plan.groundSnowCm);
                second.OpenCity(CityLibrary.Original);
                yield return Ready(modes);
                Assert.IsTrue(second == null);
                var restored = Object.FindFirstObjectByType<Streets.StreetWorkshop>().plan;
                Assert.AreEqual(21, restored.groundSnowCm);
                Assert.AreEqual(1, restored.items.Count);
                Assert.AreEqual(1, Object.FindFirstObjectByType<WorldAtmosphere>().streetLights.Length);
                Assert.AreEqual(1, SceneManager.sceneCount);
            }
            finally
            {
                PlayerPrefs.DeleteKey(TestYard.Key);
                PlayerPrefs.DeleteKey(TestYard.Key + ".Cities");
                File.Delete(Path.Combine(Application.persistentDataPath, "Cities", city.id + ".json"));
            }
            yield return new ExitPlayMode();
        }

        static IEnumerator Ready(SceneModeSwitch modes)
        {
            float end = Time.realtimeSinceStartup + 60;
            while (modes.IsLoading && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsFalse(modes.IsLoading);
        }
    }
}
