using System.Linq;
using Driving.Streets;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class StreetIronTests
    {
        static Street Road() => new(Feature.Road, new(0,-20), new(0,20));

        [Test]
        public void SteamFollowsTheGrateAndSkipsClosedCovers()
        {
            var root = new GameObject("Drain test");
            var ground = new StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var road = Road();
                road.manualIron = true;
                road.iron = new[] { new IronAnchor(true,.5f,1), new IronAnchor(false,.25f,1) };
                var plan = new StreetPlan { cover = Cover.Packed, items = { road } };
                ground.Build(plan);
                var steam = root.GetComponentsInChildren<ParticleSystem>().Single();
                Assert.IsTrue(steam.GetComponent<ParticleSystemRenderer>().sharedMaterial);
                steam.Simulate(1f);
                Assert.That(steam.particleCount, Is.Positive);
                road.iron[0] = new IronAnchor(true,.75f,-1);
                ground.Build(plan);
                var centre = ground.Iron.Single(p => p.anchor.grate).centre;
                var pos = steam.transform.localPosition;
                Assert.That(new Vector2(pos.x,pos.z), Is.EqualTo(centre));
                road.iron[1].open = true;
                ground.Build(plan);
                var gapSteam = root.GetComponentsInChildren<ParticleSystem>().Single(s => s != steam);
                var lid = ground.Iron.Single(p => !p.anchor.grate);
                var gap = gapSteam.transform.localPosition;
                var point = new Vector2(gap.x, gap.z);
                Assert.Less(Vector2.Distance(point, lid.centre), .302f);
                Assert.Greater(Vector2.Distance(point, lid.Lid), .322f);
                gapSteam.Simulate(1f);
                Assert.That(gapSteam.particleCount, Is.Positive);
                road.iron[1].open = false;
                ground.Build(plan);
                Assert.AreSame(steam, root.GetComponentsInChildren<ParticleSystem>().Single());
                road.iron = new[] { road.iron[1] };
                ground.Build(plan);
                Assert.IsEmpty(root.GetComponentsInChildren<ParticleSystem>());
            }
            finally
            {
                ground.Dispose();
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void AutomaticGratesAppearTwicePerKerbOnAHundredMetreRoad()
        {
            var road = new Street(Feature.Road, new(0,-50), new(0,50));
            var parts = new StreetSurface(new StreetPlan { items = { road } }).iron;
            Assert.AreEqual(2, parts.Count(p => p.anchor.grate && p.anchor.side < 0));
            Assert.AreEqual(2, parts.Count(p => p.anchor.grate && p.anchor.side > 0));
        }

        [Test]
        public void AutoLayoutFollowsKerbsAndSkipsJunctions()
        {
            var road = Road();
            road.symmetric = false;
            road.left.kerb = false;
            road.BendThrough(new Vector2(2,0));
            var plan = new StreetPlan { items = { road } };
            var parts = new StreetSurface(plan).iron;
            var lid = parts.Single(p => !p.anchor.grate);
            Assert.That(new StreetSurface(plan).Sample(lid.centre).pavement, Is.EqualTo(1));
            var inlet = parts.First(p => p.anchor.grate);
            Assert.IsTrue(parts.All(p => !p.anchor.grate || p.anchor.side > 0));
            Assert.That(Vector2.Distance(inlet.centre,road.At(inlet.anchor.t)),
                Is.EqualTo(road.width*.5f-.32f).Within(.001f));
            plan.items.Add(new Street(Feature.Road, inlet.centre, inlet.centre + Vector2.right*20));
            Assert.IsFalse(new StreetSurface(plan).iron.Any(p => (p.centre-inlet.centre).sqrMagnitude < 1));
        }

        [Test]
        public void ThawCrossesTileSeamsAndRestoresSnowAfterMoving()
        {
            var road = Road();
            road.manualIron = true;
            road.iron = new[] { new IronAnchor(false,.5f,0) };
            var plan = new StreetPlan { cover = Cover.Fresh, items = { road } };
            var field = new StreetSurface(plan);
            var centre = new Vector2(4.7f, 0);
            Assert.That(field.iron.Single().centre.x, Is.EqualTo(centre.x).Within(.001f));
            Assert.That(field.Sample(centre).bed, Is.EqualTo(.162f).Within(.001f));
            Assert.That(field.Sample(Vector2.zero).snowDepth, Is.Positive);
            var tile = field.Tile(new(5,-5),7.08f,out var oldKey,out _);
            var near = centre + new Vector2(-.44f,-.1f);
            Assert.That(tile.Sample(near).snowDepth, Is.Zero);
            Assert.That(field.Sample(near).snow, Is.Zero);
            Assert.That(field.Sample(centre + Vector2.up*.1f).snowDepth, Is.Zero);
            Assert.That(field.Sample(Vector2.right*1.2f).snow, Is.EqualTo(1));
            road.iron[0] = StreetIron.AtPointer(road, centre + Vector2.up*5, false).anchor;
            var changed = new StreetSurface(StreetPlan.Read(plan.Save()));
            var updated = changed.Tile(new(5,-5),7.08f,out var newKey,out _);
            Assert.AreNotEqual(oldKey, newKey);
            Assert.That(updated.Sample(near).snowDepth, Is.Positive);
            Assert.That(changed.Sample(centre + Vector2.up*5).snowDepth, Is.Zero);
            var tail = road.Split(.5f);
            Assert.IsEmpty(road.iron);
            Assert.That(new StreetIron(tail, tail.iron.Single()).centre.y, Is.EqualTo(5).Within(.001f));
            Assert.IsEmpty(new StreetSurface(StreetPlan.Read(plan.Save())).iron);
        }

        [Test]
        public void SparseCoversStayOnWalkBeyondGrassOrDisappearWithIt()
        {
            var road = new Street(Feature.Road, new(0,-55), new(0,55), Profile.Yard);
            road.symmetric = false;
            road.left.pavement = false;
            var plan = new StreetPlan { items = { road } };
            var surface = new StreetSurface(plan);
            var lids = surface.iron.Where(p => !p.anchor.grate).ToArray();
            Assert.AreEqual(2,lids.Length);
            foreach (var lid in lids)
            {
                Assert.That(lid.centre.x, Is.EqualTo(3.75f).Within(.001f));
                Assert.That(surface.Sample(lid.centre).pavement, Is.EqualTo(1));
            }
            road.right.pavement = false;
            Assert.IsEmpty(new StreetSurface(plan).iron);
            road.manualIron = true;
            road.iron = new[] { new IronAnchor(false,.5f,.32f) };
            Assert.IsEmpty(new StreetSurface(plan).iron);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DrainHasThreeBarsOverAnOpenSumpAcrossTileBoundary(bool rotated)
        {
            var road = Road();
            if (rotated) { road.a.x = -9; road.b.x = 9; }
            road.manualIron = true;
            road.iron = new[] { new IronAnchor(true,.5f,1) };
            var part = new StreetIron(road,road.iron[0]);
            var offset = new Vector2(5,0) - part.centre;
            road.a += offset;
            road.b += offset;
            var surface = new StreetSurface(new StreetPlan { items = { road }, cover = Cover.Packed });
            var builder = new StreetMesh();
            var mesh = new Mesh();
            var root = new GameObject("Drain probe");
            var collider = root.AddComponent<MeshCollider>();
            try
            {
                foreach (var z in new[]{-10,0})
                {
                    var origin = new Vector2(0,z);
                    builder.Build(surface.Tile(origin+Vector2.one*5,7.08f,out _,out _),origin,true);
                    collider.sharedMesh = null;
                    builder.Upload(mesh);
                    collider.sharedMesh = mesh;
                    foreach (float line in new[] { -.13f,.13f })
                    for (int i = -3; i <= 3; i++)
                    {
                        var p = new Vector2(5,0) + part.Right * (i*.05f) + part.axis * line;
                        var ray = new Ray(new Vector3(p.x,1,p.y),Vector3.down);
                        bool hit = collider.Raycast(ray,out var face,2);
                        if (z < 0) Assert.IsFalse(hit, "No road triangles inside the neighbouring half of the opening");
                        else
                        {
                            Assert.IsTrue(hit);
                            Assert.That(face.point.y, Is.EqualTo(i%2 == 0 ? .008f : -.152f).Within(.002f));
                        }
                    }
                    collider.sharedMesh = null;
                    builder.UploadContact(mesh);
                    collider.sharedMesh = mesh;
                    Assert.IsTrue(collider.Raycast(new Ray(new Vector3(5.05f,1,z < 0 ? -.1f : .1f),Vector3.down),out var wheel,2));
                    Assert.That(wheel.point.y,Is.GreaterThan(-.01f));
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void ShiftedCoverExposesARecessButKeepsTheWalkSolidAcrossTiles()
        {
            var road = Road();
            road.manualIron = true;
            road.iron = new[] { new IronAnchor(false,.5f,1,true) };
            var plan = new StreetPlan { items = { road }, cover = Cover.Packed };
            var surface = new StreetSurface(StreetPlan.Read(plan.Save()));
            var part = surface.iron.Single();
            Assert.IsTrue(part.anchor.open);
            Assert.That(Vector2.Distance(part.centre, part.Lid), Is.EqualTo(.15f).Within(.001f));
            var builder = new StreetMesh();
            var mesh = new Mesh();
            var root = new GameObject("Lid probe");
            var collider = root.AddComponent<MeshCollider>();
            try
            {
                foreach (var z in new[] { -10, 0 })
                {
                    var origin = new Vector2(0,z);
                    var tile = surface.Tile(origin + Vector2.one*5,7.08f,out var key,out _);
                    road.iron[0].open = false;
                    new StreetSurface(plan).Tile(origin + Vector2.one*5,7.08f,out var closedKey,out _);
                    Assert.AreNotEqual(closedKey, key);
                    road.iron[0].open = true;
                    builder.Build(tile,origin,true);
                    var gap = new Ray(new Vector3(part.centre.x+.01f,1,-.24f),Vector3.down);
                    collider.sharedMesh = null;
                    builder.Upload(mesh);
                    collider.sharedMesh = mesh;
                    if (z < 0) Assert.IsFalse(collider.Raycast(gap,out _,2));
                    else
                    {
                        Assert.IsTrue(collider.Raycast(gap,out var bottom,2));
                        Assert.Less(bottom.point.y,0);
                        var cover = new Ray(new Vector3(part.centre.x+.01f,1,.42f),Vector3.down);
                        Assert.IsTrue(collider.Raycast(cover,out var top,2));
                        Assert.That(top.point.y,Is.EqualTo(.204f).Within(.002f));
                    }
                    collider.sharedMesh = null;
                    builder.UploadContact(mesh);
                    collider.sharedMesh = mesh;
                    var walk = new Ray(new Vector3(part.centre.x+.01f,1,z < 0 ? -.24f : .15f),Vector3.down);
                    Assert.IsTrue(collider.Raycast(walk,out var support,2));
                    Assert.That(support.point.y,Is.EqualTo(.162f).Within(.002f));
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void CastingsAreDrawnOnlyOnceAndNeverEnterCollider()
        {
            var road = Road();
            road.manualIron = true;
            road.iron = new[] { new IronAnchor(false,.5f,0), new IronAnchor(true,.6f,1) };
            var surface = new StreetSurface(new StreetPlan { items = { road } });
            var builder = new StreetMesh();
            var mesh = new Mesh();
            var contact = new Mesh();
            try
            {
                int count = 0;
                for (int x=-10;x<=0;x+=10)
                for (int z=-10;z<=0;z+=10)
                {
                    var origin = new Vector2(x,z);
                    builder.Build(surface.Tile(origin + Vector2.one*5,7.08f,out _,out _), origin,true);
                    builder.Upload(mesh);
                    builder.UploadContact(contact);
                    var uv = new System.Collections.Generic.List<Vector4>();
                    mesh.GetUVs(0,uv);
                    count += uv.Count(v => v.w == -3 && v.z == 0);
                    for (int i = 0; i < uv.Count; i++)
                        if (uv[i].w == -3 && uv[i].z == 0)
                            Assert.That(mesh.vertices[i].y, Is.EqualTo(.17f).Within(.001f));
                    Assert.IsFalse(uv.Take(contact.vertexCount).Any(v => v.w == -3));
                }
                Assert.AreEqual(25,count);
                var shader = Shader.Find("Driving/Street Lab");
                Assert.IsNotNull(shader);
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(contact);
            }
        }
    }
}
