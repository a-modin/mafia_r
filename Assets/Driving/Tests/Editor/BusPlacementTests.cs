using System.Collections;
using System.Linq;
using System.Reflection;
using Driving.Streets;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class BusPlacementTests
    {
        static object Call(object target, string name, params object[] args) =>
            target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);


        const string BackupActive = "Driving.BusPlacementTests.BackupActive";
        const string BackupHadValue = "Driving.BusPlacementTests.BackupHadValue";
        const string BackupValue = "Driving.BusPlacementTests.BackupValue";

        [UnityTearDown]
        public IEnumerator RestoreSavedYardAfterPlayMode()
        {
            if (EditorApplication.isPlaying) yield return new ExitPlayMode();
            if (!SessionState.GetBool(BackupActive, false)) yield break;
            if (SessionState.GetBool(BackupHadValue, false))
                PlayerPrefs.SetString(TestYard.Key, SessionState.GetString(BackupValue, ""));
            else PlayerPrefs.DeleteKey(TestYard.Key);
            PlayerPrefs.Save();
            SessionState.EraseBool(BackupActive);
            SessionState.EraseBool(BackupHadValue);
            SessionState.EraseString(BackupValue);
        }

        [Test]
        public void BellowsSkipRigidAndHiddenMotionAndCatchUpBeforeEnteringView()
        {
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/Ikarus/Ikarus 280.prefab"));
            var camera = new GameObject("Joint test camera").AddComponent<TopDownCamera>();
            Mesh fabric = null;
            try
            {
                var joint = instance.GetComponentInChildren<BusBellows>();
                Call(joint, "Awake");
                fabric = joint.GetComponent<MeshFilter>().sharedMesh;
                instance.transform.position += Vector3.right * 8;
                Assert.IsFalse(joint.RefreshShape(null));
                camera.transform.SetPositionAndRotation(joint.transform.position + Vector3.up * 20 + Vector3.right * 200,
                    Quaternion.Euler(90, 0, 0));
                joint.rear.localRotation *= Quaternion.Euler(0, 20, 0);
                Assert.IsFalse(joint.RefreshShape(camera));
                camera.transform.position = joint.transform.position + Vector3.up * 20;
                Assert.IsTrue(joint.RefreshShape(camera));
                Assert.IsFalse(joint.RefreshShape(camera));
            }
            finally
            {
                if (fabric) Object.DestroyImmediate(fabric);
                Object.DestroyImmediate(instance);
                Object.DestroyImmediate(camera.gameObject);
            }
        }

        [Test]
        public void BellowsHaveOpposingPassengerFacesAndARoundedRoofHoop()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Ikarus/Ikarus 280.prefab");
            var instance = Object.Instantiate(source);
            Mesh mesh = null;
            try
            {
                var bellows = instance.GetComponentInChildren<BusBellows>();
                Call(bellows, "Awake");
                mesh = bellows.GetComponent<MeshFilter>().sharedMesh;
                var points = mesh.vertices;
                var hoop = mesh.GetTriangles(1).Select(i => points[i]).ToArray();
                Assert.That(hoop.Max(v => v.y), Is.EqualTo(2.156f).Within(.001f));
                Assert.GreaterOrEqual(hoop.Where(v => v.x > 1.03f && v.y > 2.02f)
                    .Select(v => v.y).Distinct().Count(), 5);
                bellows.rear.localRotation = Quaternion.Euler(3, 42, 0);
                Call(bellows, "LateUpdate");
                points = mesh.vertices;
                var normals = mesh.normals;
                int skin = 2 * BusBellows.HalfPanels * 8 * 4;
                for (int i = 0; i < skin; i++)
                {
                    Assert.AreEqual(points[i], points[i+skin]);
                    Assert.Less(Vector3.Dot(normals[i], normals[i+skin]), -.99f);
                }
            }
            finally
            {
                if (mesh) Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void BellowsSnowConnectsBothRoofsAndFollowsTheSameWear()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Ikarus/Ikarus 280.prefab");
            var instance = Object.Instantiate(prefab);
            Mesh fabric = null;
            try
            {
                var joint = instance.GetComponentInChildren<BusBellows>();
                Call(joint, "Awake");
                fabric = joint.GetComponent<MeshFilter>().sharedMesh;
                var cover = instance.GetComponent<VehicleSnowCover>();
                var roof = instance.transform.Find("Body/Снег · Body").GetComponent<MeshRenderer>();
                var snow = joint.transform.Find("Снег · Bellows").GetComponent<MeshRenderer>();
                Assert.AreSame(roof.sharedMaterial, snow.sharedMaterial);
                var mesh = snow.GetComponent<MeshFilter>().sharedMesh;
                var straight = mesh.vertices;
                // A bump or a gentle turn should not disturb the drift.
                joint.Shape(Vector3.zero, Quaternion.Euler(10, -6, 4));
                joint.Shape(Vector3.zero, Quaternion.identity);
                CollectionAssert.AreEqual(straight, mesh.vertices);
                joint.Shape(Vector3.zero, Quaternion.Euler(0, -7.1f, 0));
                joint.Shape(Vector3.zero, Quaternion.identity);
                var folded = mesh.vertices;
                // Inspect the centreline at every rib and every valley on both halves.
                // Identify a sample by its undeformed coordinates. A twisted
                // triangle can move that material point off the centreline.
                float Height(float z)
                {
                    int index = System.Array.FindIndex(straight, v => Mathf.Abs(v.x) < .001f && Mathf.Abs(v.z-z) < .001f);
                    Assert.GreaterOrEqual(index, 0, $"Missing snow sample at {z}");
                    return folded[index].y;
                }
                float pitch = (BusBellows.HalfGap - BusBellows.FrameHalfWidth) / BusBellows.FoldsPerHalf;
                foreach (int side in new[] { -1, 1 })
                for (int rib = 0; rib < BusBellows.FoldsPerHalf; rib++)
                {
                    float centre = side * (BusBellows.FrameHalfWidth + pitch * (rib + .5f));
                    float trough = Height(centre - side * .25f * pitch);
                    Assert.Greater(Height(centre), trough + .065f);
                    if (rib == 0) continue;
                    float pocket = Height(centre - side * .5f * pitch);
                    Assert.That(pocket, Is.InRange(trough + .008f, Height(centre) - .04f));
                }
                var mask = new MaterialPropertyBlock();
                foreach (float yaw in new[] { -ArticulatedBus.MaxFold, ArticulatedBus.MaxFold })
                {
                    var offset = new Vector3(.012f,-.008f,.009f);
                    var bend = Quaternion.Euler(4,yaw,-2);
                    joint.Shape(offset, bend);
                    var turned = mesh.vertices;
                    for (int i=0; i<straight.Length; i++)
                    {
                        var p = straight[i];
                        if (Mathf.Abs(p.z) < BusBellows.HalfGap) continue;
                        var expected = p.z < 0 ? offset + bend*p : p;
                        Assert.Less(Vector3.Distance(expected,turned[i]),.0001f);
                    }
                }
                cover.SetInitialPercent(35);
                joint.Shape(Vector3.zero, Quaternion.identity);
                Assert.IsTrue(snow.enabled);
                Assert.That(mesh.bounds.max.y, Is.InRange(2.156f, 2.19f));
                snow.GetPropertyBlock(mask);
                float loss = mask.GetFloat("_SnowLost");
                Assert.Greater(loss, 0);
                roof.GetPropertyBlock(mask);
                Assert.AreEqual(mask.GetFloat("_SnowLost"), loss);
                cover.SetInitialPercent(0);
                Call(joint, "LateUpdate");
                Assert.IsFalse(snow.enabled);
                cover.SetInitialPercent(100);
                Call(joint, "LateUpdate");
                Assert.IsTrue(snow.enabled);
                Assert.Greater(mesh.bounds.max.y, 2.26f);
                joint.Shape(Vector3.zero, Quaternion.identity);
                CollectionAssert.AreEqual(straight, mesh.vertices);
            }
            finally
            {
                if (fabric) Object.DestroyImmediate(fabric);
                Object.DestroyImmediate(instance);
            }
        }

        [TestCase(100)]
        [TestCase(35)]
        public void SnowStripsStayOnTheMovingFabricAfterBendingAndReversing(int percent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Ikarus/Ikarus 280.prefab");
            var source = Object.Instantiate(prefab);
            GameObject copy = null;
            Mesh sourceSkin = null, copySkin = null;
            try
            {
                var original = source.GetComponentInChildren<BusBellows>();
                Call(original, "Awake");
                sourceSkin = original.GetComponent<MeshFilter>().sharedMesh;
                copy = Object.Instantiate(source);
                var joint = copy.GetComponentInChildren<BusBellows>();
                Call(joint, "Awake");
                copySkin = joint.GetComponent<MeshFilter>().sharedMesh;
                var layer = joint.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Снег · Bellows");
                var snow = layer.sharedMesh;
                Assert.AreNotSame(original.transform.Find("Снег · Bellows").GetComponent<MeshFilter>().sharedMesh, snow);
                copy.GetComponent<VehicleSnowCover>().SetInitialPercent(percent);
                joint.Shape(Vector3.zero, Quaternion.identity);
                var fresh = snow.vertices;
                const int stride = BusBellows.SnowColumns + 3;
                // Count gaps between used rows. The straight cap now skips entire folds,
                // so a torn cap can have more faces despite the cuts.
                int Gaps()
                {
                    var indices = snow.triangles;
                    var joined = new bool[snow.vertexCount / stride - 1];
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        int a = indices[i] / stride, b = indices[i+1] / stride, c = indices[i+2] / stride;
                        int end = Mathf.Max(a, Mathf.Max(b, c));
                        for (int j = Mathf.Min(a, Mathf.Min(b, c)); j < end; j++) joined[j] = true;
                    }
                    return joined.Count(connected => !connected);
                }
                Assert.AreEqual(0, Gaps());
                joint.Shape(Vector3.zero, Quaternion.Euler(0, 8, 0));
                joint.Shape(Vector3.zero, Quaternion.identity);
                Assert.AreEqual(2 * BusBellows.HalfPanels, Gaps(), "The strips must separate at each panel");
                var straight = snow.vertices;
                foreach (float yaw in new[] { -ArticulatedBus.MaxFold, 2, ArticulatedBus.MaxFold, 0 })
                {
                    var rotation = Quaternion.Euler(5, yaw, -3);
                    joint.Shape(new Vector3(.012f, .008f, -.009f), rotation);
                    var moved = snow.vertices;
                    foreach (bool rear in new[] { false, true })
                    for (int ring = 1; ring < BusBellows.HalfPanels; ring++)
                    {
                        float along = ring / (float)BusBellows.HalfPanels;
                        float z = rear ? -Mathf.Lerp(BusBellows.FrameHalfWidth, BusBellows.HalfGap, along)
                                       : Mathf.Lerp(BusBellows.HalfGap, BusBellows.FrameHalfWidth, along);
                        int start = System.Array.FindIndex(fresh, v => Mathf.Abs(v.z-z) < .00001f);
                        Assert.GreaterOrEqual(start, 0);
                        var up = Quaternion.Slerp(Quaternion.identity, rotation, (rear ? .5f : 0f) + .5f*along) * Vector3.up;
                        // Compare the centre and both shoulders of every crest and valley
                        // to the very same fraction along the live fabric edge.
                        for (int column = 1; column < stride-1; column += 4)
                        {
                            int k = start + column;
                            float x = straight[k].x;
                            int corner = x > original.Point(rear, ring, 2).x ? 1 :
                                         x < original.Point(rear, ring, 3).x ? 3 : 2;
                            var a = original.Point(rear, ring, corner);
                            var b = original.Point(rear, ring, corner+1);
                            float s = Mathf.InverseLerp(a.x, b.x, x);
                            float height = straight[k].y - Mathf.Lerp(a.y, b.y, s);
                            var edge = Vector3.Lerp(joint.Point(rear, ring, corner), joint.Point(rear, ring, corner+1), s);
                            var expected = edge + up * height;
                            Assert.Less(Vector3.Distance(moved[k], expected), .0002f, $"Rear={rear} ring={ring} yaw={yaw}");
                        }
                    }
                }
            }
            finally
            {
                if (copySkin) Object.DestroyImmediate(copySkin);
                if (sourceSkin) Object.DestroyImmediate(sourceSkin);
                if (copy) Object.DestroyImmediate(copy);
                Object.DestroyImmediate(source);
            }
        }

        [UnityTest]
        public IEnumerator MovingCarStrikesOnlyTheTrailerAndSideGlassFallsOut()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetCars(true);
            arena.SetSnow(0);
            var bus = arena.GetComponentInChildren<ArticulatedBus>();
            bus.SetPose(new Vector3(27,.93f,-13), Quaternion.identity);
            var front = bus.tractor.transform.Find("Body").GetComponent<MeshFilter>();
            var rear = bus.trailer.transform.Find("Body").GetComponent<MeshFilter>();
            var originalFront = front.sharedMesh;
            var originalRear = rear.sharedMesh;
            float started = Time.time;
            while (Time.time - started < .4f) yield return null;
            var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.transform.position = bus.trailer.transform.TransformPoint(-5,.14f,-4.56f);
            obstacle.transform.localScale = new Vector3(3.8f,1.3f,1.65f);
            var rigid = obstacle.AddComponent<Rigidbody>();
            rigid.mass = 1450;
            rigid.useGravity = false;
            rigid.linearVelocity = Vector3.right * 13f;
            started = Time.time;
            while (Time.time - started < .8f) yield return null;
            Assert.AreSame(originalFront,front.sharedMesh);
            Assert.AreNotSame(originalRear,rear.sharedMesh);
            var damage = bus.trailer.GetComponent<IkarusDamage>();
            Assert.AreEqual("Window L2_2",damage.panes.Single(p=>!p.enabled).name);
            Object.Destroy(obstacle);
            bus.GetComponent<VehicleController>().ResetVehicle();
            Assert.AreSame(originalRear,rear.sharedMesh);
            Assert.IsTrue(damage.panes.All(p=>p.enabled));

            // A rigid obstacle ahead of the cab should damage the windscreen and headlights.
            bus.SetPose(new Vector3(27,.93f,-13), Quaternion.identity);
            var barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.transform.position = new Vector3(27,1.35f,-1);
            barrier.transform.localScale = new Vector3(6,2.7f,.5f);
            var driver = arena.GetComponent<VehicleInput>();
            driver.enabled = false;
            bus.GetComponent<VehicleController>().SetInput(0,0,false);
            bus.tractor.linearVelocity = bus.trailer.linearVelocity = Vector3.forward * 13f;
            started = Time.time;
            while (Time.time - started < .55f) yield return null;
            Assert.AreNotSame(originalFront,front.sharedMesh);
            Assert.AreSame(originalRear,rear.sharedMesh);
            var windshields = bus.tractor.GetComponent<IkarusDamage>().panes.Where(p=>p.name.StartsWith("Windshield ")).ToArray();
            Assert.IsFalse(windshields.Any(PaneFracture.Retained), "A crash must not puncture the film");
            var fracture = new MaterialPropertyBlock();
            int cracked = 0;
            foreach (var pane in windshields)
            {
                pane.GetPropertyBlock(fracture, 0);
                if (fracture.GetVector("_FractureState").x == 2) cracked++;
            }
            Assert.AreEqual(2, cracked);
            Assert.IsTrue(bus.GetComponent<IkarusEquipment>().headlamps.All(l=>!l.enabled));
            Object.Destroy(barrier);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator BusWipersSweepBothPanesAndStopWithoutPower()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetCars(true);
            var bus = arena.GetComponentInChildren<ArticulatedBus>();
            var controls = bus.GetComponent<VehicleInteractions>();
            controls.enabled = false;
            var car = bus.GetComponent<VehicleController>();
            car.SetEngineRunning(true);
            controls.SetWipersEnabled(true);
            var blades = bus.transform.Find("Wipers").GetComponent<MeshFilter>().sharedMesh;
            var rest = blades.vertices;
            var block = new MaterialPropertyBlock();
            var panes = bus.GetComponent<IkarusDamage>().panes.Where(p=>p.name.StartsWith("Windshield ")).ToArray();
            Assert.AreEqual(2, panes.Length);
            float clock = Shader.GetGlobalFloat("_GlassSnowClock");
            try
            {
                Shader.SetGlobalFloat("_GlassSnowClock", 8);
                controls.Advance(1.275f);
                CollectionAssert.AreNotEqual(rest, blades.vertices);
                foreach (var pane in panes)
                {
                    pane.GetPropertyBlock(block, 0);
                    var times = (Texture2D)block.GetTexture("_GlassWipeTimes");
                    Assert.IsTrue(block.GetTexture("_WiperContactMap"));
                    Assert.AreEqual(8, times.GetPixel(55, 0).r);
                    Assert.Zero(times.GetPixel(210, 0).r);
                }
                var stopped = blades.vertices;
                car.SetEngineRunning(false);
                controls.Advance(1);
                CollectionAssert.AreEqual(stopped, blades.vertices);
                car.SetEngineRunning(true);
                Shader.SetGlobalFloat("_GlassSnowClock", 10);
                controls.Advance(1.275f);
                Assert.AreEqual(10, ((Texture2D)block.GetTexture("_GlassWipeTimes")).GetPixel(210, 0).r);
            }
            finally { Shader.SetGlobalFloat("_GlassSnowClock", clock); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator BusShotsShatterTemperedPanesAndTearOnlyOneWindshieldHalf()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetCars(true);
            var bus = arena.GetComponentInChildren<ArticulatedBus>();
            var front = bus.GetComponent<IkarusDamage>();
            var rear = bus.trailer.GetComponent<IkarusDamage>();
            var marks = new BulletMarks();
            var right = front.panes.Single(p=>p.name=="Windshield R");
            var left = front.panes.Single(p=>p.name=="Windshield L");
            var tempered = new[] { front.panes.First(p=>p.name.StartsWith("Window ")),
                rear.panes.First(p=>p.name.StartsWith("Pane ")), rear.panes.Single(p=>p.name=="Glass") };
            try
            {
                for (int i=0; i<5; i++)
                {
                    var ray = new Ray(bus.transform.TransformPoint(.22f+.16f*i,1.08f,10.4f), -bus.transform.forward);
                    float dist = 2;
                    Assert.IsTrue(MeshPick.Closer(right, ray, ref dist, out var normal));
                    var point = ray.GetPoint(dist);
                    marks.Place(new RaycastHit { point=point, normal=normal }, ray.direction, out var kind, 0, (MeshRenderer)right);
                    Assert.AreEqual(BulletSurface.Kind.Glass, kind);
                    Assert.IsTrue(PaneFracture.Open(right,point));
                    Assert.AreEqual(i==4, PaneFracture.Open(right,point+bus.transform.up*.06f));
                    if (i==1)
                    {
                        front.ApplyImpact(new Vector3(.82f,.24f,9.55f),Vector3.back,17f);
                        Assert.IsTrue(PaneFracture.Open(right,point));
                    }
                }
                Assert.IsTrue(right.enabled && !PaneFracture.Retained(left));
                var block = new MaterialPropertyBlock();
                right.GetPropertyBlock(block,0);
                Assert.AreEqual(2,block.GetVector("_FractureState").x);
                Assert.IsTrue(block.GetTexture("_FractureMask"));
                foreach (var pane in tempered)
                {
                    var normal = pane.name=="Glass" ? -bus.trailer.transform.forward : pane.transform.right;
                    for (int i=0;i<3;i++)
                    {
                        var hit = new RaycastHit { point=pane.bounds.center+Vector3.up*(i-1)*.08f, normal=normal };
                        marks.Place(hit,-normal,out var kind,0,(MeshRenderer)pane);
                        Assert.AreEqual(BulletSurface.Kind.Glass, kind);
                        pane.GetPropertyBlock(block,0);
                        Assert.AreEqual(i==2, block.GetVector("_FractureState").y>0,pane.name);
                    }
                }
                Assert.IsTrue(rear.Damaged);
                float until = Time.time+.25f;
                while (Time.time < until) yield return null;
                Assert.IsTrue(tempered.All(p=>!p.enabled));
                Assert.IsTrue(right.enabled && left.enabled);
                front.Restore();
                rear.Restore();
                marks.Update();
                Assert.IsFalse(front.Damaged || rear.Damaged || PaneFracture.Retained(right));
                Assert.IsTrue(tempered.All(p=>p.enabled));
            }
            finally { marks.Dispose(); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator MovingBusShedsPowderFromBothSections()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetCars(true);
            var bus = arena.GetComponentInChildren<ArticulatedBus>();
            bus.SetPose(new Vector3(27,.93f,-13), Quaternion.identity);
            bus.trailer.rotation = Quaternion.Euler(0, 20, 0);
            var cover = bus.GetComponent<VehicleSnowCover>();
            cover.SetInitialPercent(100);
            bus.tractor.linearVelocity = bus.trailer.linearVelocity = Vector3.forward * 15;
            for (int i = 0; i < 8; i++) yield return new WaitForFixedUpdate();
            Assert.Less(cover.RemainingPercent, 100);
            var plume = bus.transform.Find("Сдуваемый снег").GetComponent<ParticleSystem>();
            var grains = new ParticleSystem.Particle[plume.main.maxParticles];
            int count = plume.GetParticles(grains);
            bool front = false, rear = false;
            for (int i = 0; i < count; i++)
            {
                var p = grains[i].position;
                front |= bus.tractor.transform.InverseTransformPoint(p).z > 1f;
                rear |= bus.trailer.transform.InverseTransformPoint(p).z < -6.3f;
            }
            Assert.IsTrue(front && rear);
            for (int i = 0; i < 18; i++) yield return new WaitForFixedUpdate();
            count = plume.GetParticles(grains);
            int behind = 0;
            for (int i = 0; i < count; i++)
                if (bus.trailer.transform.InverseTransformPoint(grains[i].position).z < -7) behind++;
            Assert.Greater(behind, 0, "Snow should drift beyond the tail");
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator AllBusAxlesAndBothDrivenTwinsPressTheSnow()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetCars(true);
            arena.SetSnow(32);
            var bus = arena.GetComponentInChildren<ArticulatedBus>();
            var tracks = bus.GetComponent<SnowWheelTracks>();
            Assert.IsTrue(bus.GetComponent<TireMarks>().material);
            bus.SetPose(new Vector3(27,.93f,-13), Quaternion.identity);
            var view = Camera.main;
            var eye = new GameObject("Test frustum").AddComponent<Camera>();
            eye.enabled = false;
            eye.orthographic = true;
            eye.aspect = 1;
            eye.orthographicSize = 1;
            eye.transform.SetPositionAndRotation(bus.trailer.transform.TransformPoint(0, 15, -5), Quaternion.Euler(90, 0, 0));
            Physics.SyncTransforms();
            Assert.IsTrue(tracks.DrawDetail(eye), "Visible trailer");
            eye.transform.position += Vector3.right * 50;
            view.cullingMatrix = eye.cullingMatrix;
            long previous = tracks.Samples;
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            Assert.AreEqual(previous, tracks.Samples, "Offscreen wheels");
            eye.orthographicSize = 14;
            eye.transform.position = bus.transform.position + Vector3.up * 15;
            view.cullingMatrix = eye.cullingMatrix;
            for (int i = 0; i < 35; i++) yield return new WaitForFixedUpdate();
            var snow = DeformableSnow.Active;
            Assert.GreaterOrEqual(tracks.Samples - previous, 6);
            view.ResetCullingMatrix();
            Object.Destroy(eye.gameObject);
            for (int i = 0; i < 6; i++)
            {
                Assert.IsTrue(bus.wheels[i].GetGroundHit(out var hit));
                Assert.Greater(snow.SampleDepth(hit.point), .05f, "Wheel " + i);
                if (i == 2 || i == 3)
                    Assert.Greater(snow.SampleDepth(hit.point + Vector3.right * (i == 2 ? .299f : -.299f)), .05f);
            }
            Assert.Less(snow.SampleDepth(bus.trailer.transform.TransformPoint(0,0,-4.5f)), .01f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator TractorAndTrailerCutSeparateChannelsInDeepStreetSnow()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            Object.FindFirstObjectByType<SceneModeSwitch>().SwitchTo(SceneModeSwitch.StreetWorkshopPath);
            float timeout = Time.realtimeSinceStartup + 20;
            while (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != SceneModeSwitch.StreetWorkshopPath
                   && Time.realtimeSinceStartup < timeout) yield return null;
            yield return null;
            var workshop = Object.FindFirstObjectByType<StreetWorkshop>();
            var road = new Street(Feature.Road, new(0,-24), new(0,24));
            workshop.Replace(new StreetPlan { cover = Cover.Packed, items = { road }, groundSnowCm = 45, snowReliefCm = 0 });
            workshop.StartDrive(road);
            workshop.enabled = false;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Ikarus/Ikarus 280.prefab");
            var bus = Object.Instantiate(prefab, workshop.transform).GetComponent<ArticulatedBus>();
            var car = bus.GetComponent<VehicleController>();
            workshop.BindVehicle(car);
            var snow = workshop.Banks;
            foreach (int sign in new[] { 1, -1 })
            {
                bus.SetPose(new Vector3(24*sign,.98f,0), Quaternion.identity);
                workshop.view.transform.SetPositionAndRotation(new Vector3(24*sign,30,0), Quaternion.Euler(90,0,0));
                car.SetInput(0,0,true);
                float start = Time.time;
                while (Time.time - start < .6f) yield return null;
                // Beyond either end, between tyre paths. Only the leading body can reach it.
                var probe = new Vector2(24*sign, sign > 0 ? 10.1f : -7.5f);
                float before = snow.SnowSurfaceY(probe);
                Assert.Greater(before,.3f);
                car.SetInput(0,0,false);
                bus.tractor.linearVelocity = bus.trailer.linearVelocity = Vector3.forward * (sign * 6);
                start = Time.time;
                while (bus.tractor.position.z * sign < 2 && Time.time - start < 2) yield return null;
                Assert.Greater(before - snow.SnowSurfaceY(probe), .12f, "Direction " + sign);
            }
            yield return new ExitPlayMode();
        }

        static IEnumerator CheckStairWalk(VehicleInput driver, IkarusEquipment equipment, bool entering)
        {
            var walker = driver.walker;
            var bus = equipment.transform;
            float limit = Time.realtimeSinceStartup + 12;
            int contacts = 0;
            bool reachedDeck = false;
            while (driver.IsTransitioning)
            {
                Assert.Less(Time.realtimeSinceStartup, limit, driver.Hint);
                Assert.IsTrue(equipment.IsOpen(0));
                if (walker.IsWalking && !walker.controller.enabled)
                {
                    Assert.IsTrue(equipment.FrontDoorOpen && walker.ControlsLocked && walker.visual.gameObject.activeSelf);
                    Assert.Greater(Vector3.Dot(walker.transform.forward, entering ? -bus.right : bus.right), .98f);
                    var root = bus.InverseTransformPoint(walker.transform.position);
                    Assert.That(root.z, Is.EqualTo(equipment.FrontDoorCentre.z).Within(.05f));
                    reachedDeck |= root.x < .32f && root.y > .05f;
                    if (contacts < 3)
                    {
                        int tread = entering ? contacts : 2 - contacts;
                        var foot = contacts == 1 ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot;
                        var ankle = bus.InverseTransformPoint(walker.animator.GetBoneTransform(foot).position);
                        if (Mathf.Abs(ankle.x - (1.022f - .24f * tread)) < .105f &&
                            Mathf.Abs(ankle.y - (-.355f + .204f * tread)) < .04f) contacts++;
                    }
                }
                yield return null;
            }
            Assert.IsTrue(reachedDeck, driver.Hint);
            Assert.AreEqual(3, contacts, "Expected alternating foot contacts on all three treads");
            Assert.IsFalse(walker.ControlsLocked);
            Assert.IsFalse(equipment.IsOpen(0));
        }

        [UnityTest]
        public IEnumerator PlaceMoveCopySaveBoardDriveAndResetBus()
        {
            string key = TestYard.Key;
            // EnterPlayMode replays the iterator after reloading the domain.
            // SessionState preserves the original value across those replays.
            if (!SessionState.GetBool(BackupActive, false))
            {
                SessionState.SetBool(BackupHadValue, PlayerPrefs.HasKey(key));
                SessionState.SetString(BackupValue, PlayerPrefs.GetString(key, ""));
                SessionState.SetBool(BackupActive, true);
            }
            PlayerPrefs.DeleteKey(key);
            EditorSceneManager.OpenScene(SceneModeSwitch.CourtyardPath);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            {
                yield return null;
                var editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                Assert.IsTrue(editor.enabled);
                var driver = Object.FindFirstObjectByType<VehicleInput>();
                editor.SetPlacement(true);
                editor.Place(CourtyardObjectEditor.Model.Car, new Vector3(30, 0, -30), CourtyardObjectEditor.BusSource);
                yield return null;
                var bus = Object.FindFirstObjectByType<ArticulatedBus>();
                var car = bus.GetComponent<VehicleController>();
                Assert.Contains(car, driver.vehicles);
                Assert.That(car.body, Is.EqualTo(bus.tractor));
                Assert.That(car.HandbrakeApplied);
                editor.SetSelectedYaw(90);
                Assert.That(Quaternion.Angle(bus.tractor.rotation, bus.trailer.rotation), Is.LessThan(.01f));
                Call(editor, "BeginGrab", Vector2.zero, bus.transform.position);
                Call(editor, "MoveGrab", new Vector3(35, 0, -30));
                Assert.IsTrue(bus.tractor.isKinematic && bus.trailer.isKinematic);
                Call(editor, "EndGrab", false);
                Assert.IsFalse(bus.tractor.isKinematic || bus.trailer.isKinematic);
                Assert.That(Vector3.Distance(bus.tractor.position, bus.trailer.position), Is.LessThan(.01f));
                Assert.That(bus.tractor.position.x, Is.EqualTo(35).Within(.01f));

                bus.GetComponent<VehicleSnowCover>().SetInitialPercent(63);
                bus.GetComponent<VehicleGrime>().BusSnowPercent = 17;
                Call(editor, "CopySelected");
                // Keep the 16.5 m buses on separate rows after restoring the yard.
                Assert.IsTrue((bool)Call(editor, "PasteAt", new Vector3(50, 0, -15)));
                var copy = Object.FindObjectsByType<ArticulatedBus>(FindObjectsSortMode.None).Single(b => b != bus);
                Assert.That(copy.tractor.position.y, Is.GreaterThan(.8f));
                Assert.AreEqual(63, copy.GetComponent<VehicleSnowCover>().InitialPercent);
                Assert.AreEqual(17, copy.GetComponent<VehicleGrime>().BusSnowPercent);
                Call(editor, "Save");
                string saved = PlayerPrefs.GetString(TestYard.Key);
                Assert.That(saved, Does.Contain(CourtyardObjectEditor.BusSource));
                var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
                modes.RestartGame();
                float until = Time.realtimeSinceStartup + 25;
                while ((editor || modes.IsLoading) && Time.realtimeSinceStartup < until) yield return null;
                yield return null;
                editor = Object.FindFirstObjectByType<CourtyardObjectEditor>();
                var buses = Object.FindObjectsByType<ArticulatedBus>(FindObjectsSortMode.None);
                Assert.That(buses.Length, Is.EqualTo(2));
                var restoredCopy = buses.OrderBy(b => b.tractor.position.x).Last();
                Assert.AreEqual(63, restoredCopy.GetComponent<VehicleSnowCover>().InitialPercent);
                Assert.AreEqual(17, restoredCopy.GetComponent<VehicleGrime>().BusSnowPercent);
                bus = buses.OrderBy(b => b.tractor.position.x).First();
                car = bus.GetComponent<VehicleController>();
                Assert.That(car.transform.eulerAngles.y, Is.EqualTo(90).Within(2f));
                driver = Object.FindFirstObjectByType<VehicleInput>();
                var camera = Camera.main.GetComponent<TopDownCamera>();
                bus.SetPose(bus.tractor.position, bus.tractor.rotation);
                bus.trailer.rotation *= Quaternion.Euler(0, -25, 0);
                Physics.SyncTransforms();
                // Let the manually repositioned axles settle before walking up.
                yield return new WaitForSeconds(.85f);
                Assert.Less(car.SpeedKph, 5f, bus.tractor.linearVelocity.ToString());
                foreach (var point in new[]
                {
                    bus.tractor.transform.TransformPoint(new Vector3(-2, -.8f, 8.6f)),
                    bus.tractor.transform.TransformPoint(new Vector3(2, -.8f, 7)),
                    bus.tractor.transform.TransformPoint(new Vector3(2, -.8f, 3.8f)),
                    bus.trailer.transform.TransformPoint(new Vector3(-2, -.8f, -5)),
                    bus.trailer.transform.TransformPoint(new Vector3(2, -.8f, -5))
                })
                {
                    driver.walker.SetWalking(true, point);
                    Assert.IsFalse(driver.BeginEnterNearestVehicle(), point.ToString());
                    Assert.IsFalse(driver.EnterNearestVehicle());
                }
                var equipment = car.GetComponent<IkarusEquipment>();
                var controls = car.GetComponent<VehicleInteractions>();
                Assert.IsTrue(controls.doorOpenClip && controls.doorCloseClip);
                Assert.AreNotSame(controls.doorOpenClip, controls.doorCloseClip);
                var entrance = car.transform.TransformPoint(1.95f, -.8f, 8.6f);
                driver.walker.SetWalking(true, entrance);
                Assert.IsTrue(driver.BeginEnterNearestVehicle());
                Assert.IsTrue(driver.IsTransitioning && equipment.IsOpen(0));
                Assert.IsNull(driver.vehicle);
                Assert.IsTrue(driver.walker.IsWalking);
                Assert.IsTrue(controls.OwnsDoorAudio(equipment.jambLeaves[0].GetComponentInChildren<AudioSource>()));
                driver.walker.SetWalking(true, car.transform.TransformPoint(2, -.8f, 4));
                driver.AdvanceDoorTransition(.02f);
                Assert.IsFalse(driver.IsTransitioning || equipment.IsOpen(0));
                // Interrupt a climb and check that the outside walking capsule is restored.
                driver.walker.SetWalking(true, entrance);
                Assert.IsTrue(driver.BeginEnterNearestVehicle());
                controls.Advance(1.2f);
                until = Time.realtimeSinceStartup + 6;
                while (driver.walker.controller.enabled && Time.realtimeSinceStartup < until) yield return null;
                Assert.IsFalse(driver.walker.controller.enabled);
                equipment.SetDoor(0, false);
                driver.AdvanceDoorTransition(.02f);
                Assert.IsFalse(driver.IsTransitioning || driver.walker.ControlsLocked);
                Assert.IsTrue(driver.walker.controller.enabled && driver.walker.IsWalking);
                controls.Advance(1.5f);

                driver.walker.SetWalking(true, car.transform.TransformPoint(2.35f, -.8f, 7.8f));
                equipment.SetDoor(2,true);
                Assert.IsTrue(driver.BeginEnterNearestVehicle());
                yield return CheckStairWalk(driver, equipment, true);
                Assert.AreSame(car, driver.vehicle, driver.Hint);
                Assert.IsFalse(driver.IsTransitioning || driver.walker.IsWalking);
                Assert.IsTrue(driver.walker.visual.gameObject.activeInHierarchy);
                Assert.IsFalse(driver.walker.controller.enabled);
                var rig = driver.walker.animator;
                var hip = car.transform.InverseTransformPoint(rig.GetBoneTransform(HumanBodyBones.Hips).position);
                Assert.Less(Vector3.Distance(hip,ArticulatedBus.DriverSeat),.02f);
                foreach (var hand in new[] {HumanBodyBones.LeftHand, HumanBodyBones.RightHand})
                {
                    var grip = car.transform.InverseTransformPoint(rig.GetBoneTransform(hand).position);
                    Assert.That(Vector3.Distance(grip,ArticulatedBus.SteeringHub),Is.InRange(.12f,.235f));
                }
                Assert.AreSame(car.transform, camera.target);
                Assert.IsFalse(equipment.IsOpen(0));
                Assert.IsTrue(equipment.IsOpen(2));
                Assert.Greater(Quaternion.Angle(Quaternion.identity, equipment.jambLeaves[0].localRotation), 60f);
                controls.Advance(1.5f);
                Assert.AreEqual(Quaternion.identity, equipment.jambLeaves[0].localRotation);
                equipment.SetDoor(2,false);
                var obstruction = new GameObject("Blocked bus entrance");
                obstruction.transform.position = car.transform.TransformPoint(2.05f, 0, equipment.FrontDoorCentre.z);
                obstruction.AddComponent<BoxCollider>().size = new Vector3(.65f, 2f, .65f);
                Physics.SyncTransforms();
                Assert.IsFalse(driver.BeginExitVehicle());
                Assert.AreSame(car, driver.vehicle);
                Assert.IsFalse(equipment.IsOpen(0));
                Object.Destroy(obstruction);
                yield return null;
                Assert.IsTrue(driver.BeginExitVehicle(), driver.Hint);
                yield return CheckStairWalk(driver, equipment, false);
                Assert.IsTrue(driver.walker.visual.gameObject.activeSelf && driver.walker.controller.enabled);
                var exit = car.transform.InverseTransformPoint(driver.walker.transform.position);
                Assert.That(exit.z, Is.EqualTo(equipment.FrontDoorCentre.z).Within(.08f));
                Assert.That(exit.x, Is.InRange(1.8f, 2.4f));
                Assert.AreSame(driver.walker.transform, camera.target);
                driver.walker.SetWalking(true, car.transform.TransformPoint(2.15f, -.8f, 9.28f));
                equipment.SetDoor(0,true);
                controls.Advance(1.2f);
                Assert.IsTrue(driver.EnterNearestVehicle());
                driver.AdvanceDoorTransition(.02f);
                Assert.IsNull(driver.vehicle);
                yield return CheckStairWalk(driver, equipment, true);
                Assert.AreSame(car, driver.vehicle);
                Assert.IsFalse(equipment.IsOpen(0));
                driver.enabled = false;
                Vector3 start = bus.tractor.position;
                car.SetInput(1, .6f, false);
                until = Time.realtimeSinceStartup + 8;
                while (Vector3.Distance(bus.tractor.position, start) < 3 && Time.realtimeSinceStartup < until)
                    yield return null;
                Assert.That(Vector3.Distance(bus.tractor.position, start), Is.GreaterThan(3));
                car.ResetVehicle();
                Assert.That(Vector3.Distance(bus.tractor.position, bus.trailer.position), Is.LessThan(.001f));
                car.ParkWithCurrentSteering();
                yield return new WaitForSeconds(.4f);
                Assert.IsTrue(driver.ExitVehicle());
                Assert.That(car.transform.InverseTransformPoint(driver.walker.transform.position).z,
                    Is.EqualTo(equipment.FrontDoorCentre.z).Within(.08f));
                Assert.IsTrue(driver.walker.IsWalking);
                Assert.That(driver.vehicle, Is.Null);
                var paths = (string[])typeof(SceneModeSwitch).GetField("Paths", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                Assert.That(paths, Does.Not.Contain(SceneModeSwitch.BusPath));
                Assert.That(paths, Does.Not.Contain(SceneModeSwitch.StreetWorkshopPath));
            }
            yield return new ExitPlayMode();
        }
    }
}
