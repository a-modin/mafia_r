using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Tests
{
    public class TrafficProfileTests
    {
        [Test]
        public void WeightedIntervalsSkipZerosAndIncludeUpperBound()
        {
            float[] weights = { 0, 1, 0, 3, 0 };
            int Pick(float t) => TrafficProfile.Pick(weights.Length, i => weights[i], t);
            Assert.AreEqual(1, Pick(0));
            Assert.AreEqual(1, Pick(.249f));
            Assert.AreEqual(3, Pick(.25f));
            Assert.AreEqual(3, Pick(1));
            Assert.AreEqual(-1, TrafficProfile.Pick(5, i => 0, .5f));
        }

        [Test]
        public void NewModelsReceiveBothWeightsAndPatrolAlwaysHasOfficer()
        {
            var profile = Object.Instantiate(TrafficProfile.City);
            try
            {
                var row = profile.Ensure("future");
                Assert.AreEqual(profile.types.Count, row.drivers.Count);
                Assert.Greater(profile.Weight(row.id), 0);
                Assert.NotNull(profile.Driver(row.id));
                for (int i = 0; i < row.drivers.Count; i++) row.drivers[i] = 0;
                Assert.AreEqual(0, profile.Weight(row.id));
                row.drivers[0] = 100;
                profile.types[0].outfits = TrafficProfile.Outfit.ElderlyMan;
                Assert.AreEqual("ElderlyMan", profile.Driver(row.id));
                profile.types[0].outfits = 0;
                Assert.AreEqual(0, profile.Weight(row.id));
                Assert.AreEqual("MilitiaOfficer", profile.Driver("catalog:vaz2106-patrol"));
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void CityCatalogSeatsDriversAndSharesWeightAcrossMercedesVariants()
        {
            EditorSceneManager.OpenScene("Assets/Driving/Scenes/NewCourtyard.unity");
            var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>(FindObjectsInactive.Include);
            typeof(CourtyardObjectEditor).GetMethod("RegisterTemplates", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(editor, null);
            var profile = Object.Instantiate(TrafficProfile.City);
            try
            {
                foreach (var (id, _) in CourtyardObjectEditor.TrafficEntries())
                {
                    Assert.IsTrue(editor.CityFleet.Exists(m => m.id == id), id);
                    profile.Ensure(id).frequency = 0;
                }
                Assert.AreEqual(-1, editor.PickCityCar(profile, .5f));
                profile.Find("catalog:w140").frequency = 1;
                profile.Find("catalog:zaz968m").frequency = 1;
                int count = 0;
                for (int i = 0; i < 600; i++)
                {
                    var model = editor.CityFleet[editor.PickCityCar(profile, (i + .5f) / 600)];
                    if (model.id == "catalog:w140") count++;
                    else Assert.AreEqual("catalog:zaz968m", model.id);
                }
                Assert.AreEqual(300, count);
                foreach (var model in editor.CityFleet)
                {
                    var ai = model.Create(Vector3.zero, Quaternion.identity, null);
                    try
                    {
                        ai.PrepareForStreet();
                        Assert.NotNull(ai.transform.Find("NPC driver"), model.id);
                        Assert.NotNull(ai.vehicle.DriverTarget, model.id);
                    }
                    finally { Object.DestroyImmediate(ai.gameObject); }
                }
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void EveryOutfitCanBeSeated()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            foreach (var outfit in System.Enum.GetNames(typeof(TrafficProfile.Outfit)))
            {
                var car = Object.Instantiate(prefab);
                try
                {
                    var driver = TrafficOccupant.Seat(car.transform, false, outfit);
                    Assert.IsNotNull(driver.GetComponentInChildren<Animator>(), outfit);
                }
                finally { Object.DestroyImmediate(car); }
            }
        }
    }
}
