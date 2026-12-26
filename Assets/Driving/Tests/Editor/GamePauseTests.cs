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

        [UnityTest]
        public IEnumerator SlowMotionAdjustsPhysicsAndCanBeChangedWhilePaused()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            float speed = Time.timeScale, step = Time.fixedDeltaTime;
            var controls = Object.FindFirstObjectByType<SceneModeSwitch>();
            try
            {
                Assert.IsTrue(SceneModeSwitch.OverTimeControls(SceneModeSwitch.SlowRect.center));
                controls.SetSlowMotion(true, 25);
                Assert.That(Time.timeScale, Is.EqualTo(speed * .25f).Within(.00001f));
                Assert.That(Time.fixedDeltaTime, Is.EqualTo(step * .25f).Within(.00001f));
                controls.SetPaused(true);
                controls.SetSlowMotion(true, 5);
                Assert.IsTrue(SceneModeSwitch.IsPaused);
                Assert.AreEqual(0f, Time.timeScale);
                controls.SetPaused(false);
                Assert.That(Time.timeScale, Is.EqualTo(speed * .05f).Within(.00001f));
                controls.SetSlowMotion(false, 5);
                Assert.AreEqual(speed, Time.timeScale);
                Assert.That(Time.fixedDeltaTime, Is.EqualTo(step).Within(.000001f));
                controls.SetSlowMotion(true, 40);
                controls.SetPaused(true);
                controls.enabled = false;
                Assert.AreEqual(speed, Time.timeScale);
                Assert.That(Time.fixedDeltaTime, Is.EqualTo(step).Within(.000001f));
            }
            finally
            {
                controls.SetPaused(false);
                controls.SetSlowMotion(false, 25);
                controls.enabled = true;
                Time.timeScale = speed;
                Time.fixedDeltaTime = step;
            }
            yield return new ExitPlayMode();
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
        public IEnumerator PausedFreeCameraPreservesPistolAndReloadPose()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SelectPistol(true);
            yield return SparringArenaTests.WaitForWeapon(arena);
            var controls = Object.FindFirstObjectByType<SceneModeSwitch>();
            var camera = Camera.main.GetComponent<TopDownCamera>();
            var rig = arena.GetComponent<VehicleInput>().walker.animator;
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var weapon = arena.Pistol.Weapon;
            var left = rig.GetBoneTransform(HumanBodyBones.LeftHand);
            var right = rig.GetBoneTransform(HumanBodyBones.RightHand);
            var ammo = arena.Shots.Ammo;
            Assert.IsTrue(arena.AimingPistol);
            Assert.IsTrue(ammo.BeginReload());
            arena.Shots.Advance(.94f);
            yield return null;
            var spare = weapon.Find("Запасной магазин");
            var leftStart = left.position;
            var rightStart = right.position;
            var gunStart = weapon.rotation;
            float time = ammo.ReloadTime;
            controls.SetPaused(true);
            try
            {
                yield return null;
                camera.SetFreeMode(true);
                var start = camera.transform.position;
                for (int i = 0; i < 5; i++)
                {
                    camera.MoveFreeCamera(camera.transform, new GamepadControls.Frame
                        { Move = Vector2.up, Look = Vector2.right }, .03f, true);
                    yield return null;
                    Assert.IsTrue(spare.gameObject.activeInHierarchy);
                    Assert.AreEqual(time, ammo.ReloadTime);
                    Assert.Less(Vector3.Distance(leftStart, left.position), .001f);
                    Assert.Less(Vector3.Distance(rightStart, right.position), .001f);
                    Assert.Less(Quaternion.Angle(gunStart, weapon.rotation), .1f);
                }
                Assert.Greater(Vector3.Distance(start, camera.transform.position), .01f);
                camera.SetFreeMode(false);
                yield return null;
                Assert.IsTrue(spare.gameObject.activeInHierarchy);
                Assert.AreEqual(time, ammo.ReloadTime);
            }
            finally
            {
                camera.SetFreeMode(false);
                controls.SetPaused(false);
            }
            yield return null;
            yield return null;
            Assert.Greater(ammo.ReloadTime, time);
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
