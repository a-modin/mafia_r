using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class VhsDropoutTests
    {
        [Test]
        public void ShaderIsIncludedInResources()
        {
            var shader = Resources.Load<Shader>("VhsDropout");
            Assert.That(shader, Is.Not.Null);
            Assert.That(UnityEditor.ShaderUtil.ShaderHasError(shader), Is.False);
        }

        [Test]
        public void RetriggerRestartsThreeSecondsAndPauseDoesNotConsumeTime()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            var go = new GameObject("VHS timer");
            try
            {
                var tape = go.AddComponent<VhsDropout>();
                tape.Play(1);
                tape.Advance(2.5f);
                tape.Play(2);
                tape.Advance(2.75f);
                tape.Advance(0);
                Assert.That(tape.enabled, Is.True);
                tape.Advance(.25f);
                Assert.That(tape.enabled, Is.False);
                tape.Play(3);
                Assert.That(tape.enabled, Is.True);
                Assert.That(go.GetComponents<VhsDropout>(), Has.Length.EqualTo(1));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void FreezeHoldsTheFrameUntilRetriggerAndOtherStylesLoseTheSignal()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            var go = new GameObject("VHS styles");
            var source = RenderTexture.GetTemporary(128, 128);
            var target = RenderTexture.GetTemporary(128, 128);
            var image = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                var tape = go.AddComponent<VhsDropout>();
                void Render(Texture input)
                {
                    Graphics.Blit(input, source);
                    tape.OnRenderImage(source, target);
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 128, 128), 0, 0);
                }

                tape.Play(13, style: VhsDropout.Style.Freeze);
                tape.Advance(.7f);
                Render(Texture2D.whiteTexture);
                tape.Advance(.5f);
                Render(Texture2D.blackTexture);
                Assert.That(image.GetPixel(64, 64).g, Is.GreaterThan(.65f));
                tape.Play(14, style: VhsDropout.Style.Freeze);
                tape.Advance(.7f);
                Render(Texture2D.blackTexture);
                Assert.That(image.GetPixel(64, 64).g, Is.LessThan(.2f));

                tape.Play(13, style: VhsDropout.Style.Freeze, defeat: true);
                tape.Advance(.7f);
                Render(Texture2D.whiteTexture);
                tape.Advance(1f);
                Render(Texture2D.blackTexture);
                Assert.That(image.GetPixel(64, 64).g, Is.LessThan(.2f), "Death must show the live camera");
                tape.Advance(2f);
                Render(Texture2D.whiteTexture);
                Assert.That(tape.enabled, Is.True);
                Assert.That(image.GetPixel(64, 64).g, Is.GreaterThan(.4f));

                tape.Play(13, style: VhsDropout.Style.SignalLoss);
                tape.Advance(1.65f);
                Render(Texture2D.blackTexture);
                float min = 1f, max = 0f;
                for (int x = 32; x < 96; x++)
                {
                    float value = image.GetPixel(x, 64).g;
                    min = Mathf.Min(value, min);
                    max = Mathf.Max(value, max);
                }
                Assert.That(max - min, Is.GreaterThan(.25f));

                tape.Play(13, style: VhsDropout.Style.Shutdown);
                tape.Advance(1.34f);
                Render(Texture2D.whiteTexture);
                Assert.That(image.GetPixel(64, 64).g, Is.GreaterThan(.45f));
                Assert.That(image.GetPixel(64, 32).g, Is.LessThan(.02f));
                tape.Advance(1f);
                Render(Texture2D.whiteTexture);
                Assert.That(image.GetPixel(64, 64).g, Is.LessThan(.02f));
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(source);
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(go);
            }
        }

        [UnityTest]
        public IEnumerator HeroKnockoutShowsTheFallBeforeReloadingTheArena()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var scene = arena.gameObject.scene;
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            arena.ToggleOpponent();
            var attacker = hero.Opponent.Fighter;
            hero.boxingKnockdownHits = 2;
            var point = hero.animator.GetBoneTransform(HumanBodyBones.Head).position;
            hero.TakePunch(attacker, point);
            Assert.IsFalse(hero.IsDead);
            Assert.AreEqual(1f, Time.timeScale);
            hero.TakePunch(attacker, point);
            Assert.IsTrue(hero.IsFallen && hero.IsDead);
            Assert.IsTrue(Camera.main.GetComponent<VhsDropout>().enabled);
            Assert.AreEqual(.5f, Time.timeScale);
            var pelvis = hero.CurrentRagdoll.Pelvis;
            float initialHeight = pelvis.position.y;
            float start = Time.realtimeSinceStartup;
            var deadline = start + 15;
            while (scene.isLoaded && pelvis.position.y > initialHeight - .4f && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(scene.isLoaded && pelvis.position.y <= initialHeight - .4f);
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.IsTrue(scene.isLoaded);
            Assert.AreEqual(.5f, Time.timeScale);
            while (scene.isLoaded && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsFalse(scene.isLoaded);
            var fresh = Object.FindFirstObjectByType<SparringArena>().GetComponentInChildren<WalkingPlayer>();
            Assert.IsFalse(fresh.IsDead || fresh.IsFallen);
            Assert.AreEqual(1f, Time.timeScale);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator OnlyDefeatStartsVhsAndResetStopsIt()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            var hero = Object.FindFirstObjectByType<VehicleInput>().walker;
            var camera = Camera.main;
            hero.ApplyBlast(Vector3.forward);
            Assert.That(hero.IsFallen);
            Assert.That(camera.GetComponent<VhsDropout>(), Is.Null, "The hero will stand back up");
            hero.ReturnToSafeGround();

            var car = new GameObject("Bumper");
            var box = car.AddComponent<BoxCollider>();
            box.size = new Vector3(2, 1, 3);
            car.transform.position = hero.controller.bounds.center - Vector3.forward * (1.49f + hero.controller.radius);
            var body = car.AddComponent<VehicleController>().body;
            body.mass = 1300;
            body.linearVelocity = Vector3.forward * 8;
            Physics.SyncTransforms();
            hero.FixedUpdate();
            Object.DestroyImmediate(car);
            Assert.That(hero.IsFallen);
            var tape = camera.GetComponent<VhsDropout>();
            Assert.That(tape && tape.enabled, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(.5f));
            hero.ReturnToSafeGround();
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(tape.enabled, Is.False);

            Object.FindFirstObjectByType<SceneModeSwitch>().SwitchTo(SceneModeSwitch.CombatPath);
            var deadline = Time.realtimeSinceStartup + 15;
            while (!Object.FindFirstObjectByType<CombatSandbox>() && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return null;
            var combat = Object.FindFirstObjectByType<CombatSandbox>();
            combat.mode = CombatSandbox.CombatMode.Tactical;
            combat.TakeHit();
            combat.TakeHit();
            Assert.That(Camera.main.GetComponent<VhsDropout>(), Is.Null);
            combat.TakeHit();
            Assert.That(combat.PlayerHealth, Is.Zero);
            tape = Camera.main.GetComponent<VhsDropout>();
            Assert.That(tape && tape.enabled, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(.5f));
            combat.ResetRound();
            Assert.That(tape.enabled, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));

            var oldScene = combat.gameObject.scene;
            combat.TakeHit();
            combat.TakeHit();
            combat.TakeHit();
            Assert.That(Time.timeScale, Is.EqualTo(.5f));
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            modes.SetPaused(true);
            yield return new WaitForSecondsRealtime(VhsDropout.Duration + .1f);
            Assert.That(combat && tape.enabled, Is.True);
            modes.SetPaused(false);
            Assert.That(Time.timeScale, Is.EqualTo(.5f));
            deadline = Time.realtimeSinceStartup + 15;
            while (oldScene.isLoaded && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(oldScene.isLoaded, Is.False);
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, Is.EqualTo(SceneModeSwitch.CombatPath));
            Assert.That(Object.FindFirstObjectByType<CombatSandbox>().PlayerHealth, Is.Positive);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CanPreviewDropoutOnPausedGameWithoutResumingIt()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(SceneModeSwitch.CourtyardPath);
            yield return new EnterPlayMode();
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            modes.SetPaused(true);
            try
            {
                modes.PlayDropout();
                var tape = Camera.main.GetComponent<VhsDropout>();
                Assert.That(tape && tape.enabled, Is.True);
                yield return new WaitForSecondsRealtime(VhsDropout.Duration + .2f);
                Assert.That(tape.enabled, Is.False);
                Assert.That(SceneModeSwitch.IsPaused, Is.True);
                Assert.That(Time.timeScale, Is.Zero);
            }
            finally { modes.SetPaused(false); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CameraLosesColourDuringDropoutThenReturnsToOriginalImage()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            yield return new EnterPlayMode();
            var camera = new GameObject("VHS render").AddComponent<Camera>();
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(128, 128, 16);
            var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            try
            {
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.cullingMask = 0;
                camera.backgroundColor = Color.red;
                camera.targetTexture = target;
                Color Render()
                {
                    camera.Render();
                    RenderTexture.active = target;
                    pixel.ReadPixels(new Rect(64, 64, 1, 1), 0, 0);
                    RenderTexture.active = previous;
                    return pixel.GetPixel(0, 0);
                }

                var original = Render();
                var tape = camera.gameObject.AddComponent<VhsDropout>();
                tape.Play(109);
                tape.Advance(.28f);
                var during = Render();
                Assert.That(during.r - during.g, Is.LessThan(original.r - original.g - .25f));
                tape.Advance(3);
                Assert.That(Render(), Is.EqualTo(original));
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixel);
                Object.DestroyImmediate(camera.gameObject);
            }
            yield return new ExitPlayMode();
        }
    }
}
