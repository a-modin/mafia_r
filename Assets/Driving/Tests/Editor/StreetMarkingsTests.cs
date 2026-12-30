using System.Linq;
using Driving.Streets;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class StreetMarkingsTests
    {
        static Street Road(int lanes)
        {
            var street = new Street(Feature.Road, new(0, -20), new(0, 20));
            street.SetLanes(lanes);
            return street;
        }

        static bool Painted(StreetPlan plan, float x, float z)
        {
            var point = new Vector2(x, z);
            bool painted = false;
            StreetMarkings.Draw(plan, (a, b) =>
            {
                var delta = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(point - a, delta) / delta.sqrMagnitude);
                if (Vector2.Distance(point, a + delta * t) < StreetMarkings.HalfWidth) painted = true;
            });
            return painted;
        }

        [TestCase(2)]
        [TestCase(4)]
        [TestCase(6)]
        public void OnlySelectedLanesHaveDividers(int lanes)
        {
            var road = Road(lanes);
            var plan = new StreetPlan { items = { road } };
            Assert.AreEqual(lanes == 2, Painted(plan, 0, -19));
            Assert.IsFalse(Painted(plan, 0, -16));
            foreach (int side in new[] { -1, 1 })
            {
                Assert.AreEqual(lanes > 2, Painted(plan, side * .15f, -16));
                for (int i = 1; i <= 3; i++)
                {
                    float x = side * i * Street.LaneWidth;
                    Assert.AreEqual(i < lanes / 2, Painted(plan, x, -19));
                    Assert.IsFalse(Painted(plan, x, -16));
                }
            }
        }

        [Test]
        public void DashesKeepTheirPhaseThroughSplitAndReload()
        {
            var road = Road(2);
            var tail = road.Split(.25f);
            var plan = StreetPlan.Read(new StreetPlan { items = { road, tail } }.Save());
            Assert.IsFalse(Painted(plan, 0, -9));
            Assert.IsTrue(Painted(plan, 0, -7));
            Assert.IsFalse(Painted(plan, 0, -5));
        }

        [Test]
        public void LinesFollowBendsAndLeaveJunctionsAndCrosswalksClear()
        {
            var road = Road(4);
            var plan = new StreetPlan { items = { road } };
            road.BendThrough(new(6, 0));
            Assert.IsTrue(Painted(plan, 6.15f, 0));
            Assert.IsFalse(Painted(plan, .15f, 0));
            road.crossings = new[] { new Crosswalk(.5f, 4) };
            Assert.IsFalse(Painted(plan, 6.15f, 0));
            road.crossings = null;
            var other = Road(4);
            other.a = new(-30, 0);
            other.b = new(30, 0);
            plan.items.Add(other);
            Assert.IsFalse(Painted(plan, 6.15f, 0));
            Assert.IsFalse(Painted(plan, 6, .15f));
            Assert.IsTrue(Painted(plan, -15, .15f));
        }

        [Test]
        public void RebuildRepaintsTileBordersAndClearsYardRoadsOfTheSameWidth()
        {
            var root = new GameObject("Lane paint");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var road = Road(4);
                var plan = new StreetPlan { items = { road } };
                ground.Build(plan);
                var block = new MaterialPropertyBlock();
                var tiles = root.GetComponentsInChildren<MeshRenderer>();
                Texture2D Mask(int x)
                {
                    tiles.Single(r => r.name == $"Покрытие {x} / 0").GetPropertyBlock(block);
                    return (Texture2D)block.GetTexture("_RoadPaint");
                }

                Assert.Greater(Mask(-10).GetPixel(252, 128).r, .9f);
                Assert.Greater(Mask(0).GetPixel(3, 128).r, .9f);
                Assert.Less(Mask(0).GetPixel(0, 128).r, .1f);
                road.SetLanes(2);
                ground.Build(plan);
                Assert.Greater(Mask(-10).GetPixel(255, 128).r, .9f);
                Assert.Greater(Mask(0).GetPixel(0, 128).r, .9f);
                Assert.Less(Mask(0).GetPixel(0, 25).r, .1f);
                road.SetLanes(0);
                road.width = 7;
                ground.Build(plan);
                Assert.IsNull(Mask(0));
                Assert.IsNull(Mask(-10));
            }
            finally
            {
                ground.Dispose();
                Object.DestroyImmediate(root);
            }
        }
    }
}
