using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class ModelViewerTests
    {
        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator BurntCrateIsASeparateCollapsedModel()
        {
            yield return new UnityEngine.TestTools.EnterPlayMode();
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(SceneModeSwitch.ViewerPath);
            yield return null;
            var viewer = Object.FindFirstObjectByType<ModelViewer>();
            int index = System.Array.FindIndex(viewer.entries, e => e.label == BurntCrate.Label);
            Assert.Greater(index, 0);
            Assert.AreEqual("Деревянный ящик", viewer.entries[index - 1].label);
            viewer.Select(index);
            yield return null;
            var remains = Object.FindFirstObjectByType<BurntCrate>();
            var renderer = remains.GetComponent<MeshRenderer>();
            Assert.IsFalse(ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader));
            Assert.That(renderer.bounds.size.y, Is.InRange(.06f, .16f));
            Assert.Greater(renderer.bounds.size.x, .55f);
            Assert.IsNull(remains.GetComponent<CrateImpact>());
            viewer.Select(index - 1);
            yield return null;
            Assert.IsTrue(Object.FindFirstObjectByType<MarketCrate>());
            Assert.IsFalse(remains);
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }

        [Test]
        public void SixMouldingsFollowEachPanel()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2106/VAZ2106 Parked.prefab");
            foreach (var side in new[] { "L", "R" })
            {
                var strips = prefab.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(r => r.name == $"Moulding_{side}_Fittings")
                    .OrderBy(r => r.bounds.center.z).ToArray();
                CollectionAssert.AreEqual(new[] { "Body", "Door_R" + side, "Door_F" + side, "Fender_F" + side },
                    strips.Select(r => r.transform.parent.name));
                foreach (var strip in strips)
                {
                    Assert.Greater(strip.sharedMaterial.GetFloat("_Metallic"), .8f);
                    Assert.AreEqual(side == "L" ? -1 : 1, Mathf.Sign(strip.bounds.center.x));
                }
                for (int i = 1; i < strips.Length; i++)
                    Assert.That(strips[i].bounds.min.z - strips[i-1].bounds.max.z, Is.InRange(.005f, .03f));
            }
        }

        [TestCase("VAZ2106", "425 Адриатика")]
        [TestCase("VAZ2109", "105 Франкония")]
        public void PaletteRepaintsOnlyBodyPanels(string model, string initialColour)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/{model}/{model} Parked.prefab");
            var car = Object.Instantiate(prefab);
            try
            {
                var paint = car.GetComponent<VehiclePaint>();
                Assert.That(paint.palette.Distinct().Count(), Is.EqualTo(model == "VAZ2109" ? 11 : 17));
                if (model == "VAZ2109")
                {
                    Assert.That(paint.palette.Take(10).Select(m => m.name.Replace("VAZ2106 Paint ", "").Substring(0, 3)),
                        Is.EquivalentTo(new[] { "105", "107", "170", "277", "280", "420", "421", "448", "449", "690" }));
                }
                var livery = paint.palette.Last();
                Assert.That(livery.name, Is.EqualTo("Милиция"));
                Assert.That(livery.IsKeywordEnabled("_SIDE_LIVERY"), Is.True);
                Assert.That(livery.GetTexture("_SideMask"), Is.Not.Null);
                Assert.That(ShaderUtil.ShaderHasError(livery.shader), Is.False);
                Assert.That(paint.palette.Take(paint.palette.Length - 1).Any(m => m.IsKeywordEnabled("_SIDE_LIVERY")), Is.False);
                Assert.That(paint.ColourName, Is.EqualTo(initialColour));
                var initial = paint.palette[paint.colourIndex];
                var panels = car.GetComponentsInChildren<MeshRenderer>(true).ToDictionary(r => r, r => r.sharedMaterials);
                Assert.That(panels.Where(p => p.Value.Contains(initial)).Select(p => p.Key.name),
                    Is.EquivalentTo(model == "VAZ2109"
                        ? new[] { "Body", "Hood", "Hood_Inner", "EngineBay", "Grille", "Trunk", "Door_FL", "Door_FR", "Door_RL", "Door_RR" }
                        : new[] { "Body", "Hood", "Trunk", "Fender_FL", "Fender_FR", "Door_FL", "Door_FR", "Door_RL", "Door_RR" }));
                int start = paint.colourIndex;
                for (int step = 1; step <= paint.palette.Length; step++)
                {
                    var colour = paint.palette[(start + step) % paint.palette.Length];
                    Assert.That(colour && colour.shader, Is.True);
                    paint.Apply(paint.colourIndex + 1);
                    foreach (var panel in panels)
                        Assert.That(panel.Key.sharedMaterials, Is.EqualTo(panel.Value.Select(m => m == initial ? colour : m)), panel.Key.name);
                }
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void PlacedKioskRestoresSettingsAfterRotationAndCanRevertToOriginal()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/KioskModel/Refined/Продукты.prefab");
            var kiosk = Object.Instantiate(prefab, new Vector3(22, 1, -31), Quaternion.Euler(0, 68, 0));
            try
            {
                var shell = kiosk.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Kiosk_OriginalShell");
                var original = shell.sharedMaterial;
                var stock = kiosk.GetComponentsInChildren<MeshRenderer>().First(r => r.name.StartsWith("Stock_"));
                var position = stock.transform.position;
                KioskAppearance.ApplyTo(kiosk, default);
                Assert.AreSame(original, shell.sharedMaterial);
                var settings = new KioskPreview.Settings { press = true, width = 4.65f, colour = 2, wear = .73f };
                KioskAppearance.ApplyTo(kiosk, JsonUtility.FromJson<KioskPreview.Settings>(JsonUtility.ToJson(settings)));
                Assert.NotNull(kiosk.GetComponentInChildren<KioskPress>());
                Assert.False(stock.gameObject.activeInHierarchy);
                Assert.That(shell.sharedMaterial.GetFloat("_Wear"), Is.EqualTo(.73f).Within(.001f));
                Assert.That(shell.sharedMaterial.GetColor("_Paint").a, Is.EqualTo(1f));
                Assert.That(kiosk.transform.localScale.x * KioskPreview.BaseWidth, Is.EqualTo(4.65f).Within(.001f));
                settings.press = false;
                KioskAppearance.ApplyTo(kiosk, settings);
                Assert.True(stock.gameObject.activeInHierarchy);
                Assert.That(kiosk.GetComponentsInChildren<MeshRenderer>()
                    .Count(r => r.transform.parent.name.StartsWith("Стойка витрины")), Is.EqualTo(2));
                KioskAppearance.ApplyTo(kiosk, default);
                Assert.That(shell.sharedMaterial.GetFloat("_Wear"), Is.Zero);
                Assert.That(shell.sharedMaterial.GetColor("_Paint").a, Is.Zero);
                Assert.That(Vector3.Distance(position, stock.transform.position), Is.LessThan(.001f));
                Assert.AreEqual(Vector3.one, kiosk.transform.localScale);
            }
            finally { Object.DestroyImmediate(kiosk); }
        }

        [Test]
        public void KioskPreviewPreservesLightsAndStockWhenWidened()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/KioskModel/Refined/Продукты.prefab");
            var kiosk = Object.Instantiate(prefab);
            var preview = new KioskPreview(kiosk);
            try
            {
                var shell = kiosk.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Kiosk_OriginalShell");
                var material = shell.sharedMaterial;
                Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
                Assert.That(material.GetColor("_Paint").a, Is.Zero);
                var lights = kiosk.GetComponentsInChildren<Light>();
                var colours = lights.Select(l => l.color).ToArray();
                var stock = kiosk.GetComponentsInChildren<MeshRenderer>().First(r => r.name.StartsWith("Stock_"));
                var bounds = stock.bounds;
                var snow = kiosk.GetComponentInChildren<CourtyardPropSnow>();
                snow.SetDepth(.04f);
                preview.SetWidth(KioskPreview.MaxWidth);
                preview.SetWear(.85f);
                preview.NextColour();
                Assert.That(material.GetColor("_Paint").a, Is.EqualTo(1f));
                Assert.That(preview.Wear, Is.EqualTo(.85f).Within(.001f));
                Assert.That(material.GetFloat("_WidthScale"), Is.EqualTo(1.5f).Within(.001f));
                Assert.That(shell.bounds.size.x, Is.EqualTo(4.8f).Within(.002f));
                Assert.That(snow.transform.Find("Снег на объекте").GetComponent<Renderer>().bounds.size.x,
                    Is.EqualTo(4.8f).Within(.002f));
                Assert.That(stock.bounds.size.x, Is.EqualTo(bounds.size.x).Within(.001f));
                Assert.That(stock.bounds.center.x, Is.Not.EqualTo(bounds.center.x).Within(.001f));
                Assert.That(lights.Length, Is.EqualTo(3));
                Assert.That(lights.Select(l => l.color), Is.EqualTo(colours));
                Assert.That(lights.All(l => l.type == LightType.Spot), Is.True);
                preview.SetWidth(KioskPreview.BaseWidth);
                Assert.That(material.GetFloat("_WidthScale"), Is.EqualTo(1f));
                Assert.That(stock.bounds.center.x, Is.EqualTo(bounds.center.x).Within(.001f));
                for (int i = 1; i < 6; i++) preview.NextColour();
                Assert.That(material.GetColor("_Paint").a, Is.Zero);
            }
            finally { preview.Release(); Object.DestroyImmediate(kiosk); }
        }

        [Test]
        public void KioskWidthFillsShelvesAndRestoresOriginalDisplay()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/KioskModel/Refined/Продукты.prefab");
            var kiosk = Object.Instantiate(prefab);
            MeshRenderer[] Stock() => kiosk.GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.name.StartsWith("Stock_")).ToArray();
            var initial = Stock().ToDictionary(r => r, r => r.bounds.center);
            var preview = new KioskPreview(kiosk);
            try
            {
                int poolSize = kiosk.GetComponentsInChildren<MeshRenderer>(true).Length;
                int count = initial.Count;
                for (int step = 32; step <= 48; step++)
                {
                    float width = step / 10f;
                    preview.SetWidth(width);
                    var stock = Stock();
                    Assert.That(stock.Length, Is.GreaterThanOrEqualTo(count), $"Width {width}");
                    count = stock.Length;
                    var posts = kiosk.GetComponentsInChildren<MeshRenderer>()
                        .Where(r => r.transform.parent.name.StartsWith("Стойка витрины")).ToArray();
                    Assert.That(posts.Length, Is.EqualTo(width >= KioskPreview.SplitWidth ? 2 : 0));
                    foreach (var post in posts)
                        Assert.That(stock.Any(r => r.bounds.Intersects(post.bounds)), Is.False);
                }
                Assert.That(count, Is.GreaterThan(initial.Count * 1.35f));
                preview.SetWidth(KioskPreview.BaseWidth);
                Assert.That(Stock(), Is.EquivalentTo(initial.Keys));
                foreach (var item in initial)
                    Assert.That(Vector3.Distance(item.Key.bounds.center, item.Value), Is.LessThan(.001f));
                Assert.That(kiosk.GetComponentsInChildren<MeshRenderer>(true).Length, Is.EqualTo(poolSize));
            }
            finally { preview.Release(); Object.DestroyImmediate(kiosk); }
        }

        [Test]
        public void PressReplacesGroceriesAndFillsWiderShelves()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/KioskModel/Refined/Продукты.prefab");
            var kiosk = Object.Instantiate(prefab);
            var preview = new KioskPreview(kiosk);
            try
            {
                int Groceries() => kiosk.GetComponentsInChildren<MeshRenderer>().Count(r => r.name.StartsWith("Stock_"));
                Assert.That(preview.IsPress, Is.False);
                preview.SetWear(.6f);
                preview.NextColour();
                preview.SetPress(true);
                Assert.That(Groceries(), Is.Zero);
                var sign = kiosk.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Kiosk_OriginalShell").sharedMaterial;
                Assert.That(sign.GetTexture("_PressSign").name, Is.EqualTo("KioskPressSign"));
                Assert.That(sign.GetFloat("_Press"), Is.EqualTo(1f));
                var rack = kiosk.GetComponentInChildren<KioskPress>();
                Assert.That(rack.GetComponent<MeshRenderer>().sharedMaterial.mainTexture.name, Is.EqualTo("KioskPressCovers"));
                var mesh = rack.GetComponent<MeshFilter>().sharedMesh;
                int original = mesh.vertexCount;
                Assert.That(original, Is.GreaterThan(0));
                preview.SetWidth(KioskPreview.MaxWidth);
                Assert.That(mesh.vertexCount, Is.GreaterThan(original));
                Assert.That(mesh.vertices.Any(v => Mathf.Abs(v.x) < .6f && v.y < 1.48f), Is.False);
                preview.SetPress(false);
                Assert.That(Groceries(), Is.GreaterThan(71));
                Assert.That(rack.gameObject.activeSelf, Is.False);
                Assert.That(sign.GetFloat("_Press"), Is.Zero);
                Assert.That(preview.ColourName, Is.EqualTo("Вишнёвая"));
                Assert.That(preview.Wear, Is.EqualTo(.6f).Within(.001f));
            }
            finally { preview.Release(); Object.DestroyImmediate(kiosk); }
        }

        [Test]
        public void SubstationSnowFormsADriftWithLowEdges()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Driving.Editor.SubstationInstaller.PrefabPath);
            var station = Object.Instantiate(prefab);
            try
            {
                var snow = station.GetComponent<CourtyardPropSnow>();
                snow.SetDepth(.12f);
                var cover = station.transform.Find("Снег на объекте").GetComponent<MeshRenderer>();
                var mesh = cover.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.bounds.size.x, Is.EqualTo(6.13f).Within(.002f));
                Assert.That(mesh.bounds.size.z, Is.EqualTo(4.13f).Within(.002f));
                var top = mesh.vertices.Take(mesh.vertexCount / 2).ToArray();
                var rim = top.Where(p => Mathf.Abs(p.x) > 3.06f || Mathf.Abs(p.z) > 2.06f);
                var middle = top.Where(p => Mathf.Abs(p.x) < 1.5f && Mathf.Abs(p.z) < 1.5f);
                var drift = top.Where(p => p.x > 2f && p.x < 2.65f && Mathf.Abs(p.z) < 1.5f);
                Assert.That(middle.Average(p => p.y) - rim.Average(p => p.y), Is.GreaterThan(.05f));
                Assert.That(drift.Average(p => p.y) - middle.Average(p => p.y), Is.GreaterThan(.025f));
                Assert.That(middle.Max(p => p.y) - middle.Min(p => p.y), Is.GreaterThan(.05f));
                snow.SetDepth(0);
                Assert.IsFalse(cover.enabled);
            }
            finally { Object.DestroyImmediate(station); }
        }

        [Test]
        public void KioskSnowCoversOnlyTheEntireCanopy()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/KioskModel/Refined/Продукты.prefab");
            var kiosk = Object.Instantiate(prefab);
            try
            {
                var snow = kiosk.GetComponentsInChildren<CourtyardPropSnow>(true).Single();
                snow.SetDepth(.02f);
                var cover = snow.transform.Find("Снег на объекте").GetComponent<MeshRenderer>();
                Assert.That(cover.enabled, Is.True);
                Assert.That(cover.bounds.min.y, Is.GreaterThan(2.4f));
                Assert.That(cover.bounds.size.x, Is.EqualTo(3.2f).Within(.002f));
                Assert.That(cover.bounds.size.z, Is.EqualTo(2.86f).Within(.002f));
                var mesh = cover.GetComponent<MeshFilter>().sharedMesh;
                var points = mesh.vertices.Select(cover.transform.TransformPoint).ToArray();
                var indices = mesh.triangles;
                float area = 0;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = points[indices[i]];
                    area += Vector3.Cross(points[indices[i+1]] - a, points[indices[i+2]] - a).y * .5f;
                }
                Assert.That(area, Is.EqualTo(3.2f * 2.86f).Within(.005f));
                // Remove the canopy slope before comparing the snow relief.
                snow.SetDepth(.1f);
                var top = mesh.vertices.Take(mesh.vertexCount / 2).Select(cover.transform.TransformPoint).ToArray();
                float Depth(Vector3 p) => p.y - Mathf.Min(2.654f, 2.581f + .055f * p.z);
                var middle = top.Where(p => Mathf.Abs(p.x) < .8f && Mathf.Abs(p.z) < 1f).Select(Depth).ToArray();
                var edge = top.Where(p => Mathf.Abs(p.x) > 1.59f).Select(Depth);
                Assert.That(middle.Max() - middle.Min(), Is.GreaterThan(.035f));
                Assert.That(edge.Average(), Is.LessThan(middle.Average() * .65f));
                snow.SetDepth(0);
                Assert.That(cover.enabled, Is.False);
            }
            finally { Object.DestroyImmediate(kiosk); }
        }

        [TestCase("CigaretteLit", .080f, true)]
        [TestCase("CigaretteButt", .028f, false)]
        public void CigarettesShareFilterPivotAndOnlyLitTipSmokes(string model, float length, bool lit)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/Cigarette/{model}.prefab");
            var bounds = prefab.GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.That(bounds.max.x, Is.EqualTo(0f).Within(.0001f));
            Assert.That(bounds.size.x, Is.EqualTo(length).Within(.001f));
            Assert.Less(ModelViewer.FitDistance(bounds.size, 40, 1), 2f * length);
            var material = prefab.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.NotNull(material.mainTexture);
            Assert.AreEqual(lit, material.IsKeywordEnabled("_EMISSION"));
            var smoke = prefab.GetComponentInChildren<ParticleSystem>(true);
            Assert.AreEqual(lit, smoke != null);
            if (!lit) return;
            Assert.NotNull(material.GetTexture("_EmissionMap"));
            Assert.IsTrue(smoke.main.playOnAwake && smoke.main.loop);
            Assert.That(smoke.transform.localPosition.x, Is.EqualTo(-length).Within(.006f));
        }

        [Test] public void CameraDistanceFitsTallAndWideModels()
        {
            float tall = ModelViewer.FitDistance(new Vector3(1, 10, 1), 60f, 1f);
            float wide = ModelViewer.FitDistance(new Vector3(10, 1, 1), 60f, 1f);
            Assert.That(tall, Is.GreaterThan(8f));
            Assert.That(wide, Is.GreaterThan(8f));
        }
    }
}
