using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using System.Collections;

namespace Driving.Tests
{
    public class PistolAmmoTests
    {
        static void Fire(PistolAmmo ammo, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int total = ammo.Total;
                Assert.IsTrue(ammo.TryFire());
                Assert.AreEqual(total - 1, ammo.Total);
            }
        }

        [Test]
        public void TacticalThenEmptyReloadPreservesThePartialMagazine()
        {
            var ammo = new PistolAmmo(2);
            int inserts = 0, releases = 0;
            ammo.MagazineSound += () => inserts++;
            ammo.ReleaseSound += () => releases++;
            Assert.AreEqual((7, true, 8, 24), (ammo.InMagazine, ammo.Chambered, ammo.InWeapon, ammo.Total));
            Fire(ammo, 5);
            Assert.AreEqual((2, true, 3), (ammo.InMagazine, ammo.Chambered, ammo.InWeapon));
            Assert.IsTrue(ammo.BeginReload());
            Assert.IsFalse(ammo.BeginReload());
            Assert.IsFalse(ammo.TryFire());
            ammo.Advance(PistolAmmo.PartialDuration);
            Assert.AreEqual((8, true, 9, 19), (ammo.InMagazine, ammo.Chambered, ammo.InWeapon, ammo.Total));
            Assert.AreEqual((1, 0), (inserts, releases));
            Assert.IsFalse(ammo.BeginReload());
            Fire(ammo, 9);
            Assert.AreEqual((0, false, 0, 10), (ammo.InMagazine, ammo.Chambered, ammo.InWeapon, ammo.Total));
            ammo.Advance(PistolAmmo.InsertAt + .1f);
            Assert.IsTrue(ammo.Reloading);
            Assert.IsFalse(ammo.TryFire());
            ammo.Advance(ammo.Duration);
            Assert.AreEqual((7, true, 8, 10), (ammo.InMagazine, ammo.Chambered, ammo.InWeapon, ammo.Total));
            Assert.AreEqual((2, 1), (inserts, releases));
            Fire(ammo, 8);
            ammo.Advance(ammo.Duration);
            Assert.AreEqual((1, true, 2), (ammo.InMagazine, ammo.Chambered, ammo.Total));
            Fire(ammo, 2);
            Assert.AreEqual(0, ammo.Total);
            Assert.IsFalse(ammo.BeginReload());
            Assert.IsFalse(ammo.TryFire());
        }

        [Test]
        public void InterruptKeepsCommittedMagazineAndChamberChanges()
        {
            var ammo = new PistolAmmo(1);
            Fire(ammo, 5);
            ammo.BeginReload();
            ammo.Advance(.1f);
            ammo.Interrupt();
            Assert.AreEqual(2, ammo.InMagazine);
            ammo.BeginReload();
            ammo.Advance(PistolAmmo.RemoveAt + .04f);
            ammo.Interrupt();
            Assert.IsFalse(ammo.HasMagazine);
            Assert.AreEqual(11, ammo.Total);
            Fire(ammo, 1);
            ammo.Advance(PistolAmmo.InsertAt + .04f);
            ammo.Interrupt();
            Assert.AreEqual((8, false, 10), (ammo.InMagazine, ammo.Chambered, ammo.Total));
            Assert.IsFalse(ammo.TryFire());
            Assert.IsTrue(ammo.BeginReload());
            ammo.Advance(PistolAmmo.FeedAt - PistolAmmo.InsertAt + .04f);
            ammo.Interrupt();
            Assert.AreEqual((7, true, 10), (ammo.InMagazine, ammo.Chambered, ammo.Total));
            Assert.IsFalse(ammo.BeginReload());
        }

        [Test]
        public void NoSpareNeverStartsReload()
        {
            var ammo = new PistolAmmo(0);
            Assert.IsFalse(ammo.BeginReload());
            Fire(ammo, 8);
            Assert.IsFalse(ammo.Reloading);
            Assert.IsFalse(ammo.TryFire());
        }

        [UnityTest]
        public IEnumerator RReloadsWithRoundChamberedWithoutMovingSlide()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SelectPistol(true);
            yield return SparringArenaTests.WaitForWeapon(arena);
            var camera = Camera.main.GetComponent<TopDownCamera>();
            var slide = arena.Pistol.Weapon.Find("Slide");
            var ammo = arena.Shots.Ammo;
            var input = new InputTestFixture();
            input.Setup();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                foreach (bool cursor in new[] { false, true })
                {
                    if (camera.CursorMode != cursor) camera.ToggleCursorMode();
                    Fire(ammo, cursor ? ammo.InWeapon - 1 : 5);
                    int total = ammo.Total;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
                    InputSystem.Update();
                    Assert.IsTrue(DesktopInput.Pressed(Key.R));
                    arena.GetComponent<PistolController>().HandleReloadInput(default);
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    InputSystem.Update();
                    Assert.IsTrue(ammo.Reloading);
                    Assert.IsFalse(ammo.RackSlide);
                    Assert.AreEqual(PistolAmmo.PartialDuration, ammo.Duration);
                    for (int step = 0; step < 50 && ammo.Reloading; step++)
                    {
                        arena.Shots.Advance(.05f);
                        arena.Pistol.Pose();
                        Assert.AreEqual(Vector3.zero, slide.localPosition);
                        Assert.IsTrue(ammo.Chambered);
                    }
                    Assert.IsFalse(ammo.Reloading);
                    Assert.AreEqual((8, 9, total), (ammo.InMagazine, ammo.InWeapon, ammo.Total));
                }
            }
            finally { input.TearDown(); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ReloadMovesBothHandsAndReturnsToAim()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SelectPistol(true);
            yield return SparringArenaTests.WaitForWeapon(arena);
            var hero = arena.GetComponent<VehicleInput>().walker;
            var aim = arena.Pistol;
            var weapon = aim.Weapon;
            hero.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var left = hero.animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var right = hero.animator.GetBoneTransform(HumanBodyBones.RightHand);
            var hips = hero.animator.GetBoneTransform(HumanBodyBones.Hips);
            var spare = weapon.Find("Запасной магазин");
            var slide = weapon.Find("Slide");
            var shots = arena.Shots;
            var view = Camera.main;
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(aim.Pivot + Vector3.forward * 6), true, true, .02f);
            aim.Pose();
            var start = weapon.position;
            float elapsed = 0;
            void Sample(float t)
            {
                while (elapsed < t)
                {
                    var previousLeft = left.position;
                    var previousRight = right.position;
                    float next = Mathf.Min(t, elapsed + 1f / 60f);
                    shots.Advance(next - elapsed);
                    elapsed = next;
                    aim.Pose();
                    Assert.Less(Vector3.Distance(left.position, previousLeft), .065f, $"Left wrist at {elapsed}");
                    Assert.Less(Vector3.Distance(right.position, previousRight), .055f, $"Right wrist at {elapsed}");
                    if (spare.gameObject.activeSelf)
                        Assert.Less(Vector3.Distance(left.position, spare.position), .12f);
                }
            }
            for (int i = 0; i < 8; i++) shots.Fire();
            Sample(.65f);
            Assert.IsNotNull(arena.transform.Find("Выпавший магазин"));
            Assert.Less(Vector3.Distance(left.position, hips.position), .30f);
            Assert.Greater(Vector3.Dot(start - weapon.position, hero.transform.forward), .10f);
            Sample(.99f);
            Assert.IsTrue(spare.gameObject.activeSelf);
            Assert.Less(Vector3.Distance(left.position, spare.position), .12f);
            Sample(PistolAmmo.InsertAt - .04f);
            float before = weapon.position.y;
            Sample(PistolAmmo.InsertAt + .04f);
            Assert.IsFalse(spare.gameObject.activeSelf);
            Assert.That(weapon.position.y - before, Is.InRange(.016f,.028f));
            Sample(PistolAmmo.ReleaseAt - .01f);
            Assert.Less(Vector3.Distance(left.position, slide.TransformPoint(Vector3.back * .02f)), .10f);
            Assert.Less(slide.localPosition.z, -.04f);
            Sample(PistolAmmo.ReleaseAt + .13f);
            Assert.AreEqual(Vector3.zero, slide.localPosition);
            Sample(PistolAmmo.FullDuration + .02f);
            Assert.Less(Vector3.Distance(start, weapon.position), .01f);
            Assert.IsTrue(shots.Ammo.BeginReload());
            Sample(elapsed + 1f);
            Assert.IsTrue(spare.gameObject.activeSelf);
            shots.InterruptReload();
            Assert.IsFalse(spare.gameObject.activeSelf);
            Assert.IsTrue(shots.Ammo.BeginReload());
            aim.Pose(); // Reset the interrupted pose before restarting.
            Sample(elapsed + PistolAmmo.PartialDuration + .02f);
            Assert.AreEqual(Vector3.zero, slide.localPosition);
            Assert.AreEqual(9, shots.Ammo.InWeapon);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator EmptyShotLocksSlideUntilRelease()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SelectPistol(true);
            yield return SparringArenaTests.WaitForWeapon(arena);
            var shots = arena.Shots;
            var slide = arena.Pistol.Weapon.Find("Slide");
            var sound = arena.transform.Find("Перезарядка ТТ").GetComponent<AudioSource>();
            Assert.AreEqual((8, 200), (shots.Ammo.InWeapon, shots.Ammo.Total));
            shots.Fire();
            Assert.AreEqual((6, true, 7, 199), (shots.Ammo.InMagazine, shots.Ammo.Chambered,
                shots.Ammo.InWeapon, shots.Ammo.Total));
            for (int i = 1; i < 8; i++) shots.Fire();
            shots.Advance(PistolAmmo.RemoveAt + .03f);
            Assert.IsTrue(sound.isPlaying);
            Assert.AreEqual(arena.Pistol.Weapon.position, sound.transform.position);
            Assert.AreEqual(1f, sound.spatialBlend);
            Assert.AreEqual(0f, sound.dopplerLevel);
            Assert.AreEqual(AudioRolloffMode.Custom, sound.rolloffMode);
            var gain = sound.GetCustomCurve(AudioSourceCurveType.CustomRolloff);
            float GainAt(float metres) => gain.Evaluate(metres / sound.maxDistance);
            Assert.AreEqual(1f, GainAt(6f), .01f);
            Assert.That(GainAt(23f), Is.InRange(.25f, .45f));
            Assert.That(GainAt(45f), Is.InRange(.02f, .08f));
            Assert.Less(slide.localPosition.z, -.03f);
            shots.Fire();
            Assert.AreEqual(192, shots.Ammo.Total);
            shots.Advance(PistolAmmo.InsertAt - PistolAmmo.RemoveAt);
            Assert.AreEqual(8, shots.Ammo.InMagazine);
            Assert.IsFalse(shots.Ammo.Chambered);
            Assert.Less(slide.localPosition.z, -.03f);
            arena.SelectPistol(false);
            yield return SparringArenaTests.WaitForWeapon(arena);
            Assert.IsFalse(shots.Ammo.Reloading);
            Assert.IsFalse(sound.isPlaying);
            arena.SelectPistol(true);
            yield return SparringArenaTests.WaitForWeapon(arena);
            shots.Advance(PistolAmmo.FullDuration - PistolAmmo.InsertAt);
            Assert.IsTrue(sound.isPlaying);
            Assert.AreEqual(arena.Pistol.Weapon.position, sound.transform.position);
            Assert.AreEqual(Vector3.zero, slide.localPosition);
            Assert.AreEqual((7, true, 192), (shots.Ammo.InMagazine, shots.Ammo.Chambered, shots.Ammo.Total));
            yield return new ExitPlayMode();
        }
    }
}
