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
                "ВАЗ-2107", "ВАЗ-2106", "ВАЗ-2109", "Mercedes W140 · пять спиц", "Mercedes W140", "Mercedes W140 · новый кузов", "Герой", "Бездомная собака", "Чёрная собака", "Кирпичная хрущёвка",
                "Песочница", "Качели-лодочка", "Разрушенная кирпичная стена", "Трансформаторная подстанция", "Ларёк Продукты", "Металлический гараж", "Гараж-ракушка",
                "Зимняя берёза 1", "Зимняя берёза 2", "Зимняя берёза 3", "Зимняя сирень", "Ель", "Пистолет ТТ",
                "Горящая сигарета", "Бычок"
            }));
            Assert.That(viewer.entries.All(entry => entry.prefab), Is.True);
        }

        [TestCase("Walk", 48)]
        [TestCase("Run", 24)]
        public void StrayDogGaitHasGroundContactAndLoops(string gait, int frames)
        {
            EditorSceneManager.OpenScene("Assets/Driving/Scenes/ModelViewer.unity");
            var viewer = Object.FindFirstObjectByType<ModelViewer>();
            var entry = viewer.entries.Single(e => e.label == "Бездомная собака");
            var clip = entry.animations.Single(c => c.name == gait);
            Assert.That(clip.isLooping, Is.True);
            Assert.That(clip.length, Is.EqualTo(frames / 60f).Within(.001f));
            bool flight = false;
            var dog = Object.Instantiate(entry.prefab);
            Assert.That(dog.GetComponent<Animator>(), Is.Not.Null);
            var skin = dog.GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.That(skin.sharedMaterial.mainTexture, Is.Not.Null);
            var paws = skin.bones.Where(b => b.name.Contains("Paw")).ToArray();
            Assert.That(paws.Length, Is.EqualTo(4));
            var standing = paws.Select(p => p.position).ToArray();
            var lifted = new bool[4];
            var mesh = new Mesh();
            try
            {
                Vector3[] first = null;
                for (int frame = 0; frame <= frames; frame++)
                {
                    clip.SampleAnimation(dog, clip.length * frame / frames);
                    skin.BakeMesh(mesh);
                    var vertices = mesh.vertices;
                    if (frame == 0) first = vertices;
                    if (frame == frames)
                        Assert.That(vertices.Zip(first, Vector3.Distance).Max(), Is.LessThan(.001f));
                    float floor = vertices.Min(v => skin.transform.TransformPoint(v).y);
                    Assert.That(floor, Is.InRange(-.002f, gait == "Run" ? .025f : .002f), $"Frame {frame}");
                    int support = 0;
                    for (int i = 0; i < paws.Length; i++)
                    {
                        var delta = paws[i].position - standing[i];
                        if (delta.y > .035f) lifted[i] = true;
                        if (Mathf.Abs(delta.y) < .002f) support++;
                        Assert.That(Mathf.Abs(delta.x), Is.LessThan(.003f));
                    }
                    if (support == 0 && floor > .001f) flight = true;
                    else Assert.That(support, Is.GreaterThanOrEqualTo(2));
                }
                Assert.That(flight, Is.EqualTo(gait == "Run"));
                Assert.That(lifted.All(value => value), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(dog);
            }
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
