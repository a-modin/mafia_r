using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class ModelViewerTests
    {
        [TestCase("VAZ2106", "425 Адриатика")]
        [TestCase("VAZ2109", "105 Франкония")]
        public void PaletteRepaintsOnlyBodyPanels(string model, string initialColour)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/{model}/{model} Parked.prefab");
            var car = Object.Instantiate(prefab);
            try
            {
                var paint = car.GetComponent<VehiclePaint>();
                Assert.That(paint.palette.Distinct().Count(), Is.EqualTo(model == "VAZ2109" ? 11 : 16));
                if (model == "VAZ2109")
                {
                    Assert.That(paint.palette.Take(10).Select(m => m.name.Replace("VAZ2106 Paint ", "").Substring(0, 3)),
                        Is.EquivalentTo(new[] { "105", "107", "170", "277", "280", "420", "421", "448", "449", "690" }));
                    var livery = paint.palette.Last();
                    Assert.That(livery.name, Is.EqualTo("Милиция"));
                    Assert.That(livery.IsKeywordEnabled("_SIDE_LIVERY"), Is.True);
                    Assert.That(livery.GetTexture("_SideMask"), Is.Not.Null);
                    Assert.That(ShaderUtil.ShaderHasError(livery.shader), Is.False);
                    Assert.That(paint.palette.Take(10).Any(m => m.IsKeywordEnabled("_SIDE_LIVERY")), Is.False);
                }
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

        [Test] public void CameraDistanceFitsTallAndWideModels()
        {
            float tall = ModelViewer.FitDistance(new Vector3(1, 10, 1), 60f, 1f);
            float wide = ModelViewer.FitDistance(new Vector3(10, 1, 1), 60f, 1f);
            Assert.That(tall, Is.GreaterThan(8f));
            Assert.That(wide, Is.GreaterThan(8f));
        }
    }
}
