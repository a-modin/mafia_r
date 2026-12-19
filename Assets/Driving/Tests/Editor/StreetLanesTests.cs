using Driving.Streets;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class StreetLanesTests
    {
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
