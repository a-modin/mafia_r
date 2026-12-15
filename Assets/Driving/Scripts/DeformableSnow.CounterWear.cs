using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class DeformableSnow
    {
        // A temporary wear layer follows each counter independently of real foot and tyre tracks.
        const float CounterRadius = 1.55f;
        readonly Dictionary<KioskSnowWear, CounterPatch> counters = new();
        readonly Dictionary<Tile, List<CounterPatch>> counterTiles = new();

        sealed class CounterPatch
        {
            internal Vector2 center, right;
            internal readonly List<Tile> tiles = new();

            internal float Weight(float x, float z)
            {
                var delta = new Vector2(x, z) - center;
                float u = Vector2.Dot(delta, right);
                float v = right.x * delta.y - right.y * delta.x;
                if (Mathf.Abs(u) > 1.30f || Mathf.Abs(v) > 1.18f) return 0f;
                float grain = Mathf.PerlinNoise(8f + 5.2f * u, 13f + 4.7f * v);
                float distance = Mathf.Sqrt(u * u / 1.27f + v * v / .68f);
                float worn = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.48f, 1.02f + .10f * grain, distance));
                return worn * (.67f + .29f * grain);
            }
        }

        internal void RemoveCounterWear(KioskSnowWear owner)
        {
            if (!counters.Remove(owner, out var patch)) return;
            foreach (var tile in patch.tiles)
            {
                var patches = counterTiles[tile];
                patches.Remove(patch);
                if (patches.Count == 0) counterTiles.Remove(tile);
                InvalidateBootMesh(tile);
            }
        }

        internal void SetCounterWear(KioskSnowWear owner, Vector3 center, Vector3 right)
        {
            RemoveCounterWear(owner);
            var patch = new CounterPatch { center = new Vector2(center.x, center.z), right = new Vector2(right.x, right.z).normalized };
            counters.Add(owner, patch);
            for (int z = Mathf.FloorToInt((center.z-CounterRadius)/TileSize); z <= Mathf.FloorToInt((center.z+CounterRadius)/TileSize); z++)
            for (int x = Mathf.FloorToInt((center.x-CounterRadius)/TileSize); x <= Mathf.FloorToInt((center.x+CounterRadius)/TileSize); x++)
            {
                if (!tiles.TryGetValue(new Vector2Int(x,z), out var tile)) continue;
                if (!counterTiles.TryGetValue(tile, out var patches)) counterTiles.Add(tile, patches = new List<CounterPatch>());
                patches.Add(patch);
                patch.tiles.Add(tile);
                bootTiles.Add(tile);
                InvalidateBootMesh(tile);
            }
        }

        static float CounterWeight(List<CounterPatch> patches, float x, float z)
        {
            float weight = 0;
            if (patches != null)
                foreach (var patch in patches) weight = Mathf.Max(weight, patch.Weight(x,z));
            return weight;
        }

        static float CounterSink(float weight, float layer) => weight * Mathf.Min(.095f, .65f * Mathf.Max(0, layer - Residual));
    }
}
