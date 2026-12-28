using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    internal static class CityShaderWarmup
    {
        static readonly ProfilerMarker Marker = new("Driving.CityShaderWarmup");

        internal static void Run(Camera camera)
        {
            if (!camera || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            using var sample = Marker.Auto();
            var variants = new ShaderVariantCollection();
            try
            {
                Collect(variants, camera.actualRenderingPath, camera.allowHDR);
                if (variants.variantCount > 0) variants.WarmUp();
            }
            finally
            {
                Object.Destroy(variants);
            }
        }

        // Keep startup bounded to one primary pass per shader, even on a cold shader cache.
        internal static void Collect(ShaderVariantCollection variants, RenderingPath path, bool hdr)
        {
            AddOpaque("Driving/Bus Bellows");
            AddOpaque("Driving/Traffic lens");
            Add("Driving/Vehicle Glass", PassType.ForwardBase, "DIRECTIONAL");
            Add("Driving/Traffic halo", PassType.Normal);

            void AddOpaque(string name)
            {
                if (path != RenderingPath.DeferredShading) Add(name, PassType.ForwardBase, "DIRECTIONAL");
                else if (hdr) Add(name, PassType.Deferred, "UNITY_HDR_ON");
                else Add(name, PassType.Deferred);
            }

            void Add(string name, PassType pass, params string[] keywords)
            {
                var shader = Shader.Find(name);
                if (!shader || !shader.isSupported) return;
                try
                {
                    variants.Add(new ShaderVariantCollection.ShaderVariant(shader, pass, keywords));
                }
                catch (System.ArgumentException)
                {
                    Debug.LogWarning($"Skipped unsupported {name} {pass} ({string.Join(", ", keywords)})");
                }
            }
        }
    }
}
