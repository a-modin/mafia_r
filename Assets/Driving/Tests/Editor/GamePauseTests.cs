using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class GamePauseTests
    {
        static void Pause(SceneModeSwitch controls, bool paused)
        {
            var method = typeof(SceneModeSwitch).GetMethod("SetPaused");
            Assert.That(method, Is.Not.Null, "The game needs a pause control");
            method.Invoke(controls, new object[] { paused });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ResumeRestoresPreviousSpeedAndAudioState(bool alreadyMuted)
        {
            float originalSpeed = Time.timeScale;
            bool originalAudio = AudioListener.pause;
            var controls = new GameObject("Pause test").AddComponent<SceneModeSwitch>();
            try
            {
                Time.timeScale = .5f;
                AudioListener.pause = alreadyMuted;
                Pause(controls, true);
                Pause(controls, true);
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(AudioListener.pause, Is.True);
                Pause(controls, false);
                Pause(controls, false);
                Assert.That(Time.timeScale, Is.EqualTo(.5f));
                Assert.That(AudioListener.pause, Is.EqualTo(alreadyMuted));
            }
            finally
            {
                controls.SetPaused(false);
                Object.DestroyImmediate(controls.gameObject);
                Time.timeScale = originalSpeed;
                AudioListener.pause = originalAudio;
            }
        }

        [UnityTest]
        public IEnumerator DisablingPauseControlsRestoresTheWorld()
        {
            yield return new EnterPlayMode();
            float originalSpeed = Time.timeScale;
            bool originalAudio = AudioListener.pause;
            var controls = Object.FindFirstObjectByType<SceneModeSwitch>();
            Assert.That(controls, Is.Not.Null);
            try
            {
                Time.timeScale = .75f;
                AudioListener.pause = false;
                Pause(controls, true);
                controls.enabled = false;
                Assert.That(Time.timeScale, Is.EqualTo(.75f));
                Assert.That(AudioListener.pause, Is.False);
            }
            finally
            {
                controls.SetPaused(false);
                controls.enabled = true;
                Time.timeScale = originalSpeed;
                AudioListener.pause = originalAudio;
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator FreeCameraMovesWhilePhysicsAndParticlesStayFrozen()
        {
            yield return new EnterPlayMode();
            var controls = Object.FindFirstObjectByType<SceneModeSwitch>();
            Assert.That(controls, Is.Not.Null);
            var fixture = new GameObject("Frozen world test");
            var body = fixture.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.linearVelocity = Vector3.right * 4;
            var particles = fixture.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            particles.Emit(1);
            var cameraObject = new GameObject("Pause camera test");
            cameraObject.AddComponent<Camera>();
            var camera = cameraObject.AddComponent<TopDownCamera>();
            yield return null;
            camera.SetFreeMode(true);
            Pause(controls, true);
            try
            {
                yield return null;
                var frozenPosition = body.position;
                float frozenParticleTime = particles.time;
                var cameraStart = camera.transform.position;
                for (int frame = 0; frame < 5; frame++)
                {
                    yield return null;
                    typeof(TopDownCamera).GetMethod("UpdateFreeCamera", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(camera, new object[] { new GamepadControls.Frame { Move = Vector2.up } });
                }
                Assert.That(body.position, Is.EqualTo(frozenPosition));
                Assert.That(particles.time, Is.EqualTo(frozenParticleTime));
                Assert.That(Vector3.Distance(cameraStart, camera.transform.position), Is.GreaterThan(.01f));
                Pause(controls, false);
                // A fast player loop can render several frames before the next physics step.
                float deadline = Time.realtimeSinceStartup + 1f;
                while (Time.realtimeSinceStartup < deadline && body.position == frozenPosition)
                    yield return null;
                Assert.That(Vector3.Distance(body.position, frozenPosition), Is.GreaterThan(.01f));
            }
            finally
            {
                Pause(controls, false);
                Object.Destroy(fixture);
                Object.Destroy(cameraObject);
            }
            yield return new ExitPlayMode();
        }
    }
}
