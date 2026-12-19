using Driving.Streets;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class StreetLanesTests
    {
        [Test]
        public void TrafficViewLooksAcrossTheLongestRoadAtHalfItsLength()
        {
            var plan = new StreetPlan();
            plan.items.Add(new Street(Feature.Path, new(-80, 0), new(80, 0)));
            Assert.IsFalse(new StreetLanes(plan).TryLongestRoadView(out _, out _));
            plan.items.Add(new Street(Feature.Road, new(0, 0), new(0, 35)));
            plan.items.Add(new Street(Feature.Road, new(0, 5), new(40, 5))
                { curved = true, control = new(4, 5), width = 8f });
            Assert.IsTrue(new StreetLanes(plan).TryLongestRoadView(out var point, out var axis));
            Assert.That(Vector2.Distance(point, new(20, -1)), Is.LessThan(.01f));
            Assert.AreEqual(Vector2.up, axis);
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
