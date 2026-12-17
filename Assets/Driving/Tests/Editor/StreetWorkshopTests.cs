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
        static Street Road() => new(Feature.Road, new(0,-30), new(0,30));
        static StreetSurface Build(params Street[] entries) =>
            new(new StreetPlan { items = entries.ToList() });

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
                Assert.That(drop, Is.InRange(.015f,.055f));
            }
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

        [Test]
        public void PackedTrafficHasOverlappingPassesThatWanderAcrossTheLane()
        {
            var texture = new Texture2D(2048,2048,TextureFormat.R8,true,true);
            try
            {
                StreetTraffic.Draw(texture, new StreetPlan { items = { Road() }, cover = Cover.Packed });
                float Wear(float x, float z) => texture.GetPixelBilinear(.5f+x/120,.5f+z/120).r;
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
                    Assert.That(tile.Raycast(ray, out var hit, 4), Is.True, cover.ToString());
                    float expected = new StreetSurface(plan).Sample(new Vector2(1.7f,-22)).height;
                    Assert.That(hit.point.y, Is.EqualTo(expected).Within(.002f));
                    ground.Drive(false);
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
                Assert.That(bottom, Is.InRange(-.056f,-.02f));
                Assert.That(faces, Is.LessThan(20000), "Four straight tiles must use less than one full 10 cm grid");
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
            var free = new Street(Feature.Kerb, new(8,1), new(8,9));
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
