using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class EngineCharringTests
    {
        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator MercedesBlastCharsFittingsAndFoldsGrilleUntilRepair()
        {
            yield return new UnityEngine.TestTools.EnterPlayMode();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/MercedesW140/MercedesW140 FiveSpoke.prefab");
            var car = Object.Instantiate(prefab, new Vector3(20f, .1f, 0), Quaternion.identity);
            yield return null;
            var damage = car.GetComponent<VehicleDamage>();
            var parts = car.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.name is "Grille" or "Cabin" or "Cylinder Block" or "BayAccessories" or "EngineBay" or "Exhaust_Tips").ToArray();
            Assert.That(parts.Length, Is.EqualTo(6));
            var grille = parts.Single(r => r.name == "Grille").GetComponent<MeshFilter>();
            var original = grille.sharedMesh.vertices;
            var chrome = grille.GetComponent<MeshRenderer>().sharedMaterial;
            var gloss = chrome.GetFloat("_Glossiness");
            damage.Explode(0);
            var bent = grille.sharedMesh.vertices;
            float dent = 0f;
            for (int i = 0; i < bent.Length; i++)
                dent = Mathf.Max(dent, grille.transform.TransformVector(bent[i] - original[i]).magnitude);
            Assert.That(dent, Is.GreaterThan(.05f));
            var block = new MaterialPropertyBlock();
            foreach (var part in parts)
            {
                var slots = part.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i].shader.name != "Standard") continue;
                    part.GetPropertyBlock(block, i);
                    Assert.That(block.HasColor("_Color"), Is.True, slots[i].name);
                    Assert.That(block.GetColor("_Color").maxColorComponent, Is.LessThan(.05f), slots[i].name);
                    Assert.That(block.GetFloat("_Metallic"), Is.EqualTo(.9f).Within(.001f));
                    Assert.That(block.GetFloat("_Glossiness"), Is.LessThan(.1f));
                }
            }
            Assert.That(chrome.GetFloat("_Glossiness"), Is.EqualTo(gloss));
            damage.Restore();
            grille.GetComponent<MeshRenderer>().GetPropertyBlock(block, 0);
            Assert.That(block.isEmpty, Is.True);
            Assert.That(grille.sharedMesh.vertices, Is.EqualTo(original));
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }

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
