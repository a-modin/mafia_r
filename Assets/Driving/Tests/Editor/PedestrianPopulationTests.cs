using System.Linq;
using System.Collections.Generic;
using Driving.Streets;
using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class PedestrianPopulationTests
    {
        static PedestrianMap Bake(params Street[] streets)
        {
            var plan = new StreetPlan { cover = Cover.Dry };
            plan.items.AddRange(streets);
            var surface = new StreetSurface(plan);
            var mesh = new StreetMesh();
            var cells = new List<Vector2Int>();
            for (int x = -10; x < 10; x += 10)
            for (int z = -10; z < 10; z += 10)
            {
                mesh.Build(surface, new Vector2(x, z), true);
                mesh.CollectWalks(cells);
            }
            var map = new PedestrianMap();
            map.Add(cells);
            return map;
        }

        [Test]
        public void PavementsAcrossAsphaltAreDisconnectedEvenWithPathOverRoad()
        {
            var map = Bake(new Street(Feature.Road, new(-20, 0), new(20, 0)),
                new Street(Feature.Path, new(0, -9), new(0, 9)));
            Assert.IsFalse(map.Contains(Vector2.zero));
            Assert.IsTrue(map.Contains(new(0, -4.5f)));
            var route = new List<Vector2>();
            Assert.IsTrue(map.Route(new(0, 4.5f), route));
            Assert.IsTrue(route.TrueForAll(p => p.y > 3.5f && map.Contains(p)));
            Assert.IsFalse(map.Clear(new(0, 5), new(0, -5)));
        }

        [Test]
        public void PathTurnsAcrossTileBoundaryAndContinuesAfterArrival()
        {
            var map = Bake(new Street(Feature.Path, new(-9, 0), new(0, 0)),
                new Street(Feature.Path, new(0, 0), new(0, 9)));
            var route = new List<Vector2>();
            Assert.IsTrue(map.Route(new(-4, 0), route));
            Assert.Greater(route[0].y, 3f);
            Assert.IsFalse(map.Clear(new(-4, 0), route[0]));
            Assert.IsTrue(map.Route(route[0], route));
        }

        [Test]
        public void OpposingWalkersPassEachOtherWithoutLeavingThePavement()
        {
            var map = Bake(new Street(Feature.Path, new(-9, 0), new(9, 0)));
            Vector2 a = new(-2, 0), b = new(2, 0);
            for (int i = 0; i < 160; i++)
            {
                Vector2 da = Vector2.right, db = Vector2.left;
                if (b.x > a.x && (a-b).sqrMagnitude <= 4)
                {
                    da = PedestrianPopulation.Walker.Avoid(map, a, da, b-a);
                    db = PedestrianPopulation.Walker.Avoid(map, b, db, a-b);
                }
                a += da * .03f;
                b += db * .03f;
                Assert.IsTrue(map.Contains(a) && map.Contains(b));
                Assert.Greater(Vector2.Distance(a,b), .6f);
            }
            Assert.Greater(a.x, b.x);
        }

        [Test]
        public void OncomingGroupsUseSeparateLanesEvenWhenRoutesShareOneEdge()
        {
            var map = Bake(new Street(Feature.Road, new(-20, 0), new(20, 0)));
            var east = new List<Vector2>();
            var west = new List<Vector2>();
            for (int i = 8; i >= -8; i--)
            {
                east.Add(new(i * .5f, 4));
                west.Add(new(-i * .5f, 4));
            }
            map.KeepRight(new(-4.5f, 4), east);
            map.KeepRight(new(4.5f, 4), west);
            for (int i = 0; i < east.Count; i++)
            {
                Assert.IsTrue(map.Contains(east[i]) && map.Contains(west[i]));
                Assert.Greater(west[i].y - east[i].y, .75f);
            }
        }

        [Test]
        public void NextTripContinuesForwardUnlessThePathEnds()
        {
            var map = Bake(new Street(Feature.Path, new(-9, 0), new(9, 0)));
            var path = new List<Vector2>();
            foreach (var direction in new[] { Vector2.right, Vector2.left })
            {
                Assert.IsTrue(map.Route(Vector2.zero, path, direction));
                Assert.Greater(Vector2.Dot(path[0], direction), 5f);
                Assert.IsTrue(map.Route(direction * 9, path, direction));
                Assert.Less(Vector2.Dot(path[0], direction), 4f);
            }
        }

        [Test]
        public void TouchingPedestriansStepSidewaysWithoutBackingUp()
        {
            var map = Bake(new Street(Feature.Path, new(-9, 0), new(9, 0)));
            var side = PedestrianPopulation.Walker.Avoid(map, Vector2.zero, Vector2.right, new(.57f, 0));
            Assert.AreEqual(Vector2.down, side);
        }

        [Test]
        public void PassingUsesLeftLaneOnlyWithEnoughPavement()
        {
            var street = new Street(Feature.Path, new(-9, 0), new(9, 0)) { width = 2 };
            Assert.IsTrue(PedestrianPopulation.Walker.PassingLane(Bake(street), new(-3, -.4f),
                new(-1, -.4f), Vector2.right, out var lane));
            Assert.Greater(lane.y, .4f);
            street.width = .8f;
            Assert.IsFalse(PedestrianPopulation.Walker.PassingLane(Bake(street), new(-3, 0),
                new(-1, 0), Vector2.right, out _));
        }

        [Test]
        public void DetourRejoinsBeyondCarAndKeepsOriginalDestination()
        {
            var map = Bake(new Street(Feature.Path, new(-9, 0), new(9, 0)));
            var path = new List<Vector2>();
            for (int i = 9; i > -5; i--) path.Add(new(i, 0));
            int index = PedestrianPopulation.Walker.RejoinPoint(path, new(-5, 0), Vector2.right, Vector2.zero, map);
            Assert.AreEqual(new Vector2(4, 0), path[index]);
            Assert.AreEqual(new Vector2(9, 0), path[0]);
            path.RemoveRange(0, 9);
            index = PedestrianPopulation.Walker.RejoinPoint(path, new(-5, 0), Vector2.right, Vector2.zero, map);
            Assert.AreEqual(0, index);
            Assert.Greater(path[index].x, 3f);
        }

        [Test]
        public void BumperIsDetectedEvenWhenAlreadyTouching()
        {
            var person = new GameObject("Walker");
            var car = new GameObject("Car");
            try
            {
                person.transform.position = new Vector3(30, 50, 0);
                var controller = person.AddComponent<CharacterController>();
                controller.radius = .29f;
                car.transform.position = person.transform.position + Vector3.forward * 2.32f;
                var vehicle = car.AddComponent<VehicleController>();
                vehicle.body = car.GetComponent<Rigidbody>() ?? car.AddComponent<Rigidbody>();
                car.AddComponent<BoxCollider>().size = new Vector3(1.7f, 1, 4);
                Physics.SyncTransforms();
                var hits = new RaycastHit[16];
                Assert.AreSame(vehicle, PedestrianPopulation.Walker.VehicleAhead(controller, Vector2.up, hits));
                Assert.IsNull(PedestrianPopulation.Walker.VehicleAhead(controller, Vector2.down, hits));
                vehicle.body.linearVelocity = Vector3.forward * 5;
                Assert.IsNull(PedestrianPopulation.Walker.VehicleAhead(controller, Vector2.up, hits));
            }
            finally
            {
                Object.DestroyImmediate(person);
                Object.DestroyImmediate(car);
            }
        }

        [Test]
        public void FootstepsAlongDistantPavementKeepSnowMeshBounded()
        {
            var root = new GameObject("Snow detour");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var plan = new StreetPlan { cover = Cover.Packed };
                plan.items.Add(new Street(Feature.Road, new(240, 300), new(390, 300)));
                ground.Build(plan);
                var snow = DeformableSnow.CreateStreetBanks(root.AddComponent<StreetWorkshop>(), ground, null, null);
                var tile = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Покрытие 320 / 300");
                var before = tile.sharedMesh.vertexCount;
                for (int i = 0; i < 50; i++)
                {
                    var p = new Vector2(321.5f + i * .12f, 305.7f + Mathf.Sin(i * Mathf.PI / 50));
                    ground.Disturb(p - Vector2.one * .16f, p + Vector2.one * .16f, .057f);
                    ground.FlushRelief(snow);
                }
                Assert.That(tile.sharedMesh.vertexCount - before, Is.InRange(1, 20000));
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void EmptyMapAndIsolatedPatchHaveNoTrip()
        {
            var map = new PedestrianMap();
            var starts = new List<Vector2>();
            map.Nearby(Vector2.zero, starts);
            Assert.IsEmpty(starts);
            map.Add(new() { Vector2Int.zero, Vector2Int.right });
            Assert.IsFalse(map.Route(Vector2.zero, starts));
        }
    }
}
