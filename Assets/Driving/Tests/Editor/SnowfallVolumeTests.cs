using NUnit.Framework;
using UnityEngine;
namespace Driving.Tests
{
    public class SnowfallVolumeTests
    {
        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator WrapVolumeChangesOnlyHorizontalPositionsAcrossBatches()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);
            yield return new UnityEngine.TestTools.EnterPlayMode();
            var obj = new GameObject("Snow volume");
            try
            {
                var snow = obj.AddComponent<ParticleSystem>();
                snow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = snow.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 2050;
                var shape = snow.shape;
                shape.scale = new Vector3(46, 1, 46);
                var volume = obj.AddComponent<SnowfallVolume>();
                var centre = obj.transform.position = new Vector3(140, 22, -120);
                var particles = new ParticleSystem.Particle[2049];
                for (int i = 0; i < particles.Length; i++)
                    particles[i] = new ParticleSystem.Particle {
                        position = new Vector3(i - 500, i % 20, -i),
                        velocity = Vector3.down, startLifetime = 5, remainingLifetime = 3, randomSeed = (uint)i + 1
                    };
                var emission = snow.emission;
                emission.enabled = false;
                main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
                snow.Play();
                snow.Emit(particles.Length);
                snow.SetParticles(particles, particles.Length);
                Assert.AreEqual(particles.Length, snow.particleCount, "Live storm before wrapping");
                yield return null;
                yield return null;
                yield return null;
                var result = new ParticleSystem.Particle[particles.Length];
                Assert.AreEqual(result.Length, snow.GetParticles(result));
                for (int i = 0; i < particles.Length; i++)
                {
                    var expected = SnowfallVolume.WrapPosition(particles[i].position, centre, 23);
                    expected.y -= particles[i].remainingLifetime - result[i].remainingLifetime;
                    Assert.Less(Vector3.Distance(expected, result[i].position), .001f);
                    Assert.AreEqual(particles[i].velocity, result[i].velocity);
                    Assert.AreEqual(particles[i].randomSeed, result[i].randomSeed);
                    Assert.Greater(result[i].remainingLifetime, 0);
                }
            }
            finally { Object.DestroyImmediate(obj); }
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }
        [Test] public void TeleportRetainsAltitudeAndKeepsExistingFlakesInsideNewArea()
        {
            var destination=new Vector3(140,22,-120);
            foreach(var p in new[]{new Vector3(-80,2,90),new Vector3(5,12,-45),new Vector3(10,21,-40)}) {
                var wrapped=SnowfallVolume.WrapPosition(p,destination,23);
                Assert.That(wrapped.y,Is.EqualTo(p.y));
                Assert.That(Mathf.Abs(wrapped.x-destination.x),Is.LessThanOrEqualTo(23));
                Assert.That(Mathf.Abs(wrapped.z-destination.z),Is.LessThanOrEqualTo(23));
            }
        }
        [Test] public void DrivingDoesNotDragFlakesAlreadyNearThePlayer()
        {
            var p=new Vector3(5,3,-40); var movedCentre=new Vector3(8,22,-44);
            Assert.That(Vector3.Distance(SnowfallVolume.WrapPosition(p,movedCentre,23),p),Is.LessThan(.0001f));
        }
    }
}
