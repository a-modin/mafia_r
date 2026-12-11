using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class EngineCharringTests
    {
        [TestCase(70)]
        [TestCase(100)]
        public void FittedEngineCharsWithTheVehicleAndRestoresWithoutChangingOtherCars(int soot)
        {
            const string path = "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab";
            var car = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var engine = car.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "VAZ2107 Engine Assembly");
                var finish = car.GetComponent<VehicleGrime>();
                finish.enabled = false; finish.enabled = true;
                var material = engine.sharedMaterial;
                var originalColor = material.color;
                var originalTexture = material.mainTexture;
                var block = new MaterialPropertyBlock();
                Color VisibleTint()
                {
                    engine.GetPropertyBlock(block, 0);
                    return block.HasColor("_Color") ? block.GetColor("_Color") : material.color;
                }
                finish.SootPercent = soot;
                var charred = VisibleTint();
                Assert.That(Mathf.Max(charred.r, charred.g, charred.b), Is.LessThan(.05f), "The complete engine assembly should be blackened with the wreck.");
                Assert.That(material.color, Is.EqualTo(originalColor), "A burning car must not darken the shared material used by healthy cars.");
                Assert.That(material.mainTexture, Is.SameAs(originalTexture));
                finish.SootPercent = 0;
                Assert.That(VisibleTint(), Is.EqualTo(originalColor), "Repair should restore the original engine finish.");
            }
            finally { PrefabUtility.UnloadPrefabContents(car); }
        }
    }
}
