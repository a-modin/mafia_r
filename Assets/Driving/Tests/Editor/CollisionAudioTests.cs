using System.Reflection;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class CollisionAudioTests
    {
#if ENABLE_MONO && UNITY_EDITOR_WIN
        [Test]
        public void PreparingImpactCodeDoesNotCreateVehiclesOrDebris()
        {
            var before = Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.InstanceID);
            VehicleDamage.PrepareImpactCode();
            VehicleDamage.PrepareImpactCode();
            CollectionAssert.AreEqual(before, Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.InstanceID));
        }
#endif
        [Test]
        public void ImpactBanksAreReadyBeforeDrivingAndSharedOnRestart()
        {
            VehicleAudio.PrepareImpactSounds();
            var banks = (System.Collections.Generic.Dictionary<string, AudioClip[]>)typeof(VehicleAudio)
                .GetField("impactBanks", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            foreach (var bank in new[] { "CarLight", "CarHeavy", "TreeLight", "TreeHeavy", "Light", "Heavy",
                "WallLight", "WallHeavy", "CarBody/Light", "CarBody/Heavy", "Headlight", "Hood", "Windshield" })
            {
                Assert.AreEqual(3, banks[bank].Length, bank);
                foreach (var clip in banks[bank]) Assert.IsTrue(clip, bank);
            }
            var hood = banks["Hood"];
            VehicleAudio.PrepareImpactSounds();
            Assert.AreSame(hood, banks["Hood"]);
        }

        [UnityTest]
        public IEnumerator BurningAndExplodingDoNotCreateAudioEmitters()
        {
            yield return new EnterPlayMode();
            var car = new GameObject("Fire audio test");
            car.transform.position = Vector3.up * 100;
            car.AddComponent<VehicleController>().enabled = false;
            car.AddComponent<BoxCollider>();
            var damage = car.AddComponent<VehicleDamage>();
            damage.SetPreviewFireLevel(20);
            yield return null;
            Assert.IsEmpty(car.GetComponentsInChildren<AudioSource>(true));
            damage.Explode(0);
            Assert.IsTrue(damage.HasExploded);
            Assert.IsNull(GameObject.Find("Car explosion"));
            yield return null;
            Assert.IsEmpty(car.GetComponentsInChildren<AudioSource>(true));
            Object.Destroy(car);
            yield return new ExitPlayMode();
        }

        [TestCase(0f, 0, false)]
        [TestCase(1.24f, 0, false)]
        [TestCase(1.25f, 1, false)]
        [TestCase(7.99f, 1, false)]
        [TestCase(8f, 2, false)]
        [TestCase(15f, 2, false)]
        [TestCase(15f, 0, true)]
        public void CollisionSeveritySelectsSoundBank(float impactSpeed, int expected, bool groundContact)
        {
            var classify = typeof(VehicleAudio).GetMethod("ClassifyCollision", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(classify, Is.Not.Null, "VehicleAudio needs a collision sound selector");
            var normal = groundContact ? Vector3.up : Vector3.forward;
            Assert.That((int)classify.Invoke(null, new object[] { impactSpeed, normal }), Is.EqualTo(expected));
        }

        [TestCase("Light")]
        [TestCase("Heavy")]
        [TestCase("CarLight")]
        [TestCase("CarHeavy")]
        [TestCase("TreeLight")]
        [TestCase("TreeHeavy")]
        [TestCase("WallLight")]
        [TestCase("WallHeavy")]
        [TestCase("Hood")]
        [TestCase("Windshield")]
        public void SoundBankContainsThreeDistinctMonoTakes(string band)
        {
            var clips = Resources.LoadAll<AudioClip>($"VAZ2107Impacts/{band}");
            Assert.That(clips, Has.Length.EqualTo(3));
            var names = new System.Collections.Generic.HashSet<string>();
            foreach (var clip in clips)
            {
                Assert.That(names.Add(clip.name), Is.True);
                Assert.That(clip.channels, Is.EqualTo(1));
                Assert.That(clip.length, Is.InRange(.15f, 1f));
            }
        }

        [Test]
        public void HeadlightBankContainsThreeShortMonoTakes()
        {
            var clips = Resources.LoadAll<AudioClip>("VAZ2107Impacts/Headlight");
            Assert.That(clips, Has.Length.EqualTo(3));
            foreach (var clip in clips)
            {
                Assert.That(clip.channels, Is.EqualTo(1));
                Assert.That(clip.length, Is.InRange(.10f, .35f));
            }
        }

        [TestCase("Light")]
        [TestCase("Heavy")]
        public void CarBodyLayerHasThreeShortMonoTakes(string band)
        {
            var clips = Resources.LoadAll<AudioClip>($"VAZ2107Impacts/CarBody/{band}");
            Assert.That(clips, Has.Length.EqualTo(3));
            foreach (var clip in clips)
            {
                Assert.That(clip.channels, Is.EqualTo(1));
                Assert.That(clip.length, Is.InRange(.15f, .5f));
            }
        }

        [TestCase("Pole", "")]
        [TestCase("Street light", "")]
        [TestCase("Perimeter street light", "")]
        [TestCase("Parking crash-test street light", "")]
        [TestCase("Фонарь", "")]
        [TestCase("Дерево", "Tree")]
        [TestCase("Snow birch · 24", "Tree")]
        [TestCase("District streets and lawns", "Wall")]
        public void ImpactMaterialUsesColliderParent(string parent, string bank)
        {
            var root = new GameObject(parent);
            try
            {
                var child = new GameObject("Collider");
                child.transform.SetParent(root.transform);
                Assert.That(VehicleAudio.ImpactMaterial(child.AddComponent<BoxCollider>()), Is.EqualTo(bank));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [UnityTest]
        public IEnumerator PoleKeepsOriginalGainAndOtherSurfacesAddBodyCrush()
        {
            yield return new EnterPlayMode();
            var surface = new GameObject("Parking crash-test street light");
            var collider = surface.AddComponent<BoxCollider>();
            try
            {
                foreach (string name in new[] { "Parking crash-test street light", "Snow birch · 8", "Скамейка" })
                {
                    surface.name = name;
                    var car = new GameObject("Test car");
                    try
                    {
                        car.AddComponent<VehicleInteractions>().useZhiguliDrivingPose = true;
                        var audio = car.AddComponent<VehicleAudio>();
                        audio.PlayCollision(18f, Vector3.zero, Vector3.back, collider);
                        var impact = car.transform.Find("Collision audio").GetComponent<AudioSource>();
                        var body = car.transform.Find("Car body impact audio");
                        if (name == "Parking crash-test street light")
                        {
                            Assert.That(impact.clip.name, Does.StartWith("ImpactHeavy"));
                            Assert.That(impact.volume, Is.EqualTo(.94f).Within(.001f));
                            Assert.That(body, Is.Null);
                        }
                        else
                        {
                            Assert.That(body.GetComponent<AudioSource>().clip.name, Does.StartWith("CarBodyHeavy"));
                            Assert.That(car.transform.Find("Windshield audio"), Is.Null);
                            Assert.That(car.transform.Find("Headlight break audio"), Is.Null);
                        }
                    }
                    finally { Object.Destroy(car); }
                }
            }
            finally { Object.Destroy(surface); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator VehicleCollisionAddsBodyLayerAtTheSameContactAsTheOriginalImpact()
        {
            yield return new EnterPlayMode();
            var parked = new GameObject("Collision test parked car");
            var car = new GameObject("Collision test moving Zhiguli");
            try
            {
                var origin = new Vector3(200f, 100f, 200f);
                parked.transform.position = origin;
                parked.AddComponent<BoxCollider>();
                parked.AddComponent<Rigidbody>().isKinematic = true;
                parked.AddComponent<VehicleController>();
                car.transform.position = origin - Vector3.right * 1.2f;
                car.AddComponent<BoxCollider>();
                var body = car.AddComponent<Rigidbody>();
                body.useGravity = false;
                car.AddComponent<VehicleInteractions>().useZhiguliDrivingPose = true;
                car.AddComponent<VehicleDamage>();
                var audio = car.AddComponent<VehicleAudio>();
                Physics.SyncTransforms();
                body.linearVelocity = Vector3.right * 3f;

                var deadline = Time.fixedTime + .5f;
                while (!car.transform.Find("Collision audio") && Time.fixedTime < deadline)
                    yield return new WaitForFixedUpdate();
                var impact = car.transform.Find("Collision audio").GetComponent<AudioSource>();
                Assert.That(impact.clip.name, Does.StartWith("CarLight"));
                var layerObject = car.transform.Find("Car body impact audio");
                Assert.That(layerObject, Is.Not.Null, "A hit on a parked car should add the sheet-metal layer.");
                var layer = layerObject.GetComponent<AudioSource>();
                Assert.That(layer.clip.name, Does.StartWith("CarBodyLight"));
                Assert.That(layer.volume, Is.Positive.And.LessThan(impact.volume));
                Assert.That(layer.transform.position, Is.EqualTo(impact.transform.position));
                VehicleAudio.SetPerspective(layer, audio, true);
                Assert.That(layer.spatialBlend, Is.EqualTo(1f));

                body.position = origin - Vector3.right * 2f;
                body.linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                body.linearVelocity = Vector3.right * 13f;
                deadline = Time.fixedTime + .5f;
                while (!impact.clip.name.StartsWith("CarHeavy") && Time.fixedTime < deadline)
                    yield return new WaitForFixedUpdate();
                Assert.That(impact.clip.name, Does.StartWith("CarHeavy"));
                Assert.That(layer.clip.name, Does.StartWith("CarBodyHeavy"));
            }
            finally
            {
                Object.Destroy(car);
                Object.Destroy(parked);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator HoodSoundsOnlyOnNewDeformation()
        {
            yield return new EnterPlayMode();
            var car = new GameObject("Hood sound test");
            try
            {
                car.AddComponent<VehicleInteractions>().useZhiguliDrivingPose = true;
                car.AddComponent<VehicleAudio>();
                var hood = GameObject.CreatePrimitive(PrimitiveType.Cube);
                hood.name = "Hood";
                hood.transform.SetParent(car.transform, false);
                hood.transform.localPosition = Vector3.forward;
                var damage = car.AddComponent<VehicleDamage>();
                var point = car.transform.TransformPoint(0f, 0f, 1.5f);
                damage.ApplyImpact(point, Vector3.back, 3f);
                Assert.That(car.transform.Find("Hood audio"), Is.Null);
                damage.ApplyImpact(point, Vector3.back, 16f);
                var source = car.transform.Find("Hood audio").GetComponent<AudioSource>();
                Assert.That(source.clip.name, Does.StartWith("Hood"));
                source.clip = null;
                damage.ApplyImpact(point, Vector3.back, 3f);
                Assert.That(source.clip, Is.Null);
            }
            finally { Object.Destroy(car); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator WallCollisionsSelectLightAndHeavyTakesWithEngineOff()
        {
            yield return new EnterPlayMode();
            var wall = new GameObject("Collision test wall");
            var car = new GameObject("Collision test Zhiguli");
            try
            {
                var origin = new Vector3(200f, 100f, 200f);
                wall.transform.position = origin;
                wall.AddComponent<BoxCollider>().size = new Vector3(1f, 8f, 8f);
                car.transform.position = origin - Vector3.right * 1.2f;
                car.AddComponent<BoxCollider>();
                var body = car.AddComponent<Rigidbody>();
                body.useGravity = false;
                var controls = car.AddComponent<VehicleInteractions>();
                controls.useZhiguliDrivingPose = true;
                car.GetComponent<VehicleController>().SetEngineRunning(false);
                var lensObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
                lensObject.name = "Headlight";
                lensObject.transform.SetParent(car.transform, false);
                lensObject.transform.localPosition = new Vector3(.5f, .1f, 0f);
                lensObject.transform.localScale = Vector3.one * .12f;
                lensObject.GetComponent<Collider>().enabled = false;
                var lens = lensObject.GetComponent<Renderer>();
                var pane = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pane.name = "Glass_Windshield";
                pane.transform.SetParent(car.transform, false);
                pane.GetComponent<Collider>().enabled = false;
                var damage = car.AddComponent<VehicleDamage>();
                car.AddComponent<VehicleAudio>();
                Physics.SyncTransforms();
                body.linearVelocity = Vector3.right * 3f;

                var deadline = Time.fixedTime + .5f;
                while (!car.transform.Find("Collision audio") && Time.fixedTime < deadline)
                    yield return new WaitForFixedUpdate();
                var emitter = car.transform.Find("Collision audio");
                Assert.That(emitter, Is.Not.Null, "A real light hit should create the impact audio source.");
                var source = emitter.GetComponent<AudioSource>();
                Assert.That(source.clip.name, Does.StartWith("WallLight"));
                Assert.That(source.spatialBlend, Is.EqualTo(1f));
                Assert.That(damage.IsLampBroken(lens), Is.False);
                Assert.That(car.transform.Find("Windshield audio"), Is.Null);
                Assert.That(car.transform.Find("Headlight break audio"), Is.Null);

                body.position = origin - Vector3.right * 2f;
                body.linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                body.linearVelocity = Vector3.right * 13f;
                deadline = Time.fixedTime + .5f;
                while (!source.clip.name.StartsWith("WallHeavy") && Time.fixedTime < deadline)
                    yield return new WaitForFixedUpdate();
                Assert.That(source.clip.name, Does.StartWith("WallHeavy"));
                Assert.That(car.transform.Find("Car body impact audio").GetComponent<AudioSource>().clip.name, Does.StartWith("CarBodyHeavy"));
                Assert.That(damage.IsLampBroken(lens), Is.True);
                var glassEmitter = car.transform.Find("Headlight break audio");
                Assert.That(glassEmitter, Is.Not.Null, "Breaking the lamp must add a separate glass sound.");
                var glass = glassEmitter.GetComponent<AudioSource>();
                Assert.That(glass.clip.name, Does.StartWith("HeadlightBreak"));
                var windshield = car.transform.Find("Windshield audio").GetComponent<AudioSource>();
                Assert.That(windshield.clip.name, Does.StartWith("Windshield"));
                windshield.clip = null;
                var firstBreak = glass.clip;
                Vector3 point = lens.transform.position;
                damage.ApplyImpact(point, Vector3.left, 13f);
                Assert.That(glass.clip, Is.SameAs(firstBreak), "A lamp that is already broken must stay silent.");
                Assert.That(windshield.clip, Is.Null);
                damage.Restore();
                damage.ApplyImpact(point, Vector3.left, 13f);
                Assert.That(windshield.clip, Is.Not.Null);
                Assert.That(glass.clip, Is.Not.SameAs(firstBreak), "A repaired lamp can break again and should use a different take.");
            }
            finally
            {
                Object.Destroy(car);
                Object.Destroy(wall);
            }
            yield return new ExitPlayMode();
        }
    }
}
