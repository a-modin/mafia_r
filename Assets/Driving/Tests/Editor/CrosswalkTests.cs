using System.Linq;
using Driving.Streets;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class CrosswalkTests
    {
        static Street Road() => new(Feature.Road, new Vector2(0, -20), new Vector2(0, 20));

        [Test]
        public void CrossingsFollowRoadShapeWidthAndSplits()
        {
            var road = Road();
            road.BendThrough(new Vector2(5, 0));
            road.crossings = new[] { new Crosswalk(.25f, 4), new Crosswalk(.75f, 3) };
            var plan = new StreetPlan { items = { road } };
            var copy = StreetPlan.Read(plan.Save()).items[0];
            Assert.IsEmpty(copy.CopyProfile().crossings);
            var tail = copy.Split(.5f);
            Assert.AreEqual(1, copy.crossings.Length);
            Assert.AreEqual(1, tail.crossings.Length);
            var first = new Crosswalk.Layout(copy, copy.crossings[0]);
            Assert.AreEqual(road.At(.25f), first.centre);
            Assert.AreEqual(7, first.bars);
            Assert.That(Vector2.Dot(first.across, road.Direction(.25f)), Is.EqualTo(0).Within(.0001f));
            Assert.AreEqual(1, first.Coverage(first.centre, .04f));
            Assert.AreEqual(0, first.Coverage(first.centre + first.across * .5f, .04f));
            Assert.AreEqual(0, first.Coverage(first.centre + first.along * 2.2f, .04f));
            tail.SetLanes(4);
            var second = new Crosswalk.Layout(tail, tail.crossings[0]);
            Assert.AreEqual(road.At(.75f), second.centre);
            Assert.AreEqual(14, second.bars);
            Assert.AreEqual(1.5f, second.halfWidth);
            road.crossings[0] = new Crosswalk(-.1f, 4);
            Assert.Throws<System.ArgumentException>(() => StreetPlan.Read(plan.Save()));
            road.crossings[0] = new Crosswalk(.2f, 1000);
            Assert.IsFalse(road.Valid());
        }

        [Test]
        public void WorkshopPlacesMovesAndDeletesPaintWithoutDeletingRoad()
        {
            var root = new GameObject("Zebra test");
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                workshop.view = root.AddComponent<Camera>();
                workshop.surfaceShader = Shader.Find("Driving/Street Lab");
                Assert.IsFalse(ShaderUtil.ShaderHasError(workshop.surfaceShader));
                var road = Road();
                workshop.Initialize(new StreetPlan { cover = Cover.Packed, items = { road } });
                workshop.BeginCrosswalks();
                Assert.IsFalse(workshop.PlaceCrosswalk(new Vector2(4, 0)), "Sidewalk");
                Assert.IsFalse(workshop.PlaceCrosswalk(new Vector2(0, 19)), "Too close to the end");
                Assert.IsTrue(workshop.PlaceCrosswalk(new Vector2(-2, 0)));
                Assert.IsFalse(workshop.PlaceCrosswalk(new Vector2(1, 1)), "Overlapping crossing");
                Assert.AreEqual(.5f, road.crossings[0].t);

                var tile = root.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Покрытие 0 / 0");
                var block = new MaterialPropertyBlock();
                tile.GetPropertyBlock(block);
                var paint = (Texture2D)block.GetTexture("_RoadPaint");
                Assert.IsTrue(paint);
                Assert.That(paint.GetPixel(0, 0).r, Is.GreaterThan(.9f));
                Assert.That(paint.GetPixel(12, 0).r, Is.LessThan(.1f));
                var ground = (StreetGround)typeof(StreetWorkshop).GetField("ground",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(workshop);
                ground.StampBoot(new Vector3(1, 0, 1), Vector3.forward, true);
                tile.GetPropertyBlock(block);
                Assert.IsTrue(block.GetTexture("_Tracks"));
                ground.ClearTracks();
                tile.GetPropertyBlock(block);
                Assert.AreSame(paint, block.GetTexture("_RoadPaint"));
                Assert.IsTrue(workshop.PlaceCrosswalk(new Vector2(1, 6), true));
                Assert.AreEqual(1, road.crossings.Length);
                Assert.That(road.At(road.crossings[0].t).y, Is.EqualTo(6).Within(.01f));
                Assert.That(paint.GetPixel(0, 0).r, Is.LessThan(.1f));
                workshop.DeleteCrosswalk();
                Assert.IsEmpty(road.crossings);
                Assert.AreEqual(1, workshop.plan.items.Count);
                tile.GetPropertyBlock(block);
                Assert.AreEqual(0, block.GetVector("_PaintMap").z);
                workshop.UndoStroke();
                Assert.AreEqual(1, workshop.plan.items[0].crossings.Length);
                workshop.RedoStroke();
                Assert.IsEmpty(workshop.plan.items[0].crossings);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
