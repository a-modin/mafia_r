using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class HouseSettingsPersistenceTests
    {
        const string SaveKey = "DrivingPlayground.PlacedObjects.v1";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        readonly List<GameObject> roots = new();
        bool hadSave;
        string previousSave;

        [SetUp]
        public void SetUp()
        {
            hadSave = PlayerPrefs.HasKey(SaveKey);
            previousSave = PlayerPrefs.GetString(SaveKey);
            PlayerPrefs.DeleteKey(SaveKey);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var root in roots)
                if (root) UnityEngine.Object.DestroyImmediate(root);
            roots.Clear();
            if (hadSave) PlayerPrefs.SetString(SaveKey, previousSave);
            else PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.Save();
        }

        [Test]
        public void FreshPlayerUsesBundledPathsAndStartUntilACustomLayoutIsSaved()
        {
            Assert.That(CourtyardObjectEditor.TryLoadStartPoint(out _), Is.True);
            Assert.That(CourtyardObjectEditor.LoadSavedGroundEdits(),
                Has.Some.Matches<GroundEdit>(edit => edit.tool == GroundTool.Footpath));
            Assert.That(PlayerPrefs.HasKey(SaveKey), Is.False);

            // An intentionally empty courtyard is a valid edit, not a first launch.
            PlayerPrefs.SetString(SaveKey, "{\"version\":2,\"items\":[],\"terrain\":[],\"hasStartPoint\":false}");
            Assert.That(CourtyardObjectEditor.TryLoadStartPoint(out _), Is.False);
            Assert.That(CourtyardObjectEditor.LoadSavedGroundEdits(), Is.Empty);
        }

        // Removing live-setting capture or automatic dirty detection must break these round trips.
        [TestCase(false, "Update")]
        [TestCase(true, "Update")]
        [TestCase(false, "OnDisable")]
        [TestCase(true, "OnApplicationPause")]
        public void ChangedHouseSettingsAreAutomaticallySavedAndRestored(bool copy, string lifecycle)
        {
            var editor = CreateEditor(out var house);
            if (copy) house = CreateCopy(editor);
            house.SetLitWindows(.73f);
            house.seed = 913;
            house.entrances = 6;
            house.glazing = .61f;
            house.grilles = .42f;
            house.wear = .27f;
            house.roofWear = .81f;
            house.downpipeWear = .19f;
            house.icicleAmount = .36f;

            if (lifecycle == "OnApplicationPause") Invoke(editor, lifecycle, true);
            else Invoke(editor, lifecycle);
            Assert.That(PlayerPrefs.HasKey(SaveKey), Is.True, "House changes must be saved without moving an object or exporting JSON.");

            var restarted = CreateEditor(out var restoredOriginal);
            Invoke(restarted, "Restore");
            var restored = copy
                ? ((Transform)Get(restarted, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true)
                : restoredOriginal;
            Assert.That(restored, Is.Not.Null);
            Assert.That(restored.litWindows, Is.EqualTo(.73f));
            Assert.That(restored.seed, Is.EqualTo(913));
            Assert.That(restored.entrances, Is.EqualTo(6));
            Assert.That(restored.glazing, Is.EqualTo(.61f));
            Assert.That(restored.grilles, Is.EqualTo(.42f));
            Assert.That(restored.wear, Is.EqualTo(.27f));
            Assert.That(restored.roofWear, Is.EqualTo(.81f));
            Assert.That(restored.downpipeWear, Is.EqualTo(.19f));
            Assert.That(restored.icicleAmount, Is.EqualTo(.36f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExplicitLayoutSaveCapturesCurrentWindowPercentage(bool copy)
        {
            var editor = CreateEditor(out var house);
            if (copy) house = CreateCopy(editor);
            house.SetLitWindows(.87f);
            Invoke(editor, "Save");
            var restarted = CreateEditor(out var restoredOriginal);
            Invoke(restarted, "Restore");
            var restored = copy
                ? ((Transform)Get(restarted, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true)
                : restoredOriginal;
            Assert.That(restored.litWindows, Is.EqualTo(.87f));
        }

        [TestCase(false, "")]
        [TestCase(true, "")]
        [TestCase(false, ",\"house\":null")]
        [TestCase(true, ",\"house\":null")]
        [TestCase(false, ",\"house\":{\"entrances\":0,\"litWindows\":0}")]
        [TestCase(true, ",\"house\":{\"entrances\":0,\"litWindows\":0}")]
        public void LegacyLayoutWithoutHouseSettingsRetainsModelDefaults(bool copy, string settings)
        {
            string identity = copy ? "\"copyId\":\"legacy-copy\",\"houseNumber\":30" : "\"original\":\"house:12\"";
            PlayerPrefs.SetString(SaveKey, "{\"version\":2,\"items\":[{\"model\":7," + identity + settings + "}]}");
            var editor = CreateEditor(out var original);
            Invoke(editor, "Restore");
            var restored = copy
                ? ((Transform)Get(editor, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true)
                : original;
            Assert.That(restored.litWindows, Is.EqualTo(.32f), "Absent legacy settings must not become a command to turn every window off.");
            Assert.That(restored.entrances, Is.EqualTo(4));
            Assert.That(restored.seed, Is.EqualTo(447));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IntentionallyUnlitHouseStaysUnlitAfterRestart(bool copy)
        {
            var editor = CreateEditor(out var house);
            if (copy) house = CreateCopy(editor);
            house.SetLitWindows(0f);
            Invoke(editor, "Save");
            var restarted = CreateEditor(out var original);
            Invoke(restarted, "Restore");
            var restored = copy
                ? ((Transform)Get(restarted, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true)
                : original;
            Assert.That(restored.litWindows, Is.Zero);
            Assert.That(restored.entrances, Is.EqualTo(4));
        }

        [Test]
        public void DisabledUninitializedEditorDoesNotOverwriteExistingLayout()
        {
            const string savedLayout = "{\"version\":2,\"items\":[],\"deleted\":[\"house:12\"]}";
            PlayerPrefs.SetString(SaveKey, savedLayout);
            var editor = Root("Uninitialized persistence test camera").AddComponent<CourtyardObjectEditor>();
            Invoke(editor, "OnDisable");
            Assert.That(PlayerPrefs.GetString(SaveKey), Is.EqualTo(savedLayout));
        }

        [Test]
        public void UnchangedTrackedHouseDoesNotCreateASaveOnDisable()
        {
            var editor = CreateEditor(out _);
            Invoke(editor, "OnDisable");
            Assert.That(PlayerPrefs.HasKey(SaveKey), Is.False);
        }

        [TestCase(1, .45f, "Update")]
        [TestCase(0, 0f, "Update")]
        [TestCase(1, .45f, "OnDisable")]
        [TestCase(1, .45f, "OnApplicationPause")]
        public void HouseCountAndBuildingSnowAreAutomaticallyRestored(int count, float snow, string lifecycle)
        {
            var editor = CreateEditor(out var house);
            var weather = AttachWeather(editor, house);
            Invoke(editor, "Update");
            weather.SetHouseCount(count);
            weather.SetHouseSnowAmount(snow);
            if (lifecycle == "OnApplicationPause") Invoke(editor, lifecycle, true);
            else Invoke(editor, lifecycle);
            Assert.That(PlayerPrefs.HasKey(SaveKey), Is.True);

            var restarted = CreateEditor(out var restartedHouse);
            var restoredWeather = AttachWeather(restarted, restartedHouse);
            Invoke(restarted, "Restore");
            // WorldAtmosphere.Start may bind its defaults after the editor's Start.
            restoredWeather.SetHouseCount(2);
            restoredWeather.SetHouseSnowAmount(1f);
            Invoke(restarted, "Update");
            Assert.That(restoredWeather.ConfiguredHouseCount, Is.EqualTo(count));
            Assert.That(restoredWeather.HouseSnowAmount, Is.EqualTo(snow));
            Assert.That(restartedHouse.snowAmount, Is.EqualTo(snow));
        }

        [TestCase("")]
        [TestCase(",\"houseEnvironment\":null")]
        public void OldLayoutRetainsDefaultHouseCountAndBuildingSnow(string environment)
        {
            PlayerPrefs.SetString(SaveKey, "{\"version\":2,\"items\":[]" + environment + "}");
            var editor = CreateEditor(out var house);
            var weather = AttachWeather(editor, house);
            Invoke(editor, "Restore");
            Invoke(editor, "Update");
            Assert.That(weather.ConfiguredHouseCount, Is.EqualTo(2));
            Assert.That(weather.HouseSnowAmount, Is.EqualTo(1f));
        }

        WorldAtmosphere AttachWeather(CourtyardObjectEditor editor, KhrushchevkaWorkshop house)
        {
            var weather = Root("Persistence test atmosphere").AddComponent<WorldAtmosphere>();
            var second = Root("Persistence test second house").AddComponent<KhrushchevkaWorkshop>();
            var houses = new KhrushchevkaWorkshop[CourtyardHouseLayout.Houses.Length];
            houses[0] = house;
            houses[1] = second;
            Set(weather, "houses", houses);
            weather.SetHouseCount(2);
            Set(editor, "weather", weather);
            return weather;
        }

        CourtyardObjectEditor CreateEditor(out KhrushchevkaWorkshop house)
        {
            var camera = Root("Persistence test camera");
            var editor = camera.AddComponent<CourtyardObjectEditor>();
            var district = Root("Persistence test houses");
            house = district.AddComponent<KhrushchevkaWorkshop>();
            house.placedInWorld = true;
            var courtyard = Root("Persistence test courtyard");
            Set(editor, "houses", district.transform);
            Set(editor, "courtyard", courtyard.transform);
            var model = typeof(CourtyardObjectEditor).GetNestedType("Model", BindingFlags.NonPublic);
            Invoke(editor, "RegisterGenerated", district, Enum.Parse(model, "House"), "house:12", null);
            return editor;
        }

        KhrushchevkaWorkshop CreateCopy(CourtyardObjectEditor editor)
        {
            var itemType = typeof(CourtyardObjectEditor).GetNestedType("Item", BindingFlags.NonPublic);
            var item = Activator.CreateInstance(itemType, true);
            itemType.GetField("model").SetValue(item, 7);
            itemType.GetField("copyId").SetValue(item, "test-house-copy");
            Invoke(editor, "SpawnHouse", item);
            return ((Transform)Get(editor, "courtyard")).GetComponentInChildren<KhrushchevkaWorkshop>(true);
        }

        GameObject Root(string name)
        {
            var root = new GameObject(name);
            root.SetActive(false);
            roots.Add(root);
            return root;
        }

        static object Invoke(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method, Private).Invoke(target, args);
        static object Get(object target, string field) => target.GetType().GetField(field, Private).GetValue(target);
        static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    }
}
