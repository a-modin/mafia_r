using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class CourtyardTerrainEditingTests
    {
        [Test]
        public void LevellingParkingSnowPreservesItsSurroundingSurfaceColour()
        {
            var centre = new Vector2(110f, -140f);
            var network = new SnowRoadNetwork();
            try
            {
                var before = ReadPoint(network, centre);
                network.ApplyEdits(new[] { new GroundEdit {
                    tool = GroundTool.LevelSurface, from = centre, to = centre, radius = 6f
                } });
                var after = ReadPoint(network, centre);
                Assert.That(after.r, Is.EqualTo(before.r), "Levelling must retain the surrounding paving/snow shading");
                Assert.That(after.g, Is.EqualTo(before.g));
                Assert.That(after.b, Is.Zero, "Levelling must not expose or stain the underlying paving");
                Assert.That(network.RenderLayerAt(centre.x, centre.y),
                    Is.EqualTo((.01f - DeformableSnow.Residual) / .296f).Within(.00001f));
            }
            finally
            {
                Object.DestroyImmediate(network.field);
                Object.DestroyImmediate(network.oldTracks);
                Object.DestroyImmediate(network.ringTracks);
            }
        }

        [Test]
        public void LevelSurfacePreservesRoadColourAndKeepsSnowAboveZeroHeight()
        {
            const float depth = .296f;
            var centre = new Vector2(125f, 115f);
            var road = new GroundEdit
            {
                tool = GroundTool.Road,
                from = centre - Vector2.up * 12f,
                to = centre + Vector2.up * 12f,
                radius = 4f
            };
            var network = new SnowRoadNetwork();
            try
            {
                var point = centre + Vector2.right * 2f;
                var initial = ReadPoint(network, point);
                var roadUndo = new SnowRoadNetwork.EditUndo();
                network.ApplyEdits(new[] { road }, undo: roadUndo);
                var built = ReadPoint(network, point);
                Assert.That(built.g, Is.EqualTo(255));
                Assert.That(network.FindRoadJoin(point, out _), Is.Not.Null);
                var roadHeight = network.LayerAt(point.x, point.y);
                var clearUndo = new SnowRoadNetwork.EditUndo();
                network.ApplyEdits(new[] { new GroundEdit
                {
                    tool = GroundTool.ClearSnow,
                    from = point,
                    to = point,
                    radius = 4f
                } }, undo: clearUndo);
                var cleared = ReadPoint(network, point);
                Assert.That(cleared.b, Is.EqualTo(255));

                var level = new GroundEdit
                {
                    tool = GroundTool.LevelSurface,
                    from = centre,
                    to = centre + Vector2.up,
                    radius = 6f
                };
                var levelUndo = new SnowRoadNetwork.EditUndo();
                network.ApplyEdits(new[] { level, level }, undo: levelUndo);
                var flattened = ReadPoint(network, point);
                Assert.That(flattened.r, Is.EqualTo(built.r));
                Assert.That(flattened.g, Is.EqualTo(built.g));
                Assert.That(flattened.b, Is.Zero);
                Assert.That(network.FindRoadJoin(point, out _), Is.Not.Null);
                Assert.That(DeformableSnow.Residual + depth * network.LayerAt(point.x, point.y), Is.EqualTo(0f).Within(.00001f));
                Assert.That(network.SupportAt(point.x, point.y), Is.EqualTo(0f).Within(.00001f));
                Assert.That(DeformableSnow.Residual + depth * network.RenderLayerAt(point.x, point.y), Is.EqualTo(.01f).Within(.00001f));

                network.UndoEdits(levelUndo);
                Assert.That(ReadPoint(network, point), Is.EqualTo(cleared));
                network.UndoEdits(clearUndo);
                Assert.That(ReadPoint(network, point), Is.EqualTo(built));
                Assert.That(network.LayerAt(point.x, point.y), Is.EqualTo(roadHeight));
                Assert.That(network.FindRoadJoin(point, out _), Is.Not.Null);
                network.UndoEdits(roadUndo);
                Assert.That(ReadPoint(network, point), Is.EqualTo(initial));
                Assert.That(network.FindRoadJoin(point, out _), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(network.field);
                Object.DestroyImmediate(network.oldTracks);
                Object.DestroyImmediate(network.ringTracks);
                Object.DestroyImmediate(network.AuthoredRoads);
                Object.DestroyImmediate(network.JunctionTracks);
            }
        }

        [Test]
        public void OneTimesSnowBrushLevelsDriftsAndFollowsGlobalDepth()
        {
            var centre = new Vector2(125f, 115f);
            var network = new SnowRoadNetwork();
            try
            {
                float initial = network.LayerAt(centre.x, centre.y);
                var undo = new SnowRoadNetwork.EditUndo();
                network.ApplyEdits(new[] { new GroundEdit
                {
                    tool = GroundTool.PileSnow,
                    from = centre,
                    to = centre,
                    radius = 6f,
                    snowHeight = 1f
                } }, undo: undo);
                foreach (float depth in new[] { .296f, .596f })
                {
                    network.SetTerrainSnowDepth(depth);
                    for (int x = -2; x <= 2; x++)
                        Assert.That(network.RenderLayerAt(centre.x + x, centre.y), Is.EqualTo(1f).Within(.00001f));
                }
                network.SetTerrainSnowDepth(.296f);
                network.UndoEdits(undo);
                Assert.That(network.LayerAt(centre.x, centre.y), Is.EqualTo(initial));
            }
            finally
            {
                Object.DestroyImmediate(network.field);
                Object.DestroyImmediate(network.oldTracks);
                Object.DestroyImmediate(network.ringTracks);
            }
        }

        [Test]
        public void FootpathStrokeSurvivesSerializationAndUndoesAsOneEdit()
        {
            var centre = new Vector2(125f, 115f);
            var first = new GroundEdit { tool = GroundTool.Footpath, from = centre - Vector2.up * 4f,
                to = centre, radius = 1.5f };
            var second = new GroundEdit { tool = GroundTool.Footpath, from = centre,
                to = centre + Vector2.right * 4f, radius = 1.5f };
            var network = new SnowRoadNetwork();
            try
            {
                network.ApplyEdits(new[] { new GroundEdit { tool = GroundTool.PileSnow, snowHeight = 1,
                    from = centre, to = centre, radius = 7f } });
                float previousLayer = network.RenderLayerAt(centre.x, centre.y);
                var before = ReadPoint(network, centre);
                var undo = new SnowRoadNetwork.EditUndo();
                network.ApplyEdits(new[] { JsonUtility.FromJson<GroundEdit>(JsonUtility.ToJson(first)), second }, undo: undo);
                float Wear(Vector2 point)
                {
                    var map = SnowRoadNetwork.FieldMapping;
                    return network.Footpaths.GetPixelBilinear((point.x + map.x) * map.z, (point.y + map.y) * map.w).r;
                }
                Assert.That(network.RenderLayerAt(centre.x, centre.y), Is.LessThan(previousLayer * .4f));
                // Sample beyond the irregular shoulder and the bilinear interpolation footprint.
                Assert.That(network.RenderLayerAt(centre.x - 2.5f, centre.y), Is.EqualTo(previousLayer).Within(.001f));
                Assert.That(Wear(first.from), Is.GreaterThan(.8f));
                Assert.That(Wear(second.to), Is.GreaterThan(.8f));
                Assert.That(Wear(centre + Vector2.left * 2.5f), Is.Zero);
                Assert.That(ReadPoint(network, centre).a, Is.LessThan(before.a));
                Assert.That(ReadPoint(network, centre).r, Is.EqualTo(before.r));
                network.UndoEdits(undo);
                Assert.That(network.RenderLayerAt(centre.x, centre.y), Is.EqualTo(previousLayer));
                Assert.That(Wear(first.from), Is.Zero);
                Assert.That(Wear(second.to), Is.Zero);
                Assert.That(ReadPoint(network, centre), Is.EqualTo(before));
            }
            finally
            {
                Object.DestroyImmediate(network.Footpaths);
                Object.DestroyImmediate(network.field);
                Object.DestroyImmediate(network.oldTracks);
                Object.DestroyImmediate(network.ringTracks);
            }
        }

        static Color32 ReadPoint(SnowRoadNetwork network, Vector2 point)
        {
            var mapping = SnowRoadNetwork.FieldMapping;
            int x = Mathf.FloorToInt((point.x + mapping.x) * mapping.z * network.field.width);
            int y = Mathf.FloorToInt((point.y + mapping.y) * mapping.w * network.field.height);
            return network.field.GetPixel(x, y);
        }
    }
}
