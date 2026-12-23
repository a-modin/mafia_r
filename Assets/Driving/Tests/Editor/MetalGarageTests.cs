using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class MetalGarageTests
    {
        MetalGarage garage;

        [SetUp]
        public void SetUp()
        {
            garage = Object.Instantiate(Resources.Load<GameObject>("MetalGarage")).GetComponent<MetalGarage>();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(garage.gameObject);

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void PressureOpensPastManualAngleAndCanReverseAtStop(int index)
        {
            var opening = index == 2 ? MetalGarage.Opening.Wicket : MetalGarage.Opening.Gates;
            garage.Apply(new MetalGarage.Settings { opening = opening }, true);
            var leaf = index == 0 ? garage.left : index == 1 ? garage.right : garage.wicket;
            void Push(float impulse)
            {
                var point = leaf.position + leaf.right * (index == 0 ? -1 : 1);
                garage.Push(leaf, point, leaf.forward * impulse);
                for (int i = 0; i < 100; i++) garage.Coast(.02f);
            }
            Push(85);
            Assert.That(Quaternion.Angle(leaf.localRotation, Quaternion.identity), Is.EqualTo(175).Within(.01f));
            Push(-85);
            Assert.That(Quaternion.Angle(leaf.localRotation, Quaternion.identity), Is.LessThan(70));
            garage.Toggle(opening);
            garage.Advance(180);
            Assert.IsTrue(garage.padlock.activeSelf);
        }

        [Test]
        public void ImpactMovesOnlyTheStruckLeafAndManualControlStillWorks()
        {
            garage.Apply(new MetalGarage.Settings { opening = MetalGarage.Opening.Gates }, true);
            void Close(Transform leaf, float sign, float impulse)
            {
                garage.Push(leaf, leaf.position + leaf.forward, leaf.right * sign * impulse);
                for (int i = 0; i < 100; i++) garage.Coast(.02f);
                garage.Advance(100);
            }
            Close(garage.left, -1, 24);
            Assert.That(garage.left.localEulerAngles.y, Is.InRange(65f, 90f));
            Assert.That(Quaternion.Angle(garage.right.localRotation, Quaternion.identity), Is.EqualTo(100).Within(.01f));
            Close(garage.left, -1, 85);
            Assert.IsFalse(garage.padlock.activeSelf);
            Close(garage.right, 1, 85);
            Assert.IsTrue(garage.padlock.activeSelf);
            Assert.AreEqual(MetalGarage.Opening.Closed, garage.Current.opening);
            garage.Toggle(MetalGarage.Opening.Gates);
            garage.Advance(100);
            Assert.That(garage.left.localEulerAngles.y, Is.EqualTo(100).Within(.01f));
        }

        [Test]
        public void GarageFitsFootprintAndFinishIsPerInstance()
        {
            Assert.That(Resources.Load<Texture2D>("MetalGaragePreview"), Is.Not.Null);
            var bounds = garage.painted[0].bounds;
            foreach (var part in garage.painted)
            {
                Assert.That(part.sharedMaterial.mainTexture, Is.Not.Null);
                Assert.That(ShaderUtil.ShaderHasError(part.sharedMaterial.shader), Is.False);
                bounds.Encapsulate(part.bounds);
            }
            Assert.That(bounds.min.y, Is.EqualTo(0).Within(.01f));
            Assert.That(bounds.size.x, Is.EqualTo(3.4f).Within(.01f));
            Assert.That(bounds.size.y, Is.EqualTo(2.7f).Within(.01f));
            Assert.That(bounds.size.z, Is.EqualTo(5.2f).Within(.01f));
            var settings = new MetalGarage.Settings { colour = 1, customWear = true, wear = .92f, withoutLock = true };
            garage.Apply(JsonUtility.FromJson<MetalGarage.Settings>(JsonUtility.ToJson(settings)));
            var block = new MaterialPropertyBlock();
            foreach (var part in garage.painted)
            {
                part.GetPropertyBlock(block);
                var paint = block.GetColor("_Paint");
                Assert.That(paint.g, Is.GreaterThan(paint.r));
                Assert.That(block.GetFloat("_Wear"), Is.EqualTo(.92f).Within(.001f));
                Assert.That(part.sharedMaterial.GetFloat("_Wear"), Is.EqualTo(.35f).Within(.001f));
            }
            Assert.That(garage.padlock.activeSelf, Is.False);
            garage.Apply(default);
            Assert.That(garage.padlock.activeSelf, Is.True);
        }

        [TestCase("MetalGarage")]
        [TestCase("ShellGarage")]
        public void DistantSnowKeepsRoofExtentAndFollowsDepth(string prefab)
        {
            var root = Object.Instantiate(Resources.Load<GameObject>(prefab));
            try
            {
                var snow = root.GetComponent<CourtyardPropSnow>();
                snow.SetDepth(.045f);
                var group = root.transform.Find("Снег на объекте").GetComponent<LODGroup>();
                var levels = group.GetLODs();
                var meshes = levels.Select(l => l.renderers.Single().GetComponent<MeshFilter>().sharedMesh).ToArray();
                TestContext.WriteLine(prefab + " triangles " + string.Join(" -> ", meshes.Select(m => m.GetIndexCount(0)/3)));
                Assert.AreEqual(3, meshes.Length);
                Assert.Less(meshes[0].GetIndexCount(0)/3, 2100);
                Assert.Less(meshes[1].GetIndexCount(0)/3, 250);
                Assert.Less(meshes[2].GetIndexCount(0)/3, 115);
                var material = levels[0].renderers.Single().sharedMaterial;
                Assert.IsFalse(ShaderUtil.ShaderHasError(material.shader));
                Assert.Greater(material.mainTexture.mipmapCount, 1);
                Assert.IsTrue(levels.All(l => l.renderers.Single().sharedMaterial == material));
                Assert.Less(meshes[2].GetIndexCount(0), meshes[1].GetIndexCount(0)/2);
                foreach (var mesh in meshes)
                {
                    Assert.AreEqual(meshes[0].bounds.size.x, mesh.bounds.size.x, .001f);
                    Assert.AreEqual(meshes[0].bounds.size.z, mesh.bounds.size.z, .001f);
                }
                float height = meshes[2].bounds.max.y;
                snow.SetDepth(.1f);
                Assert.Greater(meshes[2].bounds.max.y, height);
                snow.SetDepth(0);
                Assert.IsTrue(levels.All(l => !l.renderers.Single().enabled));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void WireViewDrawsOnlyOneSnowLevelAtEachZoom()
        {
            garage.GetComponent<CourtyardPropSnow>().SetDepth(.045f);
            var group = garage.transform.Find("Снег на объекте").GetComponent<LODGroup>();
            var levels = group.GetLODs();
            var camera = new GameObject("Wire camera").AddComponent<Camera>();
            camera.transform.SetParent(garage.transform);
            camera.enabled = false;
            camera.orthographic = true;
            var wire = SceneMeshView.For(camera);
            foreach (float span in new[] { 3f, 12f, 40f })
            {
                camera.orthographicSize = span * QualitySettings.lodBias * .5f;
                wire.ScanLevels();
                var visible = levels.Select(l => l.renderers.Single()).Single(r => wire.SelectedForCamera(r, camera));
                int expected = Mathf.Max(QualitySettings.maximumLODLevel, span == 3 ? 0 : span == 12 ? 1 : 2);
                Assert.AreSame(levels[Mathf.Min(2, expected)].renderers.Single(), visible);
            }
        }

        [Test]
        public void DeepSnowRoundsTheRidgeAndKeepsItsDriftsWhenDepthChanges()
        {
            var snow = garage.GetComponent<CourtyardPropSnow>();
            snow.SetDepth(.10f);
            var mesh = garage.transform.Find("Снег на объекте").GetComponent<MeshFilter>().sharedMesh;
            var top = mesh.vertices.Take(mesh.vertexCount/2).ToArray();
            var crest = top.Where(p => Mathf.Abs(p.x) < .001f && Mathf.Abs(p.z) < 2.3f).ToArray();
            Assert.That(crest.Max(p => p.y) - crest.Min(p => p.y), Is.GreaterThan(.02f));
            Assert.That(crest.Min(p => p.y), Is.GreaterThan(2.74f));
            var section = top.Where(p => Mathf.Abs(p.z + .023f) < .001f).OrderBy(p => Mathf.Abs(p.x)).Take(3).ToArray();
            float drop = section[0].y - .5f*(section[1].y + section[2].y);
            Assert.That(Mathf.Abs(drop), Is.LessThan(.015f));
            snow.SetDepth(.02f);
            snow.SetDepth(.10f);
            Assert.IsTrue(top.SequenceEqual(mesh.vertices.Take(top.Length)));
            garage.transform.position += Vector3.right * 4;
            snow.SurfaceChanged();
            Assert.IsFalse(crest.Select(p => p.y).SequenceEqual(mesh.vertices.Take(top.Length)
                .Where(p => Mathf.Abs(p.x) < .001f && Mathf.Abs(p.z) < 2.3f).Select(p => p.y)));
        }

        [Test]
        public void SnowCoversRoofHingesAndOnlyVisibleLock()
        {
            garage.transform.rotation = Quaternion.Euler(0, 68, 0);
            var snow = garage.GetComponent<CourtyardPropSnow>();
            snow.SetDepth(.02f);
            var cover = garage.transform.Find("Снег на объекте").GetComponent<MeshRenderer>();
            var mesh = cover.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(cover.enabled && cover.sharedMaterial, Is.True);
            Assert.That(mesh.bounds.size.x, Is.GreaterThan(3.39f));
            Assert.That(mesh.bounds.size.z, Is.GreaterThan(5.14f));
            var points = mesh.vertices;
            foreach (var (x, y) in new[] { (-1.145f, .681f), (-1.145f, 1.849f), (1.233f, .636f), (1.233f, 1.813f) })
                Assert.That(points.Any(p => Mathf.Abs(p.x - x) < .05f && Mathf.Abs(p.y - y) < .05f && p.z > 2.5f));
            bool OnLock(Vector3 p) => Mathf.Abs(p.x + .354f) < .08f && p.z > 2.54f && p.y < 1.3f;
            Assert.That(points.Any(OnLock));
            float lightSnow = mesh.bounds.max.y;
            snow.SetDepth(BenchSnow.MaxDepth);
            Assert.That(mesh.bounds.max.y, Is.GreaterThan(lightSnow));
            garage.Apply(new MetalGarage.Settings { withoutLock = true });
            Assert.That(mesh.vertices.Any(OnLock), Is.False);
            Assert.That(mesh.bounds.max.y, Is.GreaterThan(lightSnow));
            snow.SetDepth(0);
            Assert.That(cover.enabled, Is.False);
        }

        [TestCase(-.75f, 1f, "Wicket")]
        [TestCase(-.35f, 1.03f, "Wicket")]
        [TestCase(.6f, 1f, "Gates")]
        [TestCase(-.17f, 1f, "Gates")]
        [TestCase(.6f, 2.2f, "Closed")]
        public void ViewerClickSelectsNearestVisiblePart(float x, float y, string expected)
        {
            var ray = new Ray(new Vector3(x, y, 5), Vector3.back);
            var nearest = float.PositiveInfinity;
            Transform surface = null;
            foreach (var renderer in garage.GetComponentsInChildren<MeshRenderer>())
                if (MeshPick.Closer(renderer, ray, ref nearest)) surface = renderer.transform;
            Assert.That(surface, Is.Not.Null);
            garage.Toggle(garage.Part(surface));
            Assert.That(garage.Current.opening.ToString(), Is.EqualTo(expected));
        }

        [Test]
        public void SwitchingOpeningClosesOtherLeafBeforeMoving()
        {
            garage.Toggle(MetalGarage.Opening.Wicket);
            garage.Advance(100);
            Assert.That(garage.padlock.activeSelf, Is.False);
            Assert.That(garage.left.localRotation, Is.EqualTo(Quaternion.identity));
            garage.Toggle(MetalGarage.Opening.Gates);
            garage.Advance(50);
            Assert.That(garage.right.localRotation, Is.EqualTo(Quaternion.identity));
            garage.Advance(100);
            Assert.That(garage.wicket.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(garage.left.localRotation, Is.Not.EqualTo(Quaternion.identity));
            garage.Toggle(MetalGarage.Opening.Gates);
            garage.Advance(100);
            Assert.That(garage.padlock.activeSelf, Is.True);
        }

        [TestCase(false, -.753f, false)]
        [TestCase(true, -.753f, true)]
        [TestCase(true, .6f, false)]
        public void PlayerCanOnlyEnterThroughOpenPart(bool wicket, float x, bool passes)
        {
            var player = new GameObject("Test walker");
            try
            {
                var controller = player.AddComponent<CharacterController>();
                controller.height = 1.8f;
                controller.center = Vector3.up * .9f;
                controller.radius = .29f;
                controller.skinWidth = .025f;
                controller.stepOffset = .22f;
                bool Crosses()
                {
                    player.transform.position = new Vector3(x,.06f,4);
                    Physics.SyncTransforms();
                    for (int i = 0; i < 45; i++) controller.Move(Vector3.back * .06f);
                    return player.transform.position.z < 2;
                }
                if (wicket) garage.Apply(new MetalGarage.Settings { opening = MetalGarage.Opening.Wicket }, true);
                Assert.That(Crosses(), Is.EqualTo(passes));
                garage.Apply(new MetalGarage.Settings { opening = MetalGarage.Opening.Gates }, true);
                Assert.That(Crosses(), Is.True);
            }
            finally { Object.DestroyImmediate(player); }
        }
    }

    public class HeavyPropTests
    {
        [UnityTest]
        public System.Collections.IEnumerator VehiclePushesBinAndClosesOneGate()
        {
            yield return new EnterPlayMode();
            var scene = SceneManager.CreateScene("Bin impact", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            try
            {
                var bin = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Driving/Models/Dumpster/Courtyard Dumpster.prefab"));
                SceneManager.MoveGameObjectToScene(bin, scene);
                var body = CourtyardObjectEditor.PrepareDumpster(bin, false);
                var car = GameObject.CreatePrimitive(PrimitiveType.Cube);
                SceneManager.MoveGameObjectToScene(car, scene);
                var bounds = bin.GetComponentInChildren<Collider>().bounds;
                car.transform.position = bounds.center - Vector3.right * (bounds.extents.x + .6f);
                var bumper = car.AddComponent<Rigidbody>();
                var vehicle = car.AddComponent<VehicleController>();
                vehicle.enabled = false; // Keep collision callbacks, without engine or suspension forces.
                bumper.centerOfMass = Vector3.zero;
                bumper.useGravity = false;
                bumper.mass = 1300;
                bumper.linearVelocity = Vector3.right * 5;
                var start = body.position;
                var physics = scene.GetPhysicsScene();
                for (int i = 0; i < 100; i++) physics.Simulate(.02f);
                var travel = body.position - start;
                TestContext.WriteLine($"Travel {travel.x:F3} m");
                Assert.That(travel.x, Is.InRange(.03f, .35f));
                Assert.That(travel.y, Is.EqualTo(0).Within(.001f));
                Assert.That(body.linearVelocity.magnitude, Is.LessThan(.01f));

                var garage = Object.Instantiate(Resources.Load<GameObject>("MetalGarage")).GetComponent<MetalGarage>();
                SceneManager.MoveGameObjectToScene(garage.gameObject, scene);
                garage.transform.position = Vector3.right * 20;
                garage.Apply(new MetalGarage.Settings { opening = MetalGarage.Opening.Gates }, true);
                bumper.position = garage.left.position + new Vector3(1.3f, 1, .9f);
                bumper.rotation = Quaternion.identity;
                bumper.angularVelocity = Vector3.zero;
                bumper.linearVelocity = Vector3.left * 5;
                Physics.SyncTransforms();
                for (int i = 0; i < 100; i++)
                {
                    physics.Simulate(.02f);
                    garage.Coast(.02f);
                }
                TestContext.WriteLine($"Left gate {garage.left.localEulerAngles.y:F1} degrees");
                Assert.That(garage.left.localEulerAngles.y, Is.LessThan(10f));
                Assert.That(Quaternion.Angle(garage.right.localRotation, Quaternion.identity), Is.EqualTo(100).Within(.01f));
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
            yield return new ExitPlayMode();
        }
    }

    public class MetalGarageCollisionTests
    {
        [UnityTest]
        public System.Collections.IEnumerator MovingGateYieldsToChassisFromEitherSide()
        {
            yield return new EnterPlayMode();
            var scene = SceneManager.CreateScene("Gate impact", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var physics = scene.GetPhysicsScene();
            var garage = Object.Instantiate(Resources.Load<GameObject>("MetalGarage"),
                Vector3.up * 100, Quaternion.identity).GetComponent<MetalGarage>();
            var car = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(garage.gameObject, scene);
            SceneManager.MoveGameObjectToScene(car, scene);
            car.transform.localScale = Vector3.one * .3f;
            var body = car.AddComponent<Rigidbody>();
            body.mass = 1100;
            body.useGravity = false;
            car.AddComponent<VehicleController>();
            try
            {
                foreach (float sign in new[] { -1f, 1f })
                {
                    garage.Apply(new MetalGarage.Settings { opening = MetalGarage.Opening.Gates }, true);
                    var leaf = garage.left;
                    var direction = leaf.forward * sign;
                    body.position = leaf.position + Vector3.up - leaf.right * .95f - direction * .32f;
                    body.rotation = Quaternion.identity;
                    body.angularVelocity = Vector3.zero;
                    body.linearVelocity = direction * 2f;
                    Physics.SyncTransforms();
                    for (int i = 0; i < 12; i++)
                    {
                        physics.Simulate(.02f);
                        garage.Coast(.02f);
                        Physics.SyncTransforms();
                    }
                    float angle = leaf.localEulerAngles.y;
                    float speed = Vector3.Dot(body.linearVelocity, direction);
                    Debug.Log($"Garage push {sign}: angle {angle}, speed {speed}");
                    Assert.That((angle - 100) * sign, Is.GreaterThan(10));
                    Assert.That(speed, Is.GreaterThan(1.6f));
                }

                garage.Apply(default, true);
                body.position = garage.left.position + Vector3.up - Vector3.right * .95f + Vector3.forward * .32f;
                body.linearVelocity = Vector3.back * 2f;
                Physics.SyncTransforms();
                for (int i = 0; i < 12; i++) physics.Simulate(.02f);
                Assert.That(body.linearVelocity.z, Is.GreaterThan(-.2f));
                Assert.IsTrue(garage.padlock.activeSelf);
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
            yield return new ExitPlayMode();
        }
    }
}
