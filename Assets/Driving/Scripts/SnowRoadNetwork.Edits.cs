using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal sealed partial class SnowRoadNetwork
    {
        Color32[] authoredRoadPixels, junctionPixels;
        // R is actual wear. G keeps the lateral profile so a fading tip never forms a snow ridge.
        internal struct PathPixel { internal byte wear, profile; }
        PathPixel[] footpathPixels;
        internal Texture2D Footpaths { get; private set; }
        float[] gradedHeights;
        float snowDepthMetres;
        internal readonly HashSet<Vector2Int> GradedTiles = new();
        internal Texture2D AuthoredRoads { get; private set; }
        internal Texture2D JunctionTracks { get; private set; }

        internal sealed class EditUndo
        {
            internal readonly struct TexelState
            {
                internal readonly Color32 field, road, junction;
                internal readonly float height;
                internal readonly PathPixel footpath;

                internal TexelState(Color32 field, Color32 road, Color32 junction, float height, PathPixel footpath)
                {
                    this.field = field;
                    this.road = road;
                    this.junction = junction;
                    this.height = height;
                    this.footpath = footpath;
                }
            }

            internal readonly Dictionary<int, TexelState> texels = new();
            internal readonly HashSet<Vector2Int> tiles = new(), addedSurface = new(), addedRoad = new(), addedGraded = new();
            internal int roadCount;
            internal bool changedRoads, changedJunctions, changedFootpaths;
        }

        static byte Channel(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp(value, 0, 255));

        internal void ApplyEdits(IReadOnlyList<GroundEdit> edits, HashSet<Vector2Int> touchedTiles = null,
            float snowDepth = DeformableSnow.DefaultSnowHeight - DeformableSnow.Residual, EditUndo undo = null)
        {
            snowDepthMetres = Mathf.Max(.006f, snowDepth);
            if (edits == null) return;
            if (undo != null) undo.roadCount = roadSegments.Count;
            bool changed = false, changedRoads = false, changedJunctions = false, changedFootpaths = false;
            var turns = new List<GroundEdit>();
            for (int i = 0; i < edits.Count; i++)
            {
                var edit = edits[i];
                if (edit == null || !DeformableSnow.WithinMap(edit.from.x, edit.from.y) ||
                    !DeformableSnow.WithinMap(edit.to.x, edit.to.y) || !(edit.radius <= 20f) ||
                    !(edit.radius >= (edit.tool == GroundTool.Footpath ? GroundEdit.MinFootpathWidth * .5f : .5f)) ||
                    (uint)edit.tool > (uint)GroundTool.Footpath) continue;
                if (edit.tool == GroundTool.Road && (edit.to - edit.from).sqrMagnitude < .01f) continue;
                if (edit.tool == GroundTool.Footpath)
                {
                    // A mouse-down stamp starts each saved stroke. Skip it for drags, retain single clicks.
                    int last = i;
                    float length = Vector2.Distance(edit.from, edit.to);
                    while (last + 1 < edits.Count && edits[last + 1] is { tool: GroundTool.Footpath } next &&
                           next.radius == edit.radius && next.from == edits[last].to && next.from != next.to &&
                           DeformableSnow.WithinMap(next.to.x, next.to.y))
                    {
                        length += Vector2.Distance(next.from, next.to);
                        last++;
                    }
                    if (i != last && edit.from == edit.to) i++;
                    bool closed = edits[i].from == edits[last].to;
                    float offset = 0f;
                    for (int j = i; j <= last; j++)
                    {
                        Raster(edits[j], false, offset, closed ? 0f : length, j == i, j == last);
                        offset += Vector2.Distance(edits[j].from, edits[j].to);
                    }
                    i = last;
                    continue;
                }
                Raster(edit, false);
                if (edit.tool != GroundTool.Road) continue;

                roadSegments.Add(new RoadSegment(edit.from, edit.to, edit.radius));
                turns.Clear();
                TurnSegments(edit.from, edit.to - edit.from, edit.radius, edit.startJoin, edit.joinRun, turns);
                TurnSegments(edit.to, edit.from - edit.to, edit.radius, edit.endJoin, edit.joinRun, turns);
                foreach (var turn in turns) Raster(turn, true);
            }

            if (undo != null)
            {
                undo.changedFootpaths = changedFootpaths;
                undo.changedRoads = changedRoads;
                undo.changedJunctions = changedJunctions;
                if (undo.texels.Count == 0) roadSegments.RemoveRange(undo.roadCount, roadSegments.Count - undo.roadCount);
            }
            if (changedFootpaths) UploadFootpaths();
            if (changedRoads) AuthoredRoads = UpdateTrackTexture(AuthoredRoads, authoredRoadPixels, "Edited road direction");
            if (changedJunctions) JunctionTracks = UpdateTrackTexture(JunctionTracks, junctionPixels, "Road junction turns");
            if (changed && field)
            {
                field.SetPixels32(pixels);
                field.Apply(false, false);
            }

            void Raster(GroundEdit edit, bool junction, float offset = 0f, float run = 0f,
                bool first = false, bool last = false)
            {
                float fade = Mathf.Clamp(edit.radius * 1.4f, 1.1f, 2.2f);
                float tail = Mathf.Min(fade, run);
                var direction = (edit.to - edit.from).normalized;
                var start = first ? edit.from - direction * tail : edit.from;
                var end = last ? edit.to + direction * tail : edit.to;
                float shoulder = edit.tool == GroundTool.Footpath ? Mathf.Min(.10f, edit.radius * .11f) : 0f;
                var padding = Vector2.one * (edit.radius + (edit.tool == GroundTool.Road ? 2.35f : shoulder));
                var lo = Vector2.Min(start, end);
                var hi = Vector2.Max(start, end);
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
                var delta = end - start;
                float lengthSquared = delta.sqrMagnitude;
                var heading = direction;
                if (heading.x < 0 || (heading.x == 0 && heading.y < 0)) heading = -heading;

                if (edit.tool == GroundTool.Road)
                {
                    if (junction) junctionPixels ??= new Color32[pixels.Length];
                    else authoredRoadPixels ??= new Color32[pixels.Length];
                }

                if (edit.tool == GroundTool.Footpath) footpathPixels ??= new PathPixel[pixels.Length];

                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2((x + .5f) * Texel - HalfWidth, (z + .5f) * Texel - HalfHeight);
                    float along = lengthSquared > 0f ? Mathf.Clamp01(Vector2.Dot(p - start, delta) / lengthSquared) : 0f;
                    Vector2 centre = start + along * delta;
                    Vector2 localHeading = heading;
                    if (edit.control.HasValue)
                    {
                        centre = ClosestPointOnTurn(p, edit.from, edit.control.Value, edit.to, out localHeading);
                        if (Vector2.Dot(localHeading, heading) < 0f) localHeading = -localHeading;
                    }
                    float distance = Vector2.Distance(p, centre);
                    int index = z * Width + x;
                    var before = pixels[index];
                    var previousRoad = authoredRoadPixels?[index] ?? default;
                    var previousJunction = junctionPixels?[index] ?? default;
                    float previousHeight = gradedHeights?[index] ?? 0f;
                    var after = Paint(before, edit, p, distance, snowDepth, junction);
                    var oldPixel = footpathPixels?[index] ?? default;
                    byte oldPath = oldPixel.wear;
                    byte profile = oldPixel.profile;
                    byte path = oldPath;
                    if (edit.tool == GroundTool.Footpath && distance < edit.radius + shoulder)
                    {
                        var sample = PaintFootpath(p, distance, edit.radius, shoulder,
                            offset + Vector2.Dot(p - edit.from, direction), run, fade, tail);
                        path = sample.wear;
                        if (path <= oldPath) continue;
                        profile = sample.profile;
                        // Apply only the extra compression, including on raised roadside banks.
                        float fraction = (path - oldPath) / (255f - oldPath);
                        // Cut through the ploughed bank even as the dirt fades into the road.
                        float edge = before.r * Reach / 255f - 4.65f;
                        float bank = 1f - Ease(.65f, 1.8f, edge);
                        fraction += bank * fraction * (1f - fraction);
                        after.a = Channel(Mathf.Lerp(before.a, Mathf.Min(12f, before.a), fraction));
                    }
                    else if (oldPath != 0 && distance < edit.radius)
                    {
                        path = Channel(oldPath * Ease(.58f, 1f, distance / edit.radius));
                        if (path == 0) profile = 0;
                    }
                    if (path != oldPath)
                    {
                        footpathPixels[index] = new PathPixel { wear = path, profile = profile };
                        changedFootpaths = true;
                    }
                    bool changedHeight = UpdateGradedHeight(index, before, edit, p, distance, oldPath, path);
                    bool trackChanged = false;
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
                            var next = new Color32(Channel((lateral + 13f) * 255f / 26f),
                                Channel((localHeading.x * .5f + .5f) * 255f), Channel((localHeading.y * .5f + .5f) * 255f),
                                Channel(edit.radius * 255f / 20f));
                            trackChanged = !old.Equals(next);
                            if (trackChanged)
                            {
                                track[index] = next;
                                if (junction) changedJunctions = true;
                                else changedRoads = true;
                            }
                        }
                    }
                    else if ((edit.tool is GroundTool.EraseRoad or GroundTool.LevelSurface) && before.g != after.g && after.g == 0)
                    {
                        if (previousRoad.a != 0)
                        {
                            authoredRoadPixels[index] = default;
                            changedRoads = trackChanged = true;
                        }
                        if (previousJunction.a != 0)
                        {
                            junctionPixels[index] = default;
                            changedJunctions = trackChanged = true;
                        }
                    }
                    bool changedField = !before.Equals(after);
                    if (!changedHeight && !changedField && !trackChanged && path == oldPath) continue;
                    undo?.texels.TryAdd(index, new EditUndo.TexelState(before, previousRoad, previousJunction, previousHeight, oldPixel));
                    pixels[index] = after;
                    changed |= changedField;
                    MarkEditedTiles(p, touchedTiles, changedHeight && gradedHeights[index] != 0f, undo);
                }
            }
        }

        internal void UndoEdits(EditUndo undo)
        {
            foreach (var (index, state) in undo.texels)
            {
                pixels[index] = state.field;
                if (footpathPixels != null) footpathPixels[index] = state.footpath;
                if (authoredRoadPixels != null) authoredRoadPixels[index] = state.road;
                if (junctionPixels != null) junctionPixels[index] = state.junction;
                if (gradedHeights != null) gradedHeights[index] = state.height;
            }
            roadSegments.RemoveRange(undo.roadCount, roadSegments.Count - undo.roadCount);
            surfaceTiles.ExceptWith(undo.addedSurface);
            roadTiles.ExceptWith(undo.addedRoad);
            GradedTiles.ExceptWith(undo.addedGraded);
            if (undo.changedFootpaths) UploadFootpaths();
            if (undo.changedRoads) AuthoredRoads = UpdateTrackTexture(AuthoredRoads, authoredRoadPixels, "Edited road direction");
            if (undo.changedJunctions) JunctionTracks = UpdateTrackTexture(JunctionTracks, junctionPixels, "Road junction turns");
            field.SetPixels32(pixels);
            field.Apply(false, false);
        }

        internal void SetTerrainSnowDepth(float depth) => snowDepthMetres = Mathf.Max(.006f, depth);

        void UploadFootpaths()
        {
            if (!Footpaths)
                Footpaths = new Texture2D(Width, Height, TextureFormat.RG16, false, true) {
                    name = "Packed footpaths", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
            Footpaths.SetPixelData(footpathPixels, 0);
            Footpaths.Apply(false, false);
        }

        internal void RestoreSurfaceTextures()
        {
            field.SetPixels32(pixels);
            field.Apply(false, false);
            if (footpathPixels != null) UploadFootpaths();
            if (authoredRoadPixels != null)
                AuthoredRoads = UpdateTrackTexture(AuthoredRoads, authoredRoadPixels, "Edited road direction");
            if (junctionPixels != null)
                JunctionTracks = UpdateTrackTexture(JunctionTracks, junctionPixels, "Road junction turns");
        }

        bool UpdateGradedHeight(int index, Color32 before, GroundEdit edit, Vector2 p, float distance, byte oldPath, byte path)
        {
            bool levelsSnow = edit.tool == GroundTool.PileSnow && edit.snowHeight > 0f && edit.snowHeight <= 1f;
            bool levels = levelsSnow || edit.tool == GroundTool.LevelSurface ||
                (edit.tool == GroundTool.EraseRoad && edit.customLevel);
            if (edit.tool == GroundTool.Footpath)
            {
                if (path <= oldPath || gradedHeights == null || gradedHeights[index] == 0f) return false;
                // Compact only the newly covered fraction, even where brush segments overlap.
                float previous = gradedHeights[index];
                float ratio = (255f - .8f * path) / (255f - .8f * oldPath);
                gradedHeights[index] = previous > 0f ? 1f + (previous - 1f) * ratio
                    : -1f + (previous + 1f) * ratio;
                return gradedHeights[index] != previous;
            }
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
            float start = stored != 0f ? DecodeGradedHeight(stored)
                : DeformableSnow.Residual + before.a / 64f * DriftAt(p.x, p.y) * snowDepthMetres;
            float t = 1f - Ease(.58f, 1f, distance / edit.radius);
            float target = levelsSnow
                ? -(1f + Mathf.Lerp(start / (snowDepthMetres + DeformableSnow.Residual), edit.snowHeight, t))
                : 1f + Mathf.Lerp(start, edit.surfaceHeight, t);
            if (Mathf.Abs(target - stored) <= .00001f) return false;
            gradedHeights[index] = target;
            return true;
        }

        // Positive values store absolute elevation; negative values track the global snow depth.
        float DecodeGradedHeight(float stored) => stored > 0f ? stored - 1f
            : (-stored - 1f) * (snowDepthMetres + DeformableSnow.Residual);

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

        readonly Dictionary<int, int> apronCoverage = new();

        // Count overlaps so moving one substation reveals the underlying authored terrain.
        internal void UpdateApron(List<int> previous, BoxCollider slab, HashSet<Vector2Int> changed)
        {
            void Mark(int x, int z)
            {
                float wx = (x + .5f) * Texel - HalfWidth, wz = (z + .5f) * Texel - HalfHeight;
                for (int tz = Mathf.FloorToInt((wz - 2*Texel)/TileSize); tz <= Mathf.FloorToInt((wz + 2*Texel)/TileSize); tz++)
                for (int tx = Mathf.FloorToInt((wx - 2*Texel)/TileSize); tx <= Mathf.FloorToInt((wx + 2*Texel)/TileSize); tx++)
                    changed.Add(new Vector2Int(tx,tz));
            }
            foreach (int index in previous)
            {
                if (!apronCoverage.TryGetValue(index, out int count)) continue;
                if (count > 1) apronCoverage[index] = count - 1;
                else apronCoverage.Remove(index);
                Mark(index % Width, index / Width);
            }
            previous.Clear();
            if (!slab) return;
            var tr = slab.transform;
            var centre = tr.TransformPoint(slab.center);
            var half = Vector3.Scale(slab.size, tr.lossyScale) * .5f;
            var side = tr.right;
            var forward = tr.forward;
            // Include a sampling halo so interpolation at the slab edge stays below its top.
            float radius = half.magnitude + 3*Texel;
            for (int z = Mathf.Max(0, Row(centre.z-radius)); z <= Mathf.Min(Height-1, Row(centre.z+radius)); z++)
            for (int x = Mathf.Max(0, Column(centre.x-radius)); x <= Mathf.Min(Width-1, Column(centre.x+radius)); x++)
            {
                var delta = new Vector3((x+.5f)*Texel-HalfWidth-centre.x, 0, (z+.5f)*Texel-HalfHeight-centre.z);
                if (Mathf.Abs(Vector3.Dot(delta,side)) > half.x + Texel ||
                    Mathf.Abs(Vector3.Dot(delta,forward)) > half.z + Texel) continue;
                int index = z*Width+x;
                apronCoverage.TryGetValue(index, out int count);
                apronCoverage[index] = count + 1;
                previous.Add(index);
                Mark(x,z);
            }
        }

        void MarkEditedTiles(Vector2 p, HashSet<Vector2Int> touchedTiles, bool graded, EditUndo undo)
        {
            // Refresh the sampling halo so neighbouring mesh normals agree.
            const float margin = 2 * Texel;
            int left = Mathf.FloorToInt((p.x - margin) / TileSize), right = Mathf.FloorToInt((p.x + margin) / TileSize);
            int bottom = Mathf.FloorToInt((p.y - margin) / TileSize), top = Mathf.FloorToInt((p.y + margin) / TileSize);
            for (int tz = bottom; tz <= top; tz++)
            for (int tx = left; tx <= right; tx++)
            {
                var tile = new Vector2Int(tx, tz);
                if (surfaceTiles.Add(tile)) undo?.addedSurface.Add(tile);
                if (roadTiles.Add(tile)) undo?.addedRoad.Add(tile);
                if (graded && GradedTiles.Add(tile)) undo?.addedGraded.Add(tile);
                touchedTiles?.Add(tile);
                undo?.tiles.Add(tile);
            }
        }

        // Both cities paint the same two channels. Preserve the full profile
        // separately so the raised lip can taper with the rest of the stroke.
        internal static PathPixel PaintFootpath(Vector2 p, float distance, float radius, float shoulder,
            float station, float run, float fade, float tail)
        {
            float drift = Mathf.PerlinNoise(p.x * .53f + 81f, p.y * .53f + 7f);
            radius += shoulder * (2f * drift - 1f);
            if (distance >= radius) return default;
            float core = Mathf.Max(.30f * radius, .4f * Texel);
            float worn = 1f - Ease(core, radius, distance);
            // Project past internal caps too, so an overlapping segment cannot
            // stamp a full-strength disk back onto the end of a stroke.
            float remaining = Mathf.Min(station, run - station);
            float strength = run > 0 ? Ease(-tail, Mathf.Min(fade, run * .45f), remaining) : 1f;
            return new PathPixel { wear = Channel(255f * worn * strength), profile = Channel(255f * worn) };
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

            if (edit.tool == GroundTool.Footpath) return pixel;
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
                    if (!(edit.snowHeight > 1f && edit.snowHeight <= 3.5f)) break;
                    // Shape each stroke from a target elevation, independent of input sampling rate.
                    float target = 64f * Mathf.Lerp(1f, edit.snowHeight, brush) / Mathf.Max(.25f, DriftAt(p.x, p.y));
                    pixel.a = System.Math.Max(pixel.a, Channel(Mathf.Lerp(pixel.a, target, Mathf.Min(1, brush * 2f))));
                    pixel.b = System.Math.Max(pixel.b, Channel(brush * 255f));
                    break;
                case GroundTool.ClearSnow:
                case GroundTool.LevelSurface:
                    float levelBrush = 1f - Ease(.58f, 1f, distance / edit.radius);
                    if (edit.tool == GroundTool.LevelSurface)
                    {
                        // Grading changes elevation, not the underlying surface. Keep the
                        // road shading continuous with neighbouring snow and clear only
                        // the bare-ground override left by snow removal.
                        pixel.b = Channel(Mathf.Lerp(pixel.b, 0f, levelBrush));
                        pixel.a = Channel(Mathf.Lerp(pixel.a, targetLevel, levelBrush));
                    }
                    else
                    {
                        pixel.a = Channel(Mathf.Lerp(pixel.a, 0f, levelBrush));
                        pixel.b = System.Math.Max(pixel.b, Channel(levelBrush * 255f));
                    }
                    break;
            }
            return pixel;
        }
    }
}
