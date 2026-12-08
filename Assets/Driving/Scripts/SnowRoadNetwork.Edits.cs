using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal sealed partial class SnowRoadNetwork
    {
        Color32[] authoredRoadPixels, junctionPixels;
        float[] gradedHeights;
        float snowDepthMetres;
        internal readonly HashSet<Vector2Int> GradedTiles = new();
        internal Texture2D AuthoredRoads { get; private set; }
        internal Texture2D JunctionTracks { get; private set; }

        static byte Channel(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp(value, 0, 255));

        internal void ApplyEdits(IReadOnlyList<GroundEdit> edits, HashSet<Vector2Int> touchedTiles = null,
            float snowDepth = DeformableSnow.DefaultSnowHeight - DeformableSnow.Residual)
        {
            snowDepthMetres = Mathf.Max(.006f, snowDepth);
            if (edits == null) return;
            bool changed = false, changedRoads = false, changedJunctions = false;
            var turns = new List<GroundEdit>();
            foreach (var edit in edits)
            {
                if (edit == null || !DeformableSnow.WithinMap(edit.from.x, edit.from.y) ||
                    !DeformableSnow.WithinMap(edit.to.x, edit.to.y) || !(edit.radius >= .5f && edit.radius <= 20f) ||
                    (uint)edit.tool > (uint)GroundTool.LevelSurface) continue;
                if (edit.tool == GroundTool.Road && (edit.to - edit.from).sqrMagnitude < .01f) continue;
                Raster(edit, false);
                if (edit.tool != GroundTool.Road) continue;

                roadSegments.Add(new RoadSegment(edit.from, edit.to, edit.radius));
                turns.Clear();
                TurnSegments(edit.from, edit.to - edit.from, edit.radius, edit.startJoin, edit.joinRun, turns);
                TurnSegments(edit.to, edit.from - edit.to, edit.radius, edit.endJoin, edit.joinRun, turns);
                foreach (var turn in turns) Raster(turn, true);
            }

            if (changedRoads) AuthoredRoads = UpdateTrackTexture(AuthoredRoads, authoredRoadPixels, "Edited road direction");
            if (changedJunctions) JunctionTracks = UpdateTrackTexture(JunctionTracks, junctionPixels, "Road junction turns");
            if (changed && field)
            {
                field.SetPixels32(pixels);
                field.Apply(false, false);
            }

            void Raster(GroundEdit edit, bool junction)
            {
                var padding = Vector2.one * (edit.radius + (edit.tool == GroundTool.Road ? 2.35f : 0f));
                var lo = Vector2.Min(edit.from, edit.to);
                var hi = Vector2.Max(edit.from, edit.to);
                if (edit.control.HasValue)
                {
                    lo = Vector2.Min(lo, edit.control.Value);
                    hi = Vector2.Max(hi, edit.control.Value);
                }
                lo -= padding;
                hi += padding;
                int x0 = Mathf.Clamp(Column(lo.x), 0, Width - 1);
                int x1 = Mathf.Clamp(Column(hi.x), 0, Width - 1);
                int z0 = Mathf.Clamp(Row(lo.y), 0, Height - 1);
                int z1 = Mathf.Clamp(Row(hi.y), 0, Height - 1);
                var delta = edit.to - edit.from;
                float lengthSquared = delta.sqrMagnitude;
                var heading = delta.normalized;
                if (heading.x < 0 || (heading.x == 0 && heading.y < 0)) heading = -heading;

                if (edit.tool == GroundTool.Road)
                {
                    if (junction) junctionPixels ??= new Color32[pixels.Length];
                    else authoredRoadPixels ??= new Color32[pixels.Length];
                }

                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2((x + .5f) * Texel - HalfWidth, (z + .5f) * Texel - HalfHeight);
                    float along = lengthSquared > 0f ? Mathf.Clamp01(Vector2.Dot(p - edit.from, delta) / lengthSquared) : 0f;
                    Vector2 centre = edit.from + along * delta;
                    Vector2 localHeading = heading;
                    if (edit.control.HasValue)
                    {
                        centre = ClosestPointOnTurn(p, edit.from, edit.control.Value, edit.to, out localHeading);
                        if (Vector2.Dot(localHeading, heading) < 0f) localHeading = -localHeading;
                    }
                    float distance = Vector2.Distance(p, centre);
                    int index = z * Width + x;
                    var before = pixels[index];
                    var after = Paint(before, edit, p, distance, snowDepth, junction);
                    bool changedHeight = UpdateGradedHeight(index, before, edit, p, distance);
                    if (changedHeight && gradedHeights[index] > 0)
                        MarkEditedTiles(p, GradedTiles);
                    if (edit.tool == GroundTool.Road && distance <= edit.radius + (junction ? .25f : 2.35f))
                    {
                        var track = junction ? junctionPixels : authoredRoadPixels;
                        var side = new Vector2(-localHeading.y, localHeading.x);
                        float lateral = Vector2.Dot(p - centre, side);
                        var old = track[index];
                        float oldLateral = old.r / 255f * 26f - 13f;
                        // Choose the closest track when two curves share the same texel.
                        if (old.a == 0 || before.g == 0 || distance < Mathf.Abs(oldLateral) + .05f)
                        {
                            track[index] = new Color32(Channel((lateral + 13f) * 255f / 26f),
                                Channel((localHeading.x * .5f + .5f) * 255f), Channel((localHeading.y * .5f + .5f) * 255f),
                                Channel(edit.radius * 255f / 20f));
                            if (junction) changedJunctions = true;
                            else changedRoads = true;
                        }
                    }
                    else if (edit.tool == GroundTool.EraseRoad && junctionPixels != null && before.g != after.g && after.g == 0)
                    {
                        junctionPixels[index] = default;
                        changedJunctions = true;
                    }
                    if (!changedHeight && after.r == before.r && after.g == before.g && after.b == before.b && after.a == before.a) continue;
                    pixels[index] = after;
                    changed = true;
                    MarkEditedTiles(p, touchedTiles);
                }
            }
        }

        internal void SetTerrainSnowDepth(float depth) => snowDepthMetres = Mathf.Max(.006f, depth);

        bool UpdateGradedHeight(int index, Color32 before, GroundEdit edit, Vector2 p, float distance)
        {
            bool levels = edit.tool == GroundTool.LevelSurface ||
                (edit.tool == GroundTool.EraseRoad && edit.customLevel);
            if (distance >= edit.radius) return false;
            if (!levels)
            {
                if (gradedHeights == null || gradedHeights[index] == 0f) return false;
                gradedHeights[index] = 0f;
                return true;
            }
            if (!(edit.surfaceHeight >= 0f && edit.surfaceHeight <= .85f)) return false;
            gradedHeights ??= new float[pixels.Length];
            float stored = gradedHeights[index];
            float start = stored > 0f ? stored - 1f
                : DeformableSnow.Residual + before.a / 64f * DriftAt(p.x, p.y) * snowDepthMetres;
            float t = 1f - Ease(.58f, 1f, distance / edit.radius);
            gradedHeights[index] = 1f + Mathf.Lerp(start, edit.surfaceHeight, t);
            return Mathf.Abs(gradedHeights[index] - stored) > .00001f;
        }

        static Texture2D UpdateTrackTexture(Texture2D texture, Color32[] values, string label)
        {
            if (!texture)
                texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false, true) {
                    name = label, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
            texture.SetPixels32(values);
            texture.Apply(false, false);
            return texture;
        }

        void MarkEditedTiles(Vector2 p, HashSet<Vector2Int> touchedTiles)
        {
            // Refresh the sampling halo so neighbouring mesh normals agree.
            const float margin = 2 * Texel;
            int left = Mathf.FloorToInt((p.x - margin) / TileSize), right = Mathf.FloorToInt((p.x + margin) / TileSize);
            int bottom = Mathf.FloorToInt((p.y - margin) / TileSize), top = Mathf.FloorToInt((p.y + margin) / TileSize);
            for (int tz = bottom; tz <= top; tz++)
            for (int tx = left; tx <= right; tx++)
            {
                var tile = new Vector2Int(tx, tz);
                surfaceTiles.Add(tile);
                roadTiles.Add(tile);
                touchedTiles?.Add(tile);
            }
        }

        static float Ease(float min, float max, float x) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(min, max, x));

        Color32 Paint(Color32 pixel, GroundEdit edit, Vector2 p, float distance, float snowDepth, bool junction)
        {
            if (edit.tool == GroundTool.Road)
            {
                float edge = distance - edit.radius;
                if (edge >= 2.35f) return pixel;
                byte road = Channel((edge + 4.65f) * 255f / Reach);
                bool joinsExistingRoad = pixel.r < road && pixel.r < 4.65f * 255f / Reach;
                pixel.r = System.Math.Min(pixel.r, road);
                float lumps = Mathf.PerlinNoise(p.x * .58f + 14f, p.y * .58f + 38f);
                float grain = Mathf.PerlinNoise(p.x * 2.2f + 9f, p.y * 2.2f + 11f);
                float shoulderEdge = edge + .28f * (lumps - .5f) + .12f * (grain - .5f);
                float shoulder = Ease(-.38f, .30f, shoulderEdge);
                float crest = .37f + .31f * lumps;
                float bank = Mathf.Exp(-Mathf.Pow((shoulderEdge - crest) / .56f, 2f)) * (1f - Ease(1.3f, 2.2f, edge));
                float packedSnow = .075f + .07f * lumps;
                float flank = edit.noSideBanks ? 1f : 1f + bank * (1.16f + .74f * grain);
                float height = Mathf.Lerp(packedSnow, flank, shoulder);
                // Turning traffic cuts through both banks. Feather the cut into the original snow.
                if (junction) height = Mathf.Lerp(packedSnow, pixel.a / 64f, shoulder);
                if (joinsExistingRoad) height = Mathf.Min(height, pixel.a / 64f);
                pixel.a = Channel(Mathf.Lerp(pixel.a, height * 64f, 1f - Ease(1.55f, 2.35f, edge)));
                pixel.g = System.Math.Max(pixel.g, Channel((1f - Ease(-.55f, .15f, edge)) * 255f));
                return pixel;
            }

            float brush = 1f - Mathf.SmoothStep(0f, 1f, distance / edit.radius);
            if (brush <= 0f) return pixel;
            float level = Mathf.Max(0f, edit.surfaceHeight - DeformableSnow.Residual);
            float targetLevel = 64f * level / (Mathf.Max(.006f, snowDepth) * Mathf.Max(.22f, DriftAt(p.x, p.y)));
            switch (edit.tool)
            {
                case GroundTool.EraseRoad:
                    float edge = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.65f, 1f, distance / edit.radius));
                    pixel.r = Channel(Mathf.Lerp(pixel.r, 255, edge));
                    pixel.g = Channel(Mathf.Lerp(pixel.g, 0, edge));
                    pixel.a = Channel(Mathf.Lerp(pixel.a, edit.customLevel ? targetLevel : Mathf.Max(pixel.a, 64f), edge));
                    if (edit.customLevel) pixel.b = System.Math.Max(pixel.b, Channel(edge * 255f));
                    break;
                case GroundTool.PileSnow:
                    if (!(edit.snowHeight >= 1f && edit.snowHeight <= 3.5f)) break;
                    // Shape each stroke from a target elevation, independent of input sampling rate.
                    float target = 64f * Mathf.Lerp(1f, edit.snowHeight, brush) / Mathf.Max(.25f, DriftAt(p.x, p.y));
                    pixel.a = System.Math.Max(pixel.a, Channel(Mathf.Lerp(pixel.a, target, Mathf.Min(1, brush * 2f))));
                    pixel.b = System.Math.Max(pixel.b, Channel(brush * 255f));
                    break;
                case GroundTool.ClearSnow:
                case GroundTool.LevelSurface:
                    float levelBrush = 1f - Ease(.58f, 1f, distance / edit.radius);
                    pixel.a = Channel(Mathf.Lerp(pixel.a, edit.tool == GroundTool.LevelSurface ? targetLevel : 0f, levelBrush));
                    pixel.b = System.Math.Max(pixel.b, Channel(levelBrush * 255f));
                    break;
            }
            return pixel;
        }
    }
}
