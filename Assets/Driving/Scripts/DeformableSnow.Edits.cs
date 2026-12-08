using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    public sealed partial class DeformableSnow
    {
        readonly HashSet<Vector2Int> editedTiles = new();

        internal bool CanEditTerrain => network != null;

        internal bool ApplyTerrainEdits(IReadOnlyList<GroundEdit> edits)
        {
            if (!CanEditTerrain || edits.Count == 0) return false;

            editedTiles.Clear();
            network.ApplyEdits(edits, editedTiles, MaximumDepth);
            if (network.AuthoredRoads) networkMaterial.SetTexture("_AuthoredRoads", network.AuthoredRoads);
            if (network.JunctionTracks) networkMaterial.SetTexture("_JunctionTracks", network.JunctionTracks);
            RebuildEditedTerrain(editedTiles);
            return editedTiles.Count != 0;
        }

        void RebuildEditedTerrain(IEnumerable<Vector2Int> changed)
        {
            foreach (var key in changed)
            {
                if (!tiles.TryGetValue(key, out var tile)) continue;
                var renderer = tile.filter.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = networkMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                if (cutMeshes.Remove(tile, out var cut)) Release(cut);
                dirtyCuts.Remove(tile);
                for (int z = 0; z <= CutCells; z++)
                for (int x = 0; x <= CutCells; x++)
                    offsets.Remove(new Vector2Int(key.x * CutCells + x, key.y * CutCells + z));

                Release(tile.mesh);
                tile.vertices = null;
                tile.normals = null;
                tile.mesh = network.MakeSurface(key.x, key.y, TileSize, tile.baseY, true, tile.varyingHeight,
                    VisualBaseHeight, out tile.roadHeights, out tile.roadSlopes);
                if (tile.mesh) tile.ApplyRoadHeight(MaximumDepth);
                tile.filter.sharedMesh = tile.mesh ? tile.mesh : flat;
                RebuildBank(key);
                if (tile.bootMesh) dirtyBoots.Add(tile);
            }
            FlushBootMeshes();
        }

        internal RoadJoin FindRoadJoin(Vector2 point, out Vector2 snapped)
        {
            snapped = point;
            return network?.FindRoadJoin(point, out snapped);
        }

        void RebuildBank(Vector2Int key)
        {
            if (!bankColliders) return;
            if (bankSupports.Remove(key, out var previous)) previous.Release();
            var mesh = network.MakeShoulder(key.x, key.y);
            if (!mesh) return;
            var root = new GameObject($"Shoulder {key.x},{key.y}");
            root.transform.SetParent(bankColliders, false);
            var bank = new BankSupport(root.AddComponent<MeshCollider>(), mesh);
            bank.Update(MaximumDepth);
            bankSupports.Add(key, bank);
        }
    }
}
