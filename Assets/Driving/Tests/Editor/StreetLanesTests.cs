using Driving.Streets;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class StreetLanesTests
    {
        [Test]
        public void TrafficPagesMatchContinuousTracksAcrossTheOriginAndFilteredEdges()
        {
            var road = new Street(Feature.Road, new(-45, 0), new(45, 0));
            var plan = new StreetPlan { items = { road }, cover = Cover.Packed };
            var tracks = StreetTraffic.PrepareAsync(plan, tiled: true).GetAwaiter().GetResult();
            Assert.IsNull(tracks.Page(new Vector2(300, 410), out _));
            var original = tracks.Upload(true);
            try
            {
                foreach (int x in new[] { -10, 0 })
                foreach (int y in new[] { -10, 0 })
                {
                    var page = tracks.Page(new Vector2(x, y), out var map, true);
                    Assert.IsNotNull(page);
                    try
                    {
                        Assert.AreEqual(224, page.width);
                        float scale = original.width / tracks.span;
                        int left = Mathf.RoundToInt(map.x * scale + original.width * .5f);
                        int bottom = Mathf.RoundToInt(map.y * scale + original.height * .5f);
                        Assert.AreEqual(0, (left | bottom) & 15);
                        Assert.AreEqual(scale, page.width * map.z, .0001f);
                        for (int mip = 0; mip <= 3; mip++)
                        {
                            var full = original.GetPixelData<byte>(mip);
                            var small = page.GetPixelData<byte>(mip);
                            int side = page.width >> mip;
                            int nonzero = 0;
                            for (int j = 0; j < side; j++)
                            for (int i = 0; i < side; i++)
                            {
                                int expected = full[((bottom >> mip) + j) * (original.width >> mip) + (left >> mip) + i];
                                if (expected > 0) nonzero++;
                                if (Mathf.Abs(small[j * side + i] - expected) > 1)
                                    Assert.Fail($"Track mismatch at ({x}, {y}), mip {mip}, pixel ({i}, {j})");
                            }
                            Assert.Positive(nonzero);
                        }
                    }
                    finally { Object.DestroyImmediate(page); }
                }
            }
            finally { Object.DestroyImmediate(original); }
        }

        [Test]
        public void BackgroundTrafficUsesSnapshotAndMatchesMainThread()
        {
            var road = new Street(Feature.Road, new(-65, 0), new(65, 0));
            var plan = new StreetPlan { items = { road, new Street(Feature.Road, new(0, -20), new(0, 20)) } };
            var expected = StreetTraffic.Bake(plan, out float span, true);
            Texture2D actual = null;
            try
            {
                var pending = StreetTraffic.PrepareAsync(plan);
                road.b = new Vector2(145, 0);
                plan.items.Clear();
                var tracks = pending.GetAwaiter().GetResult();
                Assert.AreEqual(span, tracks.span);
                actual = tracks.Upload(true);
                Assert.IsTrue(System.MemoryExtensions.SequenceEqual<byte>(
                    expected.GetRawTextureData<byte>().AsReadOnlySpan(),
                    actual.GetRawTextureData<byte>().AsReadOnlySpan()));
            }
            finally
            {
                Object.DestroyImmediate(expected);
                if (actual) Object.DestroyImmediate(actual);
            }
        }

        [TestCase(2)]
        [TestCase(4)]
        [TestCase(6)]
        public void StreetWidthLanesAndTracksAgreeAfterReload(int count)
        {
            var road = new Street(Feature.Road, new(0, -30), new(0, 30));
            road.SetLanes(count);
            var plan = StreetPlan.Read(new StreetPlan { items = { road }, cover = Cover.Packed }.Save());
            var loaded = plan.items[0];
            Assert.AreEqual(count, loaded.Lanes);
            Assert.AreEqual(3.5f * count, loaded.width);
            var surface = new StreetSurface(plan);
            Assert.That(surface.Sample(new(loaded.width / 2 - .3f, 0)).asphalt, Is.GreaterThan(.9f));
            Assert.That(surface.Sample(new(loaded.width / 2 + .1f, 0)).kerb, Is.GreaterThan(.9f));
            var network = new StreetLanes(plan);
            Assert.AreEqual(count, network.lanes.Count);
            var map = StreetTraffic.Bake(plan, out float span, true);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    int sign = i % 2 == 0 ? 1 : -1;
                    float x = sign * (i / 2 + .5f) * 3.5f;
                    var lane = network.lanes[i];
                    Assert.AreEqual(new Vector2(x, 0), lane.Point(30));
                    Assert.AreEqual(Vector2.up * sign, lane.Direction(30));
                    float tracks = 0;
                    for (int k = -30; k <= 30; k++)
                        tracks += map.GetPixelBilinear(.5f + (x + k * .05f) / span, .5f).r;
                    Assert.Greater(tracks, 3f);
                }
            }
            finally { Object.DestroyImmediate(map); }
        }

        [Test]
        public void OuterLaneContinuesAcrossSplitAndMergesBeforeNarrowing()
        {
            var road = new Street(Feature.Road, new(0, -90), new(0, 30));
            road.SetLanes(6);
            var middle = road.Split(.375f);
            var end = middle.Split(.6f);
            end.SetLanes(2);
            Assert.AreEqual(6, middle.Lanes);
            var network = new StreetLanes(new StreetPlan { items = { road, middle, end } });
            var widths = new System.Collections.Generic.List<float>();
            var offsets = new System.Collections.Generic.List<float>();
            var route = network.Route(network.lanes[4], 0, widths, offsets);
            Assert.AreEqual(route.Length, offsets.Count);
            Assert.AreEqual(1.75f, widths[0] * .5f - offsets[0]);
            Assert.AreEqual(new Vector3(1.75f, 0, 30), route[^1]);
            for (int i = 1; i < route.Length; i++)
            {
                Assert.AreEqual(route[i].x, offsets[i]);
                if (route[i].z < -30) Assert.AreEqual(8.75f, route[i].x);
                if (route[i].z >= 0) Assert.AreEqual(1.75f, route[i].x);
                Assert.That(route[i].z, Is.GreaterThan(route[i-1].z));
                Assert.That(Mathf.Abs(route[i].x - route[i-1].x), Is.LessThan(1.3f));
            }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator CityStartsFollowingThePlayer()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(SceneModeSwitch.CourtyardPath);
            yield return new UnityEngine.TestTools.EnterPlayMode();
            yield return null;
            yield return null;
            var camera = Object.FindFirstObjectByType<TopDownCamera>();
            var driver = Object.FindFirstObjectByType<VehicleInput>();
            Assert.IsTrue(driver.walker.IsWalking);
            Assert.AreEqual(driver.walker.transform, camera.target);
            Assert.IsFalse(camera.FreeMode);
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }

        [Test]
        public void TrafficBrakesBeforeNarrowingAndSpeedsUpAfterWidening()
        {
            var plan = new StreetPlan();
            plan.items.Add(new Street(Feature.Road, new(-70, 0), new(0, 0)) { width = 8.6f });
            plan.items.Add(new Street(Feature.Road, new(0, 0), new(50, 0)) { width = 5.6f });
            var roads = new StreetLanes(plan);
            var widths = new System.Collections.Generic.List<float>();
            var route = roads.Route(roads.lanes[0], 0, widths);
            Assert.AreEqual(route.Length, widths.Count);
            var speeds = TrafficDriver.StreetSpeeds(route, widths, 1f);
            Assert.AreEqual(52f, speeds[0]);
            Assert.AreEqual(34f, speeds[^1]);
            int change = widths.FindIndex(w => w < 6f);
            Assert.That(speeds[change - 3], Is.InRange(35f, 48f));
            route = roads.Route(roads.lanes[3], 0, widths);
            speeds = TrafficDriver.StreetSpeeds(route, widths, 0f);
            Assert.AreEqual(28f, speeds[0]);
            Assert.AreEqual(46f, speeds[^1]);
            widths[0] = 4f;
            Assert.AreEqual(18f, TrafficDriver.StreetSpeeds(route, widths, 1f)[0]);
        }

        [Test]
        public void RightHandRoutesContinueAcrossReversedStreetSegments()
        {
            var plan = new StreetPlan();
            plan.items.Add(new Street(Feature.Road, new(-50, 0), new(0, 0)));
            plan.items.Add(new Street(Feature.Road, new(50, 0), new(0, 0)));
            plan.items.Add(new Street(Feature.Path, new(50, 0), new(70, 0)));
            var roads = new StreetLanes(plan);
            Assert.AreEqual(4, roads.lanes.Count);
            var east = roads.Route(roads.lanes[0], 3);
            var west = roads.Route(roads.lanes[2], 3);
            Assert.AreEqual(new Vector3(50, 0, -1.75f), east[^1]);
            Assert.AreEqual(new Vector3(-50, 0, 1.75f), west[^1]);
            for (int i = 1; i < east.Length; i++)
                Assert.That(east[i].x - east[i - 1].x, Is.InRange(.01f, 3.1f));
        }

        [Test]
        public void NarrowCurveHasOneLaneAndDoesNotJumpTheGap()
        {
            var plan = new StreetPlan();
            var curve = new Street(Feature.Road, new(0, 0), new(40, 0), Profile.Yard);
            curve.BendThrough(new(20, 10));
            plan.items.Add(curve);
            plan.items.Add(new Street(Feature.Road, new(50, 0), new(90, 0)));
            var roads = new StreetLanes(plan);
            Assert.AreEqual(3, roads.lanes.Count);
            var lane = roads.lanes[0];
            Assert.Less(Vector2.Distance(lane.Point(lane.Length * .5f), new(20, 10)), .1f);
            Assert.AreEqual(new Vector3(40, 0, 0), roads.Route(lane, 0)[^1]);
        }

        [Test]
        public void ConnectedCornerHasNoJumpToTheOppositeEnd()
        {
            var plan = new StreetPlan();
            plan.items.Add(new Street(Feature.Road, new(-50, 0), new(0, 0)));
            plan.items.Add(new Street(Feature.Road, new(0, 0), new(0, 50)));
            var roads = new StreetLanes(plan);
            var route = roads.Route(roads.lanes[0], 0);
            Assert.AreEqual(new Vector3(1.75f, 0, 50), route[^1]);
            for (int i = 1; i < route.Length; i++) Assert.Less(Vector3.Distance(route[i-1], route[i]), 3.1f);
        }
    }
}
