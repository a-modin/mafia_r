using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class CourtyardTerrainEditingTests
    {
        [Test]
        public void WheelSprayFollowsLocalWearAndSnowCover()
        {
            var network = new SnowRoadNetwork();
            try
            {
                bool HasDirtAcross(float centre, float z, float halfWidth)
                {
                    for (float x = centre - halfWidth; x <= centre + halfWidth; x += .25f)
                        if (network.DirtyAt(x, z)) return true;
                    return false;
                }
                Assert.That(HasDirtAcross(5.5f, 0f, 4f), Is.True, "Courtyard ruts");
                Assert.That(HasDirtAcross(RingRoad.HalfWidth, 0f, 8f), Is.True, "Ring road ruts");
                var centre = new Vector2(110f, -140f);
                void Paint(GroundTool tool) => network.ApplyEdits(new[] { new GroundEdit {
                    tool = tool, from = centre, to = centre, radius = 1.1f, snowHeight = 1f
                } });
                Paint(GroundTool.ClearSnow);
                Assert.That(network.DirtyAt(centre.x, centre.y), Is.True);
                Assert.That(network.DirtyAt(centre.x + 1.5f, centre.y), Is.False, "Other wheel still on snow");
                Paint(GroundTool.PileSnow);
                Assert.That(network.DirtyAt(centre.x, centre.y), Is.False, "Paving under new snow");
            }
            finally
            {
                Object.DestroyImmediate(network.field);
                Object.DestroyImmediate(network.oldTracks);
                Object.DestroyImmediate(network.ringTracks);
            }
        }

        [Test]
        public void LevellingParkingSnowPreservesItsSurroundingSurfaceColour()
        {
            var centre = new Vector2(110f, -140f);
            var network = new SnowRoadNetwork();
            try
            {
                var before = ReadPoint(network, centre);
                Assert.That(network.OnCarriageway(centre.x, centre.y), Is.True);
                Assert.That(network.DirtyAt(centre.x, centre.y), Is.False, "Untouched parking snow");
                network.ApplyEdits(new[] { new GroundEdit {
                    tool = GroundTool.LevelSurface, from = centre, to = centre, radius = 6f
                } });
                var after = ReadPoint(network, centre);
                Assert.That(after.r, Is.EqualTo(before.r), "Levelling must retain the surrounding paving/snow shading");
                Assert.That(after.g, Is.EqualTo(before.g));
                Assert.That(after.b, Is.Zero, "Levelling must not expose or stain the underlying paving");
                Assert.That(network.DirtyAt(centre.x, centre.y), Is.False, "Levelled parking snow");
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
                Assert.That(network.DirtyAt(point.x, point.y), Is.True, "Worn lane");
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
                Assert.That(network.DirtyAt(point.x, point.y), Is.True, "Cleared paving");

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
                Assert.That(network.DirtyAt(point.x, point.y), Is.False, "Restored snow");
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
                var stamp = new GroundEdit { tool = GroundTool.Footpath, from = first.from,
                    to = first.from, radius = first.radius };
                network.ApplyEdits(new[] { stamp, JsonUtility.FromJson<GroundEdit>(JsonUtility.ToJson(first)), second }, undo: undo);
                float Wear(Vector2 point)
                {
                    var map = SnowRoadNetwork.FieldMapping;
                    return network.Footpaths.GetPixelBilinear((point.x + map.x) * map.z, (point.y + map.y) * map.w).r;
                }
                Assert.That(network.RenderLayerAt(centre.x, centre.y), Is.LessThan(previousLayer * .4f));
                // Sample beyond the irregular shoulder and the bilinear interpolation footprint.
                Assert.That(network.RenderLayerAt(centre.x - 2.5f, centre.y), Is.EqualTo(previousLayer).Within(.001f));
                Assert.That(Wear(centre), Is.GreaterThan(.95f));
                foreach (var (tip, outward) in new[] { (first.from, Vector2.down), (second.to, Vector2.right) })
                {
                    Assert.That(Wear(tip - outward * 1.5f), Is.GreaterThan(.85f));
                    Assert.That(Wear(tip), Is.InRange(.4f, .6f));
                    Assert.That(Wear(tip + outward), Is.InRange(.05f, .3f));
                    Assert.That(Wear(tip + outward * 2.5f), Is.Zero);
                    var map = SnowRoadNetwork.FieldMapping;
                    var layers = network.Footpaths.GetPixelBilinear((tip.x + map.x) * map.z, (tip.y + map.y) * map.w);
                    Assert.That(layers.g, Is.GreaterThan(.95f), "The tip is still the bed, not a side ridge.");
                }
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

        [Test]
        public void ShortFootpathSegmentsOpenTheBankWithoutRaisingTheRoad()
        {
            var tip = new Vector2(125f, 114f);
            var road = tip + Vector2.up * 4f;
            var network = new SnowRoadNetwork();
            try
            {
                network.ApplyEdits(new[] { new GroundEdit { tool = GroundTool.Road, radius = 4f,
                    from = road - Vector2.right * 10f, to = road + Vector2.right * 10f } });
                var bank = tip - Vector2.up * .55f;
                var lane = tip + Vector2.up * .8f;
                var original = ReadPoint(network, bank);
                var pavement = ReadPoint(network, lane);
                var segments = new GroundEdit[10];
                for (int i = 0; i < segments.Length; i++)
                {
                    var end = tip - Vector2.up * (.6f * (segments.Length - i - 1));
                    segments[i] = new GroundEdit { tool = GroundTool.Footpath, radius = 1.1f,
                        from = end - Vector2.up * .6f, to = end };
                }
                network.ApplyEdits(segments);
                Assert.That(ReadPoint(network, bank).a, Is.LessThan(original.a * .35f));
                Assert.That(ReadPoint(network, lane), Is.EqualTo(pavement));
                var map = SnowRoadNetwork.FieldMapping;
                var layers = network.Footpaths.GetPixelBilinear((tip.x + map.x) * map.z, (tip.y + map.y) * map.w);
                Assert.That(layers.r, Is.InRange(.4f, .6f));
                Assert.That(layers.g, Is.GreaterThan(.95f));
            }
            finally
            {
                Object.DestroyImmediate(network.Footpaths);
                Object.DestroyImmediate(network.AuthoredRoads);
                Object.DestroyImmediate(network.field);
                Object.DestroyImmediate(network.oldTracks);
                Object.DestroyImmediate(network.ringTracks);
            }
        }

        [TestCase(.5f)]
        [TestCase(.8f)]
        public void NarrowFootpathsSurviveLayoutSerialization(float width)
        {
            var centre = new Vector2(125f, 115f);
            var edit = new GroundEdit { tool = GroundTool.Footpath, radius = width * .5f,
                from = centre - Vector2.up * 3f, to = centre + Vector2.up * 3f };
            var restored = JsonUtility.FromJson<GroundEdit>(JsonUtility.ToJson(edit));
            var network = new SnowRoadNetwork(new[] { restored });
            try
            {
                var map = SnowRoadNetwork.FieldMapping;
                float Wear(float x) => network.Footpaths.GetPixelBilinear(
                    (x + map.x) * map.z, (centre.y + map.y) * map.w).r;
                Assert.That(Wear(centre.x), Is.GreaterThan(.6f));
                Assert.That(Wear(centre.x + 1f), Is.Zero);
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
