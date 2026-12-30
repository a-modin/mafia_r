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
            // In Play Mode let the editor queue variants on its compiler workers.
#if UNITY_EDITOR
            if (UnityEditor.EditorSettings.asyncShaderCompilation) return;
#endif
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

        // Match city captures, including forward lighting for reflections and transparent glass.
        // Avoid warming the full keyword product (baked lighting, fog, cookies, etc.).
        internal static void Collect(ShaderVariantCollection variants, RenderingPath path, bool hdr)
        {
            AddOpaque("Driving/Bus Bellows");
            AddOpaque("Driving/Traffic lens");
            AddOpaque("Driving/Street Lab");
            AddOpaque("Driving/Courtyard tyre");
            AddOpaque("Driving/Winter tyre");
            AddOpaque("Driving/Winter tyre", "INSTANCING_ON");
            AddOpaque("Driving/Coach hardware", "INSTANCING_ON");
            AddLights("Driving/Coach hardware");
            const string paint = "Driving/Vehicle enamel";
            AddOpaque(paint);
            AddOpaque(paint, "_SIDE_LIVERY");
            AddOpaque(paint, "_PANEL_OCCLUSION");
            AddOpaque(paint, "_SIDE_LIVERY", "_PANEL_OCCLUSION");

            const string glass = "Driving/Vehicle Glass";
            Add(glass, PassType.ForwardBase, "DIRECTIONAL", "LIGHTPROBE_SH");
            Add(glass, PassType.ForwardBase, "DIRECTIONAL", "LIGHTPROBE_SH", "INSTANCING_ON");
            AddLights(glass);
            Add("Driving/Traffic halo", PassType.Normal);

            void AddOpaque(string name, params string[] features)
            {
                if (path == RenderingPath.DeferredShading)
                    Add(name, PassType.Deferred, hdr ? With("LIGHTPROBE_SH", "UNITY_HDR_ON") : With("LIGHTPROBE_SH"));
                Add(name, PassType.ForwardBase, With("DIRECTIONAL", "LIGHTPROBE_SH"));
                Add(name, PassType.ForwardBase, With("DIRECTIONAL", "LIGHTPROBE_SH", "SHADOWS_SCREEN"));
                // ForwardAdd draws individual lights without GPU instancing.
                if (System.Array.IndexOf(features, "INSTANCING_ON") < 0) AddLights(name, features);

                string[] With(params string[] keywords) => Combine(features, keywords);
            }

            void AddLights(string name, params string[] features)
            {
                foreach (string light in new[] { "POINT", "SPOT", "DIRECTIONAL", "POINT_COOKIE" })
                    Add(name, PassType.ForwardAdd, Combine(features, light));
            }

            static string[] Combine(string[] features, params string[] keywords)
            {
                if (features.Length == 0) return keywords;
                int offset = keywords.Length;
                System.Array.Resize(ref keywords, offset + features.Length);
                features.CopyTo(keywords, offset);
                return keywords;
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
