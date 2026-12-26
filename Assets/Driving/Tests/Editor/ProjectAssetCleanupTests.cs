using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Tests
{
    public class ProjectAssetCleanupTests
    {
        [TearDown]
        public void Cleanup() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [Test]
        public void SavedCatalogContainsOnlyCurrentModels()
        {
            EditorSceneManager.OpenScene("Assets/Driving/Scenes/ModelViewer.unity");
            var viewer = Object.FindFirstObjectByType<ModelViewer>();
            Assert.That(viewer, Is.Not.Null);
            Assert.That(viewer.entries.Select(entry => entry.label), Is.EquivalentTo(new[] {
                "ГАЗ-3102 Волга · 1997", "ГАЗ-3102 Волга · такси",
                "ВАЗ-2107", "ВАЗ-2106", "ВАЗ-2109", "Mercedes W140 · пять спиц", "Mercedes W140", "Mercedes W140 · новый кузов", "Герой", "Кирпичная хрущёвка",
                "Песочница", "Качели-лодочка", "Разрушенная кирпичная стена", "Трансформаторная подстанция", "Ларёк Продукты", "Металлический гараж", "Гараж-ракушка",
                "Зимняя берёза 1", "Зимняя берёза 2", "Зимняя берёза 3", "Зимняя сирень", "Ель", "Пистолет ТТ"
            }));
            Assert.That(viewer.entries.All(entry => entry.prefab), Is.True);
        }

        [TestCase("Stalinka")]
        [TestCase("StreetKiosk")]
        [TestCase("RunAnimation")]
        [TestCase("TestCar")]
        [TestCase("VAZ2106PolygonTrial")]
        public void RetiredModelsAreNotImported(string folder)
        {
            Assert.That(AssetDatabase.IsValidFolder("Assets/Driving/Models/" + folder), Is.False);
        }

        [TestCase("GAZ3102/GAZ3102 Parked.prefab")]
        [TestCase("GAZ3102/GAZ3102 Taxi.prefab")]
        [TestCase("VAZ2107/VAZ2107 Parked.prefab")]
        [TestCase("VAZ2106/VAZ2106 Parked.prefab")]
        [TestCase("VAZ2109/VAZ2109 Parked.prefab")]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke.prefab")]
        [TestCase("MercedesW140/MercedesW140 Parked.prefab")]
        [TestCase("MercedesW140/MercedesW140 Clean.prefab")]
        public void CurrentVehiclesKeepAllRendererMaterials(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/" + path);
            Assert.That(prefab, Is.Not.Null);
            var renderers = prefab.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers, Is.Not.Empty);
            foreach (var renderer in renderers)
                Assert.That(renderer.sharedMaterials.All(material => material && material.shader),
                    Is.True, renderer.name + " has a missing material or shader");
        }
    }
}
