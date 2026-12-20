using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Model = Driving.CourtyardObjectEditor.Model;

namespace Driving.Tests
{
    public sealed class RepeatedPlacementTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator RepeatedPlacementsKeepSettingsButSaveSeparateFractures()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            const string key = CourtyardObjectEditor.YardKey;
            bool hadYard = PlayerPrefs.HasKey(key);
            string original = PlayerPrefs.GetString(key);
            PlayerPrefs.DeleteKey(key);
            try
            {
                var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
                modes.SwitchTo(SceneModeSwitch.CourtyardPath);
                float until = Time.realtimeSinceStartup + 25;
                while (SceneManager.GetActiveScene().path != SceneModeSwitch.CourtyardPath && Time.realtimeSinceStartup < until)
                    yield return null;
                yield return null;
                var editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                editor.SetPlacement(true);
                var weather = Object.FindFirstObjectByType<WorldAtmosphere>();
                var yard = GameObject.Find(CourtyardHouseLayout.PlaygroundName).transform;
                void Click(float x) => editor.ClickMap(new Ray(new Vector3(x, 10, 4), Vector3.down), Vector2.zero);
                Physics.SyncTransforms();
                editor.ChooseModel(Model.StreetLamp);
                Click(8);
                editor.SetSelectedYaw(137);
                Click(12);
                editor.ChooseModel(Model.Crate);
                Click(4);
                var first = yard.GetComponentInChildren<MarketCrate>();
                Assert.IsNotNull(first);
                var streets = Object.FindFirstObjectByType<Streets.StreetWorkshop>();
                Assert.That(first.transform.position.y, Is.EqualTo(streets.Banks.SnowSurfaceY(new Vector2(4,4))).Within(.01f));
                Assert.That(first.Rows, Is.EqualTo(4));
                Assert.That(first.Wear, Is.EqualTo(.5f));
                var snow = first.transform.Find("Снег на объекте").GetComponent<Renderer>();
                weather.SetHouseSnowAmount(0);
                Assert.IsFalse(snow.enabled);
                var settings = CourtyardObjectEditor.CrateSettings.Default;
                settings.rows = 5;
                settings.broken = 2;
                settings.missing = 3;
                settings.wear = .78f;
                settings.customSnow = true;
                settings.snowDepth = .04f;
                editor.SetSelectedCrate(settings, false);
                editor.SetSelectedYaw(63);
                yield return null;
                Click(5);
                var second = yard.GetComponentsInChildren<MarketCrate>().Single(c => c != first);
                int seed = second.LayoutSeed;
                Assert.AreNotEqual(first.LayoutSeed, seed);
                settings.seed = seed;
                editor.SetSelectedCrate(settings, true);
                Assert.AreNotEqual(seed, second.LayoutSeed);
                Assert.IsTrue((bool)typeof(CourtyardObjectEditor).GetMethod("UndoLastEdit", Hidden).Invoke(editor, null));
                Assert.AreEqual(seed, second.LayoutSeed);
                Click(6);
                editor.ChooseModel(Model.StreetLamp);
                Click(16);
                var lamps = yard.Cast<Transform>().Where(t => t.name == "Фонарь").ToArray();
                Assert.That(lamps.Length, Is.EqualTo(3));
                foreach (var lamp in lamps) Assert.That(lamp.eulerAngles.y, Is.EqualTo(137).Within(.01f));
                editor.ChooseModel(Model.Crate);
                Click(7);
                yield return null;
                var seeds = yard.GetComponentsInChildren<MarketCrate>().OrderBy(c => c.transform.position.x).Select(c => c.LayoutSeed).ToArray();
                Assert.AreEqual(4, seeds.Length);
                Assert.AreNotEqual(seeds[1], seeds[2]);
                Assert.AreNotEqual(seeds[2], seeds[3]);
                editor.ChooseModel(Model.Car, "catalog:vaz2109");
                Click(-10);
                editor.SetSelectedYaw(85);
                editor.SetSelectedPaint(3);
                editor.ChooseModel(Model.Car, "catalog:vaz2107");
                Click(-20);
                editor.SetSelectedYaw(215);
                editor.ChooseModel(Model.Car, "catalog:vaz2109");
                Click(-30);
                var cars = yard.GetComponentsInChildren<VehicleController>().OrderBy(c => c.transform.position.x).ToArray();
                Assert.AreEqual(3, cars.Length);
                Assert.That(cars[0].transform.eulerAngles.y, Is.EqualTo(85).Within(.01f));
                Assert.That(cars[0].GetComponent<VehiclePaint>().colourIndex, Is.EqualTo(3));
                Assert.That(cars[1].transform.eulerAngles.y, Is.EqualTo(215).Within(.01f));
                modes.RestartGame();
                until = Time.realtimeSinceStartup + 25;
                while (editor && Time.realtimeSinceStartup < until) yield return null;
                yield return null;
                yield return null;
                Assert.IsFalse(editor);
                var crates = Object.FindObjectsByType<MarketCrate>(FindObjectsSortMode.None).OrderBy(c => c.transform.position.x).ToArray();
                CollectionAssert.AreEqual(seeds, crates.Select(c => c.LayoutSeed));
                foreach (var crate in crates)
                {
                    Assert.AreEqual((5, 2, 3), (crate.Rows, crate.Broken, crate.Missing));
                    Assert.That(crate.Wear, Is.EqualTo(.78f).Within(.001f));
                    Assert.That(crate.transform.eulerAngles.y, Is.EqualTo(63).Within(.01f));
                    Assert.IsTrue(crate.transform.Find("Снег на объекте").GetComponent<Renderer>().enabled);
                    Assert.IsTrue(crate.GetComponent<BoxCollider>().enabled);
                }
            }
            finally
            {
                if (hadYard) PlayerPrefs.SetString(key, original);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
            yield return new ExitPlayMode();
        }
    }
}
