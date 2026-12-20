using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    public sealed partial class DeformableSnow
    {
        internal bool CanEditTerrain => network != null;

        internal SnowRoadNetwork.EditUndo ApplyTerrainEdits(IReadOnlyList<GroundEdit> edits)
        {
            if (!CanEditTerrain || edits.Count == 0) return null;

            var undo = new SnowRoadNetwork.EditUndo();
            network.ApplyEdits(edits, snowDepth: MaximumDepth, undo: undo);
            if (undo.tiles.Count == 0) return null;
            RefreshTerrainTextures();
            RebuildEditedTerrain(undo.tiles);
            return undo;
        }

        internal bool UndoTerrainEdits(SnowRoadNetwork.EditUndo undo)
        {
            if (!CanEditTerrain) return false;
            network.UndoEdits(undo);
            RefreshTerrainTextures();
            RebuildEditedTerrain(undo.tiles);
            return true;
        }

        void RefreshTerrainTextures()
        {
            if (network.Footpaths) networkMaterial.SetTexture("_Footpaths", network.Footpaths);
            if (network.AuthoredRoads) networkMaterial.SetTexture("_AuthoredRoads", network.AuthoredRoads);
            if (network.JunctionTracks) networkMaterial.SetTexture("_JunctionTracks", network.JunctionTracks);
        }

        void BindRoadMaterial()
        {
            networkMaterial.EnableKeyword("COURTYARD_ROAD");
            networkMaterial.EnableKeyword("SNOW_ROAD_NETWORK");
            networkMaterial.SetVector("_RingRoad", new Vector4(RingRoad.HalfWidth, RingRoad.HalfLength,
                RingRoad.TurnRadius, RingRoad.RoadHalfWidth));
            networkMaterial.SetVector("_RoadFieldMap", SnowRoadNetwork.FieldMapping);
            networkMaterial.SetVector("_OldTrackMap", network.trackMapping);
            networkMaterial.SetTexture("_SoleRelief", Resources.Load<Texture2D>("FootpathSoleRelief"));
            networkMaterial.SetTexture("_RoadField", network.field);
            networkMaterial.SetTexture("_OldTracks", network.oldTracks);
            networkMaterial.SetTexture("_RingTracks", network.ringTracks);
            RefreshTerrainTextures();
        }

        internal void UpdateApron(List<int> previous, BoxCollider slab)
        {
            if (network == null || !flat) { previous.Clear(); return; }
            var changed = new HashSet<Vector2Int>();
            network.UpdateApron(previous, slab, changed);
            RebuildEditedTerrain(changed, detailBoundary: true);
        }

        void RebuildEditedTerrain(IEnumerable<Vector2Int> changed, bool detailBoundary = false)
        {
            InvalidateLayers();
            foreach (var key in changed)
            {
                if (!tiles.TryGetValue(key, out var tile)) continue;
                var renderer = tile.filter.GetComponent<MeshRenderer>();
                bool roadSurface = network.OverlapsSurfaceTile(key.x, key.y);
                renderer.sharedMaterial = roadSurface ? networkMaterial : material;
                renderer.shadowCastingMode = roadSurface ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (detailBoundary)
                {
                    if (cutMeshes.Remove(tile, out var displaced))
                    {
                        Release(displaced);
                        dirtyCuts.Add(tile);
                    }
                }
                else
                {
                    if (cutMeshes.Remove(tile, out var cut)) Release(cut);
                    dirtyCuts.Remove(tile);
                    for (int z = 0; z <= CutCells; z++)
                    for (int x = 0; x <= CutCells; x++)
                        offsets.Remove(new Vector2Int(key.x * CutCells + x, key.y * CutCells + z));
                }

                Release(tile.mesh);
                tile.vertices = null;
                tile.normals = null;
                tile.mesh = network.MakeSurface(key.x, key.y, TileSize, tile.baseY, roadSurface, tile.varyingHeight || detailBoundary,
                    VisualBaseHeight, out tile.roadHeights, out tile.roadSlopes);
                if (tile.mesh) tile.ApplyRoadHeight(MaximumDepth);
                tile.filter.sharedMesh = tile.mesh ? tile.mesh : flat;
                RebuildBank(key);
                if (tile.bootMesh) InvalidateBootMesh(tile);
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
            if (!network.OverlapsTile(key.x, key.y)) return;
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
