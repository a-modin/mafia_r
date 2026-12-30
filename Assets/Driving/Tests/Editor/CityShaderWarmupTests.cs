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
                Assert.That(variants.variantCount, Is.InRange(60, 80));
                Check("BusBellows", PassType.Deferred, "LIGHTPROBE_SH", "UNITY_HDR_ON");
                Check("VehicleGlass", PassType.ForwardBase, "DIRECTIONAL", "LIGHTPROBE_SH");
                Check("VehicleGlass", PassType.ForwardAdd, "SPOT");
                Check("VehicleEnamel", PassType.ForwardAdd, "_SIDE_LIVERY", "POINT_COOKIE");
                Check("VehicleEnamel", PassType.ForwardBase, "_PANEL_OCCLUSION", "DIRECTIONAL", "LIGHTPROBE_SH", "SHADOWS_SCREEN");
                Check("WinterTyre", PassType.Deferred, "INSTANCING_ON", "LIGHTPROBE_SH", "UNITY_HDR_ON");
                Check("TrafficLens", PassType.Deferred, "LIGHTPROBE_SH", "UNITY_HDR_ON");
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
