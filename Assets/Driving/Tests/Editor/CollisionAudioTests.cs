using System.Reflection;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class CollisionAudioTests
    {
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
                Assert.That(impact.clip.name, Does.StartWith("ImpactLight"));
                var layerObject = car.transform.Find("Car body impact audio");
                Assert.That(layerObject, Is.Not.Null, "A hit on a parked car should add the metal and glass layer.");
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
                while (!impact.clip.name.StartsWith("ImpactHeavy") && Time.fixedTime < deadline)
                    yield return new WaitForFixedUpdate();
                Assert.That(impact.clip.name, Does.StartWith("ImpactHeavy"));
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
                Assert.That(source.clip.name, Does.StartWith("ImpactLight"));
                Assert.That(source.spatialBlend, Is.EqualTo(1f));
                Assert.That(damage.IsLampBroken(lens), Is.False);
                Assert.That(car.transform.Find("Headlight break audio"), Is.Null);

                body.position = origin - Vector3.right * 2f;
                body.linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                body.linearVelocity = Vector3.right * 13f;
                deadline = Time.fixedTime + .5f;
                while (!source.clip.name.StartsWith("ImpactHeavy") && Time.fixedTime < deadline)
                    yield return new WaitForFixedUpdate();
                Assert.That(source.clip.name, Does.StartWith("ImpactHeavy"));
                Assert.That(car.transform.Find("Car body impact audio"), Is.Null);
                Assert.That(damage.IsLampBroken(lens), Is.True);
                var glassEmitter = car.transform.Find("Headlight break audio");
                Assert.That(glassEmitter, Is.Not.Null, "Breaking the lamp must add a separate glass sound.");
                var glass = glassEmitter.GetComponent<AudioSource>();
                Assert.That(glass.clip.name, Does.StartWith("HeadlightBreak"));
                var firstBreak = glass.clip;
                Vector3 point = lens.transform.position;
                damage.ApplyImpact(point, Vector3.left, 13f);
                Assert.That(glass.clip, Is.SameAs(firstBreak), "A lamp that is already broken must stay silent.");
                damage.Restore();
                damage.ApplyImpact(point, Vector3.left, 13f);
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
