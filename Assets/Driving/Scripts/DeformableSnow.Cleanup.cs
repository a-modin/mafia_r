using System.Collections.Generic;
using Driving.Streets;
using UnityEngine;

namespace Driving
{
    public sealed partial class DeformableSnow
    {
        // Match the street renderer's 10 m tiles. Four 5 m courtyard tiles share one region.
        const int RegionSize = StreetMesh.Size;

        internal static bool KeepRegion(Vector2 origin, Vector3 focus, Plane[] planes)
        {
            var bounds = new Bounds(new Vector3(origin.x + RegionSize / 2f, 0, origin.y + RegionSize / 2f),
                new Vector3(RegionSize + 2f, 8f, RegionSize + 2f));
            return NearbyActors.Keep(bounds, focus, planes);
        }

        // A long drive can generate millions of individual samples. Drop whole
        // dictionaries so the backing arrays can be collected without scanning every rut.
        sealed class SnowSamples<T>
        {
            readonly int span;
            readonly Dictionary<Vector2Int, Dictionary<Vector2Int, T>> regions = new();
            readonly List<Vector2Int> expired = new();
            Vector2Int last;
            Dictionary<Vector2Int, T> current;
            public int Count { get; private set; }

            public SnowSamples(float step) => span = Mathf.RoundToInt(RegionSize / step);

            Dictionary<Vector2Int, T> Region(Vector2Int key, bool create)
            {
                var id = new Vector2Int(Mathf.FloorToInt(key.x / (float)span), Mathf.FloorToInt(key.y / (float)span));
                if (current != null && last == id) return current;
                last = id;
                if (!regions.TryGetValue(id, out current) && create)
                    regions.Add(id, current = new Dictionary<Vector2Int, T>());
                return current;
            }

            public bool TryGetValue(Vector2Int key, out T value)
            {
                var region = Region(key, false);
                if (region != null) return region.TryGetValue(key, out value);
                value = default;
                return false;
            }

            public T this[Vector2Int key]
            {
                set
                {
                    var region = Region(key, true);
                    int before = region.Count;
                    region[key] = value;
                    Count += region.Count - before;
                }
            }

            public void Remove(Vector2Int key)
            {
                if (Region(key, false)?.Remove(key) == true) Count--;
            }

            public void Trim(Vector3 focus, Plane[] planes)
            {
                foreach (var id in regions.Keys)
                    if (!KeepRegion((Vector2)id * RegionSize, focus, planes)) expired.Add(id);
                foreach (var id in expired)
                {
                    Count -= regions[id].Count;
                    regions.Remove(id);
                    if (last == id) current = null;
                }
                expired.Clear();
            }

            public void Clear()
            {
                regions.Clear();
                current = null;
                Count = 0;
            }
        }

        internal void TrimTracks(Vector3 focus, Plane[] planes)
        {
            walkingGrooves.Trim(focus, planes);
            offsets.Trim(focus, planes);
            if (streets != null)
            {
                bankHeights.Trim(focus, planes);
                streets.TrimTracks(focus, planes);
                return;
            }

            depths.Trim(focus, planes);
            skidMarks.Trim(focus, planes);
            soles.Trim(focus, planes);
            foreach (var tile in tiles.Values)
            {
                if (!tile.hasTracks && tile.bootBlocks == null && !cutMeshes.ContainsKey(tile) && !dirtyCuts.Contains(tile)) continue;
                var origin = new Vector2(Mathf.Floor(tile.x * TileSize / RegionSize), Mathf.Floor(tile.z * TileSize / RegionSize)) * RegionSize;
                if (KeepRegion(origin, focus, planes)) continue;

                dirty.Remove(tile);
                dirtyCuts.Remove(tile);
                if (cutMeshes.Remove(tile, out var cut)) Release(cut);
                if (tile.mask)
                {
                    tile.filter.GetComponent<Renderer>().SetPropertyBlock(null);
                    Release(tile.mask);
                    tile.mask = null;
                    tile.maskPixels = null;
                }
                tile.hasTracks = tile.hasSkidMarks = false;
                tile.minX = tile.minZ = tile.trackMinX = tile.trackMinZ = Cells;
                tile.maxX = tile.maxZ = tile.trackMaxX = tile.trackMaxZ = 0;
                // Preserve authored road geometry, raised ground and permanent wear.
                if (network == null && tile.mesh)
                {
                    if (tile.varyingHeight || tile.profile != null)
                    {
                        tile.minX = tile.minZ = 0;
                        tile.maxX = tile.maxZ = Cells;
                        dirty.Add(tile);
                    }
                    else
                    {
                        Release(tile.mesh);
                        tile.mesh = null;
                        tile.vertices = tile.normals = null;
                        tile.colors = null;
                        DetailedTileCount--;
                    }
                }
                tile.filter.sharedMesh = tile.mesh ? tile.mesh : flat;
                tile.bootBlocks = null;
                InvalidateBootMesh(tile);
                if (counterTiles.ContainsKey(tile)) continue;
                dirtyBoots.Remove(tile);
                pendingDetail.Remove(tile);
                bootTiles.Remove(tile);
                Release(tile.bootMesh);
                tile.bootMesh = null;
            }
        }
    }
}
