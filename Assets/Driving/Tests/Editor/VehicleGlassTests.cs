using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class VehicleGlassTests
    {
        const string Sedan = "VAZ2107/VAZ2107 Parked";
        GameObject car;
        VehicleDamage damage;

        void Spawn(string model)
        {
            car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/" + model + ".prefab"), new Vector3(85, 100, 92), Quaternion.Euler(0, 37, 0));
            damage = car.GetComponent<VehicleDamage>();
            Physics.SyncTransforms();
        }

        MeshRenderer Pane(string name) => car.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == name);

        [TearDown]
        public void Cleanup()
        {
            if (car) Object.DestroyImmediate(car);
        }

        [TestCase(Sedan)]
        [TestCase("BMW_E34/BMW E34 Parked")]
        [TestCase("ZAZ968M/ZAZ968M Parked")]
        [TestCase("LC80/LC80 Parked")]
        [TestCase("ZJ/ZJ Parked")]
        [TestCase("Audi80/Audi80 Parked")]
        public void CollisionCracksTheWholeLaminateWithoutOpeningHoles(string model)
        {
            Spawn(model);
            var pane = Pane("Glass_Windshield");
            var point = pane.bounds.center;
            damage.wheelBreakChance = 0;
            void Crash(float speed) => damage.ApplyImpact(point, -car.transform.forward, speed);
            Crash(13);
            Assert.IsTrue(damage.WindshieldBroken && pane.enabled);
            Assert.IsFalse(PaneFracture.Retained(pane));
            var block = new MaterialPropertyBlock();
            pane.GetPropertyBlock(block, 0);
            Assert.AreEqual(2, block.GetVector("_FractureState").x);
            var mask = (Texture2D)block.GetTexture("_FractureMask");
            var pixels = mask.GetPixels32();
            Assert.IsTrue(pixels.All(p => p.g == 0));
            for (int x = 0; x < 4; x++)
                Assert.IsTrue(pixels.Where((_, i) => i % mask.width * 4 / mask.width == x).Any(p => p.r > 0));
            damage.HitGlassWithBullet(pane, point, -car.transform.forward);
            Assert.IsTrue(PaneFracture.Open(pane, point));
            Assert.IsFalse(PaneFracture.Open(pane, point + car.transform.right * .055f));
            Crash(17);
            Assert.IsFalse(pane.enabled);
            damage.Restore();
            Assert.IsTrue(pane.enabled && !damage.WindshieldBroken && !PaneFracture.Open(pane, point));
            Crash(23);
            Assert.IsFalse(pane.enabled);
        }

        [TestCase(Sedan)]
        [TestCase("VAZ2106/VAZ2106 Parked")]
        [TestCase("VAZ2109/VAZ2109 Parked")]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke")]
        [TestCase("ZAZ968M/ZAZ968M Parked")]
        [TestCase("LC80/LC80 Parked")]
        [TestCase("ZJ/ZJ Parked")]
        [TestCase("Audi80/Audi80 Parked")]
        public void LaminateAccumulatesOnThePaneAndBulletsPassThroughHoles(string model)
        {
            Spawn(model);
            damage.laminatedCriticalHits = 3;
            var pane = Pane("Glass_Windshield");
            var rear = Pane("Glass_Rear");
            Assert.IsFalse(ShaderUtil.ShaderHasError(pane.sharedMaterial.shader));
            var block = new MaterialPropertyBlock();
            pane.GetPropertyBlock(block, 0);
            block.SetFloat("_WindowGrime", .34f);
            block.SetColor("_Color", Color.cyan);
            pane.SetPropertyBlock(block, 0);
            var axis = car.transform.right;
            var toward = (-car.transform.forward - Vector3.up).normalized;
            var centre = pane.bounds.center;
            Ray RayAt(float x) => new(centre + axis * x - toward, toward);
            bool Pick(float x, out Vector3 point)
            {
                var ray = RayAt(x);
                float distance = 2;
                bool hit = MeshPick.Closer(pane, ray, ref distance);
                point = ray.GetPoint(distance);
                return hit;
            }
            Texture2D texture = null;
            float haze = 0;
            foreach (float x in new[] { -.32f, .32f, 0f, .53f })
            {
                Assert.IsTrue(Pick(x, out var hit), x.ToString());
                damage.HitGlassWithBullet(pane, hit, toward);
                pane.GetPropertyBlock(block, 0);
                Assert.That(block.GetFloat("_WindowGrime"), Is.EqualTo(.34f));
                Assert.AreEqual(Color.cyan, block.GetColor("_Color"));
                var mask = block.GetTexture("_FractureMask") as Texture2D;
                Assert.IsTrue(mask);
                if (texture) Assert.AreSame(texture, mask);
                texture = mask;
                float next = block.GetVector("_FractureState").z;
                if (haze < damage.laminatedHaze) Assert.Greater(next, haze);
                haze = next;
                Assert.IsTrue(pane.enabled);
                Assert.IsFalse(Pick(x, out _));
                Assert.IsFalse(Pick(-.32f, out _));
                Assert.IsFalse(damage.IsGlassBroken(rear));
                Assert.AreEqual(haze >= damage.laminatedHaze, damage.WindshieldBroken);
            }
            Assert.IsFalse(Pick(.065f, out _));
            Assert.IsTrue(Pick(-.51f, out _));
            var film = Pane("Contact snow Glass_Windshield");
            car.GetComponent<VehicleSnowCover>().WipeWindshield(0, .6f);
            film.GetPropertyBlock(block);
            Assert.AreSame(texture, block.GetTexture("_FractureMask"));
            Assert.IsFalse(ShaderUtil.ShaderHasError(film.sharedMaterial.shader));
            damage.Restore();
            Assert.IsTrue(Pick(0, out _));
            Assert.IsFalse(texture);
            pane.GetPropertyBlock(block, 0);
            Assert.AreEqual(Vector4.zero, block.GetVector("_FractureState"));
            Assert.AreEqual(.34f, block.GetFloat("_WindowGrime"));
            Assert.Zero(damage.BrokenGlassCount);
        }

        [Test]
        public void CriticalTearsVaryInAreaWhileKeepingTheImpactOpen()
        {
            Spawn(Sedan);
            var pane = Pane("Glass_Windshield");
            var centre = pane.bounds.center;
            var block = new MaterialPropertyBlock();
            int smallest = int.MaxValue, largest = 0;
            // Isolate each outline at the same spot so overlaps and frame clipping
            // cannot make copies of a rotated shape look different.
            for (int hit = 5; hit < 15; hit++)
            {
                var fracture = new PaneFracture(pane);
                try
                {
                    fracture.Puncture(centre, .14f, damage.crackReach, .5f, hit, true);
                    Assert.IsTrue(PaneFracture.Open(pane, centre));
                    Assert.IsFalse(PaneFracture.Open(pane, centre + car.transform.right * .24f));
                    pane.GetPropertyBlock(block, 0);
                    var mask = (Texture2D)block.GetTexture("_FractureMask");
                    var pixels = mask.GetPixelData<byte>(0);
                    int area = 0;
                    for (int i = 1; i < pixels.Length; i += 2)
                        if (pixels[i] == 255) area++;
                    smallest = Mathf.Min(smallest, area);
                    largest = Mathf.Max(largest, area);
                }
                finally { fracture.Release(); }
            }
            Assert.Greater(largest, smallest * 1.4f);
        }

        [Test]
        public void OriginalProjectedBulletHoleSurvivesATearElsewhereUntilRepair()
        {
            Spawn(Sedan);
            var glass = Pane("Glass_Windshield");
            var marks = new BulletMarks();
            damage.laminatedCriticalHits = 2;
            try
            {
                var direction = (-car.transform.forward - Vector3.up).normalized;
                void Shoot(float x)
                {
                    var ray = new Ray(glass.bounds.center + car.transform.right * x - direction, direction);
                    float distance = 2f;
                    Assert.IsTrue(MeshPick.Closer(glass, ray, ref distance, out var normal));
                    var hit = new RaycastHit { point = ray.GetPoint(distance), normal = normal };
                    marks.Place(hit, direction, doorPart: glass);
                    marks.Update();
                }
                Shoot(-.25f);
                var decal = GameObject.Find("След пули").GetComponent<MeshRenderer>();
                Assert.AreEqual("Driving/Bullet Mark", decal.sharedMaterial.shader.name);
                var block = new MaterialPropertyBlock();
                decal.GetPropertyBlock(block);
                Assert.AreEqual(1.5f, block.GetFloat("_WebScale"));
                var mask = block.GetTexture("_FractureMask");
                Assert.IsTrue(mask);
                Shoot(.25f);
                glass.GetPropertyBlock(block, 0);
                Assert.AreSame(mask, block.GetTexture("_FractureMask"));
                Assert.IsTrue(damage.WindshieldBroken && glass.enabled && decal.enabled);
                damage.Restore();
                marks.Update();
                Assert.IsFalse(decal.enabled);
            }
            finally { marks.Dispose(); }
        }

        [Test]
        public void OverrideKeepsDamageOnMovingDoorAndRestoresDedicatedColliders()
        {
            Spawn(Sedan);
            var leaf = Pane("Glass_FL_Main");
            var rear = Pane("Glass_Rear");
            damage.temperedShatterHits = 1;
            var shape = rear.gameObject.AddComponent<BoxCollider>();
            var disabled = rear.gameObject.AddComponent<BoxCollider>();
            disabled.enabled = false;
            damage.paneOverrides = new[] { new VehicleDamage.PaneOverride { pane = leaf, type = VehicleDamage.GlassType.Laminated } };
            var point = leaf.transform.InverseTransformPoint(leaf.bounds.center);
            damage.HitGlassWithBullet(leaf, leaf.bounds.center, car.transform.right);
            car.GetComponent<VehicleInteractions>().SetPanelProgress(0, 1);
            Assert.IsTrue(PaneFracture.Open(leaf, leaf.transform.TransformPoint(point)));
            damage.HitGlassWithBullet(rear, rear.bounds.center, car.transform.forward);
            Assert.IsFalse(rear.enabled || shape.enabled);
            Assert.IsTrue(leaf.enabled && car.GetComponent<BoxCollider>().enabled);
            damage.Restore();
            Assert.IsTrue(shape.enabled && rear.enabled);
            Assert.IsFalse(disabled.enabled);
            Assert.IsFalse(PaneFracture.Open(leaf, leaf.transform.TransformPoint(point)));
        }

        [UnityTest]
        public IEnumerator ReuseCancelsPendingCrumble()
        {
            yield return new EnterPlayMode();
            Spawn(Sedan);
            var rear = Pane("Glass_Rear");
            car.GetComponent<VehicleController>().CaptureSpawnPose();
            damage.temperedShatterHits = 1;
            damage.crumbleDelay = .12f;
            damage.HitGlassWithBullet(rear, rear.bounds.center, Vector3.forward);
            Assert.IsTrue(damage.IsGlassBroken(rear) && rear.enabled);
            var block = new MaterialPropertyBlock();
            rear.GetPropertyBlock(block, 0);
            Assert.Positive(block.GetVector("_FractureState").y);
            car.GetComponent<VehicleController>().ResetVehicle();
            for (float end = Time.time + .23f; Time.time < end;) yield return null;
            Assert.IsTrue(rear.enabled);
            Assert.Zero(damage.BrokenGlassCount);
            rear.GetPropertyBlock(block, 0);
            Assert.AreEqual(Vector4.zero, block.GetVector("_FractureState"));
            Object.Destroy(car);
            yield return new ExitPlayMode();
        }
    }
}
