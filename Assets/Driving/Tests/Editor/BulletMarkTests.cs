using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Kind = Driving.BulletSurface.Kind;
using BlendMode = UnityEngine.Rendering.BlendMode;

namespace Driving.Tests
{
    public class BulletMarkTests
    {
        BulletMarks marks;
        GameObject target;
        RaycastHit hit;

        [SetUp]
        public void Setup()
        {
            marks = new BulletMarks();
            target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            target.transform.position = new Vector3(30, 80, 90);
            Physics.SyncTransforms();
            Assert.IsTrue(target.GetComponent<Collider>().Raycast(
                new Ray(target.transform.position + Vector3.back, Vector3.forward), out hit, 2));
        }

        [TearDown]
        public void Cleanup()
        {
            marks.Dispose();
            Object.DestroyImmediate(target);
        }

        [TestCase("Glass_Windshield", Kind.Glass)]
        [TestCase("Steel", Kind.Metal)]
        [TestCase("Pole", Kind.Metal)]
        [TestCase("Столб", Kind.Metal)]
        [TestCase("Wall", Kind.Solid)]
        public void StaysOnMovingSurface(string name, Kind expected)
        {
            target.name = name;
            marks.Place(hit, Vector3.forward);
            Assert.AreEqual(expected == Kind.Metal, GameObject.Find("Искры пули") != null);
            Assert.AreEqual(expected == Kind.Metal, GameObject.Find("Попадание в металл") != null);
            var mark = GameObject.Find("След пули");
            Assert.IsNull(mark.GetComponent<Collider>());
            var renderer = mark.GetComponent<Renderer>();
            Assert.IsFalse(ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader));
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            Assert.AreEqual((float)expected, properties.GetFloat("_Kind"));
            target.transform.position += Vector3.right;
            marks.Update();
            Assert.Less(Vector3.Distance(mark.transform.position, hit.point + Vector3.right), .005f);
            target.GetComponent<Renderer>().enabled = false;
            marks.Update();
            Assert.IsFalse(renderer.enabled);
        }

        [Test]
        public void StreetLampHitFollowsTheImportedShaftAndPlaysMetalEffects()
        {
            var post = new GameObject("Street light");
            try
            {
                post.transform.position = target.transform.position + Vector3.right * 5f;
                var lamp = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/StreetLamp/street_lamp_3d_model.fbx");
                var visual = Object.Instantiate(lamp, post.transform, false);
                visual.name = "Imported lamp visual";
                visual.transform.localScale = Vector3.one * 6.8033223f;
                visual.transform.localPosition = new Vector3(.7885591f, 0, -.004242942f);
                visual.transform.localRotation = Quaternion.Euler(0, 180.188f, 0);
                PracticeLotLighting.EnsureSolidShaft(post.transform);
                post.AddComponent<StreetLampImpact>().Configure(null, null);
                Physics.SyncTransforms();
                var ray = new Ray(post.transform.position + Vector3.up * 1.3f - Vector3.forward, Vector3.forward);
                var contact = new BulletTrace().Sweep(ray, 2f, target.transform).First();
                Assert.IsTrue(contact.part && contact.part.transform.IsChildOf(visual.transform));
                var point = marks.Place(contact.hit, ray.direction, out var kind, 0f, contact.part);
                Assert.AreEqual(Kind.Metal, kind);
                var mark = GameObject.Find("След пули");
                Assert.Positive(mark.GetComponent<MeshFilter>().sharedMesh.vertexCount);
                Assert.Less(Vector3.Distance(mark.transform.position, point), .001f);
                Assert.Positive(GameObject.Find("Искры пули").GetComponent<ParticleSystem>().particleCount);
                var audio = GameObject.Find("Попадание в металл").GetComponent<AudioSource>();
                Assert.IsTrue(audio.clip);
                Assert.AreEqual(point, audio.transform.position);
            }
            finally { Object.DestroyImmediate(post); }
        }

        [Test]
        public void SnowSpraysBothSidesWithoutLeavingADecal()
        {
            target.name = "Снег";
            marks.Place(hit, (Vector3.right * 5 + Vector3.forward).normalized);
            Assert.IsNull(GameObject.Find("След пули"));
            var spray = GameObject.Find("Снег от пули").GetComponent<ParticleSystem>();
            var grains = new ParticleSystem.Particle[spray.particleCount];
            spray.GetParticles(grains);
            Assert.IsTrue(grains.Any(p => p.velocity.y > .3f));
            Assert.IsTrue(grains.Any(p => p.velocity.y < -.3f));
            Assert.IsTrue(grains.All(p => p.velocity.z < 0));
        }

        [TestCase(0f, 1f, 1f)]
        [TestCase(45f, 1.15f, 1.3f)]
        [TestCase(75f, 1.5f, 1.7f)]
        [TestCase(89f, 1.8f, 1.9f)]
        public void MetalScarFollowsShotAcrossRotatingPanel(float angle, float min, float max)
        {
            target.AddComponent<BulletSurface>().surface = Kind.Metal;
            var along = new Vector3(-3, 4, 0).normalized;
            var direction = Vector3.RotateTowards(-hit.normal, along, angle * Mathf.Deg2Rad, 0);
            marks.Place(hit, direction);
            var mark = GameObject.Find("След пули").transform;
            Assert.That(mark.localScale.x / mark.localScale.y, Is.InRange(min, max));
            Assert.Less(Vector3.Distance(mark.position, hit.point), .005f);
            target.transform.rotation = Quaternion.Euler(13, 69, -25);
            marks.Update();
            Assert.Greater(Vector3.Dot(-mark.forward, target.transform.rotation * hit.normal), .999f);
            if (angle > 0) Assert.Greater(Vector3.Dot(mark.right, target.transform.rotation * along), .999f);
        }

        [Test]
        public void GrazingMarkEndsAtPanelEdgeEvenWithAnotherPanelBesideIt()
        {
            target.AddComponent<BulletSurface>().surface = Kind.Metal;
            var adjacent = GameObject.CreatePrimitive(PrimitiveType.Cube);
            adjacent.transform.SetParent(target.transform, false);
            adjacent.transform.localPosition = Vector3.right;
            Physics.SyncTransforms();
            var point = target.transform.TransformPoint(new Vector3(.48f, 0, -.5f));
            var direction = new Vector3(1, 0, .1f).normalized;
            Assert.IsTrue(target.GetComponent<Collider>().Raycast(new Ray(point - direction, direction), out hit, 2));
            marks.Place(hit, direction);
            var filter = GameObject.Find("След пули").GetComponent<MeshFilter>();
            Assert.Greater(filter.sharedMesh.vertexCount, 2);
            float end = float.MinValue;
            foreach (var vertex in filter.sharedMesh.vertices)
            {
                var local = target.transform.InverseTransformPoint(filter.transform.TransformPoint(vertex));
                Assert.That(local.x, Is.InRange(-.5001f, .5001f));
                end = Mathf.Max(end, local.x);
            }
            Assert.That(end, Is.EqualTo(.5f).Within(.0001f));
        }

        [Test]
        public void SprayChecksCurrentPanelTrianglesAfterMotionAndDents()
        {
            target.AddComponent<Rigidbody>().isKinematic = true;
            var filter = target.GetComponent<MeshFilter>();
            var mesh = Object.Instantiate(filter.sharedMesh);
            filter.sharedMesh = mesh;
            var spray = new BloodSurfaces();
            var transform = target.transform;
            try
            {
                transform.localScale = new Vector3(.65f, .8f, .25f);
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass > 0)
                    {
                        transform.rotation = Quaternion.Euler(10, 35, 18);
                        var points = mesh.vertices;
                        for (int i = 0; i < points.Length; i++)
                            if (points[i].z < 0f) points[i].z += .24f;
                        mesh.vertices = points;
                        mesh.RecalculateBounds();
                    }
                    Physics.SyncTransforms();
                    spray.Prepare(new Bounds(transform.position, Vector3.one * 3f));
                    for (int i = -5; i <= 5; i++)
                    {
                        var ray = new Ray(transform.TransformPoint(new Vector3(i * .11f, .17f, -1)), transform.forward);
                        float distance = .5f;
                        bool expected = MeshPick.Closer(mesh, transform, ray, ref distance, out var normal, out int slot);
                        bool actual = spray.First(ray.origin, ray.direction * .5f, out var contact, out var part, out int found);
                        Assert.AreEqual(expected, actual);
                        if (!expected) continue;
                        Assert.AreSame(target.GetComponent<MeshRenderer>(), part);
                        Assert.AreEqual(slot, found);
                        Assert.AreEqual(distance, contact.distance, .00001f);
                        Assert.Greater(Vector3.Dot(contact.normal, normal), .999f);
                        Assert.IsFalse(spray.First(ray.origin, ray.direction * (distance - .002f), out _, out _, out _));
                    }
                }
            }
            finally
            {
                spray.Dispose();
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void GpuOnlyPanelUsesItsOwnTrianglesAndClearsProjectionOnReuse()
        {
            var filter = target.GetComponent<MeshFilter>();
            var mesh = Object.Instantiate(filter.sharedMesh);
            try
            {
                mesh.UploadMeshData(true);
                filter.sharedMesh = mesh;
                target.AddComponent<BulletSurface>().surface = Kind.Metal;
                marks.Place(hit, Vector3.forward);
                var mark = GameObject.Find("След пули");
                Assert.AreSame(mesh, mark.GetComponent<MeshFilter>().sharedMesh);
                var block = new MaterialPropertyBlock();
                mark.GetComponent<Renderer>().GetPropertyBlock(block);
                Assert.AreEqual(1f, block.GetFloat("_ProjectPanel"));
                target.GetComponent<BulletSurface>().surface = Kind.Solid;
                for (int i = 0; i < BulletMarks.Capacity; i++) marks.Place(hit, Vector3.forward);
                mark.GetComponent<Renderer>().GetPropertyBlock(block);
                Assert.Zero(block.GetFloat("_ProjectPanel"));
                Assert.AreNotSame(mesh, mark.GetComponent<MeshFilter>().sharedMesh);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WindowShotReachesSeatedDriverAndSprayCanReturnToGlass(bool patrol)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = Object.Instantiate(prefab, new Vector3(300, 100, 500), Quaternion.identity);
            var trace = new BulletTrace();
            var spray = new BloodSurfaces();
            var state = Random.state;
            try
            {
                Random.InitState(42);
                var visual = TrafficOccupant.Seat(car.transform, patrol);
                Physics.SyncTransforms();
                var vehicle = car.GetComponent<VehicleController>();
                var driver = vehicle.DriverTarget;
                Assert.IsNotNull(driver);
                var head = driver.HeadBone.position + Vector3.up * .065f;
                var ray = new Ray(head - Vector3.right * 2f, Vector3.right);
                var aim = trace.Sweep(ray, 1.65f, target.transform, peopleOnly: true, aimedCar: vehicle).Single().hit.point;
                var contacts = trace.Sweep(ray, 4f, target.transform);
                Assert.AreEqual("Glass_FL_Main", contacts[0].part.name);
                var body = contacts[1];
                Assert.AreSame(driver, body.person);
                Assert.Less(Vector3.Distance(body.hit.point, aim), .001f);
                var delta = -ray.direction;
                spray.Prepare(new Bounds(head, Vector3.one * 3f));
                Assert.IsTrue(spray.First(aim, delta, out var stain, out var pane, out var slot));
                Assert.AreSame(contacts[0].part, pane);
                spray.Add(pane, slot, stain.point, stain.normal, Vector3.down, .01f, .01f, 1f);
                Assert.AreEqual(1, spray.Count);

                var arm = driver.Rig.GetBoneTransform(HumanBodyBones.LeftLowerArm).position;
                ShotReaction.Hit(driver, driver.Rig, null, arm, ray.direction, true);
                Assert.AreEqual(.8f, driver.Health, .001f);
                ShotReaction.Hit(driver, driver.Rig, null, arm, ray.direction, false);
                Assert.AreEqual(.8f, driver.Health, .001f);
                ShotReaction.Hit(driver, driver.Rig, null, body.hit.point, ray.direction, true);
                Assert.IsTrue(vehicle.DriverDown);
                var ai = car.AddComponent<TrafficDriver>();
                ai.vehicle = vehicle;
                vehicle.SetInput(1f, 0f, false);
                ai.DriveStep();
                Assert.IsTrue(vehicle.HandbrakeApplied);
                Assert.AreEqual(0, driver.Health);
                Assert.IsEmpty(visual.GetComponentsInChildren<Collider>());
                visual.SetActive(false);
                Assert.IsFalse(trace.Sweep(ray, 4f, target.transform).Any(c => c.person));
            }
            finally
            {
                Random.state = state;
                spray.Dispose();
                trace.Dispose();
                Object.DestroyImmediate(car);
            }
        }

        [TestCase("VAZ2107/VAZ2107 Parked", "Glass_FL_Main", "Glass_FR_Main")]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke", "Glass_SideFront_L", "Glass_SideFront_R")]
        public void BulletCrossesBothSideWindowsWithinOneCar(string model, string entry, string exit)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/" + model + ".prefab");
            var car = Object.Instantiate(prefab, new Vector3(300, 100, 500), Quaternion.identity);
            try
            {
                Physics.SyncTransforms();
                var pane = car.GetComponentsInChildren<MeshRenderer>().First(r => r.name == entry);
                var ray = new Ray(pane.bounds.center - Vector3.right * 2f, Vector3.right);
                var trace = new BulletTrace();
                var contacts = trace.Sweep(ray, 5f, target.transform);
                Assert.AreEqual(2, contacts.Count);
                Assert.AreEqual(entry, contacts[0].part.name);
                Assert.AreEqual(exit, contacts[1].part.name);
                foreach (var contact in contacts)
                {
                    marks.Place(contact.hit, ray.direction, out var kind, 0, contact.part);
                    Assert.AreEqual(Kind.Glass, kind);
                }
                var inside = new Ray(ray.GetPoint(2.5f), ray.direction);
                contacts = trace.Sweep(inside, 2.5f, target.transform);
                Assert.AreEqual(exit, contacts.Single().part.name);
            }
            finally { Object.DestroyImmediate(car); }
        }

        [TestCase("VAZ2107/VAZ2107 Parked", "Glass_FL_Main")]
        [TestCase("VAZ2109/VAZ2109 Parked", "Glass_FL_Main")]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke", "Glass_SideFront_L")]
        public void BulletDamageIsLocalToEachPaneAndRepairClearsHoles(string model, string entry)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/" + model + ".prefab");
            var car = Object.Instantiate(prefab, new Vector3(300, 100, 500), Quaternion.identity);
            try
            {
                Physics.SyncTransforms();
                var damage = car.GetComponent<VehicleDamage>();
                var pane = car.GetComponentsInChildren<MeshRenderer>().First(r => r.name == entry);
                var ray = new Ray(pane.bounds.center - Vector3.right * 2f, Vector3.right);
                var trace = new BulletTrace();
                var contacts = trace.Sweep(ray, 5f, target.transform);
                var near = contacts.First();
                var far = contacts.Last();
                Assert.AreSame(pane, near.part);
                Assert.AreNotSame(pane, far.part);
                void Hit(BulletTrace.Contact c)
                {
                    marks.Place(c.hit, ray.direction, out var kind, 0, c.part);
                    Assert.AreEqual(Kind.Glass, kind);
                }
                int VisibleHoles() => Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                    .Count(r => r.name == "След пули" && r.enabled);

                Assert.AreEqual(5, damage.temperedShatterHits);
                Hit(far);
                for (int i = 1; i < damage.temperedShatterHits; i++) Hit(near);
                Assert.Zero(damage.BrokenGlassCount);
                Assert.AreEqual(damage.temperedShatterHits, VisibleHoles());
                Hit(near);
                Assert.IsTrue(damage.IsGlassBroken(pane));
                Assert.AreEqual(1, damage.BrokenGlassCount);
                Assert.AreEqual(1, VisibleHoles());
                Assert.AreSame(far.part, trace.Sweep(ray, 5f, target.transform).First().part);

                damage.Restore();
                marks.Update();
                Assert.Zero(VisibleHoles());
                Assert.IsTrue(pane.enabled);
                for (int i = 1; i < damage.temperedShatterHits; i++) Hit(far);
                Assert.Zero(damage.BrokenGlassCount);
                Hit(far);
                Assert.IsTrue(damage.IsGlassBroken(far.part));
            }
            finally { Object.DestroyImmediate(car); }
        }

        [TestCase("Glass_FL_Main", Kind.Glass)]
        [TestCase("Door_FL", Kind.Metal)]
        public void PicksActualVehiclePartBehindChassisCollider(string name, Kind kind)
        {
            Object.DestroyImmediate(target);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            target = Object.Instantiate(prefab, new Vector3(140, 80, 90), Quaternion.identity);
            Physics.SyncTransforms();
            var part = target.GetComponentsInChildren<MeshRenderer>().First(r => r.name == name);
            var ray = new Ray(part.bounds.center - Vector3.right * 2, Vector3.right);
            Assert.IsTrue(Physics.Raycast(ray, out hit, 3, ~0, QueryTriggerInteraction.Ignore));
            var point = marks.Place(hit, ray.direction);
            Assert.AreEqual(kind == Kind.Metal, GameObject.Find("Искры пули") != null);
            var renderer = GameObject.Find("След пули").GetComponent<Renderer>();
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            Assert.AreEqual((float)kind, properties.GetFloat("_Kind"));
            Assert.Greater(renderer.GetComponent<MeshFilter>().sharedMesh.vertexCount, 2);
            Assert.Less(part.bounds.SqrDistance(point), .001f);
        }

        [Test]
        public void MetalHitsVaryWithoutConsecutiveRepeatsAtTheImpactPoint()
        {
            var clips = Resources.LoadAll<AudioClip>("BulletMetal");
            Assert.AreEqual(6, clips.Length);
            var played = new System.Collections.Generic.HashSet<AudioClip>();
            AudioClip previous = null;
            Assert.IsTrue(clips.All(c => c.channels == 1 && c.length > .25f && c.length < .7f));
            target.AddComponent<BulletSurface>().surface = Kind.Metal;
            for (int i = 0; i < clips.Length * 3; i++)
            {
                target.transform.position += Vector3.right;
                Physics.SyncTransforms();
                Assert.IsTrue(target.GetComponent<Collider>().Raycast(
                    new Ray(target.transform.position + Vector3.back, Vector3.forward), out hit, 2));
                marks.Place(hit, Vector3.forward);
                var voice = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
                    .Single(v => v.name == "Попадание в металл" && v.transform.position == hit.point);
                Assert.Contains(voice.clip, clips);
                Assert.AreNotSame(previous, voice.clip);
                if (i % clips.Length == 0) played.Clear();
                Assert.IsTrue(played.Add(voice.clip), "Each take should play once per cycle");
                previous = voice.clip;
                Assert.AreEqual(1f, voice.spatialBlend);
                Assert.AreEqual(AudioRolloffMode.Linear, voice.rolloffMode);
                float farGain = voice.volume * Mathf.InverseLerp(voice.maxDistance, voice.minDistance, 45f);
                Assert.Greater(farGain, .35f, "Metal hit at maximum walking zoom");
                Assert.Less(voice.priority, 128);
                Assert.AreEqual("Combat", voice.outputAudioMixerGroup.name);
            }
        }

        [Test]
        public void SparksLeaveMetalAndExpireWithoutContinuousEmission()
        {
            target.AddComponent<BulletSurface>().surface = Kind.Metal;
            marks.Place(hit, Vector3.forward);
            var sparks = GameObject.Find("Искры пули").GetComponent<ParticleSystem>();
            var particles = new ParticleSystem.Particle[64];
            int count = sparks.GetParticles(particles);
            Assert.Greater(count, 1);
            for (int i = 0; i < count; i++)
            {
                Assert.Less(Vector3.Distance(hit.point, particles[i].position), .03f);
                Assert.Greater(Vector3.Dot(hit.normal, particles[i].velocity), 0f);
            }
            sparks.Simulate(.3f, true, false);
            Assert.Zero(sparks.particleCount);
        }

        [Test]
        public void DelayedDripsVaryAndLandAfterLeavingTheMovingWound()
        {
            var floor = new GameObject("Drip floor");
            var blood = new GameObject("Drips").AddComponent<BoxingBlood>();
            var panel = new Mesh();
            Mesh mark = null;
            var state = Random.state;
            bool show = FightSettings.ShowBlood;
            try
            {
                FightSettings.ShowBlood = true;
                floor.transform.position = Vector3.up * 99.5f;
                floor.AddComponent<BoxCollider>().size = new Vector3(40, 1, 40);
                Physics.SyncTransforms();
                panel.vertices = new[] { new Vector3(-1,-1,0), Vector3.up, new Vector3(1,-1,0) };
                panel.triangles = new[] { 0,1,2 };
                var projection = new BulletMarkProjection();
                var indices = new System.Collections.Generic.List<int>();
                mark = projection.Project(panel, Matrix4x4.identity, null, indices);
                var intervals = new System.Collections.Generic.HashSet<int>();
                var pose = panel.vertices.ToList();
                for (int seed = 1; seed <= 4; seed++)
                {
                    var flow = projection.BeginRunoff(panel, panel, indices, seed);
                    int previous = 0, count = 0;
                    for (int tick = 1; tick <= 240; tick++)
                    {
                        var world = Matrix4x4.Translate(new Vector3(tick * .05f, 101, 0));
                        flow.Advance(pose, world, 1f/12, blood);
                        if (blood.Airborne == 0) continue;
                        Assert.AreEqual(1, blood.Airborne);
                        Assert.That(tick - previous, Is.InRange(8, 16));
                        intervals.Add(tick - previous);
                        previous = tick;
                        count++;
                        blood.Advance(1f);
                        Assert.Zero(blood.Airborne);
                        var points = blood.GetComponent<MeshFilter>().sharedMesh.vertices;
                        float x = points.Skip(points.Length - 4).Average(v => v.x);
                        Assert.That(x, Is.EqualTo(tick * .05f).Within(.2f));
                    }
                    Assert.Greater(count, 14);
                    Assert.Greater(previous, 224);
                }
                Assert.Greater(intervals.Count, 1);
            }
            finally
            {
                Random.state = state;
                FightSettings.ShowBlood = show;
                Object.DestroyImmediate(blood.gameObject);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(mark);
                Object.DestroyImmediate(panel);
            }
        }

        [Test]
        public void RunoffCrossesSeamTurnsWithGravityAndDriesOnFabric()
        {
            var panel = new Mesh();
            Mesh mark = null;
            try
            {
                // Duplicate the diagonal vertices as on a UV seam.
                var a = new Vector3(-.5f,-.52f,0);
                var b = new Vector3(.5f,.48f,0);
                panel.vertices = new[] { a, new Vector3(-.5f,.48f,0), b, a, b, new Vector3(.5f,-.52f,0) };
                panel.triangles = new[] { 0,1,2,3,4,5 };
                var projection = new BulletMarkProjection();
                var indices = new System.Collections.Generic.List<int>();
                mark = projection.Project(panel, Matrix4x4.identity, null, indices);
                var flow = projection.BeginRunoff(panel, panel, indices, 1);
                projection.ReadPose(panel);
                void Step(float seconds, float degrees)
                {
                    var world = Matrix4x4.Rotate(Quaternion.Euler(0,0,degrees));
                    projection.Follow(mark, indices, Matrix4x4.identity, flow, world, seconds);
                }
                Step(2, 0);
                var first = mark.vertices.Skip(indices.Count).ToArray();
                Assert.That(Vector3.Distance(first[0], first[1]), Is.InRange(.0078f, .0234f));
                Assert.Less(first.Min(v => v.y), -.035f);
                Step(2, 90);
                CollectionAssert.AreEqual(first, mark.vertices.Skip(indices.Count).Take(first.Length));
                Assert.Less(mark.vertices.Skip(indices.Count + first.Length).Min(v => v.x), -.02f);
                Step(6, 90);
                int atTenSeconds = mark.vertexCount;
                Step(1, 90);
                Assert.Greater(mark.vertexCount, atTenSeconds);
                Step(5, 90);
                var dry = mark.vertices;
                Step(2, 0);
                CollectionAssert.AreEqual(dry, mark.vertices);
                panel.vertices = panel.vertices.Select(v => v + Vector3.forward).ToArray();
                projection.ReadPose(panel);
                Step(.1f, 0);
                Assert.IsTrue(mark.vertices.All(v => Mathf.Abs(v.z - 1) < .001f));
                Assert.IsFalse(ShaderUtil.ShaderHasError(Resources.Load<Shader>("BulletMark")));
            }
            finally
            {
                Object.DestroyImmediate(mark);
                Object.DestroyImmediate(panel);
            }
        }

        [Test]
        public void CharacterControllerReceivesRedMark()
        {
            target.AddComponent<WalkingPlayer>();
            marks.Place(hit, Vector3.forward);
            var properties = new MaterialPropertyBlock();
            GameObject.Find("След пули").GetComponent<Renderer>().GetPropertyBlock(properties);
            Assert.AreEqual((float)Kind.Person, properties.GetFloat("_Kind"));
        }

        [Test]
        public void OverrideWinsAndPoolReusesOldestMark()
        {
            target.name = "Glass";
            var setting = target.AddComponent<BulletSurface>();
            marks.Place(hit, Vector3.forward);
            var first = GameObject.Find("След пули");
            for (int i = 1; i < BulletMarks.Capacity; i++) marks.Place(hit, Vector3.forward);
            setting.surface = Kind.Person;
            marks.Place(hit, Vector3.forward);
            var properties = new MaterialPropertyBlock();
            var renderer = first.GetComponent<Renderer>();
            renderer.GetPropertyBlock(properties);
            Assert.AreEqual((float)Kind.Person, properties.GetFloat("_Kind"));
            Assert.AreEqual((int)BlendMode.DstColor, renderer.sharedMaterial.GetInt("_SrcBlend"));
            setting.surface = Kind.Solid;
            for (int i = 0; i < BulletMarks.Capacity; i++) marks.Place(hit, Vector3.forward);
            Assert.AreEqual((int)BlendMode.SrcAlpha, renderer.sharedMaterial.GetInt("_SrcBlend"));
        }
    }

    public class BulletMarkSnowTests
    {
        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator SnowpackThrowsPowderAndClodsWithoutCuttingAChannel()
        {
            yield return new UnityEngine.TestTools.EnterPlayMode();
            var marks = new BulletMarks();
            var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var root = new GameObject("Snowpack");
            var weather = new GameObject("Weather");
            try
            {
                weather.AddComponent<WorldAtmosphere>().snow = weather.AddComponent<ParticleSystem>();
                var snow = root.AddComponent<DeformableSnow>();
                snow.SetSnowHeight(.3f);
                target.transform.position = Vector3.down * .5f;
                Physics.SyncTransforms();
                Assert.IsTrue(target.GetComponent<Collider>().Raycast(
                    new Ray(Vector3.up, Vector3.down), out var ground, 2f));
                var point = marks.Place(ground, (Vector3.right * 5 + Vector3.down).normalized);
                Assert.AreEqual(.3f, point.y, .005f);
                Assert.AreEqual(.3f, snow.SnowSurfaceY(Vector2.zero), .001f);
                Assert.AreEqual(.3f, snow.SnowSurfaceY(new Vector2(.18f, 0f)), .001f);
                Assert.AreEqual(.3f, snow.SnowSurfaceY(new Vector2(.18f, .09f)), .001f);
                Assert.AreEqual(.3f, snow.SnowSurfaceY(new Vector2(-.2f, 0f)), .001f);
                Assert.IsNull(GameObject.Find("След пули"));
                Assert.Positive(root.transform.Find("Vehicle snow powder").GetComponent<ParticleSystem>().particleCount);
                Assert.Positive(root.transform.Find("Bumper snow clods").GetComponent<ParticleSystem>().particleCount);
            }
            finally
            {
                marks.Dispose();
                Object.Destroy(target);
                Object.Destroy(root);
                Object.Destroy(weather);
            }
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }
    }
}
