using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Tests
{
    public class StreetLampImpactTests
    {
        GameObject root;
        Mesh source;
        MeshFilter model;
        MeshRenderer cap;
        StreetLampImpact impact;
        [SetUp] public void Setup()
        {
            root = new GameObject("Impact fixture");
            model = new GameObject("Imported lamp visual").AddComponent<MeshFilter>();
            model.transform.SetParent(root.transform, false);
            source = new Mesh { vertices = new[] { Vector3.zero, new Vector3(.06f, 0, 0), new Vector3(0, 6.8f, 0) }, triangles = new[] { 0, 1, 2 } };
            source.RecalculateNormals(); source.RecalculateBounds(); model.sharedMesh = source;
            cap = new GameObject("Снег на плафоне").AddComponent<MeshRenderer>();
            cap.transform.SetParent(root.transform, false);
            cap.gameObject.AddComponent<MeshFilter>().sharedMesh = source;
            impact = root.AddComponent<StreetLampImpact>();
            impact.Configure(null, cap);
        }
        [TearDown] public void Cleanup() { Object.DestroyImmediate(root); Object.DestroyImmediate(source); }
        void Settle() { for (int i = 0; i < 160; i++) impact.Advance(.02f); }

        [UnityTest] public IEnumerator StreamingOtherLightsPreservesThePoseOfBentLamps()
        {
            yield return new EnterPlayMode();
            var weather = new GameObject("Street lamps");
            var mesh = new Mesh { name = "Test / glass without bolts" };
            var finish = new Material(Shader.Find("Standard"));
            try
            {
                var world = weather.AddComponent<WorldAtmosphere>();
                mesh.vertices = new[] { new Vector3(-1,6,0), new Vector3(0,6,1), new Vector3(1,6,0) };
                mesh.subMeshCount = 2;
                mesh.SetTriangles(new[] { 0,1,2 }, 0);
                mesh.SetTriangles(new[] { 0,1,2 }, 1);
                mesh.RecalculateNormals();
                Light Add()
                {
                    var post = new GameObject("Street post");
                    post.transform.SetParent(weather.transform);
                    var visual = new GameObject("Imported lamp visual");
                    visual.transform.SetParent(post.transform);
                    visual.AddComponent<MeshFilter>().sharedMesh = mesh;
                    visual.AddComponent<MeshRenderer>().sharedMaterial = finish;
                    var light = new GameObject("Warm lamp").AddComponent<Light>();
                    light.transform.SetParent(post.transform);
                    world.RegisterCopiedLamp(post);
                    return light;
                }
                var existing = Add();
                yield return null;
                var bent = new Vector3(.3f, 5.85f, .5f);
                existing.transform.localPosition = bent;
                var incoming = Add();
                yield return null;
                Assert.AreEqual(bent, existing.transform.localPosition);
                Assert.AreEqual(LightType.Spot, incoming.type);
                Assert.AreEqual(2, world.streetBulbs.Length);
                Assert.AreEqual(2, weather.GetComponent<StreetLampSnow>().LampCount);
                world.UnregisterStreetLamp(incoming);
                yield return null;
                Assert.AreEqual(1, world.streetBulbs.Length);
                Assert.AreEqual(1, weather.GetComponent<StreetLampSnow>().LampCount);
                Assert.AreEqual(bent, existing.transform.localPosition);
            }
            finally
            {
                Object.Destroy(weather);
                Object.Destroy(mesh);
                Object.Destroy(finish);
            }
            yield return new ExitPlayMode();
        }

        [Test] public void CopiedLampWithPickingTriggerGetsOneSolidShaft()
        {
            var light = new GameObject("Warm lamp").AddComponent<Light>();
            light.transform.SetParent(root.transform, false);
            var head = root.AddComponent<BoxCollider>();
            head.isTrigger = true;
            head.center = Vector3.up * 6f;
            var world = new GameObject("Weather").AddComponent<WorldAtmosphere>();
            try
            {
                world.RegisterCopiedLamp(root);
                PracticeLotLighting.Install(world);
                world.RegisterCopiedLamp(root);
                Physics.SyncTransforms();
                Assert.That(root.GetComponents<Collider>(), Has.Length.EqualTo(2));
                Assert.IsTrue(head.isTrigger);
                var shaft = root.GetComponent<CapsuleCollider>();
                Assert.IsFalse(shaft.isTrigger);
                var ray = new Ray(root.transform.position + Vector3.up * .55f - Vector3.forward, Vector3.forward);
                Assert.IsTrue(shaft.Raycast(ray, out _, 2f));
            }
            finally { Object.DestroyImmediate(world.gameObject); }
        }

        [Test] public void FasterImpactBendsFurtherWhileFootAndSharedModelStayFixed()
        {
            Assert.That(impact.ApplyImpact(5f, Vector3.right), Is.True);
            Settle(); float slow = model.sharedMesh.vertices[2].x;
            Assert.That(slow, Is.GreaterThan(.01f));
            Assert.That(model.sharedMesh.vertices[0], Is.EqualTo(Vector3.zero));
            Assert.That(source.vertices[2].x, Is.Zero);
            Assert.That(model.sharedMesh, Is.Not.SameAs(source));
            impact.ApplyImpact(20f, Vector3.right); Settle();
            Assert.That(model.sharedMesh.vertices[2].x, Is.GreaterThan(slow * 2f));
            Assert.That(root.transform.position, Is.EqualTo(Vector3.zero));
        }
        [Test] public void TownSpeedImpactProducesClearlyVisibleBend()
        {
            impact.ApplyImpact(8f, Vector3.right); Settle();
            Assert.That(model.sharedMesh.vertices[2].x, Is.InRange(.30f, .45f), "A 29 km/h impact must visibly bend the upper shaft from the driving camera.");
        }
        [Test] public void ImpactAtRaisedContactBendsLocallyAndRocksOnceBeforeSettling()
        {
            impact.ApplyImpact(14f, Vector3.right, contactHeight: 1.8f);
            float peak = 0f;
            for (int i = 0; i < 16; i++)
            {
                impact.Advance(.02f);
                peak = Mathf.Max(peak, model.sharedMesh.vertices[2].x);
            }
            Settle();
            var settled = model.sharedMesh.vertices;
            Assert.That(settled[2].x, Is.InRange(.48f, .56f));
            Assert.That(peak - settled[2].x, Is.InRange(.12f, .21f));
            for (int i = 0; i < settled.Length; i++)
                if (settled[i].y < 1.59f)
                    Assert.That(settled[i].x, Is.InRange(-.0001f, .0601f));
            impact.Advance(1f);
            Assert.That(model.sharedMesh.vertices[2], Is.EqualTo(settled[2]));
        }
        [Test] public void OffsetHeadSwingsAcrossFrontalApproachAndRetainsASidewaysBend()
        {
            var head = new GameObject("Warm lamp").AddComponent<Light>();
            head.transform.SetParent(root.transform, false);
            head.transform.localPosition = new Vector3(1f, 6.6f, 0f);
            impact.Configure(null, cap);
            impact.ApplyImpact(14f, Vector3.forward);
            impact.Advance(.16f);
            float peak = model.sharedMesh.vertices[2].x;
            impact.Advance(.34f);
            float rebound = model.sharedMesh.vertices[2].x;
            Settle();
            var settled = model.sharedMesh.vertices[2];
            Assert.That(settled.z, Is.GreaterThan(.3f));
            Assert.That(settled.x, Is.GreaterThan(.3f));
            Assert.That(peak - rebound, Is.InRange(.16f, .38f));
        }

        [Test] public void BumpDoesNotDeformOrDislodgeSnow()
        {
            Assert.That(impact.ApplyImpact(1f, Vector3.right), Is.False);
            Assert.That(model.sharedMesh, Is.SameAs(source));
            Assert.That(cap.enabled, Is.True);
            Assert.That(impact.SnowShed, Is.False);
        }
        [Test] public void VisibleSnowFallsOnlyOnceAndAbsentSnowIsNotInvented()
        {
            cap.enabled = false;
            impact.ApplyImpact(8f, Vector3.right);
            Assert.That(impact.SnowShed, Is.False);
            cap.enabled = true;
            impact.ApplyImpact(8f, Vector3.right);
            Assert.That(cap.enabled, Is.False);
            Assert.That(impact.SnowShed, Is.True);
            impact.Configure(null, cap);
            impact.ApplyImpact(8f, Vector3.left);
            Assert.That(cap.enabled, Is.False);
        }
        [Test] public void RepeatedHardImpactsRemainSlightAndRespectWorldDirection()
        {
            root.transform.rotation = Quaternion.Euler(0, 90, 0);
            for (int i = 0; i < 20; i++) impact.ApplyImpact(40, Vector3.forward);
            Settle();
            Assert.That(impact.BendDegrees, Is.LessThanOrEqualTo(7.001f));
            var tip = model.transform.TransformPoint(model.sharedMesh.vertices[2]);
            Assert.That(tip.z, Is.InRange(.62f, .8f));
            Assert.That(tip.y, Is.GreaterThan(6.5f));
        }
        [Test] public void InvalidInputsLeaveLampUntouched()
        {
            Assert.That(impact.ApplyImpact(float.NaN, Vector3.right), Is.False);
            Assert.That(impact.ApplyImpact(10, new Vector3(float.NaN, 0, 0)), Is.False);
            Assert.That(impact.ApplyImpact(10, Vector3.up), Is.False);
            Assert.That(model.sharedMesh, Is.SameAs(source));
        }
        [Test] public void SnowSliderDoesNotRestoreDislodgedCap()
        {
            var fixture = new GameObject("Snow slider fixture"); fixture.SetActive(false);
            try
            {
                var world = fixture.AddComponent<WorldAtmosphere>();
                var light = new GameObject("Warm lamp").AddComponent<Light>(); light.transform.SetParent(root.transform, false);
                world.streetLights = new[] { light };
                source.vertices = new[] { Vector3.zero, new Vector3(0, 6.8f, 0), new Vector3(.5f, 6.8f, 0), new Vector3(0, 6.8f, -.4f) };
                source.triangles = new[] { 1, 2, 3 }; source.RecalculateNormals(); source.RecalculateBounds();
                var snow = fixture.AddComponent<StreetLampSnow>(); snow.Configure(world);
                Assert.That(cap.enabled, Is.True);
                impact.ApplyImpact(10, Vector3.right);
                snow.SetAmount(.5f); snow.SetAmount(0f); snow.SetAmount(1f);
                Assert.That(cap.enabled, Is.False);
                snow.Configure(world);
                Assert.That(cap.enabled, Is.False, "Refreshing the lamp registry must preserve the missing cap.");
            }
            finally { Object.DestroyImmediate(fixture); }
        }
        [Test] public void LightAndColliderFollowBentShaft()
        {
            var head = new GameObject("Warm lamp").transform;
            head.SetParent(root.transform, false); head.localPosition = new Vector3(1, 6.6f, 0);
            impact.ApplyImpact(20, Vector3.right); Settle();
            Assert.That(head.localPosition.x, Is.GreaterThan(1.3f));
            Assert.That(Vector3.Angle(head.up, Vector3.up), Is.InRange(5.9f, 6.1f));
        }
    }
}

namespace Driving.Tests
{
    public class StreetLampImpactPlayTests
    {
        [TestCase(10f, 0f)]
        [TestCase(30f, .5f)]
        [TestCase(40f, .75f)]
        [TestCase(50f, 1f)]
        [TestCase(80f, 1f)]
        public void ShortChanceGrowsWithImpactSpeed(float kph, float expected)
            => Assert.That(StreetLampImpact.ShortChance(kph / 3.6f), Is.EqualTo(expected).Within(.001f));

        [UnityTest] public IEnumerator CarContactBendsPoleInTravelDirection()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            yield return new EnterPlayMode();
            var lamp = new GameObject("Collision lamp");
            var car = new GameObject("Collision car");
            var mesh = new Mesh { vertices = new[] { Vector3.zero, new Vector3(.06f, 0, 0), new Vector3(0, 6.8f, 0) }, triangles = new[] { 0, 1, 2 } };
            var weather = new GameObject("Impact weather"); weather.SetActive(false);
            var capMesh = new Mesh { vertices = new[] { new Vector3(0, 6.9f, 0), new Vector3(1.8f, 6.9f, 0), new Vector3(0, 6.9f, .5f), new Vector3(0, 6.8f, 0), new Vector3(1.8f, 6.8f, 0), new Vector3(0, 6.8f, .5f) }, triangles = new[] { 0, 2, 1 } };
            var ground = new GameObject("Raised parking surface").AddComponent<BoxCollider>();
            ground.transform.position = new Vector3(0, 999f, 0);
            ground.size = new Vector3(50, .5f, 50);
            try
            {
                var world = weather.AddComponent<WorldAtmosphere>();
                world.snow = weather.AddComponent<ParticleSystem>();
                world.snow.GetComponent<ParticleSystemRenderer>().sharedMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Falling snow.mat");
                lamp.transform.position = Vector3.up * 1000;
                var model = new GameObject("Imported lamp visual").AddComponent<MeshFilter>();
                model.transform.SetParent(lamp.transform, false); model.sharedMesh = mesh;
                var cap = new GameObject("Снег на плафоне").AddComponent<MeshRenderer>();
                cap.transform.SetParent(lamp.transform, false); cap.gameObject.AddComponent<MeshFilter>().sharedMesh = capMesh;
                cap.sharedMaterial = Resources.Load<Material>("Bench Snow");
                var bulb = new GameObject("Warm lamp").AddComponent<Light>();
                bulb.transform.SetParent(lamp.transform, false);
                bulb.transform.localPosition = Vector3.up * 6.8f;
                bulb.intensity = 2f;
                world.RegisterCopiedLamp(lamp);
                var impact = lamp.AddComponent<StreetLampImpact>(); impact.Configure(world, cap);
                car.transform.position = new Vector3(-2, 1000.5f, 0);
                car.AddComponent<BoxCollider>();
                var body = car.AddComponent<Rigidbody>(); body.useGravity = false;
                car.AddComponent<VehicleController>().enabled = false;
                body.mass = 1100f;
                var damage = car.AddComponent<VehicleDamage>();
                body.linearVelocity = new Vector3(15f, 0f, 2.5f);
                // Edit Mode's test runner may advance more than once per physics step.
                float impactDeadline = Time.fixedTime + 30 * Time.fixedDeltaTime;
                while (Time.fixedTime < impactDeadline) yield return null;
                Assert.That(damage.LastCollisionSpeed, Is.GreaterThan(9f), "A fixed lamp must transmit the closing speed to the vehicle damage model.");
                Assert.That(model.sharedMesh.vertices[2].x, Is.GreaterThan(.02f), "A car arriving from the left must push the top to the right.");
                Assert.That(impact.SnowShed, Is.True);
                Assert.That(cap.enabled, Is.False);
                Assert.That(GameObject.Find("Кусок снега с фонаря"), Is.Null);
                Assert.That(bulb.isActiveAndEnabled, Is.True);
                var sparks = bulb.GetComponentInChildren<ParticleSystem>();
                Assert.That(sparks, Is.Not.Null);
                Assert.That(sparks.emission.burstCount, Is.EqualTo(2));
                Assert.That(sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial, Is.Not.Null);
                var fixture = new GameObject("Unlit street lamp");
                fixture.transform.SetParent(ground.transform, false);
                var fixtureLight = fixture.AddComponent<Light>();
                var fixtureImpact = fixture.AddComponent<StreetLampImpact>();
                fixtureImpact.Configure(null, null);
                fixtureLight.enabled = false;
                fixtureImpact.ApplyImpact(15f, Vector3.forward);
                Assert.That(fixtureImpact.ElectricalOutput(Time.time), Is.EqualTo(1f));
                Assert.That(fixture.GetComponentInChildren<ParticleSystem>(), Is.Null);
                fixtureLight.enabled = true;
                fixtureLight.intensity = 0f;
                fixtureImpact.ApplyImpact(15f, Vector3.forward);
                Assert.That(fixture.GetComponentInChildren<ParticleSystem>(), Is.Null);
                fixtureLight.intensity = 1f;
                foreach (float kph in new[] { 9.9f, 10f })
                {
                    fixtureImpact.ApplyImpact(kph / 3.6f, Vector3.forward);
                    Assert.That(fixtureImpact.ElectricalOutput(Time.time), Is.EqualTo(1f));
                    Assert.That(fixture.GetComponentInChildren<ParticleSystem>(), Is.Null);
                }
                fixtureImpact.ApplyImpact(50f / 3.6f, Vector3.forward);
                Assert.That(fixture.GetComponentInChildren<ParticleSystem>(), Is.Not.Null);
                float start = Time.time;
                Assert.That(fixtureImpact.ElectricalOutput(start + .12f), Is.LessThan(.05f));
                Assert.That(fixtureImpact.ElectricalOutput(start + .28f), Is.EqualTo(1f));
                Assert.That(fixtureImpact.ElectricalOutput(start + .48f), Is.LessThan(.05f));
                Assert.That(fixtureImpact.ElectricalOutput(start + .60f), Is.EqualTo(1f));
                var clumps = Object.FindObjectsByType<LampSnowClump>(FindObjectsSortMode.None);
                Assert.That(clumps.Length, Is.EqualTo(4));
                foreach (var clump in clumps)
                {
                    Assert.That(clump.IsCrumb, Is.False);
                    Assert.That(clump.GetComponent<MeshRenderer>().shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                }
                while (System.Array.Exists(clumps, c => c.transform.parent != null)) yield return null;
                var driftOrigins = System.Array.ConvertAll(clumps, c => c.transform.position);
                float driftDeadline = Time.fixedTime + .42f;
                while (Time.fixedTime < driftDeadline) yield return null;
                for (int i = 0; i < clumps.Length; i++)
                {
                    Vector3 drift = Vector3.ProjectOnPlane(clumps[i].transform.position - driftOrigins[i], Vector3.up);
                    Assert.That(Vector3.Dot(drift.normalized, new Vector3(15f, 0f, 2.5f).normalized), Is.GreaterThan(.995f));
                    Assert.That(drift.magnitude, Is.LessThan(.25f), "Chunks should fall almost vertically beside the shade.");
                }
                float scatterDeadline = Time.fixedTime + 145 * Time.fixedDeltaTime;
                while (Time.fixedTime < scatterDeadline && !System.Array.Exists(
                    Object.FindObjectsByType<LampSnowClump>(FindObjectsSortMode.None), c => c.IsCrumb))
                    yield return null;
                var crumbs = System.Array.FindAll(Object.FindObjectsByType<LampSnowClump>(
                    FindObjectsSortMode.None), c => c.IsCrumb);
                Assert.That(crumbs.Length, Is.GreaterThanOrEqualTo(4));
                foreach (var crumb in crumbs)
                {
                    Assert.That(crumb.transform.position.y, Is.InRange(999.24f, 999.55f));
                    Assert.That(crumb.GetComponent<MeshRenderer>().shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                }
                var initialScale = crumbs[0].transform.localScale;
                float restDeadline = Time.fixedTime + 3.5f;
                while (Time.fixedTime < restDeadline) yield return null;
                Assert.That(Object.FindObjectsByType<LampSnowClump>(FindObjectsSortMode.None).Length, Is.EqualTo(16));
                Assert.That(crumbs[0].transform.localScale, Is.EqualTo(initialScale));
                float meltDeadline = Time.fixedTime + 2.5f;
                while (Time.fixedTime < meltDeadline) yield return null;
                Assert.That(Object.FindObjectsByType<LampSnowClump>(FindObjectsSortMode.None), Is.Empty);
            }
            finally
            {
                Object.Destroy(ground.gameObject);
                Object.Destroy(lamp); Object.Destroy(car); Object.Destroy(mesh); Object.Destroy(capMesh); Object.Destroy(weather);
            }
            yield return new ExitPlayMode();
        }
    }
}
