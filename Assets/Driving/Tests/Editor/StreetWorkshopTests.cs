using System.Linq;
using Driving.Editor;
using Driving.Streets;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class StreetWorkshopTests
    {
        [Test]
        public void OnlyVisibleCarsInteractWithSnowRegardlessOfTrafficDriver()
        {
            var car = new GameObject("Street car");
            try
            {
                var tracks = car.AddComponent<SnowWheelTracks>();
                var eye = new GameObject("View").AddComponent<Camera>();
                eye.transform.SetParent(car.transform);
                eye.enabled = false;
                eye.transform.SetPositionAndRotation(new Vector3(150, 20, 0), Quaternion.Euler(90, 0, 0));
                Assert.IsFalse(tracks.DrawDetail(eye));
                var driver = car.AddComponent<TrafficDriver>();
                tracks.BindStreet(null);
                Assert.IsFalse(tracks.DrawDetail(eye));
                eye.transform.position = new Vector3(0, 150, 0);
                Assert.IsTrue(tracks.DrawDetail(eye));
                eye.transform.position = new Vector3(50, 20, 0);
                Assert.IsFalse(tracks.DrawDetail(eye));
                eye.orthographic = true;
                eye.orthographicSize = 10;
                eye.aspect = 1;
                eye.transform.position = new Vector3(10, 20, 0);
                Assert.IsTrue(tracks.DrawDetail(eye));
                driver.enabled = false;
                eye.transform.position = new Vector3(150, 20, 0);
                Assert.IsFalse(tracks.DrawDetail(eye));
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void ParkedSnowShelterCrossesTilesAndLeavesNoHistory()
        {
            var root = new GameObject("Parking");
            var shader = Shader.Find("Driving/Street Lab");
            var ground = new StreetGround(root.transform, shader, null, null, null);
            try
            {
                ground.Build(new StreetPlan { cover = Cover.Packed });
                var hull = new GameObject("Car").AddComponent<BoxCollider>();
                hull.transform.SetParent(root.transform);
                hull.size = new Vector3(1.8f, 1, 4);
                hull.transform.rotation = Quaternion.Euler(0, 45, 0);
                var first = new StreetGround.ParkingSpace(hull);
                Assert.IsTrue(first.Contains(hull));
                var tiles = root.GetComponentsInChildren<MeshRenderer>()
                    .Where(r => r.name == "Покрытие 0 / 0" || r.name == "Покрытие -10 / -10").ToArray();
                Assert.AreEqual(2, tiles.Length);
                var props = new MaterialPropertyBlock();
                void Check(int count)
                {
                    foreach (var tile in tiles)
                    {
                        tile.GetPropertyBlock(props);
                        Assert.AreEqual(count, props.GetFloat("_ParkingCount"));
                    }
                }
                ground.SetParking(first, true);
                Check(1);
                hull.transform.position = Vector3.right * 2;
                Assert.IsFalse(first.Contains(hull));
                var next = new StreetGround.ParkingSpace(hull);
                ground.SetParking(next, true);
                Check(2);
                ground.SetParking(first, false);
                Check(1);
                ground.SetParking(next, false);
                Check(0);

                var car = hull.gameObject;
                var cover = car.AddComponent<VehicleSnowCover>();
                var tracks = car.AddComponent<SnowWheelTracks>();
                car.GetComponent<VehicleController>().body = car.GetComponent<Rigidbody>() ?? car.AddComponent<Rigidbody>();
                tracks.BindStreet(DeformableSnow.CreateStreetBanks(root.AddComponent<StreetWorkshop>(), ground, null, null));
                void Invoke(string method) => typeof(SnowWheelTracks).GetMethod(method,
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(tracks, null);
                Invoke("Awake");
                Invoke("OnEnable");
                cover.covered = false;
                Invoke("LateUpdate");
                Check(0);
                cover.covered = true;
                Invoke("LateUpdate");
                Check(1);
                hull.transform.position += Vector3.forward;
                Invoke("LateUpdate");
                Check(0);
                Invoke("LateUpdate");
                Check(0);
                tracks.ResetParking();
                hull.transform.position = Vector3.zero;
                Invoke("LateUpdate");
                Check(1);
                Invoke("OnDisable");
                Check(0);
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
            }
            finally { Object.DestroyImmediate(root); ground.Dispose(); }
        }

        [Test]
        public void IncrementalTrackMipsMatchFullRegeneration()
        {
            var root = new GameObject("Street track mips");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                ground.Build(new StreetPlan { cover = Cover.Packed });
                var renderer = root.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Покрытие 0 / 0");
                var block = new MaterialPropertyBlock();
                foreach (float x in new[] { .01f, 4.77f, 4.93f, 9.99f })
                {
                    ground.StampTyre(new(x, x), new(x + .25f, x + .24f));
                    ground.StampBoot(new(x, 0, x + .1f), Vector3.forward, true);
                    ground.FlushTracks();
                    renderer.GetPropertyBlock(block);
                    var marks = (Texture2D)block.GetTexture("_Tracks");
                    var incremental = marks.GetRawTextureData<byte>().ToArray();
                    marks.Apply(true);
                    Assert.IsTrue(System.MemoryExtensions.SequenceEqual<byte>(incremental, marks.GetRawTextureData<byte>().AsSpan()),
                        $"Mismatch after contact at {x}");
                }
            }
            finally { Object.DestroyImmediate(root); ground.Dispose(); }
        }

        [Test]
        public void StreamingSpreadsVisibleTrackUploadsAcrossFramesWithoutDroppingMarks()
        {
            var root = new GameObject("Streaming tracks");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                ground.Build(new StreetPlan { cover = Cover.Packed });
                ground.StartStreetStreaming();
                var view = new GameObject("View").AddComponent<Camera>();
                view.transform.SetParent(root.transform);
                view.enabled = false;
                view.orthographic = true;
                view.orthographicSize = 42;
                view.aspect = 1;
                view.transform.SetPositionAndRotation(new Vector3(30, 8, 5), Quaternion.Euler(90, 0, 0));
                for (int x = 5; x < 60; x += 10)
                    ground.StampTyre(new(x, 4), new(x, 6));
                int first = ground.FlushTracks(view);
                Assert.That(first, Is.InRange(1, 4));
                // Add a second print to a tile still queued. Both mip chains
                // should eventually reach the renderer in a single upload.
                ground.StampTyre(new(56, 4), new(56, 6));
                int total = first;
                for (int i = 0; i < 6; i++) total += ground.FlushTracks(view);
                Assert.AreEqual(6, total);
                var block = new MaterialPropertyBlock();
                var renderers = root.GetComponentsInChildren<MeshRenderer>();
                for (int x = 0; x < 60; x += 10)
                {
                    renderers.Single(r => r.name == $"Покрытие {x} / 0").GetPropertyBlock(block);
                    var marks = (Texture2D)block.GetTexture("_Tracks");
                    Assert.Greater(marks.GetPixelBilinear(.5f, .5f, 1).r, .3f);
                    if (x == 50) Assert.Greater(marks.GetPixelBilinear(.6f, .5f, 1).r, .3f);
                }
                Assert.Zero(ground.FlushTracks());
            }
            finally { ground.Dispose(); Object.DestroyImmediate(root); }
        }

        [Test]
        public void OffscreenTracksUploadTogetherOnReturnAndUnchangedTracksStayClean()
        {
            var root = new GameObject("Street tracks");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                ground.Build(new StreetPlan { cover = Cover.Packed });
                var view = new GameObject("View").AddComponent<Camera>();
                view.transform.SetParent(root.transform);
                view.enabled = false;
                view.transform.SetPositionAndRotation(new Vector3(5, 6, 5), Quaternion.Euler(90, 0, 0));
                var renderers = root.GetComponentsInChildren<MeshRenderer>();
                Texture2D Stamp(int x)
                {
                    ground.StampTyre(new(x+5, 4), new(x+5, 6));
                    var block = new MaterialPropertyBlock();
                    renderers.Single(r => r.name == $"Покрытие {x} / 0").GetPropertyBlock(block);
                    return (Texture2D)block.GetTexture("_Tracks");
                }
                var hidden = Stamp(40);
                var visible = Stamp(0);
                Assert.AreEqual(1, ground.FlushTracks(view));
                Assert.Greater(visible.GetPixelBilinear(.5f,.5f,1).r, .3f);
                ground.StampTyre(new(46, 4), new(46, 6));
                Assert.Zero(ground.FlushTracks(view));
                view.transform.position = new Vector3(45, 6, 5);
                Assert.AreEqual(1, ground.FlushTracks(view));
                Assert.Greater(hidden.GetPixelBilinear(.5f,.5f,1).r, .3f);
                Assert.Greater(hidden.GetPixelBilinear(.6f,.5f,1).r, .3f);
                Stamp(40);
                Assert.Zero(ground.FlushTracks(view));
                ground.StampTyre(new(6,4), new(6,6));
                Assert.Zero(ground.FlushTracks(view));
                ground.ClearTracks();
                Assert.Zero(ground.FlushTracks());
                Assert.IsFalse(visible || hidden);
            }
            finally { Object.DestroyImmediate(root); ground.Dispose(); }
        }

        [Test]
        public void VehicleSootLeavesSnowAndTracksIntactAfterFireAndExplosion()
        {
            var root = new GameObject("Street soot");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var plan = new StreetPlan { cover = Cover.Packed, snowReliefCm = 0 };
                plan.items.Add(new Street(Feature.Road, new(0,-15), new(0,15)) { manualIron = true });
                ground.Build(plan);
                var snow = DeformableSnow.CreateStreetBanks(root.AddComponent<StreetWorkshop>(), ground, null, null);
                var car = new GameObject("Burning car");
                car.transform.SetParent(root.transform);
                car.transform.position = new Vector3(4.7f, .2f, 0);
                car.transform.rotation = Quaternion.Euler(90 * Vector3.up);
                car.AddComponent<BoxCollider>().size = new Vector3(1.8f, 1, 4.2f);
                car.AddComponent<VehicleDamage>();
                car.AddComponent<SnowWheelTracks>().streetBanks = snow;
                var ash = car.AddComponent<GroundAsh>();
                ash.strength = .5f;
                var walk = new Vector3(4.7f, 0, -.2f);
                var road = new Vector3(2.5f, 0, .2f);
                var bank = new Vector3(6.7f, 0, .2f);
                float film = ground.SnowDepth(walk), deep = ground.SnowDepth(bank);
                Assert.That(film, Is.InRange(.01f, .06f));
                Assert.Greater(deep, .1f);
                float roadFilm = ground.SnowDepth(road);
                Assert.Positive(roadFilm);
                ground.StampBoot(walk, Vector3.forward, true);
                ash.ScorchPaving(false);
                Assert.AreEqual(film, ground.SnowDepth(walk));
                ash.ScorchPaving(true);
                ground.StampTyre(new(4, .1f), new(5, .1f));
                ground.FlushTracks();
                Assert.AreEqual(film, ground.SnowDepth(walk));
                Assert.AreEqual(film, ground.SnowDepth(walk + Vector3.forward * 1.5f), .001f);
                Assert.AreEqual(roadFilm, ground.SnowDepth(road));
                Assert.AreEqual(deep, ground.SnowDepth(bank));
                Assert.AreEqual(film, ground.SnowDepth(walk + Vector3.forward * 5), .001f);
                var block = new MaterialPropertyBlock();
                foreach (string tile in new[] { "Покрытие 0 / -10", "Покрытие 0 / 0" })
                {
                    root.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == tile).GetPropertyBlock(block);
                    Assert.IsTrue(block.GetTexture("_Tracks"));
                    Assert.IsTrue(block.GetTexture("_VehicleSoot"));
                }
                snow.ResetStreetBanks();
                Assert.AreEqual(film, ground.SnowDepth(walk));
                ground.Build(new StreetPlan { cover = Cover.Dry });
                ash.ScorchPaving(true);
                Assert.IsFalse(root.GetComponentsInChildren<MeshRenderer>().Any(r => r.HasPropertyBlock()));
            }
            finally { Object.DestroyImmediate(root); ground.Dispose(); }
        }

        [Test]
        public void CratePrintsShareTheSnowMaskAndLimitWorkPerFrame()
        {
            var root = new GameObject("Crate snow");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                ground.Build(new StreetPlan { cover = Cover.Fresh, snowReliefCm = 0 });
                var snow = DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                var half = new Vector2(.30f, .20f);
                for (int i = 0; i < 30; i++)
                    snow.QueueCratePrint(new Vector3(1 + i % 6, 0, 1 + i / 6), Vector2.up, half);
                var timer = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 15; i++)
                {
                    Assert.AreEqual(2, snow.FlushCratePrints());
                    ground.FlushTracks();
                }
                timer.Stop();
                Debug.Log($"30 crate prints including mask uploads: {timer.Elapsed.TotalMilliseconds:F2} ms over 15 batches");
                Assert.Zero(snow.FlushCratePrints());
                var block = new MaterialPropertyBlock();
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.GetPropertyBlock(block);
                    if (block.GetTexture("_Tracks") is not Texture2D marks) continue;
                    Assert.That(marks.GetPixelBilinear(.1f, .125f).g, Is.GreaterThan(.4f));
                    Assert.Zero(marks.GetPixelBilinear(.125f, .1f).g);
                    Assert.Zero(marks.GetPixelBilinear(.1f, .1f).r);
                    break;
                }
                Assert.IsNotNull(block.GetTexture("_Tracks"));
                ground.Build(new StreetPlan { cover = Cover.Dry });
                snow.QueueCratePrint(Vector3.zero, Vector2.right, half);
                Assert.Zero(snow.FlushCratePrints());
            }
            finally { Object.DestroyImmediate(root); ground.Dispose(); }
        }

        [Test]
        public void DistantTracksReleaseTextureMeshAndSnowSamplesWhileVisibleOnesStay()
        {
            var root = new GameObject("Track cleanup");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                ground.Build(new StreetPlan { cover = Cover.Packed, groundSnowCm = 45, snowReliefCm = 0 });
                ground.Drive(true);
                var snow = DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                var view = root.AddComponent<Camera>();
                view.orthographic = true;
                view.orthographicSize = 18;
                view.transform.SetPositionAndRotation(new Vector3(-205, 30, 5), Quaternion.Euler(90, 0, 0));
                var far = new Vector3(-205, .025f, 5);
                var near = new Vector3(5, .025f, 5);
                var tile = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Покрытие -210 / 0");
                var original = tile.sharedMesh;
                var properties = new MaterialPropertyBlock();
                for (int i = 0; i < 3; i++)
                {
                    foreach (var point in new[] { near, far })
                        snow.StampStreetTyre(point - Vector3.forward, point + Vector3.forward);
                    snow.PushSnow(new Vector2(-203, 5.5f), Vector2.up, .8f, Vector2.one * .025f, 1.4f);
                    ground.FlushTracks();
                    ground.FlushRelief(snow);
                    var relief = tile.sharedMesh;
                    Assert.AreNotSame(original, relief);
                    var renderer = tile.GetComponent<MeshRenderer>();
                    renderer.GetPropertyBlock(properties);
                    var marks = properties.GetTexture("_Tracks");
                    Assert.IsTrue(marks);
                    view.transform.position = far + Vector3.up * 30;
                    snow.TrimTracks(near, GeometryUtility.CalculateFrustumPlanes(view));
                    Assert.AreSame(relief, tile.sharedMesh);
                    Assert.Less(snow.SnowSurfaceY(new Vector2(-205, 5)), .1f);
                    view.transform.position = near + Vector3.up * 30;
                    snow.TrimTracks(near, GeometryUtility.CalculateFrustumPlanes(view));
                    Assert.IsFalse(marks);
                    Assert.IsFalse(relief);
                    Assert.AreSame(original, tile.sharedMesh);
                    Assert.IsFalse(renderer.HasPropertyBlock());
                    Assert.That(snow.SnowSurfaceY(new Vector2(-205, 5)), Is.EqualTo(.45f).Within(.001f));
                    Assert.That(snow.SnowSurfaceY(new Vector2(-203, 5)), Is.EqualTo(.45f).Within(.001f));
                    Assert.Less(snow.SnowSurfaceY(new Vector2(5, 5)), .1f);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        static Street Road() => new(Feature.Road, new(0,-30), new(0,30));
        static StreetSurface Build(params Street[] entries) =>
            new(new StreetPlan { items = entries.ToList() });

        static Street Area(Feature kind, DrawMode mode, params Vector2[] points) =>
            new(kind, points[0], points[^1]) { mode = mode, stroke = points, width = 2, height = 0 };

        [TestCase(false)]
        [TestCase(true)]
        public void ParkingOpensOnlyItsOwnEntranceAndDoesNotBakeExtraTraffic(bool outline)
        {
            var road = Road();
            road.left.edging = true;
            road.wear = .18f;
            var parking = outline
                ? Area(Feature.Road, DrawMode.Outline, new(3,-2), new(13,-2), new(13,2), new(3,2))
                : Area(Feature.Road, DrawMode.Brush, new(3,0), new(9,0), new(12,0));
            foreach (var cover in new[] { Cover.Dry, Cover.Fresh, Cover.Packed, Cover.Cleared })
            {
                var plan = new StreetPlan { cover = cover, items = { road } };
                var original = new StreetSurface(plan);
                plan.MatchPaving(parking);
                Assert.AreEqual(road.wear, parking.wear);
                plan.items.Add(parking);
                var surface = new StreetSurface(StreetPlan.Read(plan.Save()));
                Assert.AreEqual(original.TrafficKey, surface.TrafficKey);
                for (int i = 29; i <= 119; i++)
                {
                    var p = surface.Sample(new(i * .1f,0));
                    Assert.That(p.asphalt, Is.EqualTo(1));
                    Assert.That(p.pavement + p.kerb + p.bank, Is.Zero);
                    Assert.That(p.drive, Is.LessThan(.06f));
                    Assert.That(p.height, Is.LessThan(.06f));
                }
                Assert.That(surface.Sample(new(3.6f,6)).kerb, Is.EqualTo(1));
                Assert.That(surface.Sample(new(4.7f,6)).pavement, Is.EqualTo(1));
                Assert.That(surface.Sample(new(11,5)).asphalt, Is.Zero);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WalkExtensionKeepsTheSlabHeightAndOnlyCutsTheOuterKerb(bool outline)
        {
            var road = Road();
            road.left.edging = true;
            road.left.height = .19f;
            road.wear = .21f;
            var area = outline
                ? Area(Feature.Path, DrawMode.Outline, new(4.6f,1), new(12,1), new(12,-1), new(4.6f,-1))
                : Area(Feature.Path, DrawMode.Brush, new(4.6f,0), new(11,0));
            var plan = new StreetPlan { items = { road } };
            plan.MatchPaving(area);
            Assert.AreEqual(.19f, area.height);
            Assert.AreEqual(road.wear, area.wear);
            plan.items.Add(area);
            foreach (var cover in new[] { Cover.Dry, Cover.Fresh, Cover.Packed, Cover.Cleared })
            {
                plan.cover = cover;
                var surface = new StreetSurface(StreetPlan.Read(plan.Save()));
                Assert.That(surface.Sample(new(3.6f,0)).kerb, Is.EqualTo(1));
                Assert.That(surface.Sample(new(5.8f,4)).kerb, Is.EqualTo(1));
                for (int i = 42; i <= 110; i++)
                {
                    var p = surface.Sample(new(i * .1f,0));
                    Assert.That(p.pavement, Is.EqualTo(1));
                    Assert.That(p.kerb + p.trail + p.bank, Is.Zero);
                    Assert.That(p.drive, Is.InRange(.19f, .26f));
                }
            }
        }

        [Test]
        public void AbuttingAreasBridgeBothEdgesWithoutOverlappingTheExistingPaving()
        {
            var road = Road();
            road.left.edging = true;
            road.wear = 0;
            var parking = Area(Feature.Road, DrawMode.Outline,
                new(3.7f,1),new(9,1),new(9,-1),new(3.7f,-1));
            var plaza = Area(Feature.Path, DrawMode.Outline,
                new(5.9f,5),new(9,5),new(9,8),new(5.9f,8));
            var plan = new StreetPlan { items = { road } };
            plan.MatchPaving(parking);
            plan.MatchPaving(plaza);
            Assert.That(plaza.height, Is.EqualTo(.15f));
            plan.items.Add(parking);
            plan.items.Add(plaza);
            var surface = new StreetSurface(plan);
            for (int i = 0; i <= 10; i++)
            {
                var entry = surface.Sample(new(3.5f + i * .02f, 0));
                Assert.That(entry.asphalt, Is.EqualTo(1));
                Assert.That(entry.drive, Is.Zero.Within(.002f));
                var walk = surface.Sample(new(5.7f + i * .02f, 6));
                Assert.That(walk.pavement, Is.EqualTo(1));
                Assert.That(walk.drive, Is.EqualTo(.162f).Within(.002f));
            }
        }

        [Test]
        public void LongBrushStillCoversEveryRun()
        {
            var points = Enumerable.Range(0, 81).Select(i => new Vector2(i - 40, i % 2)).ToArray();
            var road = Area(Feature.Road, DrawMode.Brush, points);
            var surface = Build(road);
            foreach (var p in points) Assert.That(surface.Sample(p).asphalt, Is.EqualTo(1));
            Assert.That(surface.Sample(new(30,6)).asphalt, Is.Zero);
        }

        [Test]
        public void ConcavePlazaFillsInteriorTilesButNotTheNotch()
        {
            var area = Area(Feature.Road, DrawMode.Outline,
                new(-40,-40),new(40,-40),new(40,0),new(0,0),new(0,40),new(-40,40));
            Assert.IsTrue(area.Valid());
            var surface = Build(area);
            var point = new Vector2(-15,-15);
            var tile = surface.Tile(point, 7.08f, out _, out var dense);
            Assert.IsTrue(dense);
            Assert.AreEqual(1, tile.Sample(point).asphalt);
            Assert.AreEqual(0, surface.Sample(new(10,10)).asphalt);
            Assert.AreEqual(0, area.Closest(point, out _));
            Assert.That(area.Closest(new(10,10), out _), Is.EqualTo(10).Within(.001f));
            Assert.IsFalse(Area(Feature.Path, DrawMode.Outline, new(0,2),new(2,0),new(3,2),new(0,0)).Valid());
            Assert.IsFalse(Area(Feature.Path, DrawMode.Outline, new(3,2),new(3,3),new(3,4)).Valid());
            Assert.IsFalse(Area(Feature.Kerb, DrawMode.Brush, Vector2.zero).Valid());
        }

        [Test]
        public void BrushAcceptsADabAndFollowsTheBendWithoutAClosingChord()
        {
            var bend = Area(Feature.Path, DrawMode.Brush, new(0,0), new(0,10), new(10,10));
            var dab = Area(Feature.Road, DrawMode.Brush, new Vector2(8,0));
            var surface = Build(bend, dab);
            Assert.That(surface.Sample(new(5,5)).pavement, Is.Zero);
            Assert.That(surface.Sample(new(0,5)).pavement, Is.EqualTo(1));
            Assert.That(surface.Sample(new(8,0)).asphalt, Is.EqualTo(1));
            Assert.That(surface.Sample(new(8,2)).asphalt, Is.Zero);
        }

        [TestCase("Dry")]
        [TestCase("Fresh")]
        [TestCase("Packed")]
        [TestCase("Cleared")]
        public void EntranceWalkContinuesAcrossTheOuterKerbAndOutOfTheSnow(string cover)
        {
            var road = Road();
            road.left.edging = true;
            var path = new Street(Feature.Path, new(4.7f,2), new(11,2));
            var surface = new StreetSurface(new StreetPlan
                { cover = System.Enum.Parse<Cover>(cover), items = { road, path } });
            var previous = surface.Sample(path.a);
            for (int i = 48; i <= 110; i++)
            {
                var next = surface.Sample(new(i * .1f, 2));
                Assert.That(next.pavement, Is.GreaterThan(.95f));
                Assert.That(next.widths.y, Is.Zero, "No outer stone through the passage");
                Assert.That(Mathf.Abs(next.drive - previous.drive), Is.LessThan(.027f), $"step at {i}");
                Assert.That(Mathf.Abs(next.height - previous.height), Is.LessThan(.027f));
                Assert.That(next.snowDepth, Is.LessThan(.06f));
                previous = next;
            }
            Assert.That(surface.Sample(new(5.95f,2)).drive, Is.GreaterThan(.115f));
            Assert.That(previous.drive, Is.LessThan(.08f));
        }

        [Test]
        public void NarrowBootTrailFollowsDiagonalAtCentimetreWidths()
        {
            var a = new Vector2(6.13f, 4.07f);
            var b = a + new Vector2(8, 6);
            var trail = new Street(Feature.BootTrail, a, b) { stroke = new[] { a, b } };
            var plan = new StreetPlan { items = { trail }, cover = Cover.Packed, groundSnowCm = 45, snowReliefCm = 0 };
            Assert.AreEqual(.4f, trail.width);
            foreach (float width in new[] { .2f, .37f, .5f })
            {
                trail.width = width;
                var loaded = StreetPlan.Read(plan.Save());
                Assert.AreEqual(width, loaded.items.Single().width);
                var surface = new StreetSurface(loaded);
                for (int i = 1; i < 50; i++)
                {
                    var p = Vector2.Lerp(a, b, i / 50f);
                    var centre = surface.Sample(p);
                    Assert.Greater(centre.trail, .9f);
                    Assert.That(.45f - centre.bed, Is.InRange(.07f * width, .16f * width));
                    foreach (float sign in new[] { -1f, 1f })
                    {
                        var side = new Vector2(-.6f, .8f) * sign;
                        Assert.Less(surface.Sample(p + side * (.5f * width + .05f)).trail, .05f);
                        Assert.AreEqual(.45f, surface.Sample(p + side * (.5f * width + .22f)).bed, .001f);
                    }
                }
            }
            trail.width = .19f;
            Assert.IsFalse(trail.Valid());
            trail.kind = Feature.Footpath;
            trail.width = .4f;
            Assert.IsFalse(trail.Valid());
        }

        [Test]
        public void BootTrailPushesLooseSnowToBothSidesAndKeepsCrossingsOpen()
        {
            var a = new Vector2(1, 5);
            var b = new Vector2(9, 5);
            var line = new Street(Feature.BootTrail, a, b) { stroke = new[] { a, b } };
            var plan = new StreetPlan { cover = Cover.Packed, groundSnowCm = 45, snowReliefCm = 0, items = { line } };
            var surface = new StreetSurface(plan);
            float level = surface.Sample(new(5, 7)).bed;
            foreach (float z in new[] { 4.73f, 5.27f })
            {
                var rim = surface.Sample(new(5, z));
                Assert.That(rim.bed - level, Is.InRange(.006f, .03f));
                Assert.That(rim.drive, Is.EqualTo(surface.Sample(new(5, 7)).drive).Within(.001f));
            }
            var trough = Enumerable.Range(0, 60).Select(i => surface.Sample(new(2 + .1f * i, 5)).bed).ToArray();
            Assert.That(level - trough.Max(), Is.InRange(.03f, .06f));
            Assert.Greater(trough.Max() - trough.Min(), .004f);
            plan.groundSnowCm = 10;
            Assert.Less(new StreetSurface(plan).Sample(new(5, 4.73f)).bank, .025f);
            plan.groundSnowCm = 45;
            plan.items.Add(new Street(Feature.BootTrail, new(5, 1), new(5, 9))
                { stroke = new Vector2[] { new(5, 1), new(5, 9) } });
            var crossing = new StreetSurface(plan).Sample(new(5, 4.73f));
            Assert.AreEqual(0, crossing.bank);
            Assert.Less(crossing.bed, level - .03f);
        }

        [Test]
        public void DistantRoadRetainsSeamsAndWheelSurface()
        {
            var root = new GameObject("Road zoom");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var plan = new StreetPlan { cover = Cover.Packed };
                plan.items.Add(new Street(Feature.Road, new(0,-15), new(0,15)) { manualIron = true });
                ground.Build(plan);
                ground.Drive(true);
                var camera = new GameObject("Road camera").AddComponent<Camera>();
                camera.enabled = false;
                camera.transform.SetParent(root.transform);
                var filter = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Покрытие 0 / 0");
                var collider = filter.GetComponent<MeshCollider>();
                var wheel = collider.sharedMesh;
                var near = filter.sharedMesh;
                camera.transform.position = new Vector3(5,60,5);
                ground.UpdateSnowLod(camera, null);
                var far = filter.sharedMesh;
                TestContext.WriteLine($"Road triangles {near.GetIndexCount(0)/3} -> {far.GetIndexCount(0)/3}");
                Assert.Less(far.GetIndexCount(0), near.GetIndexCount(0)/4);
                Vector3[] Border(Mesh mesh)
                {
                    var detail = new System.Collections.Generic.List<Vector4>();
                    mesh.GetUVs(0, detail);
                    return mesh.vertices.Where((p,i) => detail[i].w >= 0 &&
                        (p.x == 0 || p.x == 10 || p.z == 0 || p.z == 10)).ToArray();
                }
                CollectionAssert.AreEquivalent(Border(near), Border(far));
                Assert.AreSame(wheel, collider.sharedMesh);
                camera.transform.position = new Vector3(5,4,5);
                ground.UpdateSnowLod(camera, null);
                Assert.AreSame(near, filter.sharedMesh);
                var snow = DeformableSnow.CreateStreetBanks(root.AddComponent<StreetWorkshop>(), ground, null, null);
                snow.StampStreetTyre(new(7,.025f,1), new(7,.025f,8));
                ground.FlushRelief(snow);
                var pressed = filter.sharedMesh;
                Assert.AreNotSame(near, pressed);
                float y = snow.SnowSurfaceY(new Vector2(7,4));
                camera.transform.position = new Vector3(5,32,5);
                ground.UpdateSnowLod(camera, snow);
                Assert.AreSame(far, filter.sharedMesh);
                TestContext.WriteLine($"Driven road triangles {pressed.GetIndexCount(0)/3} -> {far.GetIndexCount(0)/3}");
                camera.transform.position = new Vector3(5,5,5);
                ground.UpdateSnowLod(camera, snow);
                Assert.AreSame(pressed, filter.sharedMesh);
                Assert.AreEqual(y, snow.SnowSurfaceY(new Vector2(7,4)));
                Assert.AreSame(wheel, collider.sharedMesh);
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void StreamedTrailIgnoresReplacedAndAppendedStepsAndMatchesWorkshop()
        {
            var pressure = new StreetGround.TrailPressure();
            var old = new System.Collections.Generic.List<(Vector2, Vector2, float)>
                { (Vector2.one, Vector2.up, .1f) };
            var current = new System.Collections.Generic.List<(Vector2, Vector2, float)>
                { (Vector2.one * 2, Vector2.right, .08f) };
            Assert.IsFalse(pressure.TryPrepare(old, out _));

            float[] grid = null;
            void Verify()
            {
                Assert.IsTrue(System.Threading.SpinWait.SpinUntil(
                    () => pressure.TryPrepare(current, out grid), 5000));
                Assert.NotNull(grid);
                var expected = new float[grid.Length];
                StreetGround.TrailPressure.RasterizeSteps(current, expected);
                Assert.IsTrue(expected.Any(value => value > 0));
                Assert.IsTrue(expected.SequenceEqual(grid));
                Assert.IsTrue(pressure.TryPrepare(current, out var cached));
                Assert.AreSame(grid, cached);
            }
            Verify();
            current.Add((Vector2.one * 3, new Vector2(.6f, .8f), .12f));
            Assert.IsFalse(pressure.TryPrepare(current, out _));
            Verify();
        }

        [Test]
        public void SnowQualityKeepsLiveGeometryAtWalkingHeightAndScalesItToAnyDistance()
        {
            var root = new GameObject("Snow quality");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                ground.Build(new StreetPlan { cover = Cover.Packed, groundSnowCm = 45, snowReliefCm = 0 });
                var snow = DeformableSnow.CreateStreetBanks(root.AddComponent<StreetWorkshop>(), ground, null, null);
                var view = new GameObject("Zoom").AddComponent<Camera>();
                view.transform.SetParent(root.transform);
                view.enabled = false;
                view.transform.rotation = Quaternion.Euler(90,0,0);
                var filter = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Покрытие 0 / 0");
                var material = filter.GetComponent<MeshRenderer>().sharedMaterial;
                var original = filter.sharedMesh;
                snow.PressLegPath(new(1,.025f,5.04f), new(9,.025f,5.04f), 1);
                snow.StampStreetTyre(new(7,.025f,1), new(7,.025f,8));
                ground.FlushRelief(snow);
                float support = snow.SnowSurfaceY(new Vector2(4,5.04f));

                uint At(float height, bool detailed, float blend = 0)
                {
                    view.transform.position = new Vector3(5,height,5);
                    ground.UpdateSnowLod(view,snow,detailed);
                    Assert.AreEqual(blend, material.GetFloat("_SnowTextureBlend"), .001f);
                    var mesh = filter.sharedMesh;
                    if (blend == 1) Assert.AreSame(original, mesh);
                    else
                    {
                        Assert.IsTrue(mesh.vertices.Any(p => p.x < 4 && p.y < .12f), "Walking groove");
                        Assert.IsTrue(mesh.vertices.Any(p => p.z < 4 && p.y < .12f), "Tyre");
                    }
                    TestContext.WriteLine($"Height {height}, detailed {detailed}, triangles {mesh.GetIndexCount(0)/3}");
                    return mesh.GetIndexCount(0);
                }

                uint near = At(4,true);
                uint middle = At(12,true);
                uint walking = At(20,false);
                Assert.Greater(near,middle);
                Assert.Greater(middle,walking);
                var block = new MaterialPropertyBlock();
                var renderer = filter.GetComponent<MeshRenderer>();
                renderer.GetPropertyBlock(block);
                Assert.IsFalse(block.GetTexture("_SnowRelief"));
                At(25,false);
                At(26,false);
                At(27.5f,false,.5f);
                At(35,false,1);
                uint far = At(120,true);
                Assert.Less(far,walking);
                snow.PressLegPath(new(1,.025f,2), new(4,.025f,2), 1);
                ground.FlushRelief(snow);
                Assert.IsTrue(filter.sharedMesh.vertices.Any(p => p.x < 4 && p.z < 3 && p.y < .12f));
                At(120,false,1);
                renderer.GetPropertyBlock(block);
                var map = (Texture2D)block.GetTexture("_SnowRelief");
                var uv = block.GetVector("_ReliefMap");
                Assert.Greater(map.GetPixelBilinear(2*uv.z+uv.w,2*uv.z+uv.w).r, .85f);
                // At high altitude only the displacement map is drawn. A zoom
                // must reveal both edits even if no idle frame occurred.
                foreach (float z in new[] { 6.5f, 8.5f })
                {
                    snow.PressLegPath(new(1,.025f,z), new(4,.025f,z), 1);
                    ground.FlushRelief(snow);
                    At(120,false,1);
                    Assert.Greater(map.GetPixelBilinear(2*uv.z+uv.w,z*uv.z+uv.w).r, .7f);
                }
                Assert.Greater(ground.DeferredReliefCount, 0);
                At(4,false);
                Assert.Zero(ground.DeferredReliefCount);
                foreach (float z in new[] { 6.5f, 8.5f })
                    Assert.IsTrue(filter.sharedMesh.vertices.Any(p => p.x < 4 && Mathf.Abs(p.z-z)<.1f && p.y<.12f));
                view.orthographic = true;
                view.orthographicSize = 60;
                At(120,true);
                view.orthographicSize = 10;
                At(120,false);
                view.orthographic = false;
                At(4,false);
                Assert.AreEqual(support, snow.SnowSurfaceY(new Vector2(4,5.04f)));
                ground.ClearTracks();
                Assert.AreSame(original, filter.sharedMesh);
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void MeltedSnowStaysBelowBoardsAtDistantLodAcrossTileBoundary()
        {
            var root = new GameObject("Melt zoom");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                ground.Build(new StreetPlan { cover = Cover.Packed, groundSnowCm = 45, snowReliefCm = 0 });
                var snow = DeformableSnow.CreateStreetBanks(root.AddComponent<StreetWorkshop>(), ground, null, null);
                var view = root.AddComponent<Camera>();
                view.enabled = false;
                view.transform.SetPositionAndRotation(new Vector3(0, 60, 5), Quaternion.Euler(90, 0, 0));
                var foot = new Vector3(0, .45f, 5);
                Assert.IsTrue(snow.MeltUnderCrate(foot, 1));
                ground.FlushRelief(snow);
                for (int i = 0; i < 3; i++) ground.UpdateSnowLod(view, snow);
                var tiles = root.GetComponentsInChildren<MeshRenderer>();
                foreach (var name in new[] { "Покрытие -10 / 0", "Покрытие 0 / 0" })
                {
                    var renderer = tiles.Single(r => r.name == name);
                    var block = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block);
                    Assert.IsTrue(block.HasFloat("_SnowTextureBlend"));
                    Assert.Zero(block.GetFloat("_SnowTextureBlend"));
                    var vertices = renderer.GetComponent<MeshFilter>().sharedMesh.vertices;
                    var contact = vertices.Where(p => Mathf.Abs(p.x) < .3f && Mathf.Abs(p.z - 5) < .3f).ToArray();
                    Assert.IsNotEmpty(contact);
                    Assert.Less(contact.Max(p => p.y), .04f);
                }
                var away = Vector3.right * 200;
                snow.TrimTracks(away, GeometryUtility.CalculateFrustumPlanes(view), forgetMelt: true);
                Assert.Less(snow.StreetStainHeight(foot), .1f);
                view.transform.position += away;
                snow.TrimTracks(away, GeometryUtility.CalculateFrustumPlanes(view), forgetMelt: true);
                Assert.That(snow.StreetStainHeight(foot), Is.EqualTo(.45f).Within(.001f));
                foreach (var tile in tiles.Where(t => t.name is "Покрытие -10 / 0" or "Покрытие 0 / 0"))
                    Assert.IsFalse(tile.HasPropertyBlock());
                Assert.IsTrue(snow.MeltUnderCrate(foot, 1));
                snow.ResetStreetBanks();
                Assert.That(snow.StreetStainHeight(foot), Is.EqualTo(.45f).Within(.001f));
            }
            finally { Object.DestroyImmediate(root); ground.Dispose(); }
        }

        [Test]
        public void ContinuousGroovesAndTheirRimsStayOnDistantSnowAcrossTileBorders()
        {
            var root = new GameObject("Groove zoom");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                ground.Build(new StreetPlan { cover = Cover.Packed, groundSnowCm = 45, snowReliefCm = 0 });
                var snow = DeformableSnow.CreateStreetBanks(root.AddComponent<StreetWorkshop>(), ground, null, null);
                var view = new GameObject("Zoom").AddComponent<Camera>();
                view.transform.SetParent(root.transform);
                view.enabled = false;
                view.transform.SetPositionAndRotation(new Vector3(0,120,5), Quaternion.Euler(90,0,0));
                var tiles = root.GetComponentsInChildren<MeshRenderer>();
                var left = tiles.Single(r => r.name == "Покрытие -10 / 0");
                var right = tiles.Single(r => r.name == "Покрытие 0 / 0");
                var block = new MaterialPropertyBlock();
                // There is no sole or tyre mask for a continuous leg sweep.
                snow.PressLegPath(new(-2,.025f,5), new(2,.025f,5), 1);
                ground.FlushRelief(snow);
                ground.UpdateSnowLod(view, snow);
                Texture2D Check(MeshRenderer renderer)
                {
                    Assert.AreEqual(6, renderer.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0));
                    renderer.GetPropertyBlock(block);
                    Assert.IsFalse(block.GetTexture("_Tracks"));
                    var map = (Texture2D)block.GetTexture("_SnowRelief");
                    Assert.Greater(map.mipmapCount, 1);
                    var uv = block.GetVector("_ReliefMap");
                    Color At(float z) => map.GetPixelBilinear(-uv.x * uv.z + uv.w, (z-uv.y)*uv.z + uv.w);
                    Assert.Greater(At(5).r, .85f);
                    Assert.Greater(Enumerable.Range(2,5).Max(i => At(5+i*DeformableSnow.GrooveStep).g), .2f);
                    Assert.AreEqual(0, At(6).r);
                    return map;
                }
                var a = Check(left);
                var b = Check(right);
                ground.UpdateSnowLod(view, snow, true);
                ground.UpdateSnowLod(view, snow, true);
                Vector3[] Seam(MeshRenderer r) => r.GetComponent<MeshFilter>().sharedMesh.vertices
                    .Where(p => p.x == 0 && Mathf.Abs(p.z - 5) < .22f).OrderBy(p => p.z).ToArray();
                Assert.IsTrue(Seam(left).Any(p => p.y < .1f));
                CollectionAssert.AreEqual(Seam(left), Seam(right));
                view.orthographic = true;
                view.orthographicSize = 100;
                ground.UpdateSnowLod(view, snow);
                Assert.AreSame(b, Check(right));
                view.orthographicSize = 4;
                ground.UpdateSnowLod(view, snow);
                Assert.Less(right.GetComponent<MeshFilter>().sharedMesh.bounds.min.y, .1f);
                snow.ResetStreetBanks();
                Assert.IsFalse(a || b);
                Assert.IsFalse(right.HasPropertyBlock());
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void DistantKerbsKeepStoneProfileAndFaceNormals()
        {
            var plan = new StreetPlan { cover = Cover.Packed };
            plan.items.Add(new Street(Feature.Road, new(0,-15), new(0,15)) { manualIron = true });
            var field = new StreetSurface(plan);
            var builder = new StreetMesh();
            var mesh = new Mesh();
            try
            {
                (Vector3,Vector3,Vector4)[] Stones()
                {
                    builder.Upload(mesh);
                    var detail = new System.Collections.Generic.List<Vector4>();
                    mesh.GetUVs(0,detail);
                    var points = mesh.vertices;
                    var normals = mesh.normals;
                    return Enumerable.Range(0,points.Length).Where(i => detail[i].w == -1)
                        .Select(i => (points[i],normals[i],detail[i])).ToArray();
                }
                builder.Build(field, Vector2.zero, true);
                var near = Stones();
                Assert.IsNotEmpty(near);
                Assert.IsTrue(builder.PrepareDistantSnow(field));
                CollectionAssert.AreEqual(near, Stones());
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void BootTrailRefinesNearCameraAndPreservesLiveFootprintsAtDistance()
        {
            var root = new GameObject("Trail distance");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var a = new Vector2(1, 5);
                var b = new Vector2(13, 5);
                var trail = new Street(Feature.BootTrail, a, b) { stroke = new[] { a, b } };
                ground.Build(new StreetPlan { cover = Cover.Packed, snowReliefCm = 0, items = { trail } });
                var snow = DeformableSnow.CreateStreetBanks(root.AddComponent<StreetWorkshop>(), ground, null, null);
                var camera = new GameObject("Trail camera").AddComponent<Camera>();
                camera.enabled = false;
                camera.transform.SetParent(root.transform);
                camera.transform.rotation = Quaternion.Euler(90, 0, 0);
                var filter = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Покрытие 0 / 0");
                var original = filter.sharedMesh;
                Mesh At(float distance)
                {
                    camera.transform.position = new Vector3(5, distance, 5);
                    ground.UpdateTrailDetail(camera, snow);
                    return filter.sharedMesh;
                }
                Assert.AreSame(original, At(80));
                ground.UpdateSnowLod(camera, snow, true);
                Assert.Less(filter.sharedMesh.bounds.min.y, original.bounds.min.y - .03f);
                Assert.AreSame(original, At(80));
                var medium = At(11);
                Assert.Greater(medium.vertexCount, original.vertexCount);
                Assert.Less(medium.bounds.min.y, original.bounds.min.y - .03f);
                At(11); // The next visible tile is processed on the following frame.
                var neighbour = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Покрытие 10 / 0");
                Vector3[] Seam(Mesh mesh) => mesh.vertices.Where(v => Mathf.Abs(v.x - 10) < .001f && Mathf.Abs(v.z - 5) < .2f)
                    .OrderBy(v => v.z).ToArray();
                var seam = Seam(medium);
                var other = Seam(neighbour.sharedMesh);
                Assert.Greater(seam.Length, 5);
                Assert.AreEqual(seam.Length, other.Length);
                for (int i = 0; i < seam.Length; i++)
                    Assert.Less(Vector3.Distance(seam[i], other[i]), .0001f);
                uint mediumCount = medium.GetIndexCount(0);
                var near = At(4);
                Assert.Greater(near.GetIndexCount(0), mediumCount);
                CollectionAssert.AreEqual(other, Seam(near));
                Assert.AreSame(near, At(8));
                Assert.AreSame(original, At(80));
                camera.orthographic = true;
                camera.orthographicSize = 5;
                var close = At(80);
                Assert.AreNotSame(original, close);
                snow.PressPlantedBoot(new Vector3(5, .05f, 5), Vector3.right, 1);
                ground.FlushRelief(snow);
                Assert.AreSame(close, filter.sharedMesh);
                Assert.Less(close.bounds.min.y, .15f);
                int detailedCount = close.vertexCount;
                camera.orthographicSize = 40;
                var live = At(80);
                Assert.Less(live.vertexCount, detailedCount);
                Assert.Less(live.bounds.min.y, .15f);
                ground.UpdateSnowLod(camera, snow);
                Assert.Less(filter.sharedMesh.vertexCount, live.vertexCount);
                camera.orthographicSize = 3;
                ground.UpdateSnowLod(camera, snow);
                Assert.Less(filter.sharedMesh.bounds.min.y, .15f);
                ground.ClearTracks();
                Assert.AreSame(original, filter.sharedMesh);
                ground.Build(new StreetPlan { cover = Cover.Dry, items = { trail } });
                Assert.IsFalse(ground.HasTrailTiles);
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void TrailContinuesFromTipMiddleAndBranchWithoutDrawingChords()
        {
            var root = new GameObject("Trail branches");
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                workshop.view = root.AddComponent<Camera>();
                workshop.surfaceShader = Shader.Find("Driving/Street Lab");
                workshop.Initialize(new StreetPlan { cover = Cover.Packed });
                workshop.SetTool((int)Feature.Footpath + 1);
                void Draw(Vector2 a, Vector2 b)
                {
                    workshop.Paint(a);
                    workshop.Paint(b);
                    workshop.FinishStroke();
                }
                Draw(new(1,2), new(7,2));
                workshop.Current.width = 1;
                Draw(new(7.08f,2), new(9,2));
                Draw(new(1,2), new(0,2));
                Draw(new(4,2.1f), new(4,8));
                Draw(new(4,8), new(4,9));
                Draw(new(4,6), new(8,6));
                var saved = StreetPlan.Read(workshop.plan.Save());
                var trail = saved.items.Single();
                Assert.AreEqual(Feature.BootTrail, trail.kind);
                Assert.AreEqual(Street.DefaultBootWidth, trail.width);
                CollectionAssert.AreEqual(new Vector2[] { new(0,2), new(1,2), new(7,2), new(9,2) }, trail.stroke);
                Assert.AreEqual(new Vector2(0,2), trail.a);
                Assert.AreEqual(new Vector2(9,2), trail.b);
                Assert.AreEqual(2, trail.branches.Count);
                CollectionAssert.AreEqual(new Vector2[] { new(4,2.1f), new(4,8), new(4,9) }, trail.branches[0].points);
                Assert.That(trail.Closest(new(7,6), out _), Is.LessThan(.001f));
                var field = new StreetSurface(saved);
                Assert.Greater(field.Sample(new(8,2)).trail, .7f);
                Assert.Greater(field.Sample(new(4,4)).trail, .7f);
                Assert.Greater(field.Sample(new(7,6)).trail, .7f);
                Assert.AreEqual(0, field.Sample(new(6,4)).trail);
                Draw(new(2,8), new(2,1));
                Assert.AreEqual(2, workshop.plan.items.Count);
                workshop.UndoStroke();
                workshop.UndoStroke();
                Assert.Greater(workshop.plan.items.Single().Closest(new(7,6), out _), 2);
                workshop.RedoStroke();
                Assert.That(workshop.plan.items.Single().Closest(new(7,6), out _), Is.LessThan(.001f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void BootTrailSurvivesTrackCleanupAndDisappearsOnUndo()
        {
            var root = new GameObject("Boot trail");
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                workshop.view = root.AddComponent<Camera>();
                workshop.surfaceShader = Shader.Find("Driving/Street Lab");
                workshop.Initialize(new StreetPlan { cover = Cover.Packed });
                workshop.SetTool((int)Feature.BootTrail + 1);
                workshop.Paint(new(2, 4));
                workshop.Paint(new(12, 4));
                workshop.Paint(new(12, 8));
                workshop.FinishStroke();
                var saved = StreetPlan.Read(workshop.plan.Save());
                Assert.AreEqual(Feature.BootTrail, saved.items.Single().kind);
                var field = new StreetSurface(saved);
                Assert.Greater(field.Sample(new(12, 6)).trail, .7f);
                Assert.AreEqual(0, field.Sample(new(7, 6)).trail);
                var block = new MaterialPropertyBlock();
                Texture Steps(int x)
                {
                    root.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == $"Покрытие {x} / 0").GetPropertyBlock(block);
                    return block.GetTexture("_BootTrail");
                }
                var prints = Steps(0);
                Assert.IsTrue(prints);
                Assert.IsTrue(Steps(10));
                Assert.IsFalse(Steps(20));
                var ground = (StreetGround)typeof(StreetWorkshop).GetField("ground",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(workshop);
                ground.StampBoot(new(4, 0, 4), Vector3.forward, true);
                ground.FlushTracks();
                Assert.AreSame(prints, Steps(0));
                Assert.IsTrue(block.GetTexture("_Tracks"));
                ground.ClearTracks();
                Assert.AreSame(prints, Steps(0));
                Assert.IsFalse(block.GetTexture("_Tracks"));
                workshop.UndoStroke();
                Assert.IsFalse(Steps(0));
                workshop.RedoStroke();
                Assert.IsTrue(Steps(0));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void BrushFollowsThePaintedBendAcrossTilesAndPreservesTheRoad()
        {
            var stroke = new Street(Feature.Footpath, new(0,2), new(15,9))
                { stroke = new Vector2[] { new(0,2), new(12,2), new(12,9), new(15,9) } };
            var plan = new StreetPlan { cover = Cover.Packed, items = { Road(), stroke } };
            var saved = StreetPlan.Read(plan.Save());
            var surface = new StreetSurface(saved);
            var tile = surface.Tile(new(15,5), 7.08f, out var key, out bool dense);
            Assert.IsTrue(dense);
            Assert.That(surface.Sample(new(0,2)).trail, Is.Zero);
            var cleanWalk = new StreetSurface(new StreetPlan { cover = Cover.Packed, items = { Road() } }).Sample(new(4.7f,2));
            Assert.That(cleanWalk.trail, Is.Zero);
            var paintedWalk = surface.Sample(new(4.7f,2));
            Assert.That(paintedWalk.trail, Is.GreaterThan(.7f));
            Assert.That(paintedWalk.bed, Is.EqualTo(cleanWalk.bed).Within(.001f));
            Assert.That(surface.Sample(new(10,6)).snowDepth, Is.GreaterThan(.3f), "No chord across the bend");
            foreach (var p in new Vector2[] { new(10,2), new(12,5), new(14,9) })
            {
                var at = surface.Sample(p);
                Assert.That(at.trail, Is.GreaterThan(.7f));
                Assert.That(at.pavement, Is.Zero);
                Assert.That(at.snowDepth, Is.LessThan(.05f));
                Assert.That(at.drive, Is.EqualTo(at.bed).Within(.001f));
                Assert.That(tile.Sample(p).bed, Is.EqualTo(at.bed));
            }
            saved.items.RemoveAt(1);
            new StreetSurface(saved).Tile(new(15,5), 7.08f, out var after, out _);
            Assert.AreNotEqual(key, after);
            stroke.stroke[1] = new(float.NaN,0);
            Assert.Throws<System.ArgumentException>(() => StreetPlan.Read(plan.Save()));
        }

        [Test]
        public void BrushTapersAtTheEndsAndASingleDabOnlyTouchesNearbyTiles()
        {
            var p = new Vector2(3, 5);
            var q = p + Vector2.right * 8;
            var line = new Street(Feature.Footpath, p, q) { stroke = new[] { p, q } };
            var painted = Build(line);
            Assert.That(painted.Sample(p).trail, Is.InRange(.25f, .68f));
            Assert.That(painted.Sample(p + Vector2.right * 4).trail, Is.GreaterThan(.8f));
            Assert.That(painted.Sample(q + Vector2.right * 1.6f).trail, Is.Zero);
            var dab = Build(new Street(Feature.Footpath, p, p) { stroke = new[] { p } });
            Assert.That(dab.Sample(p).trail, Is.GreaterThan(.7f));
            dab.Tile(new(35, 5), 7.08f, out _, out bool dense);
            Assert.IsFalse(dense);
        }

        [Test]
        public void WalkSnapsToEitherSideOfARotatedStreet()
        {
            var road = new Street(Feature.Road, new(-20,0), new(20,0)) { symmetric = false };
            road.left.walk = 3;
            var plan = new StreetPlan { items = { road } };
            Assert.That(plan.SnapWalk(new(0,6.8f)).y, Is.EqualTo(5.2f).Within(.01f));
            Assert.That(plan.SnapWalk(new(0,-5.8f)).y, Is.EqualTo(-4.7f).Within(.01f));
        }

        [Test]
        public void WorkshopRebuildsEmptyGuiStylesAfterScriptReload()
        {
            var root = new GameObject("Road controls");
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                var skin = EditorGUIUtility.GetBuiltinSkin(EditorSkin.Game);
                var fields = typeof(StreetWorkshop).GetFields(System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Where(f => f.FieldType == typeof(GUIStyle)).ToArray();
                GUIStyle Style(string key) => (GUIStyle)fields.Single(f => f.Name == key).GetValue(workshop);
                workshop.Styles(skin);
                foreach (var field in fields) field.SetValue(workshop, new GUIStyle());
                workshop.Styles(skin);
                Assert.That(Style("label").normal.textColor, Is.EqualTo(Color.white));
                Assert.That(Style("button").fixedHeight, Is.EqualTo(28));
                Assert.That(Style("toggle").fixedHeight, Is.EqualTo(23));
                Assert.That(Style("button").normal.background, Is.SameAs(skin.button.normal.background));
                Assert.That(Style("toggle").onNormal.background, Is.SameAs(skin.toggle.onNormal.background));
                Assert.That(Style("hint").wordWrap, Is.True);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void WornRoadIncludesBroadDepressionsWithSteepBrokenEdges()
        {
            int longest = 0, steep = 0;
            for (int x = -60; x <= 60; x++)
            {
                int run = 0;
                float last = 0;
                for (int z = -300; z <= 300; z++)
                {
                    float depth = StreetDamage.Potholes.Sample(new Vector2(x,z) * .1f, .62f);
                    run = depth > .025f ? run + 1 : 0;
                    longest = Mathf.Max(longest, run);
                    if (z > -300 && Mathf.Abs(depth - last) > .029f) steep++;
                    last = depth;
                }
            }
            Assert.That(longest, Is.GreaterThanOrEqualTo(15), "Long, sunken patches of asphalt");
            Assert.That(steep, Is.GreaterThan(20), "Exposed lips at the edge of a pothole");
        }

        [TestCase("Dry")]
        [TestCase("Packed")]
        public void WornKerbsHaveRealGapsWithoutBridgingSnowCaps(string mode)
        {
            var road = Road();
            var builder = new StreetMesh();
            var mesh = new Mesh();
            var uv = new System.Collections.Generic.List<Vector4>();
            var field = new StreetSurface(new StreetPlan { cover = System.Enum.Parse<Cover>(mode), items = { road } });
            int missing = 0, present = 0;
            try
            {
                for (int z = -20; z < 20; z += StreetMesh.Size)
                {
                    builder.Build(field, new Vector2(0,z), true);
                    builder.Upload(mesh);
                    mesh.GetUVs(0, uv);
                    var points = mesh.vertices;
                    var occupied = new bool[StreetMesh.Steps];
                    var triangles = mesh.triangles;
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        if (uv[triangles[i]].w != -1) continue;
                        float a = points[triangles[i]].z, b = points[triangles[i+1]].z, c = points[triangles[i+2]].z;
                        int start = Mathf.RoundToInt((Mathf.Min(a, Mathf.Min(b,c)) - z) * 10);
                        int end = Mathf.RoundToInt((Mathf.Max(a, Mathf.Max(b,c)) - z) * 10);
                        for (int j = start; j < end; j++) occupied[j] = true;
                    }
                    int gap = 0;
                    foreach (bool stone in occupied)
                    {
                        gap = stone ? 0 : gap + 1;
                        if (stone) present++;
                        if (gap == 8) missing++;
                    }
                }
                Assert.That(missing, Is.GreaterThanOrEqualTo(2));
                Assert.That(present, Is.GreaterThan(280));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void WornStraightKerbsIncludeLongUnitsWithUnevenJoints()
        {
            var field = Build(Road());
            var builder = new StreetMesh();
            var mesh = new Mesh();
            var uv = new System.Collections.Generic.List<Vector4>();
            int longUnits = 0;
            try
            {
                for (int z = -20; z < 20; z += StreetMesh.Size)
                {
                    builder.Build(field, new Vector2(0,z), true);
                    builder.Upload(mesh);
                    mesh.GetUVs(0,uv);
                    // Each unit has one tint, including its broken ends.
                    var units = mesh.vertices.Select((p,i) => (p, detail: uv[i]))
                        .Where(v => v.detail.w == -1 && v.p.y > .04f)
                        .GroupBy(v => v.detail.x);
                    foreach (var unit in units)
                        if (unit.Max(v => v.p.z) - unit.Min(v => v.p.z) > 1.15f) longUnits++;
                }
                Assert.That(longUnits, Is.GreaterThan(4));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void GapsInStandaloneKerbsLeaveNoInvisibleStep()
        {
            var kerb = new Street(Feature.Kerb, new(4,-28), new(4,28)) { wear = 1 };
            var surface = Build(kerb);
            int gaps = 0;
            float previous = surface.Sample(new(4,-25)).drive;
            for (int i = -249; i <= 250; i++)
            {
                var sample = surface.Sample(new(4,i * .1f));
                Assert.That(Mathf.Abs(sample.drive - previous), Is.LessThan(.04f));
                previous = sample.drive;
                if (sample.widths.z > 0 || sample.drive > .001f) continue;
                Assert.That(sample.height, Is.Zero.Within(.001f));
                gaps++;
            }
            Assert.That(gaps, Is.GreaterThan(5));
        }

        [Test]
        public void ShoulderAndIndependentSides()
        {
            var road = Road();
            road.symmetric = false;
            road.right = Verge.Preset(Profile.Shoulder);
            var surface = Build(road);
            Assert.That(surface.Sample(new(-3.6f,0)).kerb, Is.EqualTo(1).Within(.001f));
            Assert.That(surface.Sample(new(-4.5f,0)).pavement, Is.EqualTo(1));
            Assert.That(surface.Sample(new(3.6f,0)).kerb, Is.Zero);
            Assert.That(surface.Sample(new(4.5f,0)).pavement, Is.Zero);
            Assert.That(surface.Sample(new(-6.5f,0)).height, Is.Zero);
            road.left.kerb = false;
            Assert.That(Build(road).Sample(new(-3.6f,0)).pavement, Is.EqualTo(1));
        }

        [Test]
        public void CurveSurvivesSplitWithoutSharingProfiles()
        {
            var road = Road();
            road.BendThrough(new(12,1));
            var original = road.Copy();
            var tail = road.Split(.37f);
            tail.left.walk = 4;
            Assert.That(road.left.walk, Is.EqualTo(2));
            for (int i = 0; i <= 100; i++)
            {
                float t = i * .01f;
                var p = t <= .37f ? road.At(t / .37f) : tail.At((t - .37f) / .63f);
                Assert.That(Vector2.Distance(p, original.At(t)), Is.LessThan(.0001f));
            }
            var surface = Build(road, tail);
            var dir = tail.Direction(0);
            for (float x = -3; x <= 3; x += .1f)
                Assert.That(surface.Sample(tail.a + new Vector2(dir.y,-dir.x) * x).asphalt, Is.EqualTo(1));
        }

        [Test]
        public void JunctionDoesNotBlockThroughTraffic()
        {
            var road = Road();
            var cross = new Street(Feature.Road, new(-20,0), new(20,0));
            var surface = new StreetSurface(new StreetPlan { cover = Cover.Cleared, items = new() { road, cross } });
            for (float x = -10; x < 10; x += .1f)
            {
                var point = surface.Sample(new(x,1));
                Assert.That(point.kerb, Is.Zero);
                Assert.That(point.height, Is.LessThan(.01f));
            }
            Assert.That(surface.Sample(new(3.7f,3.7f)).asphalt, Is.GreaterThan(.9f));
        }

        [Test]
        public void KerbAndDrivewayHaveIndependentExtents()
        {
            var road = Road();
            var cut = new Street(Feature.Ramp, new(2,0), new(6,0));
            var kerb = new Street(Feature.Kerb, new(10,0), new(10,8));
            var surface = Build(road, cut, kerb);
            Assert.That(surface.Sample(new(3.6f,0)).height, Is.LessThan(.025f));
            Assert.That(surface.Sample(new(-3.6f,0)).height, Is.GreaterThan(.14f));
            Assert.That(surface.Sample(new(3.6f,4)).height, Is.GreaterThan(.14f));
            Assert.That(surface.Sample(new(10,2)).height, Is.EqualTo(.15f).Within(.001f));
        }

        [Test]
        public void SnowSoftensPotholesWithoutFlatteningThem()
        {
            var road = Road();
            road.wear = 1;
            var plan = new StreetPlan { items = { road } };
            var dry = new StreetSurface(plan);
            plan.cover = Cover.Fresh;
            var fresh = new StreetSurface(plan);
            plan.cover = Cover.Packed;
            var packed = new StreetSurface(plan);
            plan.cover = Cover.Cleared;
            var clear = new StreetSurface(plan);
            var deepest = Vector2.zero;
            float depth = 0;
            for (int x = -30; x <= 30; x++)
            for (int z = -290; z <= 290; z++)
            {
                var p = new Vector2(x,z) * .1f;
                float hole = dry.Sample(p).hole;
                if (hole <= depth) continue;
                depth = hole;
                deepest = p;
            }
            Assert.That(depth, Is.InRange(.55f,1f));
            Assert.That(fresh.Sample(deepest).snow, Is.EqualTo(1));
            var smooth = road.Copy();
            smooth.wear = 0;
            foreach (var (surface, mode) in new[] { (fresh,Cover.Fresh), (packed,Cover.Packed), (clear,Cover.Cleared) })
            {
                var dent = surface.Sample(deepest);
                var level = new StreetSurface(new StreetPlan { cover = mode, items = { smooth } });
                float drop = level.Sample(deepest).height - dent.height;
                Assert.That(dent.hole, Is.EqualTo(depth));
                Assert.That(drop, Is.InRange(.02f,.073f));
            }
            // The kerb approach deliberately bridges pits along the edge.
            // Compare wheel travel in the lane, clear of that ramp.
            var flat = new StreetSurface(new StreetPlan { cover = Cover.Packed, items = { smooth } });
            float wheelDrop = 0;
            for (int x = -20; x <= 20; x++)
            for (int z = -290; z <= 290; z++)
            {
                var p = new Vector2(x,z) * .1f;
                var dent = packed.Sample(p);
                if (dent.hole <= .5f) continue;
                var reference = flat.Sample(p);
                float drop = reference.drive - dent.drive;
                Assert.That(drop, Is.EqualTo(reference.bed - dent.bed).Within(.001f));
                wheelDrop = Mathf.Max(wheelDrop, drop);
            }
            Assert.That(wheelDrop, Is.InRange(.046f,.068f));
            Assert.That(clear.Sample(Vector2.zero).snow, Is.Zero);
            Assert.That(Build(smooth).Sample(Vector2.zero).height, Is.Zero);
        }

        [TestCase("Fresh")]
        [TestCase("Packed")]
        [TestCase("Cleared")]
        public void SnowLeavesKerbFacesVisibleAndPilesUpOnTheOpenSide(string mode)
        {
            var street = Road();
            street.symmetric = false;
            street.left = Verge.Preset(Profile.Shoulder);
            var ramp = new Street(Feature.Ramp, new(-6,5), new(6,5));
            var plan = new StreetPlan { cover = System.Enum.Parse<Cover>(mode), items = { street, ramp } };
            var field = new StreetSurface(plan);
            Assert.That(field.Sample(new(-3.4f,0)).height, Is.GreaterThan(.12f));
            Assert.That(field.Sample(new(3.4f,0)).height, Is.LessThan(.095f));
            Assert.That(field.Sample(new(-3.4f,5)).height, Is.LessThan(.105f));
            Assert.That(field.Sample(new(3.6f,0)).caps.x, Is.Positive);
            var root = new GameObject("Winter kerb");
            var mesh = new Mesh();
            try
            {
                var builder = new StreetMesh();
                builder.Build(field, Vector2.zero, true);
                builder.Upload(mesh);
                var collider = root.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                Assert.IsTrue(collider.Raycast(new Ray(new(3,.09f,1.45f),Vector3.right),out var face,1));
                Assert.That(face.point.x, Is.EqualTo(3.5f).Within(.015f));
                Assert.IsFalse(collider.Raycast(new Ray(new(3,.09f,5.35f),Vector3.right),out _,1));
                Assert.That(builder.tufts, Is.Empty);
                var uv = new System.Collections.Generic.List<Vector4>();
                mesh.GetUVs(0, uv);
                Assert.That(uv.Any(v => v.w == -1 && v.z == 1), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void SeparateKerbInterruptsTheBankOnlyAlongItsLength()
        {
            var street = new Street(Feature.Road, new(0,-20), new(0,20), Profile.Shoulder);
            var free = new Street(Feature.Kerb, new(2.6f,1), new(2.6f,9));
            var plan = new StreetPlan { cover = Cover.Cleared, items = { street, free } };
            var field = new StreetSurface(plan);
            Assert.That(field.Sample(new(2.4f,5)).height, Is.LessThan(.11f));
            Assert.That(field.Sample(new(2.4f,-5)).height, Is.GreaterThan(.12f));
            Assert.That(field.Sample(new(2.6f,5)).caps.z, Is.Positive);
            street.left.banks = false;
            Assert.That(new StreetSurface(plan).Sample(new(2.4f,-5)).height, Is.LessThan(.01f));
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void PackedTrafficTurnsIntoEachExitAndKeepsThroughLanes(bool tee, bool split)
        {
            var branch = new Street(Feature.Road, new(-20,0), Vector2.zero) { width = 4 };
            var main = new Street(Feature.Road, tee ? new(0,-20) : Vector2.zero, new(0,20)) { width = 4 };
            var plan = new StreetPlan { items = { branch, main }, cover = Cover.Packed };
            if (split) plan.items.Add(main.Split(.5f));
            var map = StreetTraffic.Bake(plan, true);
            try
            {
                float Wear(float x, float z) => map.GetPixelBilinear(.5f+x/120, .5f+z/120).r;
                // At x = -2.2 m we are beyond the through road's outer tyre.
                // The inside wheel should already have left the branch on each turn.
                for (int side = -1; side <= 1; side += 2)
                {
                    float best = 0;
                    for (int i = 37; i <= 80; i++)
                        best = Mathf.Max(best, Wear(-2.2f, side * i * .05f));
                    if (tee || side > 0) Assert.Greater(best, .2f, "Missing turn " + side);
                    else Assert.Zero(best);
                }
                float straight = 0;
                for (int i = -30; i <= 30; i++)
                    straight += Wear(i * .05f, -1);
                if (tee) Assert.Greater(straight, 5);
                else Assert.Less(straight, 4, "Tracks continue past the corner");
            }
            finally { Object.DestroyImmediate(map); }
        }

        [TestCase(4.47f, true)]
        [TestCase(7.6f, false)]
        public void CurvedResidentialApproachJoinsShoulderOnlyWhenPavingOverlaps(float gap, bool joins)
        {
            // The courtyard's centre line stops 17 cm short of the 8.6 m street.
            var branch = new Street(Feature.Road, new(0,-gap), new(-.1f,-38))
                { width = 5.6f, curved = true, control = new(-.05f,-21) };
            var main = new Street(Feature.Road, new(-42,0), new(42,0), Profile.Shoulder) { width = 8.6f };
            var plan = new StreetPlan { items = { branch, main }, cover = Cover.Packed };
            var map = StreetTraffic.Bake(plan, true);
            try
            {
                // Check the strip between the end of the branch and the outer
                // tyres of the through road. Both exits must receive turning cars.
                foreach (int side in new[] { -1, 1 })
                {
                    float ink = 0;
                    for (int i = 1; i <= 75; i++)
                        ink += map.GetPixelBilinear(.5f + side * i * .05f / 120, .5f - 4.23f / 120).r;
                    if (joins) Assert.Greater(ink, 2f);
                    else Assert.Zero(ink);
                }
            }
            finally { Object.DestroyImmediate(map); }
        }

        [Test]
        public void PackedTrafficHasOverlappingPassesThatWanderAcrossTheLane()
        {
            var texture = StreetTraffic.Bake(new StreetPlan { items = { Road() }, cover = Cover.Packed }, keepReadable: true);
            try
            {
                float Wear(float x, float z) => texture.GetPixelBilinear(.5f+x/120,.5f+z/120).r;
                Assert.That(Wear(40, 40), Is.Zero);
                int varying = 0, distinct = 0;
                bool previous = false;
                for (int i = -58; i <= 58; i++)
                {
                    float x = i * .055f;
                    float strength = Wear(x,0);
                    if (strength > .25f && !previous) distinct++;
                    if (Mathf.Abs(strength-Wear(x,14)) > .15f) varying++;
                    previous = strength > .25f;
                }
                Assert.That(distinct, Is.GreaterThan(2));
                Assert.That(varying, Is.GreaterThan(12));
            }
            finally { Object.DestroyImmediate(texture); }
        }

        [Test]
        public void WornFootwaysHaveRecessedRepairsAndBrokenEdges()
        {
            var street = Road();
            street.wear = 1;
            var surface = Build(street);
            var path = new Street(Feature.Path, new(4.7f,-30), new(4.7f,30)) { width = 2, wear = 1 };
            var separate = Build(path);
            var fresh = new StreetSurface(new StreetPlan { cover = Cover.Fresh, items = { street } });
            street = street.Copy();
            street.wear = 0;
            var intact = Build(street);
            int repairs = 0, missing = 0, preserved = 0;
            for (int i = -250; i <= 250; i++)
            {
                var centre = new Vector2(4.7f,i * .1f);
                var edge = new Vector2(5.62f,centre.y);
                var point = surface.Sample(centre);
                Assert.That(point.pavement, Is.EqualTo(1));
                Assert.That(point.height, Is.InRange(.13f,.183f));
                Assert.That(intact.Sample(centre).height, Is.EqualTo(.162f).Within(.0001f));
                Assert.That(intact.Sample(edge).pavement, Is.EqualTo(1));
                Assert.That(fresh.Sample(centre).repair, Is.Zero);
                Assert.That(separate.Sample(centre).repair, Is.EqualTo(point.repair));
                if (point.repair > .8f) repairs++;
                if (surface.Sample(edge).pavement < .3f) missing++;
                if (surface.Sample(edge).pavement > .9f) preserved++;
            }
            Assert.That(repairs, Is.GreaterThan(5));
            Assert.That(missing, Is.GreaterThan(5));
            Assert.That(preserved, Is.GreaterThan(5));
        }

        [Test]
        public void PotholesStayInPlaceWhenSplittingOrBuildingAdjacentTiles()
        {
            var street = Road();
            street.wear = 1;
            var original = Build(street.Copy());
            var tail = street.Split(.5f);
            var split = Build(street,tail);
            var tile = split.Tile(new(5,5),7.08f,out _,out _);
            int damaged = 0;
            for (int z = 0; z <= 100; z++)
            for (int x = 0; x <= 34; x++)
            {
                var p = new Vector2(x,z) * .1f;
                var hole = original.Sample(p).hole;
                Assert.That(tile.Sample(p).hole, Is.EqualTo(hole).Within(.0001f));
                if (hole > .1f) damaged++;
            }
            Assert.That(damaged, Is.Positive);
        }

        [Test]
        public void RoadToolOffersLanesOnlyForLinesAndKeepsYardSettingsSeparate()
        {
            var root = new GameObject("Road tool");
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                workshop.SetTool((int)Feature.Road + 1);
                var road = workshop.Current;
                Assert.AreEqual(2, road.Lanes);
                road.left.walk = 2.8f;
                road.SetLanes(6);
                var copy = road.CopyProfile();
                Assert.AreEqual(6, copy.Lanes);
                copy.SetLanes(0);
                Assert.AreEqual(4f, copy.width);
                Assert.AreEqual(2.8f, copy.left.walk);
                Assert.AreEqual(21f, road.width);
                road.Preset(Profile.Centre);
                Assert.AreEqual(6, road.Lanes);
                road.Preset(Profile.Yard);
                Assert.AreEqual(0, road.Lanes);
                Assert.AreEqual(4f, road.width);
                road.Preset(Profile.Residential);
                Assert.AreEqual(2, road.Lanes);
                foreach (var mode in new[] { DrawMode.Brush, DrawMode.Outline })
                {
                    workshop.BeginPaving(Feature.Road, mode);
                    Assert.AreEqual(0, workshop.Current.Lanes);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void OldMetreWidthsSurviveAndOnlySixLanesMayExceedTwentyMetres()
        {
            var plan = new StreetPlan { items = { Road() } };
            plan.items[0].width = 8.6f;
            string legacy = plan.Save().Replace("\"lanes\":0,", "");
            Assert.IsFalse(legacy.Contains("\"lanes\""));
            var loaded = StreetPlan.Read(legacy).items.Single();
            Assert.AreEqual(0, loaded.Lanes);
            Assert.AreEqual(8.6f, loaded.width);
            Assert.AreEqual(2, loaded.TrafficLanes);
            loaded.width = 21;
            Assert.IsFalse(loaded.Valid());
            loaded.SetLanes(6);
            Assert.IsTrue(loaded.Valid());
            loaded.width = 14;
            Assert.IsFalse(loaded.Valid());
            Assert.Throws<System.ArgumentOutOfRangeException>(() => loaded.SetLanes(3));
        }

        [Test]
        public void PlanRoundTripAndSnap()
        {
            var plan = StreetPlan.Example();
            plan.cover = Cover.Packed;
            var copy = StreetPlan.Read(plan.Save());
            Assert.That(copy.Save(), Is.EqualTo(plan.Save()));
            Assert.That(copy.Snap(new(.4f,46.8f)), Is.EqualTo(new Vector2(0,47)));
            Assert.That(copy.Snap(new(.4f,-25)).x, Is.EqualTo(0).Within(.001f));
            copy.items[0].width = -1;
            Assert.Throws<System.ArgumentException>(() => StreetPlan.Read(copy.Save()));
        }

        [Test]
        public void SnowSettingsSurviveOldPlansAndEditsWithoutRaisingTheStreet()
        {
            var plan = StreetPlan.Read("{\"version\":1,\"cover\":2,\"items\":[]}");
            Assert.That(plan.groundSnowCm, Is.EqualTo(45));
            Assert.That(plan.snowReliefCm, Is.EqualTo(4));
            plan.items.Add(Road());
            plan.items.Add(new Street(Feature.Path, new(11,-4), new(11,4)));
            var original = new StreetSurface(plan);
            plan.groundSnowCm = 41;
            plan.snowReliefCm = 0;
            var edited = new StreetSurface(StreetPlan.Read(plan.Save()));
            foreach (float x in new[] { 0f, 3.6f, 4.6f, 11f })
                Assert.That(edited.Sample(new(x,0)).height, Is.EqualTo(original.Sample(new(x,0)).height).Within(.0001f));
            Assert.That(edited.Sample(new(8,0)).height, Is.EqualTo(.41f).Within(.0001f));
            plan.cover = Cover.Dry;
            Assert.That(new StreetSurface(plan).Sample(new(8,0)).height, Is.Zero);
            plan.snowReliefCm = StreetPlan.MaxReliefCm + 1;
            Assert.Throws<System.ArgumentException>(() => StreetPlan.Read(plan.Save()));
        }

        [Test]
        public void RollingSnowIsSparseAndContinuousAboveTheCompactedBase()
        {
            var root = new GameObject("Snow depth test");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var plan = new StreetPlan { cover = Cover.Fresh };
                var point = new Vector2(3.7f, 6.1f);
                float drift = 0;
                foreach (int depth in new[] { 28, 36 })
                {
                    plan.groundSnowCm = depth;
                    ground.Build(plan);
                    ground.Drive(true);
                    Physics.SyncTransforms();
                    var tiles = root.GetComponentsInChildren<MeshCollider>();
                    MeshCollider Tile(float x) => tiles.Single(t => t.bounds.center.x == x && t.bounds.center.z == 5);
                    var floor = Tile(5);
                    var tile = floor.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(tile.GetIndexCount(0), Is.EqualTo(32 * 3));
                    Assert.That(tile.vertices.Max(v => v.y) - tile.vertices.Min(v => v.y), Is.GreaterThan(.01f));
                    Assert.That(tile.vertices.All(v => Mathf.Abs(v.y - depth * .01f) <= .04001f));
                    var edge = tile.vertices.Where(v => v.x == 10).OrderBy(v => v.z);
                    Assert.That(Tile(15).GetComponent<MeshFilter>().sharedMesh.vertices.Where(v => v.x == 10).OrderBy(v => v.z), Is.EqualTo(edge));
                    Assert.That(floor.sharedMesh, Is.Not.SameAs(tile));
                    Assert.That(floor.Raycast(new Ray(new(point.x, 2, point.y), Vector3.down), out var hit, 3), Is.True);
                    Assert.That(hit.point.y, Is.EqualTo(ground.HeightAt(point)).Within(.0001f));
                    Assert.That(hit.point.y, Is.EqualTo(.025f).Within(.0001f));
                    float depthAtPoint = ground.SnowDepth(hit.point);
                    Assert.That(depthAtPoint, Is.EqualTo(new StreetSurface(plan).Sample(point).height).Within(.0001f));
                    if (depth == 28) drift = depthAtPoint - .28f;
                    else Assert.That(depthAtPoint, Is.EqualTo(.36f + drift).Within(.0001f));
                    ground.Drive(false);
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [TestCase("Gopnik/Gopnik")]
        [TestCase("WinterWoman/Resources/BoxingGrandma")]
        public void FallingResidentCompressesStreetSnowAcrossTiles(string model)
        {
            var root = new GameObject("Fall in snow");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            var previous = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var workshop = root.AddComponent<StreetWorkshop>();
                ground.Build(new StreetPlan { cover = Cover.Packed, groundSnowCm = 45, snowReliefCm = 0 });
                ground.Drive(true);
                var snow = DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/" + model + ".prefab");
                var npc = Object.Instantiate(prefab, root.transform).GetComponent<WalkingPlayer>();
                npc.GetComponent<SnowFootprints>().StreetSnow = snow;
                npc.controller.enabled = false;
                npc.animator.Rebind();
                npc.animator.Update(0);
                npc.animator.enabled = false;
                // Drop sideways across x=10 with no horizontal impulse. The
                // impression must deepen as the body sinks straight down.
                npc.transform.SetPositionAndRotation(new Vector3(9, 1, 4), Quaternion.Euler(0, 0, -90));
                var body = new WalkerRagdoll(npc, Vector3.zero, npc.transform.position);
                body.AdvanceBumperContact(.02f);
                Assert.That(snow.SnowSurfaceY(new Vector2(10,4)), Is.EqualTo(.45f).Within(.01f));
                for (int i = 0; i < 70; i++)
                {
                    Physics.Simulate(.02f);
                    body.AdvanceBumperContact(.02f);
                }
                var pelvis = body.Pelvis.position;
                body.Restore();
                ground.FlushRelief(snow);
                Assert.Less(snow.SnowSurfaceY(new Vector2(pelvis.x,pelvis.z)), .20f);
                foreach (var x in new[] { 0, 10 })
                {
                    var mesh = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == $"Покрытие {x} / 0").sharedMesh;
                    Assert.IsTrue(mesh.vertices.Any(v => v.y < .18f && Mathf.Abs(v.z-4) < .55f));
                }
                Assert.That(snow.SnowSurfaceY(new Vector2(10,6)), Is.EqualTo(.45f).Within(.01f));
            }
            finally
            {
                Physics.simulationMode = previous;
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void QuietFootstepsFollowPavingAndTrailsWithoutRemovingPrints()
        {
            var root = new GameObject("Step surfaces");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var trail = new Street(Feature.Footpath, new(8,2), new(14,2))
                    { stroke = new Vector2[] { new(8,2), new(14,2) } };
                var pile = Area(Feature.Snow, DrawMode.Brush, new Vector2(0,7));
                pile.height = .25f;
                var plan = new StreetPlan { cover = Cover.Packed, items = { Road(), trail, pile } };
                ground.Build(plan);
                var snow = DeformableSnow.CreateStreetBanks(root.AddComponent<StreetWorkshop>(), ground, null, null);
                foreach (var p in new[] { Vector3.zero, new Vector3(4.7f,0,2), new Vector3(11,0,2) })
                {
                    Assert.That(ground.SnowDepth(p), Is.Positive);
                    Assert.AreEqual(FootstepAudio.Surface.Asphalt, FootstepAudio.SurfaceAt(snow,p));
                }
                Assert.AreEqual(FootstepAudio.Surface.Loose, FootstepAudio.SurfaceAt(snow,new(11,0,5)));
                Assert.AreEqual(FootstepAudio.Surface.Loose, FootstepAudio.SurfaceAt(snow,new(0,0,7)));
                plan.cover = Cover.Dry;
                ground.Build(plan);
                Assert.AreEqual(FootstepAudio.Surface.Asphalt, FootstepAudio.SurfaceAt(snow,new(11,0,5)));
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void VehicleSplashOccasionallyLeavesAFewDropsOnSnow()
        {
            var root = new GameObject("Street");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            var state = Random.state;
            bool showBlood = FightSettings.ShowBlood;
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                ground.Build(new StreetPlan { cover = Cover.Packed, groundSnowCm = 30, snowReliefCm = 0 });
                ground.Drive(true);
                var actor = new GameObject("Pedestrian");
                actor.transform.SetParent(root.transform);
                actor.AddComponent<SnowFootprints>().StreetSnow = DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                var car = new GameObject("Vehicle");
                car.transform.SetParent(root.transform);
                var marks = car.AddComponent<VehicleBloodMarks>();
                var walker = actor.GetComponent<WalkingPlayer>();
                Physics.SyncTransforms();
                Random.InitState(53);
                void Hit() => marks.TrySplash(walker, new Vector3(5, .85f, 5), Vector3.forward);
                FightSettings.ShowBlood = false;
                for (int i = 0; i < 50; i++) Hit();
                Assert.IsNull(marks.Splash);
                FightSettings.ShowBlood = true;
                int bursts = 0;
                for (int i = 0; i < 100; i++)
                {
                    Hit();
                    var blood = marks.Splash;
                    if (!blood || blood.Airborne == 0) continue;
                    bursts++;
                    int before = blood.Stains, drops = blood.Airborne;
                    Assert.That(drops, Is.InRange(2, 4));
                    for (int step = 0; step < 60; step++) blood.Advance(.025f);
                    Assert.AreEqual(before + drops, blood.Stains);
                }
                Assert.That(bursts, Is.InRange(10, 40));
                car.transform.position = Vector3.up * 10;
                Assert.That(marks.Splash.GetComponent<MeshRenderer>().bounds.center.y, Is.EqualTo(.306f).Within(.01f));
                marks.Clear();
                Assert.IsNull(marks.Splash);
            }
            finally
            {
                FightSettings.ShowBlood = showBlood;
                Random.state = state;
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void BloodLandsOnSnowButDoesNotStickToAPropCollider()
        {
            var root = new GameObject("Street");
            var prop = new GameObject("Bench collision box");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            var state = Random.state;
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                ground.Build(new StreetPlan { cover = Cover.Packed, groundSnowCm = 30, snowReliefCm = 0 });
                ground.Drive(true);
                var banks = DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                var actor = new GameObject("Fighter");
                actor.transform.SetParent(root.transform);
                var blood = actor.AddComponent<BoxingBlood>();
                blood.Footprints = actor.AddComponent<SnowFootprints>();
                blood.Footprints.StreetSnow = banks;
                prop.transform.position = new Vector3(5,.45f,5);
                prop.AddComponent<BoxCollider>().size = new Vector3(8,.5f,8);
                void Spray()
                {
                    Physics.SyncTransforms();
                    Random.InitState(53);
                    blood.Emit(new Vector3(5,1.5f,5), Vector3.forward);
                    for (int i = 0; i < 60; i++) blood.Advance(.025f);
                    Assert.That(blood.Airborne, Is.Zero);
                }
                Spray();
                Assert.That(blood.Stains, Is.Zero);
                prop.SetActive(false);
                Spray();
                Assert.That(blood.Stains, Is.Positive);
                Assert.That(blood.GetComponent<MeshFilter>().sharedMesh.bounds.center.y, Is.EqualTo(.306f).Within(.01f));
            }
            finally
            {
                Random.state = state;
                Object.DestroyImmediate(prop);
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void SnowBrushHasFalloffAndStacksOncePerStrokeAcrossTiles()
        {
            var pile = Area(Feature.Snow, DrawMode.Brush, new(8,3), new(12,3), new(12,8));
            pile.width = 4;
            pile.height = .2f;
            pile.hardness = pile.roughness = 0;
            var plan = new StreetPlan { cover = Cover.Packed, groundSnowCm = 30, snowReliefCm = 0, items = { pile } };
            var surface = new StreetSurface(plan);
            Assert.That(surface.Sample(new(12,3)).snowDepth, Is.EqualTo(.5f).Within(.001f));
            Assert.That(surface.Sample(new(10,2)).snowDepth, Is.EqualTo(.4f).Within(.001f));
            Assert.That(surface.Sample(new(8,8)).snowDepth, Is.EqualTo(.3f).Within(.001f));
            foreach (int x in new[] { 5, 15 })
            {
                var tile = surface.Tile(new(x,5), 7.08f, out _, out bool dense);
                Assert.IsTrue(dense);
                Assert.That(tile.Sample(new(10,3)).snowDepth, Is.EqualTo(.5f).Within(.001f));
            }
            pile.hardness = .9f;
            Assert.That(new StreetSurface(plan).Sample(new(10,2)).snowDepth, Is.EqualTo(.5f).Within(.001f));
            var cut = pile.Copy();
            cut.height = -.1f;
            plan.items.Add(cut);
            Assert.That(new StreetSurface(plan).Sample(new(10,3)).snowDepth, Is.EqualTo(.4f).Within(.001f));
            cut.height = -.8f;
            var cleared = new StreetSurface(plan).Sample(new(10,3));
            Assert.That(cleared.snowDepth, Is.Zero);
            Assert.That(cleared.snow, Is.Zero);
            plan.cover = Cover.Dry;
            new StreetSurface(plan).Tile(new(5,5), 7.08f, out _, out bool dryDense);
            Assert.IsFalse(dryDense);
        }

        [Test]
        public void SnowBrushSurvivesToolChanges()
        {
            var root = new GameObject("Snow brush");
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                workshop.SetTool((int)Feature.Snow + 1);
                var brush = workshop.Current;
                brush.width = 6.5f;
                brush.height = -.23f;
                brush.hardness = .72f;
                brush.roughness = .09f;
                workshop.SetTool(0);
                workshop.SetTool((int)Feature.Path + 1);
                workshop.Current.width = 2;
                workshop.SetTool((int)Feature.Snow + 1);
                var next = workshop.Current;
                Assert.AreEqual((6.5f, -.23f, .72f, .09f), (next.width, next.height, next.hardness, next.roughness));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void SnowHistoryKeepsCurrentBrushForTheNextStroke()
        {
            var root = new GameObject("Snow brush history");
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                workshop.view = root.AddComponent<Camera>();
                workshop.surfaceShader = Shader.Find("Driving/Street Lab");
                workshop.Initialize(new StreetPlan { cover = Cover.Packed });
                workshop.SetTool((int)Feature.Snow + 1);
                workshop.Paint(new Vector2(5, 5));
                workshop.FinishStroke();

                // Change settings after painting so restoring the last stroke's profile would fail.
                var brush = workshop.Current;
                brush.width = 6.5f;
                brush.height = -.23f;
                brush.hardness = .72f;
                brush.roughness = .09f;
                workshop.UndoStroke();
                Assert.IsEmpty(workshop.plan.items);
                Assert.AreSame(brush, workshop.Current);
                workshop.RedoStroke();
                Assert.Positive(workshop.plan.items.Single().height);
                Assert.AreSame(brush, workshop.Current);
                workshop.UndoStroke();
                workshop.Paint(new Vector2(8, 8));
                workshop.FinishStroke();
                var next = workshop.plan.items.Single();
                Assert.AreEqual(Feature.Snow, next.kind);
                Assert.AreEqual((6.5f, -.23f, .72f, .09f), (next.width, next.height, next.hardness, next.roughness));
                Assert.AreEqual(new Vector2(8, 8), next.stroke.Single());
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void PaintedSnowSurvivesReloadAndCanBePackedByFeet()
        {
            var root = new GameObject("Snow brush");
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                workshop.view = root.AddComponent<Camera>();
                workshop.surfaceShader = Shader.Find("Driving/Street Lab");
                workshop.Initialize(new StreetPlan { cover = Cover.Packed, groundSnowCm = 30, snowReliefCm = 0 });
                workshop.SetTool((int)Feature.Snow + 1);
                var centre = new Vector2(5,5);
                workshop.Paint(centre);
                workshop.FinishStroke();
                workshop.UndoStroke();
                Assert.IsEmpty(workshop.plan.items);
                Assert.That(workshop.Banks.SnowSurfaceY(centre), Is.EqualTo(.3f).Within(.01f));
                workshop.RedoStroke();
                var plan = StreetPlan.Read(workshop.plan.Save());
                Assert.AreEqual(Feature.Snow, plan.items.Single().kind);
                var saved = new StreetSurface(plan);
                var depth = saved.Sample(centre).snowDepth;
                Assert.That(depth, Is.InRange(.40f,.50f));
                Assert.That(depth, Is.EqualTo(new StreetSurface(workshop.plan).Sample(centre).snowDepth));
                Assert.AreNotEqual(depth, saved.Sample(centre + Vector2.right * .3f).snowDepth);
                Assert.That(workshop.Banks.SnowSurfaceY(centre), Is.EqualTo(depth).Within(.01f));
                workshop.Banks.PressLegPath(new(5,.025f,4.7f), new(5,.025f,5.3f), 1);
                Assert.Less(workshop.Banks.SnowSurfaceY(centre), .12f);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void SeparateTracksInOneFrameLeaveTheSnowBetweenThemCoarse()
        {
            var root = new GameObject("Two tracks");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                ground.Build(new StreetPlan { cover = Cover.Packed, groundSnowCm = 45, snowReliefCm = 0 });
                ground.Drive(true);
                var snow = DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                snow.PressLegPath(new(1.5f,.025f,1), new(1.5f,.025f,2), 1);
                snow.StampStreetTyre(new(8.5f,.025f,8), new(8.5f,.025f,9));
                ground.FlushRelief(snow);
                var mesh = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Покрытие 0 / 0").sharedMesh;
                var points = mesh.vertices;
                Assert.That(points.Any(v => v.x < 2 && v.y < .12f));
                Assert.That(points.Any(v => v.x > 8 && v.y < .12f));
                Assert.That(points.Count(v => v.x > 4 && v.x < 6 && v.z > 4 && v.z < 6), Is.LessThan(20),
                    "The untouched centre should only need a few vertices for the transition.");
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void PloughAndWheelTracksStayBoundedAcrossSuccessiveTiles()
        {
            var root = new GameObject("Three passes");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                ground.Build(new StreetPlan { cover = Cover.Packed, groundSnowCm = 28, snowReliefCm = 4 });
                ground.Drive(true);
                var snow = DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                var tiles = root.GetComponentsInChildren<MeshFilter>().Where(f => f.name.StartsWith("Покрытие ")).ToArray();
                long Triangles() => tiles.Sum(f => (long)f.sharedMesh.GetIndexCount(0) / 3);
                long before = Triangles();
                for (int pass = 0; pass < 3; pass++)
                for (int step = 0; step < 55; step++)
                {
                    float x = -5 + pass * 2.8f, z = -2 + step * .25f;
                    snow.PushSnow(new Vector2(x, z + 1.1f), Vector2.up, .84f, Vector2.one * .025f, 1.4f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var tyre = new Vector3(x + .7f * side, .025f, z);
                        snow.StampStreetTyre(tyre - Vector3.forward * .25f, tyre);
                    }
                    ground.FlushRelief(snow);
                }
                Assert.That(Triangles() - before, Is.InRange(1L, 90000L));
                snow.ResetStreetBanks();
                Assert.That(Triangles(), Is.EqualTo(before));
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void BootsAndTyresPressSnowAcrossTheEntireStreetMap()
        {
            var root = new GameObject("Distant powder");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                ground.Build(new StreetPlan { cover = Cover.Packed, groundSnowCm = 45, snowReliefCm = 0 });
                ground.Drive(true);
                var snow = DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                Physics.SyncTransforms();
                var tiles = root.GetComponentsInChildren<MeshCollider>();
                foreach (var p in new[] { new Vector2(5, 305), new Vector2(-405, 5), new Vector2(495, -495) })
                {
                    var foot = new Vector3(p.x, .025f, p.y);
                    var tyre = foot + Vector3.right;
                    snow.PressLegPath(foot - Vector3.forward, foot + Vector3.forward, 1f);
                    snow.StampStreetTyre(tyre - Vector3.forward, tyre + Vector3.forward);
                    ground.FlushRelief(snow);
                    Assert.That(snow.SnowSurfaceY(p), Is.LessThan(.1f), $"Boot at {p}");
                    Assert.That(snow.SnowSurfaceY(p + Vector2.right), Is.LessThan(.08f), $"Tyre at {p}");
                    Assert.That(snow.SnowSurfaceY(p - Vector2.right), Is.EqualTo(.45f).Within(.001f), $"Undisturbed at {p}");
                    var tile = tiles.Single(t => t.bounds.center.x == p.x && t.bounds.center.z == p.y);
                    var vertices = tile.GetComponent<MeshFilter>().sharedMesh.vertices;
                    Assert.Less(vertices.Where(v => Mathf.Abs(v.x - p.x) < .1f).Min(v => v.y), .12f);
                    Assert.Less(vertices.Where(v => Mathf.Abs(v.x - tyre.x) < .1f).Min(v => v.y), .1f);
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void WalkingThroughPowderLeavesLocalGroovesWithoutMovingTheCollider()
        {
            var root = new GameObject("Powder");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var workshop = root.AddComponent<StreetWorkshop>();
                ground.Build(new StreetPlan { cover = Cover.Packed, groundSnowCm = 45, snowReliefCm = 0 });
                ground.Drive(true);
                var snow = DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                Physics.SyncTransforms();
                var tiles = root.GetComponentsInChildren<MeshCollider>();
                var floor = tiles.Single(t => t.bounds.center.x == 5 && t.bounds.center.z == 5);
                var view = floor.GetComponent<MeshFilter>();
                var original = view.sharedMesh;
                var support = floor.sharedMesh;
                var path = new Vector2(4.37f, 3.2f);
                Assert.That(snow.SnowSurfaceY(path), Is.EqualTo(.45f).Within(.001f));
                snow.PressLegPath(new(4.37f,.025f,2.5f), new(4.37f,.025f,4), 1);
                ground.FlushRelief(snow);
                Assert.That(snow.SnowSurfaceY(path), Is.LessThan(.1f));
                Assert.That(view.sharedMesh.vertices.Min(v => v.y), Is.LessThan(.12f));
                Assert.That(view.sharedMesh.vertices.Max(v => v.y), Is.GreaterThan(.46f));
                Assert.That(floor.sharedMesh, Is.SameAs(support));
                Assert.That(original.GetIndexCount(0), Is.EqualTo(6));
                Assert.That(tiles.Count(t => t.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) > 6), Is.EqualTo(1));
                // A tyre crossing a tile boundary should cut one continuous rut.
                var from = new Vector3(9.6f, .025f, 5.2f);
                var to = new Vector3(10.4f, .025f, 5.2f);
                snow.StampStreetTyre(from, to);
                ground.FlushRelief(snow);
                var next = tiles.Single(t => t.bounds.center.x == 15 && t.bounds.center.z == 5);
                Vector3[] Edge(MeshFilter f) => f.sharedMesh.vertices.Where(v => v.x == 10 && Mathf.Abs(v.z - 5.2f) < .2f)
                    .OrderBy(v => v.z).ToArray();
                var edge = Edge(view);
                Assert.That(edge.Min(v => v.y), Is.LessThan(.08f));
                Assert.That(Edge(next.GetComponent<MeshFilter>()), Is.EqualTo(edge));
                var count = view.sharedMesh.vertexCount;
                snow.StampStreetTyre(to, from);
                ground.FlushRelief(snow);
                Assert.That(view.sharedMesh.vertexCount, Is.EqualTo(count));
                snow.ResetStreetBanks();
                Assert.That(view.sharedMesh, Is.SameAs(original));
                Assert.That(snow.SnowSurfaceY(path), Is.EqualTo(.45f).Within(.001f));
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void RollingTreadIsContinuousAcrossTilesAndSkidsSmearIt()
        {
            var root = new GameObject("Tread test");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                ground.Build(new StreetPlan { cover = Cover.Fresh, snowReliefCm = 0 });
                // Compare a single sweep across z = 0 with two uneven steps.
                // All tracks are centred on the same sub-texel offset.
                ground.StampTyre(new(1.25f,-1), new(1.25f,1));
                float phase = ground.StampTyre(new(2.5f,-1), new(2.5f,.07f));
                ground.StampTyre(new(2.5f,.07f), new(2.5f,1), phase);
                ground.StampTyre(new(3.75f,-1), new(3.75f,1), skid: 1);
                ground.StampTyre(new(5,-1), new(5,1), onRim: true);
                ground.FlushTracks();
                var block = new MaterialPropertyBlock();
                var tread = new System.Collections.Generic.List<Texture2D>();
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.GetPropertyBlock(block);
                    if (block.GetTexture("_Tracks") is not Texture2D marks) continue;
                    int first = block.GetVector("_TrackOrigin").y < 0 ? marks.height - 40 : 0;
                    int grooves = 0;
                    for (int i = first; i < first + 40; i++)
                    {
                        float rolling = marks.GetPixel(marks.width / 8, i).r;
                        if (rolling < .8f) grooves++;
                        Assert.That(marks.GetPixel(marks.width / 4, i).r, Is.EqualTo(rolling).Within(.01f));
                        Assert.That(marks.GetPixel(marks.width * 3 / 8, i).r, Is.GreaterThan(.99f));
                        int rim = marks.width / 2;
                        Assert.That(marks.GetPixel(rim, i).r, Is.GreaterThan(.99f));
                        Assert.Zero(marks.GetPixel(rim + 4, i).r);
                        Assert.Positive(marks.GetPixel(marks.width / 8 + 4, i).r);
                    }
                    Assert.That(grooves, Is.InRange(6, 25));
                    tread.Add(marks);
                }
                Assert.AreEqual(2, tread.Count);

                // When the player leaves, both sides of the seam must lose the
                // rolling pattern and the smooth streak from the locked wheel.
                var view = root.AddComponent<Camera>();
                view.transform.SetPositionAndRotation(new Vector3(200, 30, 0), Quaternion.Euler(90, 0, 0));
                ground.TrimTracks(Vector3.right * 200, GeometryUtility.CalculateFrustumPlanes(view));
                foreach (var texture in tread) Assert.IsFalse(texture);
                Assert.IsFalse(root.GetComponentsInChildren<MeshRenderer>().Any(r => r.HasPropertyBlock()));
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void FlatSnowHasTwoFacesAndBootPrintsCrossTileBorders()
        {
            var root = new GameObject("Snow test");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var plan = new StreetPlan { cover = Cover.Fresh, snowReliefCm = 0 };
                ground.Build(plan);
                var mesh = new Mesh();
                var builder = new StreetMesh();
                builder.Build(new StreetSurface(plan), Vector2.zero, true);
                builder.Upload(mesh);
                Assert.That(mesh.GetIndexCount(0), Is.EqualTo(6));
                Object.DestroyImmediate(mesh);

                ground.StampBoot(Vector3.zero, Vector3.forward, true);
                ground.FlushTracks();
                var block = new MaterialPropertyBlock();
                int marked = 0;
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.GetPropertyBlock(block);
                    var mask = block.GetTexture("_Tracks") as Texture2D;
                    if (!mask) continue;
                    var origin = block.GetVector("_TrackOrigin");
                    var print = mask.GetPixel(origin.x < 0 ? mask.width - 1 : 0, origin.y < 0 ? mask.height - 1 : 0);
                    Assert.That(print.g, Is.GreaterThan(.3f));
                    Assert.That(print.r, Is.Zero);
                    marked++;
                }
                Assert.That(marked, Is.EqualTo(4));
                plan.cover = Cover.Dry;
                ground.Build(plan);
                ground.StampBoot(Vector3.zero, Vector3.forward, true);
                Assert.That(root.GetComponentsInChildren<MeshRenderer>().Any(r => r.HasPropertyBlock()), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void RebuiltColliderMatchesVisibleRoadAcrossWeatherChanges()
        {
            var root = new GameObject("Street physics test");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var plan = new StreetPlan { items = new() { Road() } };
                var ray = new Ray(new Vector3(1.7f, 2, -22), Vector3.down);
                foreach (var cover in new[] { Cover.Dry, Cover.Fresh, Cover.Cleared, Cover.Packed })
                {
                    plan.cover = cover;
                    ground.Build(plan);
                    ground.Drive(true);
                    Physics.SyncTransforms();
                    var tile = root.GetComponentsInChildren<MeshCollider>().Single(c =>
                        c.bounds.Contains(new Vector3(ray.origin.x, c.bounds.center.y, ray.origin.z)));
                    var renderer = tile.GetComponent<MeshRenderer>();
                    Assert.AreSame(Texture2D.blackTexture, renderer.sharedMaterial.GetTexture("_Traffic"));
                    var props = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(props);
                    var traffic = props.GetTexture("_Traffic") as Texture2D;
                    if (cover == Cover.Packed)
                    {
                        Assert.That(traffic.width, Is.EqualTo(StreetTraffic.Tracks.PageSize));
                        Assert.That(traffic.isReadable, Is.False, "Do not retain the baked mask on the CPU.");
                    }
                    else Assert.IsNull(traffic);
                    Assert.That(tile.Raycast(ray, out var hit, 4), Is.True, cover.ToString());
                    var full = new StreetSurface(plan);
                    foreach (float x in new[] { -10f, -.001f, 0f, 1.7f, 10f, 100f })
                    foreach (float z in new[] { -22f, -10.001f, -10f, 0f, 30f })
                    {
                        var point = new Vector2(x, z);
                        var sample = full.Sample(point);
                        Assert.AreEqual(sample.drive, ground.HeightAt(point), .00001f);
                        Assert.AreEqual(cover == Cover.Dry ? 0f : Mathf.Max(0, sample.bed - sample.drive),
                            ground.BankProfile(point).y, .001f);
                    }
                    float expected = full.Sample(new Vector2(1.7f,-22)).height;
                    Assert.That(hit.point.y, Is.EqualTo(expected).Within(.002f));
                    ground.Drive(false);
                    if (cover != Cover.Packed) continue;
                    var mat = tile.GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.AreSame(Texture2D.blackTexture, mat.GetTexture("_Footpaths"));
                    var p = new Vector2(12, 5);
                    plan.items.Add(new Street(Feature.Footpath, p, p) { stroke = new[] { p } });
                    ground.Build(plan);
                    renderer.GetPropertyBlock(props);
                    Assert.AreSame(traffic, props.GetTexture("_Traffic"));
                    Assert.AreNotSame(Texture2D.blackTexture, mat.GetTexture("_Footpaths"));
                    plan.items.RemoveAt(1);
                    ground.Build(plan);
                    Assert.AreSame(Texture2D.blackTexture, mat.GetTexture("_Footpaths"));
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
                ground.Dispose();
            }
        }

        [Test]
        public void PotholesAreInTheColliderAndFlatAreasStaySparse()
        {
            var road = Road();
            road.wear = 1;
            var field = Build(road);
            var builder = new StreetMesh();
            var mesh = new Mesh();
            var root = new GameObject("Recess test");
            try
            {
                var collider = root.AddComponent<MeshCollider>();
                float bottom = 0;
                int faces = 0;
                for (int z = -20; z < 20; z += StreetMesh.Size)
                {
                    collider.sharedMesh = null;
                    builder.Build(field, new Vector2(-5,z), true);
                    builder.Upload(mesh);
                    faces += (int)mesh.GetIndexCount(0) / 3;
                    collider.sharedMesh = mesh;
                    var points = mesh.vertices;
                    var uv = new System.Collections.Generic.List<Vector4>();
                    mesh.GetUVs(0, uv);
                    for (int i = 0; i < points.Length; i++)
                    {
                        // Only recesses in the asphalt count, never the buried feet of the stones.
                        if (uv[i].y < .4f || points[i].y >= bottom) continue;
                        var ray = new Ray(points[i] + new Vector3(.001f,1,.001f), Vector3.down);
                        Assert.That(collider.Raycast(ray, out var hit, 2), Is.True);
                        Assert.That(hit.point.y, Is.EqualTo(points[i].y).Within(.002f));
                        bottom = points[i].y;
                    }
                }
                Assert.That(bottom, Is.InRange(-.073f,-.04f));
                Assert.That(faces, Is.LessThan(20000), "Four straight tiles must use less than one full 10 cm grid");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
            }
        }

        [TestCase("Dry")]
        [TestCase("Fresh")]
        [TestCase("Packed")]
        [TestCase("Cleared")]
        public void TyresRollOverKerbsWithoutHittingTheStoneFaces(string mode)
        {
            var road = Road();
            road.left.height = .22f;
            road.left.edging = true;
            var kerb = new Street(Feature.Kerb, new(8,1), new(8,9)) { height = .22f };
            var field = new StreetSurface(new StreetPlan { items = { road, kerb }, cover = System.Enum.Parse<Cover>(mode) });
            var builder = new StreetMesh();
            var mesh = new Mesh();
            var root = new GameObject("Wheel support");
            try
            {
                builder.Build(field, Vector2.zero, true);
                builder.UploadContact(mesh);
                var collider = root.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                float previous = 0;
                for (int i = 20; i < 99; i++)
                {
                    Assert.That(collider.Raycast(new Ray(new(i * .1f, 1, 4.21f), Vector3.down), out var hit, 2));
                    if (i > 20) Assert.That(Mathf.Abs(hit.point.y - previous), Is.LessThan(.045f), $"x = {i * .1f}");
                    if (i == 36 || i == 80) Assert.That(hit.point.y, Is.GreaterThan(.20f));
                    previous = hit.point.y;
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void KerbStonesHaveUprightFacesAndFollowDrops()
        {
            var street = Road();
            var cut = new Street(Feature.Ramp, new(2,5), new(6,5));
            // Check the exact design line on a new stone. Worn units can lean or be absent.
            var free = new Street(Feature.Kerb, new(8,1), new(8,9)) { wear = 0 };
            var builder = new StreetMesh();
            var mesh = new Mesh();
            var root = new GameObject("Kerb face test");
            try
            {
                builder.Build(Build(street, cut, free), Vector2.zero, true);
                builder.Upload(mesh);
                var collider = root.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                Assert.IsTrue(collider.Raycast(new Ray(new Vector3(3,.09f,1.45f),Vector3.right),out var side,1));
                Assert.That(side.point.x, Is.EqualTo(3.5f).Within(.015f));
                Assert.That(side.normal.x, Is.LessThan(-.95f));
                Assert.IsFalse(collider.Raycast(new Ray(new Vector3(3,.09f,5.35f),Vector3.right),out _,1));
                Assert.IsTrue(collider.Raycast(new Ray(new Vector3(7,.09f,3.45f),Vector3.right),out var manual,1));
                Assert.That(manual.point.x, Is.EqualTo(7.9f).Within(.015f));
                Assert.Greater(mesh.normals.Count(n => n.y > .4f && n.y < .85f), 10, "Chamfer faces");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void KerbDamageChangesTheSilhouetteAndSurvivesRebuilds(bool standalone)
        {
            var street = !standalone ? Road() : new Street(Feature.Kerb, new(4,-10), new(4,20));
            var builder = new StreetMesh();
            var mesh = new Mesh();
            var uv = new System.Collections.Generic.List<Vector4>();
            Vector3[] Stones(float wear)
            {
                street.wear = wear;
                builder.Build(Build(street), Vector2.zero, true);
                builder.Upload(mesh);
                mesh.GetUVs(0, uv);
                return mesh.vertices.Where((v,i) => uv[i].w == -1).ToArray();
            }
            try
            {
                var intact = Stones(0);
                Assert.That(builder.tufts, Is.Empty);
                float crown = intact.Max(v => v.y);
                Assert.That(intact.Where(v => v.y > 0).Min(v => v.y), Is.EqualTo(crown - .012f).Within(.001f));
                var worn = Stones(1);
                Assert.That(worn.Length, Is.GreaterThan(intact.Length));
                Assert.That(worn.Length, Is.LessThanOrEqualTo(10 * (4 * 20 + 12)), "At most four spans per metre");
                Assert.That(worn.Any(v => v.y > 0 && v.y < crown - .05f), Is.True);
                if (!standalone) Assert.That(builder.tufts, Is.Not.Empty);
                Stones(.3f);
                CollectionAssert.AreEqual(worn, Stones(1));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void SceneHasCameraCarAndShader()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(StreetWorkshopEditor.Path);
            bool open = scene.isLoaded;
            if (!open) scene = EditorSceneManager.OpenScene(StreetWorkshopEditor.Path, OpenSceneMode.Additive);
            try
            {
                var workshop = scene.GetRootGameObjects().Select(r => r.GetComponent<StreetWorkshop>()).Single(s => s);
                Assert.That(workshop.view, Is.Not.Null);
                Assert.IsTrue(workshop.asphalt && workshop.footway && workshop.kerbConcrete);
                Assert.That(workshop.asphalt, Is.Not.EqualTo(workshop.footway));
                Assert.That(workshop.carPrefab.GetComponent<VehicleController>().wheels.Length, Is.EqualTo(4));
                Assert.That(ShaderUtil.ShaderHasError(workshop.surfaceShader), Is.False);
            }
            finally { if (!open) EditorSceneManager.CloseScene(scene, true); }
        }
    }
}
