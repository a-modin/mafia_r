using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Tests
{
    public sealed class CityShaderWarmupTests
    {
        [Test]
        public void WarmsCityPassesIncludingBusGlassAndTrafficLights()
        {
            var variants = new ShaderVariantCollection();
            try
            {
                CityShaderWarmup.Collect(variants, RenderingPath.DeferredShading, true);
                Assert.AreEqual(4, variants.variantCount);
                Check("BusBellows", PassType.Deferred, "UNITY_HDR_ON");
                Check("VehicleGlass", PassType.ForwardBase, "DIRECTIONAL");
                Check("TrafficLens", PassType.Deferred, "UNITY_HDR_ON");
                Check("TrafficHalo", PassType.Normal);
                Assert.IsFalse(variants.Contains(new ShaderVariantCollection.ShaderVariant(
                    Shader.Find("Driving/Bus Bellows"), PassType.ForwardBase, "DIRECTIONAL")));
                variants.WarmUp();
                Assert.IsTrue(variants.isWarmedUp);
                Debug.Log($"Warmed {variants.variantCount} variants of {variants.shaderCount} shaders.");
            }
            finally
            {
                Object.DestroyImmediate(variants);
            }

            void Check(string file, PassType pass, params string[] keywords)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>($"Assets/Driving/Shaders/{file}.shader");
                Assert.IsTrue(variants.Contains(new ShaderVariantCollection.ShaderVariant(shader, pass, keywords)), file);
            }
        }
    }
}
