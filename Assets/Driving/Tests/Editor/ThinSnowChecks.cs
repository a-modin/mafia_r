using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    internal static class ThinSnowChecks
    {
        // Sample rectangles are in car-local millimetres. Avoid raised accessories.
        internal static IEnumerator Verify(string model,
            params (string part, string layer, int x0, int x1, int z0, int z1)[] regions)
        {
            var car = Object.FindFirstObjectByType<VehicleInput>().vehicles.Single(c => c.transform.Find(model));
            var surfaces = car.transform.Find(model).GetComponentsInChildren<MeshFilter>(true);
            var snow = car.GetComponent<VehicleSnowCover>();
            var previous = VehicleLod.Mode;
            try
            {
                foreach (var mode in new[] { VehicleLod.Detail.Full, VehicleLod.Detail.Low })
                {
                    VehicleLod.Mode = mode;
                    yield return new WaitForSecondsRealtime(.65f);
                    Assert.AreEqual(mode == VehicleLod.Detail.Low, car.GetComponent<VehicleLod>().DistantSnow);
                    foreach (int percent in new[] { 51, 50, 25 })
                    {
                        snow.SetRemainingPercent(percent);
                        foreach (var region in regions)
                        {
                            // At 50% the screens switch from the drift to a separate film.
                            if (region.layer.StartsWith("Glass_") && percent <= 50) continue;
                            Check(region);
                        }
                    }
                    snow.SetRemainingPercent(100);
                    snow.ShedSnow(car.transform.forward * 12f, 3.6f);
                    Assert.AreEqual(49, snow.RemainingPercent);
                    foreach (var region in regions)
                        if (region.part == region.layer && (region.layer is "Hood" or "Body"))
                            Check(region);
                }
            }
            finally { VehicleLod.Mode = previous; }

            void Check((string part, string layer, int x0, int x1, int z0, int z1) region)
            {
                var (part, layer, x0, x1, z0, z1) = region;
                // Raycast the actual LOD triangles, including points between snow vertices.
                // The shader can erode these triangles only below 50% coverage.
                var panel = surfaces.Single(f => f.name == part);
                var cap = surfaces.Single(f => f.name == $"Снег · {model} {layer}");
                var renderer = cap.GetComponent<MeshRenderer>();
                Assert.IsTrue(renderer.enabled);
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                Assert.AreEqual(snow.RemainingPercent < 50, block.GetFloat("_SnowLost") > 0);
                var surface = Probe(panel);
                var sheet = Probe(cap);
                try
                {
                    Physics.SyncTransforms();
                    int count = 0;
                    float min = float.PositiveInfinity;
                    var worst = Vector2Int.zero;
                    for (int x = x0; x <= x1; x += 10)
                    for (int z = z0; z <= z1; z += 10)
                    {
                        var ray = new Ray(car.transform.TransformPoint(x * .001f, 2, z * .001f), -car.transform.up);
                        if (!surface.Raycast(ray, out var metal, 1.5f)) continue;
                        if (!sheet.Raycast(ray, out var hit, 1.5f)) Assert.Fail($"Snow missing on {layer} at {x}, {z} mm");
                        float gap = metal.distance - hit.distance;
                        if (gap < min) { min = gap; worst = new Vector2Int(x, z); }
                        count++;
                    }
                    Assert.Greater(count, 500, $"{model} {layer} has too few surface hits");
                    string sample = $"{VehicleLod.Mode} {part}/{layer} at {snow.RemainingPercent}%";
                    Debug.Log($"{model} snow {sample}, {count} rays, min {min * 1000:F2} mm at {worst} mm");
                    Assert.Greater(min, .0005f, $"{sample} at {worst} mm");
                }
                finally { Object.DestroyImmediate(surface.gameObject); Object.DestroyImmediate(sheet.gameObject); }
            }

            MeshCollider Probe(MeshFilter source)
            {
                var probe = new GameObject("Snow surface probe").AddComponent<MeshCollider>();
                probe.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                probe.transform.localScale = source.transform.lossyScale;
                probe.sharedMesh = source.sharedMesh;
                return probe;
            }
        }
    }
}
