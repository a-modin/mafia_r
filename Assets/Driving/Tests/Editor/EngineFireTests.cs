using System.Collections;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class EngineFireTests
    {
        [UnityTest]
        public IEnumerator BulletsSmokeThenIgniteEngineOrInstantlyExplodeTank()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var driver = Object.FindFirstObjectByType<SparringArena>().GetComponent<VehicleInput>();
            var car = driver.vehicles[0].transform;
            var damage = car.GetComponent<VehicleDamage>();
            var trace = new BulletTrace();
            var marks = new BulletMarks(trace);
            void Shoot(Vector3 origin, Vector3 direction)
            {
                var ray = new Ray(car.TransformPoint(origin), car.TransformDirection(direction));
                var hits = trace.Sweep(ray, 3f, driver.walker.transform);
                Assert.IsNotEmpty(hits);
                var contact = hits[0];
                Assert.AreEqual(car, contact.body.transform);
                marks.Place(contact.hit, ray.direction, 0f, contact.part);
            }
            void Hood() => Shoot(new Vector3(0f, 2f, 1.5f), Vector3.down);
            const string smoke = "Smoke from damaged hood";
            try
            {
                for (int i = 0; i < 8; i++) Shoot(new Vector3(2f, .65f, 0f), Vector3.left);
                Hood();
                Hood();
                Assert.IsNull(car.Find(smoke));
                damage.Restore();
                Hood();
                Hood();
                Assert.IsFalse(car.Find(smoke));
                Hood();
                Assert.IsTrue(car.Find(smoke).GetComponent<ParticleSystem>().isEmitting);
                for (int i = 3; i < 7; i++) Hood();
                Assert.IsTrue(damage.CanStartFire);
                Hood();
                Assert.IsFalse(damage.CanStartFire);
                Assert.IsFalse(damage.HasExploded);
                for (float until = Time.time + 5f; Time.time < until && damage.BurningPercent <= 0f;)
                {
                    Hood();
                    yield return null;
                }
                Assert.Positive(damage.BurningPercent);
                Assert.IsFalse(damage.HasExploded);
                for (float until = Time.time + 35f; Time.time < until && !damage.HasExploded;)
                    yield return null;
                Assert.IsTrue(damage.HasExploded);
                damage.Restore();
                yield return null;
                Assert.IsFalse(damage.HasExploded);
                Shoot(new Vector3(2f, .72f, -1.87f), Vector3.left);
                Assert.IsTrue(damage.HasExploded);
            }
            finally
            {
                marks.Dispose();
                trace.Dispose();
            }
            yield return new ExitPlayMode();
        }

        [Test]
        public void HoodSmokeClearsWindshieldAndRoofWithoutPullingHigherSmokeDown()
        {
            var vent = new Vector3(7f, 1f, -3f);
            var particles = new ParticleSystem.Particle[4];
            particles[0].position = vent;
            particles[1].position = vent + Vector3.right * .4f;
            particles[2].position = vent + Vector3.right * 2f;
            particles[3].position = particles[2].position + Vector3.up * 2f;
            Assert.IsTrue(HoodSmoke.LiftParticles(particles, 4, vent, Vector3.up, Vector3.right));
            Assert.AreEqual(vent, particles[0].position);
            Assert.That(particles[1].position.y - vent.y, Is.InRange(.5f, .75f));
            Assert.That(particles[2].position.y - vent.y, Is.GreaterThan(.8f));
            Assert.AreEqual(vent.y + 2f, particles[3].position.y);
        }

        [UnityTest]
        public IEnumerator ManualIgnitionGoesFromWispsToBlackSmokeThenFire()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneModeSwitch.DamagePath);
            var car = Object.FindFirstObjectByType<DamagePlayground>().driver.vehicle;
            var damage = car.GetComponent<VehicleDamage>();
            damage.StartFire();
            var smoke = car.transform.Find("Smoke from damaged hood").GetComponent<ParticleSystem>();
            Assert.That(smoke.emission.rateOverTime.constant, Is.InRange(1f, 6f));

            // Simulate a script reload with the native emitter still running.
            var buffer = typeof(VehicleDamage).GetField("hoodParticles",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            buffer.SetValue(damage, null);
            yield return null;
            var restored = (ParticleSystem.Particle[])buffer.GetValue(damage);
            Assert.That(restored, Has.Length.EqualTo(smoke.main.maxParticles));
            yield return null;
            Assert.That(buffer.GetValue(damage), Is.SameAs(restored));
            Assert.That(damage.CanStartFire, Is.False);
            damage.StartFire();
            for (float until = Time.time + 3.5f; Time.time < until;) yield return null;
            Assert.That(smoke.emission.rateOverTime.constant, Is.GreaterThan(25f));
            Assert.That(smoke.transform.Find("Engine bay flames"), Is.Null);
            for (float until = Time.time + 4f; Time.time < until && !smoke.transform.Find("Engine bay flames");)
                yield return null;
            Assert.That(smoke.transform.Find("Engine bay flames"), Is.Not.Null);
            Assert.That(smoke.isEmitting);
            damage.Restore();
            Assert.That(damage.CanStartFire);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator MovingEngineFireFlowsOverTheRoofWithBrokenGlass()
        {
            if (!FireVolume.Supported || !SystemInfo.supportsAsyncGPUReadback) Assert.Ignore("Requires GPU volume readback");
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneModeSwitch.DamagePath);
            var car = Object.FindFirstObjectByType<DamagePlayground>().driver.vehicle;
            car.GetComponent<Rigidbody>().isKinematic = true;
            car.transform.SetPositionAndRotation(new Vector3(100,20,100), Quaternion.Euler(0,90,0));
            var damage = car.GetComponent<VehicleDamage>();
            for (int i = 0; i < 3; i++)
                damage.ApplyImpact(car.transform.TransformPoint(0,.7f,2), -car.transform.forward, 24);
            for (float until = Time.time + 6.3f; Time.time < until;) yield return null;
            var volume = car.GetComponentInChildren<FireVolume>();
            Assert.That(volume, Is.Not.Null);
            foreach (var mesh in car.GetComponentsInChildren<MeshRenderer>(true))
                if (mesh.name == "Glass_Windshield") mesh.enabled = false;
            for (int i = 0; i < 75; i++)
            {
                car.transform.position += car.transform.forward * (12f * FireVolume.StepTime);
                Physics.SyncTransforms();
                volume.Step();
            }

            Color Sample(Vector3 localMin, Vector3 localMax)
            {
                var a = car.transform.TransformPoint(localMin) - volume.Source;
                var b = car.transform.TransformPoint(localMax) - volume.Source;
                return FireVolumeTests.MeanGas(volume, Vector3.Min(a,b), Vector3.Max(a,b));
            }
            var source = car.transform.InverseTransformPoint(volume.Source);
            var grille = car.transform.Find("VAZ2107 Visual/Grille").GetComponent<MeshFilter>();
            var grilleCentre = car.transform.InverseTransformPoint(grille.transform.TransformPoint(grille.sharedMesh.bounds.center));
            Assert.That(source.z, Is.LessThan(grilleCentre.z), "The base must remain behind the crushed grille");
            var baseGas = Sample(source + new Vector3(-.08f,-.04f,-.05f), source + new Vector3(.08f,.08f,.05f));
            Assert.That(baseGas.r, Is.GreaterThan(.39f), "The fire must reach the surface of the engine bay");
            var cabin = Sample(new Vector3(-.48f,1.05f,-.6f), new Vector3(.48f,1.36f,.4f));
            var dashboard = Sample(new Vector3(-.35f,1.11f,.76f), new Vector3(.35f,1.23f,.88f));
            var windshield = Sample(new Vector3(-.24f,1.37f,.78f), new Vector3(.24f,1.55f,.96f));
            var roof = Sample(new Vector3(-.26f,1.50f,-.40f), new Vector3(.26f,1.75f,.12f));
            Assert.That(cabin.r + cabin.g, Is.EqualTo(0f), "Cabin must exclude both heat and soot");
            Assert.That(dashboard.r + dashboard.g, Is.EqualTo(0f), "The open windscreen must divert flow above the dashboard");
            Assert.That(windshield.r, Is.GreaterThan(.39f), "Flame should climb the outside of the windshield");
            Assert.That(roof.r, Is.LessThan(.25f), "The long plume over the centre of the roof should have cooled to smoke");
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator EngineDamageProgressesFromWispsToFireAndRepairs()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneModeSwitch.DamagePath);
            var car = Object.FindFirstObjectByType<DamagePlayground>().driver.vehicle;
            var damage = car.GetComponent<VehicleDamage>();
            var nose = car.transform.TransformPoint(new Vector3(0,.7f,2));
            var push = -car.transform.forward;
            damage.ApplyImpact(car.transform.TransformPoint(Vector3.back * 2), -push, 18);
            damage.ApplyImpact(nose, push, 4);
            Assert.IsNull(car.transform.Find("Smoke from damaged hood"));
            damage.ApplyImpact(nose, push, 10);
            var smoke = car.transform.Find("Smoke from damaged hood").GetComponent<ParticleSystem>();
            Assert.That(smoke.emission.rateOverTime.constant, Is.InRange(1f,6f));
            damage.ApplyImpact(nose, push, 12);
            Assert.That(smoke.emission.rateOverTime.constant, Is.EqualTo(13f));
            Assert.IsNull(smoke.transform.Find("Engine bay flames"));
            damage.ApplyImpact(nose, push, 24);
            Assert.That(smoke.emission.rateOverTime.constant, Is.GreaterThan(25f));
            Assert.IsTrue(smoke.isEmitting);
            Assert.That(smoke.emission.rateOverTime.constant, Is.GreaterThan(25f), "Critical smoke emission starts on the impact frame");
            Assert.IsNull(smoke.transform.Find("Engine bay flames"));
            for (float until = Time.time + 1.4f; Time.time < until;) yield return null;
            Assert.IsNull(smoke.transform.Find("Engine bay flames"));
            damage.ApplyImpact(car.transform.TransformPoint(0,.7f,2), -car.transform.forward, 10);
            Assert.IsNull(smoke.transform.Find("Engine bay flames"));
            damage.ApplyImpact(nose, push, 24);
            for (float until = Time.time + .8f; Time.time < until;) yield return null;
            Assert.IsNull(smoke.transform.Find("Engine bay flames"), "The latest engine impact must get a full smoke interval");
            for (float until = Time.time + 1.6f; !smoke.transform.Find("Engine bay flames") && Time.time < until;)
            {
                Assert.That(smoke.isEmitting && smoke.particleCount > 0);
                yield return null;
            }
            var fire = smoke.transform.Find("Engine bay flames");
            Assert.That(fire, Is.Not.Null);
            Assert.That(smoke.isEmitting && smoke.particleCount > 0, "Smoke must overlap the first flame frame");
            var firelight = fire.GetComponentInChildren<Light>();
            Assert.That(firelight.enabled);
            float initialLight = firelight.intensity;
            Assert.That(initialLight, Is.Positive);
            for (float until = Time.time + 4.1f; Time.time < until;) yield return null;
            Assert.That(firelight.intensity, Is.GreaterThan(initialLight * 1.5f));
            if (FireVolume.Supported)
            {
                var volume = fire.GetComponent<FireVolume>();
                Assert.That(volume && volume.Gas.IsCreated());
                Assert.That(smoke.isEmitting && smoke.particleCount > 0);
                if (SystemInfo.supportsAsyncGPUReadback)
                {
                    for (int i = 0; i < 23; i++) volume.Step();
                    Assert.That(FireVolumeTests.Soot(volume, new Vector3(-.3f,.15f,-.3f), new Vector3(.3f,.55f,.3f)), Is.GreaterThan(.005f));
                }
                car.transform.SetPositionAndRotation(car.transform.position + Vector3.right*3f, Quaternion.Euler(0,90,12));
                yield return null;
                var light = fire.GetComponentInChildren<Light>();
                var expected = smoke.transform.position + smoke.transform.up*.12f;
                Assert.That(Vector3.Distance(light.transform.position, expected), Is.LessThan(.05f));
                Assert.That(Quaternion.Angle(fire.rotation, Quaternion.identity), Is.LessThan(1f));
            }
            else
            {
                var flames = fire.GetComponent<ParticleSystem>();
                Assert.That(flames.isPlaying && smoke.isEmitting);
                Assert.That(flames.GetComponent<ParticleSystemRenderer>().sharedMaterial.mainTexture, Is.Not.Null);
                for (int i = 0; i < 90 && flames.particleCount < 3; i++) yield return null;
                Assert.That(flames.particleCount, Is.GreaterThanOrEqualTo(3));
                Assert.That(smoke.particleCount, Is.Positive);
            }
            Assert.That(smoke.transform.childCount, Is.EqualTo(1));
            damage.Restore();
            yield return null;
            Assert.That(smoke == null && fire == null);
            for (int i = 0; i < 3; ++i)
                damage.ApplyImpact(car.transform.TransformPoint(0,.7f,2), -car.transform.forward, 24f);
            Assert.IsNotNull(car.transform.Find("Smoke from damaged hood"));
            damage.Restore();
            for (float until = Time.time + 2.2f; Time.time < until;) yield return null;
            Assert.IsNull(car.transform.Find("Smoke from damaged hood"));
            yield return new ExitPlayMode();
        }
    }
}
