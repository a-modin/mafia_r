using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine;

namespace Driving.Tests
{
    public class SparringArenaTests
    {
        [UnityTest]
        public IEnumerator HeroCanTurnInGuardAndStepAlongScreenAxes()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.SparringPath);
            yield return new EnterPlayMode();
            yield return null;
            var hero = Object.FindFirstObjectByType<WalkingPlayer>();
            Assert.IsTrue(hero.animator.isHuman);
            hero.Strike();
            Assert.IsTrue(hero.Attacking);
            var camera = Camera.main;
            Assert.IsFalse(camera.orthographic);
            float Distance() => Vector3.Distance(camera.transform.position, hero.transform.position + Vector3.up);
            Assert.AreEqual(10.3f, Distance(), .01f);
            hero.Arena.Zoom(1, 1f);
            Assert.Less(Distance(), 10.3f);
            hero.Arena.Zoom(-1, 1f);
            Assert.AreEqual(10.3f, Distance(), .01f);
            hero.Arena.Zoom(50, 1f);
            Assert.AreEqual(5.5f, Distance(), .01f);
            hero.Arena.Zoom(-50, 1f);
            Assert.AreEqual(19f, Distance(), .01f);
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(Resources.Load<Shader>("SparringFloor")));
            var size = hero.Arena.transform.Find("Пол").GetComponent<Collider>().bounds.size;
            Assert.AreEqual(18f * 18f * 20f, size.x * size.z, .01f);
            for (int i = 0; i < 4; i++)
            {
                var direction = Quaternion.Euler(0, i * 90, 0) * Vector3.forward;
                Assert.IsTrue(Physics.Raycast(hero.transform.position + Vector3.up * .15f, direction, out var wall, 42f));
                Assert.AreEqual(size.x * .5f - .2f, wall.distance, .01f);
            }
            var pixel = camera.WorldToScreenPoint(hero.transform.position + Vector3.up + Vector3.right);
            hero.Arena.FacePointer(hero.transform, pixel);
            var start = hero.transform.position;
            hero.MoveKeyboard(Vector2.up, camera.transform.rotation, .05f, false, false, false);
            Assert.Greater(hero.transform.position.z, start.z);
            Assert.Greater(hero.transform.forward.x, .99f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator SchemesSeparateCameraFromAttackAndKeepNormalPlayback()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.SparringPath);
            yield return new EnterPlayMode();
            yield return null;
            var hero = Object.FindFirstObjectByType<WalkingPlayer>();
            var arena = hero.Arena;
            var camera = Camera.main.transform;
            var start = hero.transform.position;
            hero.MoveWithStick(Vector2.up, Quaternion.identity, .1f);
            Assert.AreEqual(.11f, hero.transform.position.z - start.z, .001f);
            Assert.AreEqual(1f, hero.animator.speed);
            Assert.IsFalse(hero.animator.GetBool("Running"));
            hero.MoveWithStick(Vector2.zero, Quaternion.identity, .05f);
            Assert.AreEqual(1f, hero.animator.speed);
            foreach (var scheme in new[] { SparringArena.Scheme.Fixed, SparringArena.Scheme.Drag })
            {
                arena.Select(scheme);
                arena.Look(Vector2.right * 30);
                Assert.AreEqual(0f, camera.eulerAngles.y, .01f);
            }
            arena.Select(SparringArena.Scheme.Auto);
            arena.Look(Vector2.right * 30);
            Assert.AreEqual(90f, camera.eulerAngles.y, .01f);
            hero.Strike();
            arena.ApplyAim(Vector2.zero);
            Assert.Greater(hero.transform.forward.z, .99f);
            arena.Look(Vector2.up * 30);
            arena.ApplyAim(Vector2.zero);
            Assert.AreEqual(90f, camera.eulerAngles.y, .01f);
            Assert.Greater(hero.transform.forward.x, .1f);
            arena.Select(SparringArena.Scheme.Movement);
            arena.ApplyAim(Vector2.down);
            Assert.Less(hero.transform.forward.x, -.99f);
            arena.Look(Vector2.right * 30);
            Assert.AreEqual(180f, camera.eulerAngles.y, .01f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PlaygroundWalkersKeepNormalPlaybackAtSlowerPace()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.RagdollPath);
            yield return new EnterPlayMode();
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            int moving = 0;
            foreach (var walker in Object.FindObjectsByType<WalkingPlayer>(FindObjectsSortMode.None))
            {
                float speed = walker.GroundVelocity.magnitude;
                if (speed < .5f) continue;
                Assert.AreEqual(1f, walker.animator.speed);
                Assert.AreEqual(1.1f, walker.walkSpeed);
                Assert.LessOrEqual(speed, 1.12f);
                moving++;
            }
            Assert.Greater(moving, 0);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator OpponentIsOptionalCanFightAndDoesNotSteerHero()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.SparringPath);
            yield return new EnterPlayMode();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            Assert.IsNull(arena.GetComponentInChildren<BoxingOpponent>());
            arena.ToggleOpponent();
            var opponent = arena.GetComponentInChildren<BoxingOpponent>();
            Assert.IsTrue(opponent && opponent.CanSpar);
            Assert.IsNotNull(opponent.GetComponent<GopnikResident>());
            hero.transform.rotation = Quaternion.Euler(0, 90, 0);
            hero.Strike();
            opponent.Advance(.05f);
            Assert.Greater(hero.transform.forward.x, .99f);
            float deadline = Time.time + 6f;
            while (hero.HitsTaken == 0 && Time.time < deadline) yield return null;
            Assert.Greater(hero.HitsTaken, 0);
            arena.ToggleOpponent();
            Assert.IsNull(arena.GetComponentInChildren<BoxingOpponent>());
            yield return null;
            Assert.IsTrue(opponent == null);
            arena.ToggleOpponent();
            Assert.IsTrue(arena.GetComponentInChildren<BoxingOpponent>().CanSpar);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator FloorSwitchIsReversibleAndBlockingPreservesFacing()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.SparringPath);
            yield return new EnterPlayMode();
            yield return null;
            var hero = Object.FindFirstObjectByType<WalkingPlayer>();
            var arena = hero.Arena;
            var floor = arena.transform.Find("Пол").GetComponent<Renderer>().sharedMaterial;
            Assert.AreEqual(0f, floor.GetFloat("_WhiteFloor"));
            arena.ToggleFloor();
            Assert.AreEqual(1f, floor.GetFloat("_WhiteFloor"));
            arena.ToggleFloor();
            Assert.AreEqual(0f, floor.GetFloat("_WhiteFloor"));
            hero.HoldBlock(true);
            Assert.IsTrue(hero.Blocking);
            foreach (SparringArena.Scheme scheme in System.Enum.GetValues(typeof(SparringArena.Scheme)))
            {
                arena.Select(scheme);
                hero.transform.rotation = Quaternion.Euler(0, 123, 0);
                arena.ApplyAim(Vector2.right);
                arena.Look(Vector2.left * 15);
                arena.ApplyAim(Vector2.down);
                Assert.AreEqual(123f, hero.transform.eulerAngles.y, .01f);
            }
            hero.HoldBlock(false);
            arena.Select(SparringArena.Scheme.Drag);
            hero.Strike();
            arena.FacePointer(hero.transform, Camera.main.WorldToScreenPoint(hero.transform.position + Vector3.up + Vector3.right));
            Assert.Greater(hero.transform.forward.x, .99f);
            yield return new ExitPlayMode();
        }

        [Test]
        public void AssistFadesAtRangeAndReleasesSidewaysOrBackwards()
        {
            var cursor = Quaternion.Euler(0, 35, 0);
            float Error(float distance) => Quaternion.Angle(Quaternion.identity,
                SparringArena.Assist(cursor, Vector3.forward * distance));
            Assert.That(Error(1f), Is.InRange(3f, 6f));
            Assert.That(Error(2.3f), Is.InRange(15f, 25f));
            Assert.That(Error(3f), Is.EqualTo(35f).Within(.01f));
            foreach (float angle in new[] { 65f, 90f, 180f })
            {
                var side = Quaternion.Euler(0, angle, 0);
                Assert.Less(Quaternion.Angle(side, SparringArena.Assist(side, Vector3.forward)), .1f);
            }
        }

        [UnityTest]
        public IEnumerator OnlyDragCorrectsAnOffCentrePunchAgainstGopnik()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.SparringPath);
            yield return new EnterPlayMode();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            arena.ToggleOpponent();
            var opponent = arena.GetComponentInChildren<BoxingOpponent>();
            var fighter = opponent.GetComponent<WalkingPlayer>();
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .83f);
            Physics.SyncTransforms();
            var aim = Quaternion.Euler(0, 35, 0) * Vector3.forward;
            var pixel = Camera.main.WorldToScreenPoint(hero.transform.position + Vector3.up + aim * 2);
            arena.Select(SparringArena.Scheme.Fixed);
            arena.FacePointer(hero.transform, pixel);
            Assert.Less(Vector3.Angle(hero.transform.forward, aim), .1f);
            arena.Select(SparringArena.Scheme.Drag);
            hero.Strike();
            for (int i = 0; i < 16; i++)
            {
                arena.FacePointer(hero.transform, pixel);
                hero.animator.Update(1f / 30f);
                fighter.animator.Update(1f / 30f);
                hero.AdvancePose(1f / 30f);
                fighter.AdvancePose(1f / 30f);
                opponent.React();
            }
            Assert.That(Vector3.Angle(hero.transform.forward, Vector3.forward), Is.InRange(3f, 6f));
            Assert.AreEqual(1, fighter.HitsTaken);
            yield return new ExitPlayMode();
        }

        [Test]
        public void AimTracksAllSidesWithTiltedCameraAndKeepsHeadingAtCentre()
        {
            var camera = new GameObject("Arena camera").AddComponent<Camera>();
            try
            {
                camera.fieldOfView = 48f;
                camera.pixelRect = new Rect(0, 0, 1280, 720);
                camera.transform.rotation = Quaternion.Euler(55, 0, 0);
                var pivot = new Vector3(2, 1, -3);
                camera.transform.position = pivot - camera.transform.forward * 14;
                var heading = Quaternion.identity;
                for (int i = 0; i < 8; i++)
                {
                    var direction = Quaternion.Euler(0, i * 45, 0) * Vector3.forward;
                    var pixel = camera.WorldToScreenPoint(pivot + direction * 2);
                    heading = SparringArena.Aim(camera, pivot, pixel, heading);
                    Assert.That(Vector3.Dot(heading * Vector3.forward, direction), Is.GreaterThan(.9999f));
                }
                Assert.AreEqual(heading, SparringArena.Aim(camera, pivot, camera.WorldToScreenPoint(pivot), heading));
            }
            finally { Object.DestroyImmediate(camera.gameObject); }
        }
    }
}
