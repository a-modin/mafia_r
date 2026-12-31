using System.Collections;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.DualShock.LowLevel;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;

namespace Driving.Tests
{
    public class SparringArenaTests
    {
        [Test]
        public void AimLeadFollowsScreenAxesAndStaysBounded()
        {
            var rect = new Rect(50, 20, 1600, 900);
            Assert.AreEqual(Vector3.zero, TopDownCamera.AimLead(rect, rect.center, 10f, 90f));
            var right = TopDownCamera.AimLead(rect, rect.center + Vector2.right * 225f, 10f, 90f);
            Assert.That(right.z, Is.EqualTo(-1.6f).Within(.001f));
            var up = TopDownCamera.AimLead(rect, rect.center + Vector2.up * 225f, 5f, 90f);
            Assert.That(up.x, Is.EqualTo(.8f).Within(.001f));
            Assert.That(TopDownCamera.AimLead(rect, rect.max, 10f, 0f).magnitude, Is.EqualTo(5f).Within(.001f));
        }

        internal static IEnumerator EquipAndAim(SparringArena arena)
        {
            HoldAim(arena);
            arena.SelectPistol(true);
            yield return WaitForWeapon(arena);
        }

        static Gamepad HoldAim(Component owner)
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            owner.GetComponent<PistolController>().destroyCancellationToken.Register(() =>
            {
                if (pad.added) InputSystem.RemoveDevice(pad);
            });
            InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 1f });
            return pad;
        }

        [UnityTest]
        public IEnumerator PistolRequiresHeldAimAndUsesCurrentMousePosition()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var gun = Object.FindFirstObjectByType<PistolController>();
            gun.ToggleShooting();
            yield return WaitForWeapon(gun);
            var view = Camera.main;
            var aim = gun.Pistol;
            int ammo = gun.Shots.Ammo.Total;
            Assert.IsFalse(gun.WantsAim);
            Assert.IsNull(gun.CameraReticle);
            Assert.Less(aim.Weapon.forward.y, -.55f);
            gun.Shots.Fire();
            Assert.AreEqual(ammo, gun.Shots.Ammo.Total);

            var pad = HoldAim(gun);
            float deadline = Time.time + 2f;
            while (!gun.CameraReticle.HasValue && Time.time < deadline) yield return null;
            Assert.IsTrue(gun.AimingPistol);
            Assert.IsTrue(aim.AimAhead);
            Assert.IsNotNull(gun.CameraReticle);
            InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 1f, rightTrigger = 1f });
            yield return null;
            yield return null;
            Assert.AreEqual(ammo - 1, gun.Shots.Ammo.Total);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            yield return null;
            Assert.IsFalse(gun.WantsAim);
            Assert.IsNull(gun.CameraReticle);
            deadline = Time.time + .25f;
            while (Time.time < deadline) yield return null;
            Assert.Less(aim.Weapon.forward.y, -.55f);

            yield return CheckMouseAim(gun, view, ammo - 1);
            yield return new ExitPlayMode();
        }

        static IEnumerator CheckMouseAim(PistolController gun, Camera view, int ammo)
        {
            // Feed the game input buffer directly so the editor cannot consume mouse events.
            var mouse = InputSystem.AddDevice<Mouse>();
            var state = new MouseState();
            void FeedMouse()
            {
                if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
                InputState.Change(mouse, state);
                mouse.MakeCurrent();
            }
            InputSystem.onAfterUpdate += FeedMouse;
            try
            {
                Vector2 pixel = view.pixelRect.center + Vector2.right * view.pixelWidth * .16f;
                var sight = new MouseState { position = pixel }.WithButton(MouseButton.Right);
                state = sight;
                float deadline = Time.time + 2f;
                while (!gun.CameraReticle.HasValue && Time.time < deadline) yield return null;
                Assert.AreEqual(pixel, gun.CameraReticle);
                state = sight.WithButton(MouseButton.Left);
                yield return null;
                yield return null;
                Assert.AreEqual(ammo - 1, gun.Shots.Ammo.Total);
                state = new MouseState { position = pixel };
                yield return null;
                yield return null;
                Assert.IsNull(gun.CameraReticle);
                gun.Shots.Fire();
                Assert.AreEqual(ammo - 1, gun.Shots.Ammo.Total);
            }
            finally
            {
                InputSystem.onAfterUpdate -= FeedMouse;
                InputSystem.RemoveDevice(mouse);
            }
        }

        internal static IEnumerator WaitForWeapon(Component owner)
        {
            var gun = owner.GetComponent<PistolController>();
            float deadline = Time.time + 2f;
            do { yield return null; } while (gun.SwitchingWeapon && Time.time < deadline);
            Assert.IsFalse(gun.SwitchingWeapon);
        }

        [UnityTest]
        public IEnumerator DualSenseShouldersCycleWeaponsWithTheMouseCursorReleased()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var gun = arena.GetComponent<PistolController>();
            var hero = arena.GetComponent<VehicleInput>().walker;
            arena.ToggleOpponent();
            hero.Opponent.Retaliating = true;
            hero.HoldBlock(true);
            Assert.IsTrue(hero.Blocking && hero.FacingOpponent);
            var camera = Camera.main.GetComponent<TopDownCamera>();
            var input = new InputTestFixture();
            input.Setup();
            try
            {
                var pad = InputSystem.AddDevice<DualSenseGamepadHID>();
                void Report(byte buttons, float now)
                {
                    InputSystem.QueueStateEvent(pad, new DualSenseHIDInputReport {
                        leftStickX = 128, leftStickY = 128, rightStickX = 128, rightStickY = 128,
                        buttons0 = 8, buttons1 = buttons
                    });
                    InputSystem.Update();
                    gun.HandleWeaponInput(GamepadControls.Read(GamepadControls.Active), false, 0, now);
                }

                Report(0, 0);
                if (!camera.CursorMode) camera.ToggleCursorMode();
                Report(2, 1f); // R1
                Assert.IsTrue(gun.Selected && gun.HoldingPistol);
                Assert.IsFalse(hero.InGuard || camera.CursorMode);
                Report(2, 1.05f);
                Report(0, 1.1f);
                Assert.IsTrue(gun.Selected);

                camera.ToggleCursorMode();
                Report(1, 2f); // L1
                Assert.IsTrue(gun.Selected);
                Report(0, 2.1f);
                Assert.IsFalse(gun.Selected);

                hero.Strike();
                Assert.IsTrue(hero.Attacking);
                Report(1, 3f);
                Report(0, 3.1f);
                Assert.IsTrue(gun.Selected && gun.HoldingPistol);
                Assert.IsFalse(hero.InGuard || hero.Attacking);
            }
            finally { input.TearDown(); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator LeftShoulderTapCyclesBackAndPanKeepsWeapon()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var gun = Object.FindFirstObjectByType<SparringArena>().GetComponent<PistolController>();
            var down = new GamepadControls.Frame { PreviousWeaponPressed = true, CameraLookHeld = true };
            var up = new GamepadControls.Frame { PreviousWeaponReleased = true };
            gun.HandleWeaponInput(down, false, 0, 0f);
            Assert.IsFalse(gun.Selected);
            gun.HandleWeaponInput(up, false, 0, .1f);
            yield return WaitForWeapon(gun);
            Assert.IsTrue(gun.Selected && !gun.AimingPistol);
            gun.HandleWeaponInput(down, false, 0, 1f);
            gun.HandleWeaponInput(new GamepadControls.Frame { CameraLookHeld = true, Look = Vector2.left }, false, 0, 1.05f);
            gun.HandleWeaponInput(up, false, 0, 1.1f);
            Assert.IsTrue(gun.Selected);
            gun.HandleWeaponInput(down, false, 0, 2f);
            gun.HandleWeaponInput(up, false, 0, 2.6f);
            Assert.IsTrue(gun.Selected);
            gun.HandleWeaponInput(down, false, 0, 3f);
            gun.HandleWeaponInput(up, false, 0, 3.1f);
            yield return WaitForWeapon(gun);
            Assert.IsFalse(gun.Selected || gun.HoldingPistol);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator DrawingPistolStartsAheadAndSubstationStopsShotsAtTheDoor()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var gun = arena.GetComponent<PistolController>();
            var aim = gun.Pistol;
            var view = Camera.main;
            var root = aim.Shooter;
            var hero = root.GetComponent<WalkingPlayer>();
            var heading = Vector3.ProjectOnPlane(view.transform.right, Vector3.up).normalized;
            root.rotation = Quaternion.LookRotation(heading);
            Vector2 oldCursor = view.WorldToScreenPoint(aim.Pivot - heading * 3);
            for (int draw = 0; draw < 2; draw++)
            {
                gun.SelectPistol(true);
                hero.MoveWithStick(Vector2.right, view.transform.rotation, .02f, false, true);
                aim.Aim(view, Vector2.zero, oldCursor, false, true, .02f);
                Assert.Greater(Vector3.Dot(root.forward, heading), .999f);
                Assert.Greater(Vector3.Dot(hero.GroundVelocity, heading), 0);
                Assert.Greater(Vector3.Dot(aim.Target - aim.Pivot, heading), 1f);
                Assert.Less(Vector2.Distance(aim.Reticle, view.WorldToScreenPoint(aim.Target)), .1f);
                aim.Aim(view, Vector2.zero, oldCursor, true, true, .02f);
                Assert.AreEqual(oldCursor, aim.Reticle);
                gun.SelectPistol(false);
                root.rotation = Quaternion.LookRotation(heading);
            }

            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(Driving.Editor.SubstationInstaller.PrefabPath);
            var station = Object.Instantiate(prefab, Vector3.up * 100, Quaternion.Euler(0, 27, 0));
            Physics.SyncTransforms();
            var ray = new Ray(station.transform.TransformPoint(-1.5f, 1.4f, -5f), station.transform.forward);
            Assert.IsTrue(station.GetComponent<BoxCollider>().Raycast(ray, out var box, 6f));
            Assert.IsTrue(aim.Cast(ray, 6f, out var sight, out var door));
            Assert.IsNotNull(door);
            Assert.Greater(sight.distance, box.distance + .01f);
            var hits = aim.Trace.Sweep(ray, 6f, root);
            Assert.IsNotEmpty(hits);
            Assert.AreSame(door, hits[0].part);
            Assert.Less(Vector3.Distance(sight.point, hits[0].hit.point), .001f);
            var marks = new BulletMarks();
            try
            {
                marks.Place(hits[0].hit, ray.direction, out var kind, 0f, hits[0].part);
                Assert.AreEqual(BulletSurface.Kind.Metal, kind);
                var mark = GameObject.Find("След пули").GetComponent<MeshFilter>();
                Assert.Positive(mark.sharedMesh.vertexCount);
                Assert.Less(Vector3.Distance(sight.point, mark.transform.position), .001f);
            }
            finally
            {
                marks.Dispose();
                Object.Destroy(station);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolSwitchTurnsGraduallyBetweenOppositeAimAndWalkDirections()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var gun = arena.GetComponent<PistolController>();
            var hero = arena.GetComponent<VehicleInput>().walker;
            var root = hero.transform;
            var view = Camera.main;
            float oldStep = Time.captureDeltaTime;
            const float dt = 1f / 60f;
            try
            {
                Time.captureDeltaTime = dt;
                // Supply both inputs explicitly, independent of the editor's mouse and keyboard.
                hero.enabled = false;
                HoldAim(gun);
                var cameraRotation = view.transform.rotation;
                var up = Vector3.Cross(cameraRotation * Vector3.right, Vector3.up).normalized;
                root.rotation = Quaternion.LookRotation(-up);
                hero.MoveWithStick(Vector2.down, cameraRotation, dt);
                yield return null;
                foreach (bool draw in new[] { true, false })
                {
                    gun.SelectPistol(draw);
                    var target = draw ? up : -up;
                    float remaining = Vector3.Angle(root.forward, target);
                    Assert.Greater(remaining, 175f);
                    for (int i = 0; i < 32; i++)
                    {
                        hero.MoveWithStick(Vector2.down, cameraRotation, dt, false, gun.CanAimPistol);
                        if (draw)
                        {
                            Vector2 pixel = view.WorldToScreenPoint(gun.Pistol.Pivot + up * 3f);
                            gun.Pistol.Aim(view, Vector2.zero, pixel, true, true, dt);
                        }
                        yield return null;
                        float angle = Vector3.Angle(root.forward, target);
                        Assert.That(remaining - angle, Is.InRange(-.1f, 10f), $"frame {i}, draw {draw}");
                        if (i == 0) Assert.That(remaining - angle, Is.InRange(.1f, 4f));
                        if (i == 11) Assert.That(angle, Is.InRange(65f, 120f));
                        Assert.Greater(Vector3.Dot(hero.GroundVelocity.normalized, -up), .99f);
                        remaining = angle;
                    }
                    Assert.Less(remaining, 1f);
                    Assert.AreEqual(draw, gun.AimingPistol);
                }
            }
            finally
            {
                hero.enabled = true;
                Time.captureDeltaTime = oldStep;
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolDrawAndHolsterPassTheRightHipAndBlockEarlyShots()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var gun = arena.GetComponent<PistolController>();
            var hero = arena.GetComponent<VehicleInput>().walker;
            HoldAim(gun);
            var hips = hero.animator.GetBoneTransform(HumanBodyBones.Hips);
            var hand = hero.animator.GetBoneTransform(HumanBodyBones.RightHand);
            var support = hero.animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var weapon = gun.Pistol.Weapon;
            int total = gun.Shots.Ammo.Total;
            float oldStep = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 60f;
                yield return null;
                foreach (bool draw in new[] { true, false })
                {
                    gun.ToggleShooting();
                    int atBelt = 0;
                    float deadline = Time.time + 1f;
                    while (gun.SwitchingWeapon && Time.time < deadline)
                    {
                        gun.Shots.Fire();
                        Assert.AreEqual(total, gun.Shots.Ammo.Total);
                        yield return null;
                        if (gun.DrawAmount < .22f) Assert.IsFalse(weapon.gameObject.activeSelf);
                        if (gun.DrawAmount < .27f || gun.DrawAmount > .39f) continue;
                        atBelt++;
                        var offset = hero.transform.InverseTransformDirection(weapon.position - hips.position);
                        Assert.IsTrue(weapon.gameObject.activeSelf);
                        Assert.That(offset.x, Is.InRange(.14f, .37f));
                        Assert.That(offset.y, Is.InRange(-.03f, .22f));
                        Assert.Less(weapon.forward.y, -.8f);
                        Assert.Less(Vector3.Distance(hand.position, weapon.position), .15f);
                        Assert.Greater(Vector3.Distance(support.position, weapon.position), .25f);
                    }
                    Assert.Positive(atBelt);
                    Assert.IsFalse(gun.SwitchingWeapon);
                    Assert.AreEqual(draw, gun.AimingPistol);
                    Assert.AreEqual(draw, weapon.gameObject.activeSelf);
                    if (draw) Assert.Less(Vector3.Distance(support.position, weapon.position), .21f);
                }
            }
            finally { Time.captureDeltaTime = oldStep; }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolDrawCanPauseAndReverseMidMotion()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var gun = Object.FindFirstObjectByType<SparringArena>().GetComponent<PistolController>();
            var controls = Object.FindFirstObjectByType<SceneModeSwitch>();
            var weapon = gun.Pistol.Weapon;
            float oldStep = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 60f;
                yield return null;
                gun.ToggleShooting();
                for (int i = 0; i < 16; i++) yield return null;
                float progress = gun.DrawAmount;
                Assert.That(progress, Is.InRange(.4f, .7f));
                var grip = weapon.position;
                controls.SetPaused(true);
                yield return null;
                yield return null;
                Assert.AreEqual(progress, gun.DrawAmount);
                Assert.Less(Vector3.Distance(grip, weapon.position), .001f);
                controls.SetPaused(false);
                gun.ToggleShooting();
                Assert.AreEqual(progress, gun.DrawAmount);
                yield return null;
                Assert.That(gun.DrawAmount, Is.InRange(progress - .06f, progress - .01f));
                Assert.IsTrue(weapon.gameObject.activeSelf);
                yield return WaitForWeapon(gun);
                Assert.IsFalse(weapon.gameObject.activeSelf);
            }
            finally
            {
                controls.SetPaused(false);
                Time.captureDeltaTime = oldStep;
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator WeaponsStartWithFistsAndCycleOnFootWithoutResettingAmmo()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var gun = arena.GetComponent<PistolController>();
            var hero = arena.GetComponent<VehicleInput>().walker;
            var shoulder = new GamepadControls.Frame { NextWeaponPressed = true };
            Assert.IsFalse(gun.Selected || gun.Pistol.Weapon.gameObject.activeSelf);
            gun.HandleWeaponInput(default, false, 1, 0f);
            gun.HandleWeaponInput(default, false, .2f, .04f);
            yield return WaitForWeapon(gun);
            Assert.IsTrue(gun.Selected && gun.Pistol.Weapon.gameObject.activeSelf);
            var ammo = gun.Shots.Ammo;
            int total = ammo.Total;
            Assert.IsTrue(ammo.TryFire());
            gun.HandleWeaponInput(default, false, -1, .06f);
            yield return WaitForWeapon(gun);
            Assert.IsFalse(gun.Selected || gun.Pistol.Weapon.gameObject.activeSelf);
            arena.ToggleOpponent();
            hero.Opponent.Retaliating = true;
            Assert.IsTrue(hero.FacingOpponent);
            gun.HandleWeaponInput(shoulder, false, 0, 1f);
            yield return WaitForWeapon(gun);
            Assert.IsFalse(gun.AimingPistol);
            Assert.IsFalse(hero.FacingOpponent);
            Assert.AreEqual(total - 1, gun.Shots.Ammo.Total);
            hero.TakePunch(hero.Opponent.Fighter, hero.transform.position + Vector3.up);
            Assert.IsTrue(hero.Staggered && gun.HoldingPistol);
            gun.HandleWeaponInput(default, true, 0, 2f);
            yield return WaitForWeapon(gun);
            Assert.IsFalse(gun.Selected);
            Assert.IsTrue(hero.FacingOpponent);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CityPistolFootprints()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var hero = arena.GetComponent<VehicleInput>().walker;
            var gun = hero.Gun;
            hero.walkSpeed = 1.5f;
            hero.controller.skinWidth = .025f;
            arena.transform.Find("Пол").GetComponent<Collider>().enabled = false;
            var root = new GameObject("Flat street");
            var ground = new Streets.StreetGround(root.transform, Shader.Find("Driving/Street Lab"), null, null, null);
            try
            {
                var workshop = root.AddComponent<Streets.StreetWorkshop>();
                ground.Build(new Streets.StreetPlan { cover = Streets.Cover.Packed, groundSnowCm = 4, snowReliefCm = 0 });
                ground.Drive(true);
                var feet = hero.GetComponent<SnowFootprints>() ?? hero.gameObject.AddComponent<SnowFootprints>();
                feet.StreetSnow = DeformableSnow.CreateStreetBanks(workshop, ground, null, null);
                Physics.SyncTransforms();
                var rig = hero.animator;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var sample = typeof(SnowFootprints).GetMethod("LateUpdate",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                for (int dir = 0; dir < 8; dir++)
                {
                    var move = Quaternion.Euler(0, dir * 45, 0) * Vector3.forward;
                    hero.SetWalking(true, Vector3.up * .05f);
                    hero.transform.rotation = Quaternion.identity;
                    ground.ClearTracks();
                    int before = feet.FootprintCount;
                    for (int i = -30; i < 130; i++)
                    {
                        var input = i < 0 ? Vector2.zero : new Vector2(move.x, move.z);
                        hero.MoveWithStick(input, Quaternion.identity, .02f, false, true);
                        gun.Pistol.AnimateMovement(true, hero.GroundVelocity, hero.walkSpeed, .02f);
                        rig.Update(.02f);
                        gun.Pistol.Pose();
                        sample.Invoke(feet, null);
                        if (i == -1) Assert.AreEqual(before, feet.FootprintCount, "Stationary aim");
                    }
                    Assert.That(feet.FootprintCount - before, Is.InRange(4, 10), $"Direction {dir * 45} degrees");
                    Assert.Greater(ground.FlushTracks(), 0, "The boot marks must reach the street texture.");
                }
            }
            finally
            {
                ground.Dispose();
                Object.Destroy(root);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CityShootingToggleEquipsFiresAndReturnsToWalking()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            modes.SwitchTo(SceneModeSwitch.CourtyardPath);
            float deadline = Time.realtimeSinceStartup + 20f;
            while ((modes.IsLoading || UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != SceneModeSwitch.CourtyardPath) &&
                Time.realtimeSinceStartup < deadline) yield return null;
            Assert.AreEqual(SceneModeSwitch.CourtyardPath, UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
            yield return null;
            yield return null;
            var hud = Object.FindFirstObjectByType<DrivingHUD>();
            var hero = hud.driver.walker;
            var gun = hero.Gun;
            var camera = Camera.main.GetComponent<TopDownCamera>();
            Assert.AreSame(hud.driver, camera.Driver);
            Assert.IsFalse(gun.Selected);
            Assert.IsTrue(gun.CanEquip);
            camera.SetThirdPersonMode(true);
            HoldAim(gun);
            gun.ToggleShooting();
            yield return WaitForWeapon(gun);
            Assert.IsTrue(camera.OverheadView);
            Assert.IsTrue(gun.AimingPistol);
            Assert.IsTrue(gun.Pistol.Weapon.gameObject.activeInHierarchy);
            Assert.AreEqual(1f, hero.animator.GetLayerWeight(hero.animator.GetLayerIndex("Pistol")));
            var view = Camera.main;
            bool foundStreet = false;
            for (int i = 0; i < 16; i++)
            {
                var point = hero.transform.position + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * 4f;
                Vector2 pixel = view.WorldToScreenPoint(point);
                var ray = view.ScreenPointToRay(pixel);
                if (!gun.Pistol.Cast(ray, view.farClipPlane, out var hit, out _) ||
                    hit.collider is not MeshCollider || !hit.collider.GetComponentInParent<Streets.StreetWorkshop>()) continue;
                if (gun.Pistol.Trace.Sweep(ray, hit.distance, hero.transform, peopleOnly: true).Count != 0) continue;
                gun.Pistol.Aim(view, Vector2.zero, pixel, true, true, .02f);
                gun.Pistol.Pose();
                Assert.AreEqual(0f, gun.Pistol.ShotDirection.y, .0001f);
                Assert.AreEqual(0f, gun.Pistol.Weapon.forward.y, .0001f);
                foundStreet = true;
                break;
            }
            Assert.IsTrue(foundStreet);
            int ammo = gun.Shots.Ammo.Total;
            gun.Shots.Fire();
            Assert.AreEqual(ammo - 1, gun.Shots.Ammo.Total);
            Assert.IsTrue(gun.Shots.Ammo.BeginReload());
            gun.ToggleShooting();
            yield return WaitForWeapon(gun);
            Assert.IsFalse(gun.Shots.Ammo.Reloading);
            Assert.IsFalse(gun.Pistol.Weapon.gameObject.activeSelf);
            Assert.AreEqual(0f, hero.animator.GetLayerWeight(hero.animator.GetLayerIndex("Pistol")));
            gun.ToggleShooting();
            Assert.AreEqual(ammo - 1, gun.Shots.Ammo.Total);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolBlendsHeightAtSilhouetteWithoutDelayingShots()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            arena.SetSnow(0);
            var hero = arena.GetComponent<VehicleInput>().walker;
            var aim = arena.Pistol;
            var view = Camera.main;
            var head = hero.animator.GetBoneTransform(HumanBodyBones.Head);
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.transform.position = hero.transform.position + view.transform.right * 2f + Vector3.up * .1f;
            block.transform.localScale = new Vector3(.4f, .2f, .4f);
            Physics.SyncTransforms();
            Vector2 low = view.WorldToScreenPoint(block.transform.position);
            Vector2 floor = low + Vector2.right * 45f;
            void Step(Vector2 pixel, float dt)
            {
                hero.animator.Update(dt);
                aim.Aim(view, Vector2.zero, pixel, true, true, dt);
                aim.Pose();
            }
            Step(floor, .25f);
            var level = aim.Weapon.forward;
            var levelHead = head.rotation;
            Step(low, .02f);
            Assert.AreEqual(low, aim.Reticle);
            Assert.That(aim.Weapon.forward.y, Is.InRange(-.25f, -.001f));
            Assert.Greater(Vector3.Dot(aim.ShotDirection, (aim.Target - aim.Muzzle).normalized), .9999f);
            Assert.Less(Quaternion.Angle(levelHead, head.rotation), 18f);
            var target = aim.Target;
            arena.Shots.Fire();
            arena.Shots.Advance(.1f);
            var trail = arena.transform.Find("Пуля").GetComponent<LineRenderer>();
            Assert.Less(Vector3.Distance(target, trail.GetPosition(1)), .015f);
            arena.Shots.Advance(.3f);
            for (int i = 0; i < 5; i++) Step(low, .02f);
            var down = aim.Weapon.forward;
            Assert.Less(down.y, -.4f);
            Assert.Greater(Quaternion.Angle(levelHead, head.rotation), 20f);
            // A tiny miss at the silhouette should not lift the arms or lock the next shot.
            block.SetActive(false);
            Step(low + Vector2.right * 2f, .02f);
            Assert.Less(Vector3.Angle(down, aim.Weapon.forward), 3f);
            Assert.AreEqual(0f, aim.ShotDirection.y, .0001f);
            Step(floor, .02f);
            Assert.Less(aim.Weapon.forward.y, -.3f);
            Step(floor, .07f);
            Assert.That(aim.Weapon.forward.y, Is.InRange(down.y + .05f, -.05f));
            Step(floor, .1f);
            Assert.Less(Vector3.Angle(level, aim.Weapon.forward), .1f);
            Assert.AreEqual(0f, aim.Weapon.forward.y, .0001f);
            // The unlowered barrel can already extend past a target at the player's feet.
            block.transform.localScale = new Vector3(.1f, .06f, .1f);
            block.transform.position = hero.transform.position + view.transform.right * .35f + Vector3.up * .03f;
            block.SetActive(true);
            Physics.SyncTransforms();
            Step(view.WorldToScreenPoint(block.transform.position), .01f);
            target = aim.Target;
            arena.Shots.Fire();
            arena.Shots.Advance(.1f);
            Assert.Less(Vector3.Distance(aim.Muzzle, trail.GetPosition(0)), .001f);
            Assert.Less(Vector3.Distance(target, trail.GetPosition(1)), .015f);
            Object.Destroy(block);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolTracksCloseTargetsWithHeadAndTorso()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var hero = arena.GetComponent<VehicleInput>().walker;
            var aim = arena.Pistol;
            var view = Camera.main;
            var head = hero.animator.GetBoneTransform(HumanBodyBones.Head);
            var left = hero.animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var right = hero.animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var root = hero.transform;
            var far = root.position + view.transform.right * 9f;
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(far), true, true, .02f);
            aim.Pose();
            var farHead = head.rotation;
            float farReach = Vector3.Dot(head.position - root.position, root.forward);

            var lowTarget = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lowTarget.transform.localScale = new Vector3(.1f, .06f, .1f);
            foreach (float distance in new[] { 1f, .5f, .1f })
            {
                var point = root.position + view.transform.right * distance + Vector3.up * .03f;
                lowTarget.transform.position = point;
                Physics.SyncTransforms();
                // Inspect the final pose once the arms have lowered.
                aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(point), true, true, .12f);
                aim.Pose();
                Assert.Greater(Quaternion.Angle(farHead, head.rotation), 35f);
                Assert.Greater(Vector3.Dot(head.position - root.position, root.forward), farReach + .06f);
                Assert.Greater(Vector3.Dot((right.position - left.position).normalized, root.right), .9f);
                Assert.Greater(Vector3.Dot(aim.Weapon.position - root.position, root.forward), .3f);
                var rig = hero.animator;
                var forearm = rig.GetBoneTransform(HumanBodyBones.RightHand).position -
                    rig.GetBoneTransform(HumanBodyBones.RightLowerArm).position;
                var support = rig.GetBoneTransform(HumanBodyBones.LeftHand).position -
                    rig.GetBoneTransform(HumanBodyBones.LeftLowerArm).position;
                Assert.Less(Vector3.Angle(aim.Weapon.forward, forearm), 35f);
                Assert.Less(Vector3.Angle(aim.Weapon.forward, support), 35f);
                Assert.Greater(Vector3.Dot(aim.Weapon.forward, (aim.Target - aim.Muzzle).normalized), .999f);
            }
            Object.Destroy(lowTarget);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolShotSoftensAsCameraPullsBack()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var camera = Camera.main.transform;
            var origin = arena.Pistol.Muzzle;
            camera.position = origin + Vector3.up * 5f;
            arena.Shots.Fire();
            var emitter = arena.transform.Find("Выстрел ТТ");
            var source = emitter.GetComponent<AudioSource>();
            var lowPass = emitter.GetComponent<AudioLowPassFilter>();
            var reverb = emitter.GetComponent<AudioReverbFilter>();
            Assert.AreEqual(origin, emitter.position);
            Assert.AreEqual(1f, source.spatialBlend);
            Assert.AreEqual(AudioRolloffMode.Linear, source.rolloffMode);
            Assert.That(source.minDistance, Is.InRange(5f, 7f));
            Assert.That(source.maxDistance, Is.InRange(55f, 75f));
            Assert.Greater(lowPass.cutoffFrequency, 18000f);
            float nearRoom = reverb.room;

            camera.position = origin + Vector3.up * 25f;
            arena.Shots.Advance(.02f);
            Assert.That(lowPass.cutoffFrequency, Is.InRange(5000f, 10000f));
            Assert.Greater(reverb.room, nearRoom);
            float middleRoom = reverb.room;

            camera.position = origin + Vector3.up * 45f;
            arena.Shots.Fire();
            Assert.That(lowPass.cutoffFrequency, Is.InRange(2000f, 3000f));
            Assert.Greater(reverb.room, middleRoom);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolSmokeDriftsFromTheMuzzleAndDissipates()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var aim = arena.Pistol;
            var smoke = arena.transform.Find("Дымок ТТ").GetComponent<ParticleSystem>();
            Assert.AreEqual(0, smoke.particleCount);
            aim.Pose();
            var origin = aim.Muzzle;
            arena.Shots.Fire();
            var puffs = new ParticleSystem.Particle[smoke.main.maxParticles];
            Assert.Greater(smoke.GetParticles(puffs), 0);
            Assert.Less(Vector3.Distance(origin, puffs[0].position), .08f);
            arena.Shots.Advance(.3f);
            smoke.Simulate(.3f, false, false, false);
            Assert.Greater(smoke.GetParticles(puffs), 0);
            Assert.Greater(Vector3.Dot(puffs[0].position - origin, aim.Weapon.up), 0f);
            Assert.That(puffs[0].GetCurrentColor(smoke).a, Is.InRange(1, 17));
            smoke.Simulate(.8f, false, false, false);
            Assert.AreEqual(0, smoke.particleCount);
            Assert.IsTrue(arena.Shots.Ammo.BeginReload());
            arena.Shots.Fire();
            Assert.AreEqual(0, smoke.particleCount);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolFlashLightsOnlySuccessfulShotsAndFollowsTheMuzzle()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var aim = arena.Pistol;
            var shots = arena.Shots;
            var burst = aim.Weapon.Find("Muzzle/Вспышка ТТ");
            var lamp = burst.GetComponent<Light>();
            var fire = burst.GetComponent<MeshRenderer>();
            Assert.IsFalse(burst.gameObject.activeSelf);
            Assert.IsNotNull(burst.GetComponent<MeshFilter>().sharedMesh);
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(fire.sharedMaterial.shader));
            aim.Pose();
            shots.Fire();
            Assert.IsTrue(fire.gameObject.activeInHierarchy && lamp.isActiveAndEnabled);
            Assert.AreEqual(LightType.Point, lamp.type);
            Assert.Greater(lamp.range, 1.5f);
            float peak = lamp.intensity;
            shots.Advance(.025f);
            aim.Pose();
            Assert.Less(Vector3.Distance(burst.position, aim.Muzzle), .09f);
            Assert.Greater(lamp.intensity, 0f);
            Assert.Less(lamp.intensity, peak);
            shots.Advance(.035f);
            Assert.IsFalse(lamp.isActiveAndEnabled);
            Assert.IsFalse(fire.gameObject.activeSelf);
            shots.Fire();
            Assert.AreEqual(peak, lamp.intensity);
            shots.Advance(.1f);
            Assert.IsTrue(shots.Ammo.BeginReload());
            shots.Fire();
            Assert.IsFalse(burst.gameObject.activeSelf);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolRecoilLiftsBothHandsAndEjectsOncePerShot()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var aim = arena.Pistol;
            var hero = arena.GetComponent<VehicleInput>().walker;
            var view = Camera.main;
            var point = hero.transform.position + view.transform.right * 6f;
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(point), true, true, .02f);
            aim.Pose();
            var slide = aim.Weapon.Find("Slide");
            var right = hero.animator.GetBoneTransform(HumanBodyBones.RightHand);
            var left = hero.animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var rightStart = right.position;
            var leftStart = left.position;
            var elbows = new[] { hero.animator.GetBoneTransform(HumanBodyBones.LeftLowerArm),
                hero.animator.GetBoneTransform(HumanBodyBones.RightLowerArm) };
            var elbowStart = new[] { elbows[0].position, elbows[1].position };
            var direction = aim.Weapon.forward;
            var cursor = aim.Reticle;
            arena.Shots.Fire();
            arena.Shots.Advance(.045f);
            aim.Pose();
            Assert.Less(slide.localPosition.z, -.025f);
            Assert.Greater(aim.Weapon.forward.y, direction.y + .08f);
            Assert.Greater(right.position.y, rightStart.y + .025f);
            Assert.Greater(left.position.y, leftStart.y + .025f);
            Assert.Greater(Vector3.Dot(rightStart - right.position, direction), .02f);
            Assert.Greater(Vector3.Dot(leftStart - left.position, direction), .02f);
            for (int i = 0; i < elbows.Length; i++)
                Assert.Greater(Vector3.Distance(elbowStart[i], elbows[i].position), .012f);
            Assert.AreEqual(cursor, aim.Reticle);
            var shell = arena.transform.Find("Гильза");
            Assert.IsTrue(shell.gameObject.activeSelf);
            var start = shell.position;
            arena.Shots.Advance(.09f);
            aim.Pose();
            Assert.AreEqual(Vector3.zero, slide.localPosition);
            Assert.Greater(aim.Weapon.forward.y, direction.y);
            Assert.Greater(Vector3.Dot(shell.position - start, aim.Weapon.right), .08f);
            Assert.AreEqual(0f, aim.ShotDirection.y, .0001f);
            arena.Shots.Fire();
            arena.Shots.Advance(.09f);
            foreach (var trail in arena.GetComponentsInChildren<LineRenderer>())
                if (trail.name == "Пуля" && trail.enabled)
                    Assert.AreEqual(trail.GetPosition(0).y, trail.GetPosition(1).y, .001f);
            arena.Shots.Advance(.22f);
            aim.Pose();
            Assert.Greater(Vector3.Dot(aim.Weapon.forward, (aim.Target - aim.Muzzle).normalized), .999f);
            int count = 0;
            foreach (Transform child in arena.transform)
                if (child.name == "Гильза" && child.gameObject.activeSelf) count++;
            Assert.AreEqual(2, count);
            arena.Shots.Advance(5f);
            Assert.IsFalse(shell.gameObject.activeSelf);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolRunLowersWeaponAndBlocksFireUntilWalking()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var hero = arena.GetComponent<VehicleInput>().walker;
            var aim = arena.Pistol;
            var view = Camera.main;
            int ammo = arena.Shots.Ammo.Total;
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(hero.transform.position + Vector3.forward * .7f), true, true, .02f);
            aim.Pose();
            var startPitch = aim.Weapon.forward.y;
            void Step(bool run)
            {
                hero.MoveWithStick(Vector2.right, Quaternion.identity, .02f, run, !run && !hero.RunningWithPistol);
                aim.AnimateMovement(true, hero.GroundVelocity, hero.walkSpeed, .02f);
                hero.animator.Update(.02f);
                aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(hero.transform.position + Vector3.forward * 6f), true, true, .02f);
                aim.Pose();
            }
            for (int i = 0; i < 70; i++)
            {
                Step(true);
                if (i == 0) Assert.That(aim.Weapon.forward.y, Is.EqualTo(startPitch).Within(.1f));
                Assert.IsFalse(arena.AimingPistol);
                arena.Shots.Fire();
                Assert.AreEqual(ammo, arena.Shots.Ammo.Total);
            }
            Assert.IsTrue(aim.Weapon.gameObject.activeSelf);
            Assert.Greater(Vector3.Dot(hero.transform.forward, Vector3.right), .95f);
            Assert.Less(aim.Weapon.forward.y, -.55f);
            var rig = hero.animator;
            Assert.AreEqual(0f, rig.GetLayerWeight(rig.GetLayerIndex("Pistol")));
            Assert.That(hero.GroundVelocity.magnitude, Is.EqualTo(hero.runSpeed).Within(.02f));
            Assert.IsTrue(rig.GetCurrentAnimatorStateInfo(0).IsName("Run"));
            var right = rig.GetBoneTransform(HumanBodyBones.RightHand);
            var left = rig.GetBoneTransform(HumanBodyBones.LeftHand);
            for (int i = 0; i < 30; i++)
            {
                rig.Update(.02f);
                var leftStart = left.position;
                var rightStart = right.position;
                aim.Pose();
                Assert.Less(Vector3.Distance(left.position, leftStart), .001f);
                Assert.Less(Vector3.Distance(right.position, rightStart), .001f);
                Assert.Less(Vector3.Distance(right.position, aim.Weapon.position), .15f);
            }
            Step(false);
            arena.Shots.Fire();
            Assert.AreEqual(ammo, arena.Shots.Ammo.Total);
            for (int i = 0; i < 32; i++) Step(false);
            Assert.IsTrue(arena.AimingPistol);
            Assert.Greater(Vector3.Dot(aim.Weapon.forward, (aim.Target - aim.Muzzle).normalized), .999f);
            arena.Shots.Fire();
            Assert.AreEqual(ammo - 1, arena.Shots.Ammo.Total);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolStepsKeepKneesForwardAndFeetAligned()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var hero = arena.GetComponent<VehicleInput>().walker;
            var rig = hero.animator;
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var root = hero.transform;
            var left = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            var right = rig.GetBoneTransform(HumanBodyBones.RightFoot);
            for (int dir = 0; dir < 8; dir++)
            {
                var velocity = root.rotation * Quaternion.Euler(0, dir * 45, 0) * Vector3.forward * hero.walkSpeed;
                for (int i = 0; i < 150; i++)
                {
                    arena.Pistol.AnimateMovement(true, velocity, hero.walkSpeed, .02f);
                    rig.Update(.02f);
                    var leftStart = left.position;
                    var rightStart = right.position;
                    arena.Pistol.Pose();
                    Assert.Less(Vector3.Distance(leftStart, left.position), .001f);
                    Assert.Less(Vector3.Distance(rightStart, right.position), .001f);
                    for (int side = 0; side < 2; side++)
                    {
                        Vector3 Bone(HumanBodyBones id) => root.InverseTransformPoint(rig.GetBoneTransform(id + side).position);
                        var hip = Bone(HumanBodyBones.LeftUpperLeg);
                        var knee = Bone(HumanBodyBones.LeftLowerLeg);
                        var foot = Bone(HumanBodyBones.LeftFoot);
                        var toes = Bone(HumanBodyBones.LeftToes) - foot;
                        Assert.GreaterOrEqual(Vector3.ProjectOnPlane(knee - hip, foot - hip).z, -.001f);
                        Assert.Less(toes.normalized.y, -.09f);
                        Assert.Less(Mathf.Abs(Mathf.Atan2(toes.x, toes.z) * Mathf.Rad2Deg), 49f);
                    }
                }
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolStepsFollowAimRelativeVelocity()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var hero = arena.GetComponent<VehicleInput>().walker;
            var rig = hero.animator;
            int layer = rig.GetLayerIndex("Pistol");
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Assert.Greater(layer, 0);
            hero.transform.rotation = Quaternion.Euler(0, 75f, 0);
            void Check(Vector3 local, float speed, params string[] expected)
            {
                var velocity = hero.transform.TransformDirection(local.normalized * speed);
                for (int i = 0; i < 30; i++)
                {
                    arena.Pistol.AnimateMovement(true, velocity, hero.walkSpeed, .02f);
                    rig.Update(.02f);
                }
                var clips = rig.GetCurrentAnimatorClipInfo(layer);
                Assert.AreEqual(1f, rig.GetLayerWeight(layer));
                foreach (string name in expected)
                    Assert.IsTrue(System.Array.Exists(clips, c => c.clip.name == "Pistol " + name &&
                        c.clip.humanMotion && c.clip.isLooping && c.weight > .45f), name);
            }
            Check(Vector3.zero, 0f, "Idle");
            Check(Vector3.forward, hero.walkSpeed, "Forward");
            Check(Vector3.right, hero.walkSpeed, "Right");
            Check(Vector3.back, hero.walkSpeed, "Backward");
            Check(Vector3.left, hero.walkSpeed, "Left");
            Check(Vector3.forward + Vector3.left, hero.walkSpeed, "Forward", "Left");
            Check(Vector3.back + Vector3.right, hero.walkSpeed, "Backward", "Right");
            Check(Vector3.zero, 0f, "Idle");
            var left = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            var right = rig.GetBoneTransform(HumanBodyBones.RightFoot);
            var leftStart = left.position;
            var rightStart = right.position;
            float drift = 0f;
            for (int i = 0; i < 150; i++)
            {
                arena.Pistol.AnimateMovement(true, Vector3.zero, hero.walkSpeed, .02f);
                rig.Update(.02f);
                arena.Pistol.Pose();
                drift = Mathf.Max(drift, Mathf.Max(Vector3.Distance(leftStart, left.position),
                    Vector3.Distance(rightStart, right.position)));
            }
            Assert.Less(drift, .001f, "Both feet should stay planted after braking.");
            Check(Vector3.forward, hero.walkSpeed, "Forward");
            Assert.Greater(rig.GetFloat("AimRate"), 0f);
            arena.SelectPistol(false);
            yield return WaitForWeapon(arena);
            Assert.AreEqual(0f, rig.GetLayerWeight(layer));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator OpenDoorFollowsMetalHitButNotGlass()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            int tested = 0;
            foreach (var parked in Object.FindObjectsByType<ParkedVehicle>(FindObjectsSortMode.None))
            {
                if (!parked.name.Contains("Mercedes") && !parked.name.Contains("2107")) continue;
                var car = parked.GetComponent<VehicleInteractions>();
                for (int i = 0; i < 2; i++)
                {
                    car.SetPanelProgress(i, 1f);
                    car.ReleasePanel(i);
                    car.StartSwing(i);
                    Physics.SyncTransforms();
                    var door = car.panels[i];
                    var parts = door.GetComponentsInChildren<MeshRenderer>();
                    var glass = System.Array.Find(parts, r => r.name.StartsWith("Glass_") && r.enabled);
                    var metal = System.Array.Find(parts, r => r.name.StartsWith("Door_") && r.enabled);
                    Assert.IsTrue(glass && metal, parked.name);
                    var axis = car.transform.up * (i == 0 ? 1f : -1f);
                    var tangent = Vector3.Cross(axis, metal.bounds.center - door.position).normalized;
                    foreach (var part in new[] { glass, metal })
                    {
                        var direction = i == 0 ? -tangent : tangent;
                        var ray = new Ray(part.bounds.center - direction * .55f, direction);
                        Assert.IsTrue(arena.Pistol.Cast(ray, 1f, out var hit, out var picked), part.name);
                        Assert.IsTrue(picked, part.name + " hit " + hit.collider.name);
                        Assert.IsFalse(arena.Pistol.Cast(ray, hit.distance - .005f, out _, out _));
                        var lastStep = new Ray(ray.GetPoint(hit.distance - .005f), direction);
                        Assert.IsTrue(arena.Pistol.Cast(lastStep, .01f, out _, out var nearPart));
                        Assert.AreSame(picked, nearPart);
                        var marks = new BulletMarks();
                        marks.Place(hit, direction, doorPart: picked);
                        var mark = GameObject.Find("След пули").transform;
                        var local = door.InverseTransformPoint(mark.position);
                        var before = door.localRotation;
                        for (int step = 0; step < 20; step++) car.StepDoorPhysics(.02f);
                        marks.Update();
                        float change = Quaternion.Angle(before, door.localRotation);
                        if (part == glass) Assert.Less(change, .05f, picked.name);
                        else
                        {
                            Assert.That(change, Is.InRange(.25f, 7f), picked.name);
                            Assert.Greater(Vector3.Dot(mark.position - hit.point, direction), 0f);
                        }
                        Assert.Less(Vector3.Distance(door.TransformPoint(local), mark.position), .001f);
                        marks.Dispose();
                        yield return null;
                    }
                    car.SetPanelProgress(i, 0f);
                    car.ReleasePanel(i);
                    var closed = door.localRotation;
                    car.NudgeDoor(metal.transform, metal.bounds.center, car.transform.right);
                    car.StepDoorPhysics(.02f);
                    Assert.Less(Quaternion.Angle(closed, door.localRotation), .05f);
                    tested++;
                }
            }
            Assert.GreaterOrEqual(tested, 4);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator GlassKeepsMarksAndRoundStopsAtFirstSolidInSameStep()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var aim = arena.Pistol;
            var view = Camera.main;
            var hero = arena.GetComponent<VehicleInput>().walker.transform;
            var point = hero.position + view.transform.right * 6f;
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(point), true, true, .02f);
            aim.Pose();
            var ray = new Ray(aim.Muzzle, aim.ShotDirection);
            var surfaces = new GameObject[4];
            for (int i = 0; i < surfaces.Length; i++)
            {
                var panel = surfaces[i] = GameObject.CreatePrimitive(PrimitiveType.Cube);
                panel.transform.SetPositionAndRotation(ray.GetPoint(i + 1), Quaternion.LookRotation(ray.direction));
                panel.transform.localScale = new Vector3(.5f, .5f, .02f);
                panel.AddComponent<BulletSurface>().surface = i == 2 ? BulletSurface.Kind.Metal : BulletSurface.Kind.Glass;
            }
            Physics.SyncTransforms();
            arena.Shots.Fire();
            var trail = arena.transform.Find("Пуля").GetComponent<LineRenderer>();
            arena.Shots.Advance(1f / 86f);
            Assert.Less(Vector3.Distance(ray.GetPoint(1f), trail.GetPosition(1)), .002f);
            arena.Shots.Advance(.1f);
            Assert.Less(Vector3.Distance(ray.GetPoint(2.99f), trail.GetPosition(1)), .002f);
            var glassAudio = System.Array.FindAll(Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None),
                v => v.name == "Пробитие стекла");
            Assert.AreEqual(2, glassAudio.Length);
            foreach (var voice in glassAudio)
            {
                Assert.IsTrue(voice.isPlaying);
                Assert.AreEqual("BulletGlass", voice.clip.name);
                Assert.That(voice.clip.length, Is.EqualTo(.35f).Within(.002f));
                Assert.AreEqual("Combat", voice.outputAudioMixerGroup.name);
            }
            Assert.IsTrue(GameObject.Find("Попадание в металл").GetComponent<AudioSource>().isPlaying);
            arena.Shots.Advance(.25f);
            var marks = System.Array.FindAll(Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None),
                r => r.name == "След пули");
            Assert.AreEqual(3, marks.Length);
            for (int i = 0; i < 3; i++)
            {
                var expected = ray.GetPoint(i + .99f);
                var mark = System.Array.Find(marks, r => Vector3.Distance(r.transform.position, expected) < .005f);
                Assert.IsTrue(mark);
                var block = new MaterialPropertyBlock();
                mark.GetPropertyBlock(block);
                Assert.AreEqual((float)surfaces[i].GetComponent<BulletSurface>().surface, block.GetFloat("_Kind"));
            }
            foreach (var panel in surfaces) Object.Destroy(panel);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolShotThroughWindowWoundsDriverAndStainsGlass()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var aim = arena.Pistol;
            var view = Camera.main;
            var point = arena.GetComponent<VehicleInput>().walker.transform.position + view.transform.right * 6f;
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(point), true, true, .02f);
            aim.Pose();
            var ray = new Ray(aim.Muzzle, aim.ShotDirection);
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = Object.Instantiate(prefab, Vector3.zero, Quaternion.FromToRotation(Vector3.right, ray.direction));
            var state = Random.state;
            var saved = UseDefaultBloodControls();
            bool show = FightSettings.ShowBlood;
            try
            {
                Random.InitState(72);
                FightSettings.ShowBlood = true;
                TrafficOccupant.Seat(car.transform, true);
                var driver = car.GetComponent<VehicleController>().DriverTarget;
                car.transform.position += ray.GetPoint(1.6f) - driver.HeadBone.position - car.transform.up * .065f;
                Physics.SyncTransforms();
                var pane = System.Array.Find(car.GetComponentsInChildren<MeshRenderer>(), r => r.name == "Glass_FL_Main");
                arena.Shots.Fire();
                arena.Shots.Advance(.1f);
                Assert.AreSame(driver, arena.Shots.LastHit);
                Assert.IsTrue(driver.Dead);
                var cap = driver.Rig.GetComponent<LooseHat>();
                Assert.IsTrue(cap.Dropped);
                Assert.IsFalse(cap.hat.IsChildOf(car.transform));
                var wound = System.Array.Find(Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None),
                    f => f.name == "След пули" && Vector3.Distance(f.transform.position, driver.HeadBone.position) < .20f);
                Assert.IsNotNull(wound);
                Assert.Greater(wound.sharedMesh.vertexCount, 4);
                var blood = arena.Shots.Blood;
                Assert.Positive(blood.Airborne);
                blood.Advance(.15f);
                int stains = blood.SurfaceStains;
                var damage = car.GetComponent<VehicleDamage>();
                for (int i = 0; i < damage.temperedShatterHits; i++)
                    damage.HitGlassWithBullet(pane, pane.bounds.center, ray.direction);
                blood.SendMessage("LateUpdate");
                Assert.Less(blood.SurfaceStains, stains, "Breaking the side window removes its blood stains");
            }
            finally
            {
                FightSettings.ShowBlood = show;
                RestoreBloodControls(saved);
                Random.state = state;
                Object.Destroy(car);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator RepeatedShotsShatterBothWindowsWithDebrisAndBreakSound()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var aim = arena.Pistol;
            var view = Camera.main;
            var point = arena.GetComponent<VehicleInput>().walker.transform.position + view.transform.right * 6f;
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(point), true, true, .02f);
            aim.Pose();
            var ray = new Ray(aim.Muzzle, aim.ShotDirection);
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = Object.Instantiate(prefab, Vector3.zero, Quaternion.FromToRotation(Vector3.right, ray.direction));
            var pane = System.Array.Find(car.GetComponentsInChildren<MeshRenderer>(), r => r.name == "Glass_FL_Main");
            car.transform.position += ray.GetPoint(1f) - pane.bounds.center;
            Physics.SyncTransforms();
            var damage = car.GetComponent<VehicleDamage>();
            for (int i = 0; i < damage.temperedShatterHits; i++)
            {
                Assert.Zero(damage.BrokenGlassCount);
                arena.Shots.Fire();
                arena.Shots.Advance(.3f);
            }
            Assert.AreEqual(2, damage.BrokenGlassCount);
            Assert.IsTrue(pane.enabled);
            for (float end = Time.time + damage.crumbleDelay + .1f; pane.enabled && Time.time < end;) yield return null;
            Assert.IsFalse(pane.enabled);
            var debris = GameObject.Find("Settled glass · " + car.name).GetComponent<GlassDebris>();
            Assert.That(debris.FragmentCount, Is.InRange(1, 48));
            var crumbs = debris.GetComponent<ParticleSystem>();
            Assert.IsTrue(crumbs && crumbs.particleCount > 0);
            Assert.IsEmpty(debris.GetComponentsInChildren<Rigidbody>());
            var breaks = System.Array.FindAll(Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None),
                v => v.name == "Разбитие стекла");
            Assert.AreEqual(2, breaks.Length);
            foreach (var voice in breaks)
            {
                Assert.AreSame(Resources.Load<AudioClip>("WindowStrike"), voice.clip);
                Assert.IsTrue(voice.isPlaying);
            }
            int fragments = debris.FragmentCount;
            arena.Shots.Fire();
            arena.Shots.Advance(.3f);
            Assert.AreEqual(fragments, debris.FragmentCount);
            yield return new ExitPlayMode();
        }

        static readonly float[] HoodImpacts = { 0f, 14f, 22f };

        [UnityTest]
        public IEnumerator MercedesHoodReceivesShallowShotAtReticle([ValueSource(nameof(HoodImpacts))] float speed)
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var car = System.Array.Find(Object.FindObjectsByType<ParkedVehicle>(FindObjectsSortMode.None),
                v => v.name.Contains("Mercedes"));
            var hood = car.GetComponent<VehicleInteractions>().panels[4].GetComponent<MeshRenderer>();
            if (speed > 0f)
            {
                var damage = car.GetComponent<VehicleDamage>();
                damage.wheelBreakChance = 0f;
                damage.ApplyImpact(car.transform.TransformPoint(-.55f, .7f, 2.5f), -car.transform.forward, speed);
                Assert.IsFalse(hood.gameObject.activeInHierarchy);
                hood = Object.FindFirstObjectByType<PhysicalLid>().GetComponent<MeshRenderer>();
                Assert.AreEqual(speed >= 18f, hood.TryGetComponent<LooseHoodSheet>(out _));
            }
            var centre = hood.bounds.center;
            var hero = arena.GetComponent<VehicleInput>().walker;
            var start = centre - car.transform.right * 5f;
            start.y = .015f;
            hero.SetWalking(true, start);
            Physics.SyncTransforms();
            var view = Camera.main;
            view.transform.SetPositionAndRotation(centre + Vector3.up * 8f, Quaternion.LookRotation(Vector3.down, Vector3.forward));
            var sight = view.ScreenPointToRay(view.pixelRect.center);
            float distance = 10f;
            Assert.IsTrue(MeshPick.Closer(hood, sight, ref distance));
            var aim = arena.Pistol;
            aim.Aim(view, Vector2.zero, view.pixelRect.center, true, true, .02f);
            Assert.Less(Vector3.Distance(aim.Target, sight.GetPoint(distance)), .005f);
            aim.Pose();
            var shot = new Ray(aim.Muzzle, aim.ShotDirection);
            distance = 8f;
            Assert.IsTrue(MeshPick.Closer(hood, shot, ref distance));
            arena.Shots.Fire();
            arena.Shots.Advance(.2f);
            var mark = GameObject.Find("След пули").GetComponent<Renderer>();
            Assert.IsTrue(mark.enabled);
            Assert.Less(Vector3.Distance(mark.transform.position, shot.GetPoint(distance)), .006f);
            var properties = new MaterialPropertyBlock();
            mark.GetPropertyBlock(properties);
            Assert.AreEqual((float)BulletSurface.Kind.Metal, properties.GetFloat("_Kind"));
            Assert.Greater(properties.GetFloat("_Stretch"), 1f);
            Assert.AreEqual("Bullet mark", mark.GetComponent<MeshFilter>().sharedMesh.name);
            Assert.IsTrue(GameObject.Find("Попадание в металл").GetComponent<AudioSource>().isPlaying);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator EmptyFloorAndSnowKeepPistolAndBulletLevelBeyondCursor()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var aim = arena.Pistol;
            var view = Camera.main;
            var direction = view.transform.right;
            var stop = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stop.transform.position = aim.Pivot + direction * 6f;
            Physics.SyncTransforms();
            foreach (int cm in new[] { 0, 35 })
            {
                arena.SetSnow(cm);
                foreach (float reach in new[] { .12f, 2f })
                {
                    Vector2 pixel = view.WorldToScreenPoint(aim.Pivot + direction * reach);
                    aim.Aim(view, Vector2.zero, pixel, true, true, .02f);
                    aim.Pose();
                    Assert.Greater(Vector3.Dot(aim.Weapon.forward, direction), .999f);
                    Assert.AreEqual(0f, aim.Weapon.forward.y, .0001f);
                    Assert.AreEqual(0f, aim.ShotDirection.y, .0001f);
                }
                var origin = aim.Muzzle;
                arena.Shots.Fire();
                arena.Shots.Advance(.05f);
                var trail = arena.transform.Find("Пуля").GetComponent<LineRenderer>();
                Assert.AreEqual(origin.y, trail.GetPosition(1).y, .001f);
                Assert.Greater(Vector3.Dot(trail.GetPosition(1) - origin, direction), 4f);
                arena.Shots.Advance(.05f);
                var end = trail.GetPosition(1);
                Assert.AreEqual(origin.y, end.y, .001f);
                Assert.Less(Vector3.Distance(end, stop.GetComponent<Collider>().ClosestPoint(end)), .001f);
                arena.Shots.Advance(.3f);
            }
            Object.Destroy(stop);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolRoundTravelsFromMuzzleToReticleAndStopsAtCover()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var aim = arena.Pistol;
            var view = Camera.main;
            var hero = arena.GetComponent<VehicleInput>().walker.transform;
            var point = hero.position + view.transform.right * 5f;
            var targetBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            targetBlock.transform.position = point + Vector3.up * .25f;
            targetBlock.transform.localScale = new Vector3(.6f, .5f, .6f);
            Physics.SyncTransforms();
            point = targetBlock.transform.position;
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(point), true, true, .02f);
            aim.Pose();
            var origin = aim.Muzzle;
            var target = aim.Target;
            Assert.That(target.y, Is.EqualTo(point.y + .25f).Within(.01f));
            arena.Shots.Fire();
            var trail = arena.transform.Find("Пуля").GetComponent<LineRenderer>();
            Assert.Less(Vector3.Distance(origin, trail.GetPosition(0)), .001f);
            arena.Shots.Advance(.01f);
            Assert.That(Vector3.Distance(origin, trail.GetPosition(1)), Is.InRange(.1f, 1f));
            hero.Rotate(0, 90, 0);
            arena.Shots.Advance(.2f);
            Assert.Less(Vector3.Distance(target, trail.GetPosition(1)), .01f);
            Assert.AreEqual(2, trail.positionCount);
            Assert.Less(trail.endWidth, .025f);
            float alpha = trail.endColor.a;
            Assert.That(alpha, Is.InRange(.1f, .35f));
            Assert.Less(trail.startColor.a, alpha);
            arena.Shots.Advance(.1f);
            Assert.IsTrue(trail.enabled);
            Assert.That(trail.endColor.a, Is.InRange(.01f, alpha - .01f));
            Assert.Less(Vector3.Distance(target, trail.GetPosition(1)), .01f);
            arena.Shots.Advance(.11f);
            Assert.IsFalse(trail.enabled);
            Assert.AreEqual(0f, trail.endColor.a);

            var cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cover.AddComponent<BulletSurface>().surface = BulletSurface.Kind.Metal;
            cover.transform.position = (origin + target) * .5f;
            cover.transform.localScale = new Vector3(.06f, 1f, .06f);
            Physics.SyncTransforms();
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(point), true, true, .02f);
            aim.Pose();
            arena.Shots.Fire();
            Assert.AreEqual(alpha, trail.endColor.a);
            arena.Shots.Advance(.2f);
            Assert.Less(Vector3.Distance(cover.transform.position, trail.GetPosition(1)), .08f);
            var impact = GameObject.Find("Попадание в металл").GetComponent<AudioSource>();
            Assert.IsTrue(impact.isPlaying);
            Assert.Less(Vector3.Distance(impact.transform.position, trail.GetPosition(1)), .001f);
            cover.SetActive(false);
            Object.Destroy(cover);
            targetBlock.SetActive(false);
            Object.Destroy(targetBlock);
            point.y -= .25f;

            arena.Shots.Advance(.1f);
            var crate = arena.GetComponentInChildren<CrateImpact>();
            var box = crate.GetComponent<BoxCollider>();
            crate.transform.position += point - box.bounds.center + Vector3.up * box.bounds.extents.y;
            Physics.SyncTransforms();
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(box.bounds.center), true, true, .02f);
            aim.Pose();
            Assert.IsFalse(crate.Loose);
            arena.Shots.Fire();
            arena.Shots.Advance(.2f);
            Assert.IsTrue(crate.Loose);
            var boards = crate.GetComponent<MarketCrate>();
            Assert.Greater(boards.Broken + boards.Missing, 0);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PistolTracksPointerAndStickWhileWalkingBackwards()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var hero = arena.GetComponent<VehicleInput>().walker;
            var view = Camera.main;
            var aim = arena.Pistol;
            Assert.IsTrue(arena.AimingPistol);
            Assert.IsTrue(aim.Weapon.gameObject.activeInHierarchy);
            Assert.IsNull(aim.Weapon.GetComponentInChildren<Collider>());
            Assert.AreEqual(2, aim.Weapon.GetComponent<LODGroup>().lodCount);
            Assert.AreEqual(aim.Weapon.Find("Muzzle").position, aim.Muzzle);
            var mesh = aim.Weapon.GetComponentInChildren<MeshFilter>().sharedMesh;
            Assert.That(aim.Weapon.InverseTransformPoint(aim.Muzzle).z, Is.EqualTo(mesh.bounds.max.z).Within(.002f));
            var pivot = hero.transform.position + Vector3.up * 1.4f;
            Vector2 origin = view.WorldToScreenPoint(pivot);
            Vector2 mouse = origin + Vector2.left * 90f;
            aim.Aim(view, Vector2.zero, mouse, true, true, .02f);
            aim.Pose();
            Assert.AreEqual(mouse, aim.Reticle);
            Assert.Greater(Vector3.Dot(aim.Weapon.forward, (aim.Target - aim.Muzzle).normalized), .999f);
            Assert.Less(Vector2.Distance(mouse, view.WorldToScreenPoint(aim.Target)), .1f);
            Assert.Less(Vector3.Distance(aim.Weapon.position,
                hero.animator.GetBoneTransform(HumanBodyBones.RightHand).position), .15f);

            aim.Aim(view, Vector2.right, mouse, false, true, .02f);
            var first = aim.Reticle;
            Assert.Greater(first.x, mouse.x);
            Assert.AreEqual(mouse.y, first.y);
            aim.Aim(view, Vector2.right, mouse, false, true, .02f);
            Assert.Greater(aim.Reticle.x, first.x);
            aim.Aim(view, Vector2.right, mouse, false, true, 2f);
            var edge = aim.Reticle;
            Assert.AreEqual(view.pixelRect.xMax - 1f, edge.x);
            hero.MoveWithStick(Vector2.left, view.transform.rotation, .04f, false, true);
            aim.Aim(view, Vector2.zero, mouse, false, true, .02f);
            Assert.AreEqual(edge, aim.Reticle);
            Assert.Greater(Vector3.Dot(hero.transform.forward, view.transform.right), .9f);
            Assert.Less(Vector3.Dot(hero.GroundVelocity, hero.transform.forward), -.1f);
            aim.Aim(view, Vector2.zero, mouse, true, true, .02f);
            Assert.AreEqual(mouse, aim.Reticle);
            arena.SelectPistol(false);
            yield return WaitForWeapon(arena);
            Assert.IsFalse(aim.Weapon.gameObject.activeSelf);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator EveryParkingLaneHasCratesAndOnlyTheHitStackFalls()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var cars = arena.GetComponent<VehicleInput>().vehicles;
            var crates = arena.GetComponentsInChildren<MarketCrate>();
            Assert.AreEqual(51, crates.Length);
            foreach (var car in cars)
            {
                var ahead = System.Array.Find(crates, c =>
                {
                    var p = car.transform.InverseTransformPoint(c.transform.position);
                    return Mathf.Abs(p.x) < .6f && p.z > 10;
                });
                Assert.IsNotNull(ahead, car.name);
            }
            foreach (var crate in crates)
            {
                Assert.Greater(crate.transform.position.magnitude, 7f);
                Assert.IsFalse(crate.GetComponent<CrateImpact>().Loose);
            }

            var body = System.Array.Find(cars, c => Mathf.Abs(c.transform.position.x + 3f) < .2f).body;
            body.position = new Vector3(-3f, .1f, -4f);
            body.linearVelocity = Vector3.back * 19;
            Physics.SyncTransforms();
            float until = Time.realtimeSinceStartup + 5;
            while (!System.Array.Exists(crates, c => c.GetComponent<CrateImpact>().Loose)
                && Time.realtimeSinceStartup < until) yield return null;
            foreach (var crate in crates)
                Assert.AreEqual(Mathf.Abs(crate.transform.position.x + 3f) < 1.8f,
                    crate.GetComponent<CrateImpact>().Loose, crate.name);
            Assert.IsTrue(System.Array.Exists(crates, c => c.Broken + c.Missing > 0));
            Assert.AreEqual(crates.Length, arena.GetComponentsInChildren<CrateImpact>().Length);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PyramidStaysStackedUntilTheHatchbackHitsItsBase() => HitPyramid(0f);

        [UnityTest]
        public IEnumerator PyramidGlancingHitDoesNotLaunchCratesFromTheWheels() => HitPyramid(.65f);

        static IEnumerator HitPyramid(float offset)
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var pile = arena.transform.Find("Деревянные ящики/Пирамида");
            var boxes = pile.GetComponentsInChildren<CrateImpact>();
            Assert.AreEqual(30, boxes.Length);
            var car = System.Array.Find(arena.GetComponent<VehicleInput>().vehicles, c => c.name.Contains("2109"));
            var target = car.transform.InverseTransformPoint(pile.position);
            Assert.That(target.x, Is.EqualTo(0).Within(.1f));
            Assert.That(target.z, Is.EqualTo(30).Within(.1f));
            float height = MarketCrate.HeightForRows(4);
            var tick = new WaitForFixedUpdate();
            float until = Time.fixedTime + .5f;
            while (Time.fixedTime < until) yield return tick;
            CrateImpact top = null;
            for (int level = 0; level < 4; level++)
            {
                int width = 4 - level;
                float middle = (width - 1) * .5f;
                for (int row = 0; row < width; row++)
                for (int col = 0; col < width; col++)
                {
                    var slot = new Vector3((col - middle) * .63f, level * height, (row - middle) * .43f);
                    var box = System.Array.Find(boxes, b => Vector3.Distance(b.transform.localPosition, slot) < .001f);
                    Assert.IsNotNull(box, $"Missing crate at {slot}");
                    Assert.IsFalse(box.Loose);
                    if (width == 1) top = box;
                }
            }
            var topStart = top.transform.position;
            car.body.position = pile.position + new Vector3(offset, .1f, 5);
            const float speed = 18f;
            car.body.linearVelocity = Vector3.back * speed;
            Physics.SyncTransforms();
            until = Time.fixedTime + 1.5f;
            float peak = 0, sideways = 0, rise = 0;
            while (Time.fixedTime < until)
            {
                yield return tick;
                foreach (var box in pile.GetComponentsInChildren<CrateImpact>())
                {
                    var v = box.GetComponent<Rigidbody>().linearVelocity;
                    peak = Mathf.Max(peak, v.magnitude);
                    sideways = Mathf.Max(sideways, Mathf.Abs(v.x));
                    rise = Mathf.Max(rise, v.y);
                }
            }
            Debug.Log($"Pyramid peak {peak:F2}, lateral {sideways:F2}, up {rise:F2} m/s");
            // Regression guard for the delayed impulse when the suspension reaches the pile.
            Assert.Less(peak, speed * 2f);
            Assert.IsTrue(System.Array.TrueForAll(boxes, b => b.Loose));
            Assert.IsTrue(System.Array.Exists(boxes, b => b.GetComponent<MarketCrate>().Broken > 0));
            Assert.AreEqual(30, pile.GetComponentsInChildren<CrateImpact>().Length);
            Assert.Greater(Vector3.Distance(top.transform.position, topStart), height);
            Assert.Less(car.body.position.z, pile.position.z - 3);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator AimingBeforeEntryKeepsMercedesDriverOnSeatWhileClosingDoor()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            yield return EquipAndAim(arena);
            var driver = arena.GetComponent<VehicleInput>();
            var car = System.Array.Find(driver.vehicles, c => c.name.Contains("Mercedes"));
            var hero = driver.walker;
            var rig = hero.animator;
            var door = car.transform.TransformPoint(-1.35f, 0f, .3f);
            door.y = .02f;
            hero.SetWalking(true, door);
            yield return null;
            Assert.IsTrue(arena.AimingPistol);
            int layer = rig.GetLayerIndex("Pistol");
            Assert.AreEqual(1f, rig.GetLayerWeight(layer));
            Assert.IsTrue(driver.BeginEnterNearestVehicle(), driver.Hint);
            Assert.AreSame(car, driver.TransitionVehicle);
            yield return null;
            yield return null;
            Assert.IsFalse(arena.Pistol.Weapon.gameObject.activeSelf);
            var entry = rig.GetComponent<MixamoCarEntry>();
            var hip = rig.GetBoneTransform(HumanBodyBones.Hips);
            Vector3 LocalHip() => car.transform.InverseTransformPoint(hip.position);
            for (int i = 0; i < 180 && driver.IsTransitioning && entry.Progress < .9f; i++)
            {
                driver.AdvanceDoorTransition(.05f);
                entry.ApplyEntryPose();
            }
            Assert.IsTrue(driver.IsTransitioning);
            Assert.GreaterOrEqual(entry.Progress, .9f);
            var closing = LocalHip();
            driver.AdvanceDoorTransition(2f);
            Assert.AreSame(car, driver.vehicle);
            Assert.IsFalse(hero.Gun.UsesWeaponWheel);
            hero.Gun.HandleWeaponInput(new GamepadControls.Frame { NextWeaponPressed = true }, false, 1, 1f);
            Assert.IsTrue(hero.Gun.Selected);
            Assert.That(LocalHip().x, Is.InRange(-.48f, -.32f));
            Assert.Less(Vector3.Distance(closing, LocalHip()), .12f, $"Closing at {closing}, seated at {LocalHip()}");
            Assert.IsTrue(driver.BeginExitVehicle(), driver.Hint);
            yield return WaitForTransition(driver);
            yield return WaitForWeapon(arena);
            Assert.IsTrue(arena.AimingPistol);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CanDriveEachArenaCarAndReturnToSparring()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            for (int i = 0; i < 20; i++) yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var driver = arena.GetComponent<VehicleInput>();
            var hero = driver.walker;
            Assert.AreEqual(15, driver.vehicles.Length);
            Assert.IsTrue(System.Array.Exists(driver.vehicles, c => c.TryGetComponent<ArticulatedBus>(out _)));
            Assert.IsTrue(System.Array.Exists(driver.vehicles, c => c.name == "GAZ3102 Parked"));
            foreach (var car in driver.vehicles)
            {
                var door = car.TryGetComponent<ArticulatedBus>(out _)
                    ? car.transform.TransformPoint(1.6f, 0f, 8.5f)
                    : car.transform.TransformPoint(-1.35f, 0f, .3f);
                door.y = .02f;
                hero.SetWalking(true, door);
                yield return null;
                Assert.IsTrue(driver.BeginEnterNearestVehicle(), car.name + " " + driver.Hint);
                yield return WaitForTransition(driver);
                Assert.AreSame(car, driver.vehicle);
                Assert.IsFalse(hero.IsWalking);

                // Batch mode has no focused game window. Feed the same pedal frames directly.
                driver.enabled = false;
                var start = car.body.position;
                driver.HandleDrivingInput(new GamepadControls.Frame { Throttle = 1f });
                float limit = Time.realtimeSinceStartup + 8;
                while (Vector3.Dot(car.body.position - start, car.transform.forward) < 1f)
                {
                    Assert.Less(Time.realtimeSinceStartup, limit, car.name);
                    yield return null;
                }
                Assert.IsTrue(car.EngineRunning);
                // In motion the game camera leads the car down the road.
                Assert.AreSame(car.transform, Camera.main.GetComponent<TopDownCamera>().target);
                driver.HandleDrivingInput(new GamepadControls.Frame { Handbrake = true });
                limit = Time.realtimeSinceStartup + 8;
                while (car.SpeedKph > 1f)
                {
                    Assert.Less(Time.realtimeSinceStartup, limit, car.name);
                    yield return null;
                }
                AssertCentered(car.transform);
                driver.enabled = true;
                Assert.IsTrue(driver.BeginExitVehicle(), car.name + " " + driver.Hint);
                yield return WaitForTransition(driver);
                Assert.IsNull(driver.vehicle);
                Assert.IsTrue(hero.IsWalking && hero.controller.enabled);
                Assert.AreSame(arena.transform, hero.transform.parent);
                AssertCentered(hero.transform);
            }
            hero.Strike();
            Assert.IsTrue(hero.Attacking);
            yield return new ExitPlayMode();
        }

        static IEnumerator WaitForTransition(VehicleInput driver)
        {
            float limit = Time.realtimeSinceStartup + 15;
            while (driver.IsTransitioning)
            {
                Assert.Less(Time.realtimeSinceStartup, limit, driver.Hint);
                yield return null;
            }
            yield return null;
        }

        static void AssertCentered(Transform target)
        {
            var follow = Camera.main.GetComponent<TopDownCamera>();
            Assert.That(follow.target, Is.SameAs(target));
            // Let the driving lead or walking follow lag settle.
            for (int i = 0; i < 40; i++) follow.FollowStep(.02f);
            var center = Camera.main.WorldToViewportPoint(target.position);
            Assert.AreEqual(.5f, center.x, .04f);
            Assert.AreEqual(.5f, center.y, .04f);
        }

        [UnityTest]
        public IEnumerator HeroCanTurnInGuardAndStepAlongScreenAxes()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var hero = Object.FindFirstObjectByType<WalkingPlayer>();
            Assert.IsTrue(hero.animator.isHuman);
            hero.Strike();
            Assert.IsTrue(hero.Attacking);
            var camera = Camera.main;
            Assert.IsFalse(camera.orthographic);
            var follow = camera.GetComponent<TopDownCamera>();
            float Distance() => Vector3.Distance(camera.transform.position, hero.transform.position);
            void Zoom(float scroll)
            {
                follow.ApplyMouseLook(Vector2.zero, scroll);
                follow.FollowStep(1f);
            }
            float initialDistance = Distance();
            Assert.AreEqual(follow.heightDistance * follow.HeightScale, initialDistance, .02f);
            Zoom(1f);
            Assert.Less(Distance(), initialDistance);
            Zoom(-1f);
            Assert.AreEqual(initialDistance, Distance(), .02f);
            Zoom(50f);
            Assert.AreEqual(follow.heightDistance * .2f, Distance(), .02f);
            Zoom(-50f);
            Assert.AreEqual(follow.heightDistance * 1.4f, Distance(), .02f);
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(Resources.Load<Shader>("SparringFloor")));
            var size = hero.Arena.transform.Find("Пол").GetComponent<Collider>().bounds.size;
            Assert.AreEqual(6480f * 3f, size.x * size.z, .01f);
            for (int i = 0; i < 4; i++)
            {
                var direction = Quaternion.Euler(0, i * 90, 0) * Vector3.forward;
                Assert.IsTrue(Physics.Raycast(hero.transform.position + Vector3.up * .15f, direction, out var wall, size.x * .5f));
                Assert.AreEqual(size.x * .5f - .2f, wall.distance, .01f);
            }
            var pixel = camera.WorldToScreenPoint(hero.transform.position + Vector3.up + Vector3.right);
            hero.transform.rotation = hero.Arena.PointerDirection(hero.transform, pixel);
            var start = hero.transform.position;
            hero.MoveKeyboard(Vector2.up, camera.transform.rotation, .05f, false, false, false);
            Assert.Greater(hero.transform.position.z, start.z);
            Assert.Greater(hero.transform.forward.x, .99f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator SchemesSeparateCameraFromAttackAndKeepNormalPlayback()
        {
            yield return SceneModeSwitchTests.EnterSparring();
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
            var follow = camera.GetComponent<TopDownCamera>();
            follow.FollowStep(.02f);
            float yaw = camera.eulerAngles.y;
            foreach (SparringArena.Scheme scheme in System.Enum.GetValues(typeof(SparringArena.Scheme)))
            {
                arena.Select(scheme);
                follow.ApplyMouseLook(Vector2.right * 30, 0f);
                follow.FollowStep(.02f);
                Assert.AreEqual(yaw, camera.eulerAngles.y, .01f);
            }
            follow.ApplyMouseLook(Vector2.right * ((90f - yaw) / follow.orbitSensitivity), 0f, wheelDrag: true);
            follow.FollowStep(.02f);
            arena.Select(SparringArena.Scheme.Auto);
            hero.Strike();
            arena.ApplyAim(Vector2.zero);
            Assert.Greater(hero.transform.forward.z, .99f);
            arena.MoveAim(Vector2.up * 30);
            arena.ApplyAim(Vector2.zero);
            Assert.AreEqual(90f, camera.eulerAngles.y, .01f);
            Assert.Greater(hero.transform.forward.z, .99f);
            Assert.Greater((arena.ActionDirection(Vector2.zero).Value * Vector3.forward).x, .1f);
            arena.Select(SparringArena.Scheme.Movement);
            arena.ApplyAim(Vector2.down);
            Assert.Less(hero.transform.forward.x, -.99f);
            follow.ApplyMouseLook(Vector2.right * 30, 0f, wheelDrag: true);
            follow.FollowStep(.02f);
            Assert.AreEqual(180f, camera.eulerAngles.y, .01f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator PlaygroundWalkersKeepNormalPlaybackAtSlowerPace()
        {
            yield return new EnterPlayMode();
            Object.FindFirstObjectByType<SceneModeSwitch>().SwitchTo(SceneModeSwitch.RagdollPath);
            float deadline = Time.realtimeSinceStartup + 15f;
            while (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != SceneModeSwitch.RagdollPath &&
                   Time.realtimeSinceStartup < deadline) yield return null;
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
        public IEnumerator SparringAutoCameraIsOptionalAndLowersHeightByTenPercent()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            var view = Camera.main;
            var follow = view.GetComponent<TopDownCamera>();
            bool savedCamera = FightSettings.AutoCamera;
            try
            {
                FightSettings.AutoCamera = false;
                var initial = view.transform.position;
                float height = initial.y - hero.transform.position.y;
                arena.ToggleOpponent();
                var opponent = arena.GetComponentInChildren<BoxingOpponent>();
                void Settle()
                {
                    for (int i = 0; i < 100; i++) follow.FollowStep(.03f);
                }
                Settle();
                Assert.That(Vector3.Distance(initial, view.transform.position), Is.LessThan(.01f));
                FightSettings.AutoCamera = true;
                Settle();
                var a = view.WorldToViewportPoint(hero.transform.position + Vector3.up);
                var b = view.WorldToViewportPoint(opponent.transform.position + Vector3.up);
                Assert.That(a.y, Is.EqualTo(b.y).Within(.01f));
                Assert.That(a.x + b.x, Is.EqualTo(1f).Within(.01f));
                Assert.That(view.transform.position.y - hero.transform.position.y, Is.EqualTo(height * .9f).Within(.01f));
                follow.ApplyMouseLook(Vector2.zero, 1f);
                follow.FollowStep(1f);
                Assert.Less(view.transform.position.y, initial.y);
                arena.ToggleOpponent();
                Settle();
                Assert.That(view.transform.position.y, Is.EqualTo(initial.y).Within(.01f));
            }
            finally { FightSettings.AutoCamera = savedCamera; }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator GroupClickSwitchesDuringRecoveryEvenWithFullQueue()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            int capacity = FightSettings.StaminaCapacity;
            try
            {
                FightSettings.StaminaCapacity = 3;
                arena.ToggleGroup();
                var lead = arena.Group.Lead;
                var rivals = arena.GetComponentsInChildren<BoxingOpponent>();
                var side = rivals[0] == lead ? rivals[1] : rivals[0];
                lead.Fighter.SetWalking(true, hero.transform.position + Vector3.forward * .84f);
                side.Fighter.SetWalking(true, hero.transform.position + Vector3.left * 2.45f);
                side.transform.rotation = Quaternion.LookRotation(Vector3.right);
                Physics.SyncTransforms();
                hero.PlayerKickPercent = 0;
                var click = new GamepadControls.Frame { AttackPressed = true };
                Vector2 front = Camera.main.WorldToScreenPoint(lead.transform.position + Vector3.up);
                Vector2 flank = Camera.main.WorldToScreenPoint(side.transform.position + Vector3.up * 1.6f);
                for (int i = 0; i < 3; i++) hero.HandleBoxingInput(click, pointer: front);
                hero.animator.Update(.44f);
                hero.AdvancePose(.44f);
                lead.React();
                Assert.AreEqual(1, lead.Fighter.HitsTaken);
                Assert.IsTrue(hero.Attacking && hero.HasQueuedStrike);
                hero.HandleBoxingInput(default, pointer: flank);
                Assert.AreSame(lead, hero.Opponent);
                hero.HandleBoxingInput(click, pointer: flank);
                Assert.AreSame(side, hero.Opponent);
                Assert.AreSame(side, hero.ApproachTarget);
                Assert.IsFalse(hero.HasQueuedStrike);
                var start = hero.transform.position;
                const float dt = 1f / 60f;
                for (int i = 0; i < 18; i++)
                {
                    arena.Group.Advance(dt);
                    hero.animator.Update(dt);
                    hero.AdvancePose(dt);
                    side.React();
                    lead.React();
                    if (i == 0) Assert.Less(hero.transform.position.x, start.x);
                }
                Assert.AreEqual(1, side.Fighter.HitsTaken);
                Assert.AreEqual(1, lead.Fighter.HitsTaken);
                Assert.AreEqual(1f, hero.Stamina, .01f);
                Assert.AreEqual(.84f, Vector3.Distance(hero.transform.position, side.transform.position), .03f);
            }
            finally { FightSettings.StaminaCapacity = capacity; }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator GroupWindupFollowsLatestClickWithoutChargingTwice()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            arena.ToggleGroup();
            var rivals = arena.GetComponentsInChildren<BoxingOpponent>();
            var front = arena.Group.Lead;
            var left = rivals[0] == front ? rivals[1] : rivals[0];
            var right = rivals[2] == front ? rivals[1] : rivals[2];
            front.Fighter.SetWalking(true, hero.transform.position + Vector3.forward * .84f);
            left.Fighter.SetWalking(true, hero.transform.position + Vector3.left * 1.5f);
            right.Fighter.SetWalking(true, hero.transform.position + Vector3.right * 2f);
            right.transform.rotation = Quaternion.LookRotation(Vector3.left);
            Physics.SyncTransforms();
            hero.PlayerKickPercent = 100;
            float stamina = hero.Stamina;
            var click = new GamepadControls.Frame { AttackPressed = true };
            hero.HandleBoxingInput(click, pointer: Camera.main.WorldToScreenPoint(front.transform.position + Vector3.up));
            hero.animator.Update(.29f);
            hero.AdvancePose(.29f);
            hero.HandleBoxingInput(click, pointer: Camera.main.WorldToScreenPoint(left.transform.position + Vector3.up));
            Assert.AreSame(left, hero.ApproachTarget);
            hero.animator.Update(.06f);
            hero.AdvancePose(.06f);
            hero.HandleBoxingInput(click, pointer: Camera.main.WorldToScreenPoint(right.transform.position + Vector3.up));
            Assert.AreSame(right, hero.ApproachTarget);
            Assert.AreEqual(stamina - 1, hero.Stamina, .01f);
            const float dt = 1f / 30f;
            for (int i = 0; i < 15; i++)
            {
                arena.Group.Advance(dt);
                hero.animator.Update(dt);
                hero.AdvancePose(dt);
                foreach (var rival in rivals) rival.React();
            }
            Assert.IsTrue(hero.IsKicking);
            Assert.AreEqual(2, right.Fighter.HitsTaken);
            Assert.That(right.Fighter.HealthFraction, Is.EqualTo(.8f).Within(.001f));
            Assert.AreEqual(0, left.Fighter.HitsTaken + front.Fighter.HitsTaken);
            Assert.AreEqual(stamina - 1, hero.Stamina, .01f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator GroupAttackSelectsFlankAndBlockReturnsToLead()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            arena.ToggleGroup();
            Assert.IsNotNull(arena.Group);
            var lead = arena.Group.Lead;
            var rivals = arena.GetComponentsInChildren<BoxingOpponent>();
            Assert.AreEqual(3, rivals.Length);
            var side = rivals[0] == lead ? rivals[1] : rivals[0];
            side.Fighter.SetWalking(true, hero.transform.position + Vector3.left * 1.4f);
            side.BlockPercent = 0;
            hero.PlayerKickPercent = 0;
            hero.HoldBlock(true);
            hero.HoldBlock(false);
            Physics.SyncTransforms();
            Vector2 pixel = Camera.main.WorldToScreenPoint(side.transform.position + Vector3.up);
            hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true }, pointer: pixel);
            Assert.AreSame(side, hero.Opponent);
            float deadline = Time.time + .8f;
            while (side.Fighter.HitsTaken == 0 && Time.time < deadline) yield return null;
            Assert.AreEqual(1, side.Fighter.HitsTaken);
            Assert.AreEqual(0, lead.Fighter.HitsTaken);
            hero.HandleBoxingInput(default, mouseBlockPressed: true, pointer: pixel);
            Assert.IsTrue(hero.Blocking);
            Assert.AreSame(lead, hero.Opponent);
            arena.ToggleOpponent();
            Assert.IsNull(arena.Group);
            Assert.AreEqual(1, arena.GetComponentsInChildren<BoxingOpponent>().Length);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ThreeRivalsShareOnlyOneAttackAndReplaceDefeatedLeader()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            hero.boxingKnockdownHits = 100;
            arena.ToggleOpponent();
            var first = hero.Opponent;
            arena.ToggleGroup();
            var rivals = arena.GetComponentsInChildren<BoxingOpponent>();
            Assert.AreEqual(3, rivals.Length);
            Assert.AreSame(first, hero.Opponent);
            var turns = new System.Collections.Generic.HashSet<BoxingOpponent>();
            int fps = Time.captureFramerate;
            float draw = FightSettings.DrawTime;
            try
            {
                Time.captureFramerate = 30;
                FightSettings.DrawTime = .5f;
                foreach (var rival in rivals) rival.DoublePercent = 100;
                for (int frame = 0; frame < 420; frame++)
                {
                    yield return null;
                    int swinging = 0;
                    foreach (var rival in rivals)
                    {
                        if (rival.Fighter.Attacking) swinging++;
                        if (!rival.Fighter.DrawingStrike) continue;
                        turns.Add(rival);
                        Assert.AreSame(rival, hero.Opponent);
                    }
                    Assert.LessOrEqual(swinging, 1);
                    if (turns.Count == 3 && hero.HitsTaken >= 3) break;
                }
                Assert.AreEqual(3, turns.Count);
                Assert.GreaterOrEqual(hero.HitsTaken, 3);
                var leader = arena.Group.Lead;
                leader.Fighter.boxingKnockdownHits = 1;
                leader.Fighter.TakePunch(hero, leader.transform.position + Vector3.up);
                yield return null;
                Assert.AreNotSame(leader, arena.Group.Lead);
                Assert.IsTrue(hero.FacingOpponent);
                arena.SetEndlessWaves(true);
                yield return null;
                int live = 0;
                foreach (var rival in arena.GetComponentsInChildren<BoxingOpponent>())
                    if (rival.Fighting(hero)) live++;
                Assert.AreEqual(3, live);
                Assert.IsTrue(leader.DefeatedInArena && !leader.enabled);
                arena.ToggleGroup();
                yield return null;
                Assert.IsNull(hero.Opponent);
                Assert.IsNull(arena.Group);
            }
            finally
            {
                FightSettings.DrawTime = draw;
                Time.captureFramerate = fps;
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator EndlessWavesRushHeroAfterEachKnockoutAndRespectManualRemoval()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            arena.SetEndlessWaves(true);
            var first = hero.Opponent;
            for (int i = 0; i < 3; i++)
            {
                var current = hero.Opponent;
                Assert.IsTrue(current && current.Fighting(hero));
                var fighter = current.GetComponent<WalkingPlayer>();
                Assert.AreEqual(1f, fighter.HealthFraction);
                float distance = Vector3.Distance(hero.transform.position, fighter.transform.position);
                current.Advance(1f / 30f);
                Assert.IsTrue(fighter.IsRunning);
                Assert.Less(Vector3.Distance(hero.transform.position, fighter.transform.position), distance);
                fighter.boxingKnockdownHits = 1;
                fighter.TakePunch(hero, fighter.animator.GetBoneTransform(HumanBodyBones.Head).position);
                Assert.IsTrue(fighter.IsFallen);
                yield return null;
                Assert.AreNotSame(current, hero.Opponent);
            }
            arena.ToggleOpponent();
            yield return null;
            Assert.IsNull(hero.Opponent);
            arena.ToggleOpponent();
            arena.SetEndlessWaves(false);
            var last = hero.Opponent.GetComponent<WalkingPlayer>();
            last.boxingKnockdownHits = 1;
            last.TakePunch(hero, last.animator.GetBoneTransform(HumanBodyBones.Head).position);
            float deadline = Time.time + 3.5f;
            while (Time.time < deadline) yield return null;
            Assert.IsTrue(first && first.gameObject.activeInHierarchy && !first.enabled);
            Assert.IsTrue(first.GetComponent<WalkingPlayer>().IsFallen);
            Assert.IsFalse(first.Fighting(hero));
            Assert.AreEqual(4, arena.GetComponentsInChildren<BoxingOpponent>().Length);
            Assert.IsTrue(last && last.IsFallen);
            Assert.IsNull(hero.Opponent);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator DefeatedGopnikIsReplacedWithFreshFighter()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            arena.ToggleOpponent();
            var old = hero.Opponent;
            var npc = old.GetComponent<WalkingPlayer>();
            Assert.IsTrue(old.Fighting(hero));
            hero.Strike();
            Assert.IsTrue(hero.InGuard);
            var point = npc.animator.GetBoneTransform(HumanBodyBones.Head).position;
            for (int i = 0; i < 10; i++)
            {
                Assert.IsFalse(npc.IsFallen);
                Assert.That(npc.HealthFraction, Is.EqualTo(1f - i / 10f).Within(.001f));
                npc.TakePunch(hero, point);
            }
            Assert.IsTrue(npc.IsFallen && npc.CurrentRagdoll != null);
            Assert.IsFalse(hero.FacingOpponent);
            Assert.IsFalse(hero.InGuard);
            Assert.AreEqual(0f, npc.HealthFraction);
            arena.ToggleOpponent();
            Assert.IsNull(hero.Opponent);
            arena.ToggleOpponent();
            Assert.AreNotSame(old, hero.Opponent);
            Assert.IsTrue(hero.FacingOpponent);
            Assert.AreEqual(1f, hero.Opponent.GetComponent<WalkingPlayer>().HealthFraction);
            yield return null;
            Assert.IsTrue(old == null);
            yield return new ExitPlayMode();
        }

        static int[] UseDefaultBloodControls()
        {
            var values = System.Array.ConvertAll(FightSettings.BloodControls, control => control.Value);
            foreach (var control in FightSettings.BloodControls) control.Value = control.Default;
            return values;
        }

        static void RestoreBloodControls(int[] values)
        {
            for (int i = 0; i < values.Length; i++) FightSettings.BloodControls[i].Value = values[i];
        }

        // A fixed screen pixel can cross a rib in one idle pose and miss it in
        // another. Select a clear passage on the live mesh for exit-only tests.
        static BulletTrace.Contact AimThroughSoftTissue(PistolAim aim, Transform npc, out Ray ray)
        {
            var view = Camera.main;
            var rig = npc.GetComponentInChildren<Animator>();
            var spine = rig.GetBoneTransform(HumanBodyBones.Spine);
            var bones = new BulletBones();
            foreach (float height in new[] { .05f, .025f, .075f, 0f })
            foreach (float offset in new[] { .075f, -.075f, .10f, -.10f, .09f, -.09f, .115f, -.115f })
            {
                view.transform.position = aim.Pivot;
                view.transform.LookAt(spine.position + npc.right * offset + Vector3.up * height);
                aim.Aim(view, Vector2.zero, view.pixelRect.center, true, true, .02f);
                aim.Pose();
                ray = new Ray(aim.Muzzle, aim.ShotDirection);
                var hits = aim.Trace.Sweep(ray, 5f, aim.Shooter);
                if (hits.Count == 0) continue;
                var c = hits[0];
                if (!c.skin || !c.skin.transform.IsChildOf(npc)) continue;
                float depth = c.exit.distance - c.hit.distance;
                if (depth < .12f || depth > .27f) continue;
                float energy = bones.Trace(rig, c.hit.point, c.exit.point, 1f, out _);
                if (Mathf.Abs(energy - PistolShots.ResidualEnergy(1f, depth)) < .0001f) return c;
            }
            throw new AssertionException("No unobstructed passage in the spectator's idle pose.");
        }

        [UnityTest]
        public IEnumerator OpponentDropsOnePistolOnDeathAndReusesItOnReset()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetSnow(25);
            arena.ToggleGroup();
            yield return null;
            var rivals = arena.GetComponentsInChildren<BoxingOpponent>();
            Assert.AreEqual(3, rivals.Length);
            foreach (var rival in rivals)
            {
                var held = rival.GetComponent<OpponentPistol>().Weapon;
                Assert.AreEqual(rival.Fighter.animator.GetBoneTransform(HumanBodyBones.RightHand), held.parent);
                Assert.IsTrue(held.Find("Muzzle"));
                Assert.That(held.lossyScale.x, Is.EqualTo(arena.Pistol.Weapon.lossyScale.x).Within(.001f));
                Assert.IsNull(held.GetComponent<Rigidbody>());
            }
            var fighter = rivals[0].Fighter;
            var pistol = fighter.GetComponent<OpponentPistol>();
            var weapon = pistol.Weapon;
            var start = fighter.transform.position;
            var heldAt = weapon.position;
            var hero = arena.GetComponent<VehicleInput>().walker;
            fighter.TakeShot(hero, fighter.MaxHealth, fighter.controller.bounds.center, fighter.transform.forward);
            Assert.IsTrue(fighter.IsDead && pistol.Dropped);
            Assert.IsFalse(weapon.IsChildOf(fighter.transform));
            Assert.Less(Vector3.Distance(heldAt, weapon.position), .001f);
            Assert.IsTrue(weapon.GetComponent<Rigidbody>());
            fighter.TakeShot(hero, fighter.MaxHealth, heldAt, Vector3.up);
            Assert.AreSame(weapon, pistol.Weapon);
            float until = Time.fixedTime + 1.2f;
            while (Time.fixedTime < until) yield return null;
            Assert.IsFalse(rivals[1].GetComponent<OpponentPistol>().Dropped);
            var p = weapon.position;
            float surface = DeformableSnow.Active.SnowSurfaceY(new Vector2(p.x, p.z));
            Assert.That(p.y, Is.EqualTo(surface + .02f).Within(.025f));
            Assert.Greater(Mathf.Abs(weapon.right.y), .95f);
            arena.SetSnow(0);
            Assert.That(weapon.position.y, Is.EqualTo(.02f).Within(.005f));
            fighter.SetWalking(true, start);
            Assert.IsFalse(pistol.Dropped);
            Assert.AreSame(weapon, pistol.Weapon);
            Assert.AreEqual(fighter.animator.GetBoneTransform(HumanBodyBones.RightHand), weapon.parent);
            Assert.IsNull(weapon.GetComponent<Collider>());
            for (int i = 0; i < fighter.MaxHealth; i++) fighter.TakePunch(hero, heldAt);
            Assert.IsTrue(fighter.IsFallen && !fighter.IsDead && !pistol.Dropped);
            fighter.RunOver();
            Assert.IsTrue(fighter.IsDead && pistol.Dropped);
            arena.SetGopniks(false);
            yield return null;
            yield return null;
            Assert.IsFalse(weapon);
            yield return new ExitPlayMode();
        }

        // These tests need a clear shot at a fixed distance and angle.
        static Transform PositionCloseTarget(SparringArena arena)
        {
            var target = arena.transform.Find("Гопник");
            var offset = new Vector3(-2.2f, 0, 2.4f);
            target.SetPositionAndRotation(offset + Vector3.up * target.position.y, Quaternion.LookRotation(-offset));
            arena.ArmOpponent(target.gameObject, target.GetComponentInChildren<Animator>());
            Physics.SyncTransforms();
            return target;
        }

        [UnityTest]
        public IEnumerator PistolHitsIdleSpectatorWithBloodHiddenAndHeadshotFallsImmediately()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var npc = PositionCloseTarget(arena);
            yield return EquipAndAim(arena);
            arena.SetSnow(0);
            var rig = npc.GetComponentInChildren<Animator>();
            var pistol = npc.GetComponent<OpponentPistol>();
            var weapon = pistol.Weapon;
            var aim = arena.Pistol;
            var mesh = new Mesh();
            bool blood = FightSettings.ShowBlood;
            try
            {
                FightSettings.ShowBlood = false;
                AimThroughSoftTissue(aim, npc, out _);
                arena.Shots.Fire();
                arena.Shots.Advance(.1f);
                var response = npc.GetComponent<ShotReaction>();
                Assert.IsNotNull(response);
                Assert.That(response.Health, Is.EqualTo(.7f).Within(.001f));
                Assert.AreEqual(rig.GetBoneTransform(HumanBodyBones.RightHand), weapon.parent);
                Assert.IsTrue(rig.enabled);
                Assert.IsNull(arena.Shots.Blood);
                float settled = Time.time + .5f;
                while (Time.time < settled) yield return null;
                Assert.IsFalse(response.enabled);
                var view = Camera.main;
                view.transform.position = aim.Pivot;
                view.transform.LookAt(rig.GetBoneTransform(HumanBodyBones.Head).position + Vector3.up * .075f);
                aim.Aim(view, Vector2.zero, view.pixelRect.center, true, true, .02f);
                aim.Pose();

                // Follow the same boot vertices as the body rolls onto its side.
                var skin = npc.GetComponentInChildren<SkinnedMeshRenderer>();
                var vertices = new System.Collections.Generic.List<Vector3>();
                var boots = new System.Collections.Generic.List<int>();
                Matrix4x4 SamplePose()
                {
                    skin.BakeMesh(mesh);
                    mesh.GetVertices(vertices);
                    // The baked vertices already include the rig scale.
                    return Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                }
                var standing = SamplePose();
                for (int i = 0; i < vertices.Count; i++)
                    if (standing.MultiplyPoint3x4(vertices[i]).y < .155f) boots.Add(i);
                Assert.IsNotEmpty(boots);

                arena.Shots.Fire();
                arena.Shots.Advance(.1f);
                Assert.AreEqual(ShotReaction.Zone.Head, response.LastZone);
                Assert.IsTrue(response.Dead);
                Assert.IsTrue(pistol.Dropped && !weapon.IsChildOf(npc));
                Assert.IsFalse(rig.enabled);
                Assert.Zero(response.Health);
                Assert.IsFalse(npc.GetComponent<CapsuleCollider>().enabled);
                Assert.Greater(npc.GetComponentsInChildren<Rigidbody>().Length, 5);
                float height = response.HeadBone.position.y;
                float until = Time.fixedTime + 1.3f;
                float lowest = float.PositiveInfinity;
                float sampledAt = float.NegativeInfinity;
                while (Time.fixedTime < until)
                {
                    if (Time.fixedTime != sampledAt)
                    {
                        sampledAt = Time.fixedTime;
                        var pose = SamplePose();
                        foreach (int i in boots)
                            lowest = Mathf.Min(lowest, pose.MultiplyPoint3x4(vertices[i]).y);
                    }
                    yield return null;
                }
                Debug.Log($"Lowest boot vertex during the fall: {lowest:F4} m");
                Assert.That(lowest, Is.GreaterThan(-.025f), "Boots sank into the arena floor.");
                Assert.Less(response.HeadBone.position.y, height - .5f);
                Assert.That(weapon.position.y, Is.InRange(.005f, .08f));
            }
            finally { Object.Destroy(mesh); FightSettings.ShowBlood = blood; }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator BulletHitsOnlyTheVisibleSpectatorAndFollowsTheIdlePose()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var npc = PositionCloseTarget(arena);
            yield return EquipAndAim(arena);
            arena.SetSnow(0);
            var aim = arena.Pistol;
            var skin = npc.GetComponentInChildren<SkinnedMeshRenderer>();
            var gap = new Ray(npc.position + npc.forward + npc.right * .24f + Vector3.up * 1.58f, -npc.forward);
            Assert.IsTrue(npc.GetComponent<Collider>().Raycast(gap, out _, 2f));
            Assert.IsEmpty(aim.Trace.Sweep(gap, 2f, aim.Shooter));

            var contact = AimThroughSoftTissue(aim, npc, out var ray);
            Assert.AreSame(skin, contact.skin);
            Assert.Greater(contact.exit.distance, contact.hit.distance);
            Assert.Less(Vector3.Dot(contact.hit.normal, ray.direction), 0);
            Assert.Greater(Vector3.Dot(contact.exit.normal, ray.direction), 0);
            Assert.Positive(PistolShots.ResidualEnergy(1f, contact.exit.distance - contact.hit.distance));
            var previous = FightSettings.ShowBlood;
            var saved = UseDefaultBloodControls();
            var pose = new Mesh();
            try
            {
                FightSettings.ShowBlood = true;
                arena.Shots.Fire();
                arena.Shots.Advance(.05f);
                var trail = arena.transform.Find("Пуля").GetComponent<LineRenderer>();
                Assert.GreaterOrEqual(trail.positionCount, 3);
                Assert.Less(Vector3.Distance(contact.exit.point, trail.GetPosition(1)), .001f);
                float travel = Vector3.Dot(trail.GetPosition(trail.positionCount - 1) - ray.origin, ray.direction);
                Assert.Greater(travel, contact.exit.distance);
                Assert.Less(travel, 86f * .05f);
                MeshFilter mark = null, rear = null;
                foreach (var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                {
                    if (filter.name != "След пули") continue;
                    if (Vector3.Distance(filter.transform.position, contact.hit.point) < .001f) mark = filter;
                    if (Vector3.Distance(filter.transform.position, contact.exit.point) < .001f) rear = filter;
                }
                Assert.IsNotNull(mark);
                Assert.IsNotNull(rear);
                Assert.Greater(rear.sharedMesh.vertexCount, 4);
                var spray = arena.Shots.Blood;
                Assert.Positive(spray.Airborne);
                Assert.Zero(spray.Stains);
                spray.Advance(.025f);
                var particles = spray.GetComponent<MeshFilter>().sharedMesh.vertices;
                bool backward = false, forward = false;
                for (int j = 0; j < particles.Length; j += 8)
                {
                    var point = (particles[j] + particles[j + 2]) * .5f;
                    float distance = Vector3.Dot(point - ray.origin, ray.direction);
                    backward |= distance < contact.hit.distance;
                    forward |= distance > contact.exit.distance;
                }
                Assert.IsTrue(backward && forward);
                spray.Advance(3f);
                Assert.Positive(spray.Stains);
                Assert.Zero(spray.Airborne);
                Assert.That(spray.GetComponent<MeshFilter>().sharedMesh.bounds.max.y, Is.LessThan(.01f));
                // The original patch uses skin vertices. Runoff appends interpolated pairs.
                int stainVertices = mark.sharedMesh.vertexCount;
                Assert.Greater(stainVertices, 4);
                var properties = new MaterialPropertyBlock();
                mark.GetComponent<Renderer>().GetPropertyBlock(properties);
                Assert.AreEqual((float)BulletSurface.Kind.Person, properties.GetFloat("_Kind"));
                for (int i = 0; i < 2; i++)
                {
                    // Without useScale the baked avatar already includes its FBX scale.
                    skin.BakeMesh(pose);
                    var vertices = pose.vertices;
                    var patch = mark.sharedMesh.vertices;
                    for (int j = 0; j < stainVertices; j += 3)
                    {
                        var local = Quaternion.Inverse(skin.transform.rotation) *
                            (mark.transform.TransformPoint(patch[j]) - skin.transform.position);
                        Assert.IsTrue(System.Array.Exists(vertices, v => (v - local).sqrMagnitude < 1e-8f),
                            "A stain vertex left the animated surface.");
                    }
                    if (i == 0) yield return new WaitForSeconds(.4f);
                }
                Assert.Greater(mark.sharedMesh.vertexCount, stainVertices);
                Assert.Zero((mark.sharedMesh.vertexCount - stainVertices) % 2);
                var patient = arena.Shots.LastHit;
                Assert.IsFalse(patient.Dead);
                Assert.Less(patient.Health, 1f);
                arena.Shots.Advance(16f);
                spray.Advance(3f);
                arena.Shots.Advance(1.4f);
                Assert.Positive(spray.Airborne);
                spray.Advance(3f);
                ShotReaction.Hit(contact.person, patient.Rig, aim.Shooter.GetComponent<WalkingPlayer>(),
                    patient.HeadBone.position, ray.direction, true);
                Assert.IsTrue(patient.Dead);
                arena.Shots.Advance(2f);
                Assert.Zero(spray.Airborne);
            }
            finally
            {
                RestoreBloodControls(saved);
                FightSettings.ShowBlood = previous;
                Object.Destroy(pose);
            }
            yield return new ExitPlayMode();
        }

        static AudioSource[] BodyImpacts() =>
            System.Array.FindAll(Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None),
                voice => voice.name == "Попадание в тело");

        [Test]
        public void BodyHitsRotateAllThreeClipsWithoutRepeating()
        {
            var marks = new BulletMarks();
            var names = new string[3];
            string last = null;
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    Vector3 point = Vector3.right * (i + 1);
                    marks.BodyHit(point, 0f);
                    var voice = System.Array.Find(BodyImpacts(), v => v.transform.position == point);
                    Assert.IsNotNull(voice);
                    Assert.AreEqual(.41f, voice.volume, .0001f);
                    Assert.AreEqual(1f, voice.spatialBlend);
                    Assert.IsNotNull(voice.clip);
                    Assert.AreNotEqual(last, voice.clip.name);
                    names[i % 3] = last = voice.clip.name;
                    if (i % 3 == 2)
                        CollectionAssert.AreEquivalent(new[] { "138478__justinvoke__bullet-blood-1",
                            "138479__justinvoke__bullet-blood-2", "138480__justinvoke__bullet-blood-3" }, names);
                }
            }
            finally
            {
                marks.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator StoppedShotOnlySpraysBackFromEntry()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var npc = PositionCloseTarget(arena);
            yield return EquipAndAim(arena);
            var aim = arena.Pistol;
            // Thicken the fixture uniformly to force a long, closed passage.
            npc.localScale = Vector3.one * 2f;
            npc.position -= Vector3.up * 1.05f;
            Physics.SyncTransforms();
            var view = Camera.main;
            view.transform.position = aim.Pivot;
            view.transform.LookAt(npc.position + Vector3.up * 2.25f);
            aim.Aim(view, Vector2.zero, view.pixelRect.center, true, true, .02f);
            aim.Pose();
            var ray = new Ray(aim.Muzzle, aim.ShotDirection);
            var contact = aim.Trace.Sweep(ray, 5f, aim.Shooter)[0];
            Assert.IsNotNull(contact.skin);
            Assert.Greater(contact.exit.distance - contact.hit.distance, .32f);
            var previous = FightSettings.ShowBlood;
            var saved = UseDefaultBloodControls();
            try
            {
                FightSettings.ShowBlood = true;
                arena.Shots.Fire();
                arena.Shots.Advance(.06f);
                var trail = arena.transform.Find("Пуля").GetComponent<LineRenderer>();
                var stopped = Vector3.Dot(trail.GetPosition(1) - ray.origin, ray.direction);
                Assert.Greater(stopped, contact.hit.distance);
                Assert.Less(stopped, contact.exit.distance);
                var hits = BodyImpacts();
                Assert.AreEqual(1, hits.Length);
                Assert.IsTrue(hits[0].isPlaying);
                Assert.Less(Vector3.Distance(contact.hit.point, hits[0].transform.position), .001f);
                var blood = arena.Shots.Blood;
                blood.Advance(.025f);
                Assert.Positive(blood.Airborne);
                var vertices = blood.GetComponent<MeshFilter>().sharedMesh.vertices;
                for (int i = 0; i < vertices.Length; i += 8)
                {
                    var centre = (vertices[i] + vertices[i + 2]) * .5f;
                    Assert.Less(Vector3.Dot(centre - contact.hit.point, ray.direction), 0f);
                }
            }
            finally
            {
                RestoreBloodControls(saved);
                FightSettings.ShowBlood = previous;
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator AnimatedBoneCanStopAnOtherwiseThroughShot()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var npc = PositionCloseTarget(arena);
            yield return EquipAndAim(arena);
            var rig = npc.GetComponentInChildren<Animator>();
            var bones = new BulletBones();
            var hip = rig.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var knee = rig.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            var middle = (hip.position + knee.position) * .5f;
            var half = Vector3.Cross(npc.right, hip.position - knee.position).normalized * .09f;
            var side = Vector3.Cross(hip.position - knee.position, half).normalized;
            float Trace(float x, float energy) => bones.Trace(rig, middle + x * side - half,
                middle + x * side + half, energy, out _);
            float clear = Trace(.06f, 1f);
            Assert.AreEqual(PistolShots.ResidualEnergy(1f, .18f), clear, .0001f);
            Assert.That(Trace(.024f, 1f), Is.InRange(.001f, clear - .001f));
            Assert.Zero(Trace(.024f, .65f));
            Assert.Zero(Trace(0f, 1f));
            Vector3 position = hip.position;
            hip.position += side * .08f;
            Assert.AreEqual(clear, Trace(0f, 1f), .0001f);
            hip.position = position;

            var aim = arena.Pistol;
            var view = Camera.main;
            view.transform.position = aim.Pivot;
            view.transform.LookAt(rig.GetBoneTransform(HumanBodyBones.Spine).position);
            aim.Aim(view, Vector2.zero, view.pixelRect.center, true, true, .02f);
            aim.Pose();
            var ray = new Ray(aim.Muzzle, aim.ShotDirection);
            var c = aim.Trace.Sweep(ray, 5f, aim.Shooter)[0];
            float depth = c.exit.distance - c.hit.distance;
            Assert.Positive(PistolShots.ResidualEnergy(1f, depth));
            Assert.Zero(bones.Trace(rig, c.hit.point, c.exit.point, 1f, out float travel));
            Assert.That(travel, Is.InRange(.001f, depth - .001f));
            var previous = FightSettings.ShowBlood;
            try
            {
                FightSettings.ShowBlood = false;
                arena.Shots.Fire();
                arena.Shots.Advance(.1f);
                var trail = arena.transform.Find("Пуля").GetComponent<LineRenderer>();
                Assert.Less(Vector3.Distance(c.hit.point + ray.direction * travel, trail.GetPosition(1)), .001f);
                Assert.AreEqual(1, BodyImpacts().Length);
            }
            finally { FightSettings.ShowBlood = previous; }
            yield return new ExitPlayMode();
        }

        [Test]
        public void ExitDirectionAndTumbleAreSeparateAndStayOutsideTheSkin()
        {
            var random = new System.Random(184);
            float shallow = 0f, deep = 0f;
            bool stable = false, unstable = false;
            var forward = Vector3.forward;
            var grazingNormal = new Vector3(1f, 0f, .001f).normalized;
            for (int i = 0; i < 128; i++)
            {
                var shortPath = PistolShots.ExitFlight.Sample(forward, forward, .04f, random);
                var longPath = PistolShots.ExitFlight.Sample(forward, forward, .25f, random);
                shallow += Vector3.Angle(forward, shortPath.direction);
                deep += Vector3.Angle(forward, longPath.direction);
                float exposure = longPath.Broadside(.6f);
                stable |= exposure < .02f;
                unstable |= exposure > .8f;
                var grazing = PistolShots.ExitFlight.Sample(forward, grazingNormal, .25f, random);
                Assert.Positive(Vector3.Dot(grazing.direction, grazingNormal));
                Assert.AreEqual(1f, grazing.direction.magnitude, 1e-5f);
            }
            Assert.Greater(deep, 10 * shallow);
            Assert.IsTrue(stable && unstable);
        }

        [UnityTest]
        public IEnumerator ExitWaitsForTravelAndResweepsBehindTheSpectator()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var npc = PositionCloseTarget(arena);
            yield return EquipAndAim(arena);
            var aim = arena.Pistol;
            var contact = AimThroughSoftTissue(aim, npc, out var ray);
            float depth = contact.exit.distance - contact.hit.distance;
            float finalSpeed = 86f * Mathf.Sqrt(PistolShots.ResidualEnergy(1f, depth));
            float crossing = 2f * depth / (86f + finalSpeed);
            float entry = contact.hit.distance / 86f;
            Assert.Positive(finalSpeed);
            var saved = UseDefaultBloodControls();
            var previous = FightSettings.ShowBlood;
            var state = Random.state;
            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var centre = contact.exit.point + ray.direction * 2f;
            panel.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(ray.direction));
            panel.transform.localScale = new Vector3(1f, 1f, .01f);
            panel.AddComponent<BulletSurface>().surface = BulletSurface.Kind.Metal;
            Physics.SyncTransforms();
            try
            {
                FightSettings.ShowBlood = true;
                Random.InitState(1642);
                arena.Shots.Fire();
                var trail = arena.transform.Find("Пуля").GetComponent<LineRenderer>();
                Vector3 Tip() => trail.GetPosition(trail.positionCount - 1);
                arena.Shots.Advance(entry + crossing * .5f);
                var sounds = BodyImpacts();
                Assert.AreEqual(1, sounds.Length);
                Assert.IsTrue(sounds[0].isPlaying);
                Assert.Less(Vector3.Distance(contact.hit.point, sounds[0].transform.position), .001f);
                int initial = arena.Shots.Blood.Airborne;
                Assert.Positive(initial);
                float progress = Vector3.Dot(Tip() - contact.hit.point, ray.direction) / depth;
                Assert.That(progress, Is.InRange(.50f, .76f));
                arena.Shots.Advance(crossing * .49f);
                Assert.AreEqual(initial, arena.Shots.Blood.Airborne);
                arena.Shots.Advance(crossing * .02f);
                Assert.Greater(arena.Shots.Blood.Airborne, initial);
                Assert.Less(Vector3.Distance(contact.exit.point, trail.GetPosition(1)), .001f);

                arena.Shots.Advance(.2f);
                Vector3 first = Tip();
                Assert.AreEqual(-.005f, Vector3.Dot(first - centre, ray.direction), .001f);
                Assert.Greater(Vector3.ProjectOnPlane(first - centre, ray.direction).magnitude, .02f);
                Assert.Less(Vector3.Distance(first, GameObject.Find("Попадание в металл").transform.position), .001f);
                arena.Shots.Advance(.4f);

                Assert.AreEqual(1, BodyImpacts().Length, "Exit must not replay the entry sound.");
                int impacts = 1;
                // Replay against a target narrow enough for the original ray to miss.
                panel.transform.position = first + ray.direction * .005f;
                panel.transform.localScale = new Vector3(.02f, .02f, .01f);
                Physics.SyncTransforms();
                Assert.IsFalse(panel.GetComponent<Collider>().Raycast(ray, out _, 10f));
                FightSettings.ShowBlood = false;
                foreach (float dt in new[] { .2f, 1f / 30f, 1f / 144f })
                {
                    Random.InitState(1642);
                    arena.Shots.Fire();
                    Assert.AreEqual(2, trail.positionCount);
                    for (float time = 0; time < .15f; time += dt) arena.Shots.Advance(dt);
                    Assert.AreEqual(++impacts, BodyImpacts().Length, "Body audio should work with blood hidden.");
                    Assert.Less(Vector3.Distance(first, Tip()), .001f, $"Frame step {dt}");
                    arena.Shots.Advance(.4f);
                }
            }
            finally
            {
                RestoreBloodControls(saved);
                FightSettings.ShowBlood = previous;
                Random.state = state;
                Object.Destroy(panel);
            }
            yield return new ExitPlayMode();
        }

        [Test]
        public void ShotLosesEnergyOverSuccessivePassages()
        {
            float shortPass = PistolShots.ResidualEnergy(1f, .12f);
            Assert.That(shortPass, Is.InRange(.01f, .99f));
            Assert.Less(PistolShots.ResidualEnergy(1f, .21f), shortPass);
            Assert.Zero(PistolShots.ResidualEnergy(shortPass, .21f));
            Assert.Zero(PistolShots.ResidualEnergy(1f, .4f));
        }

        [UnityTest]
        public IEnumerator MovingWallCatchesDropsAndKeepsBloodOnItsFace()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var blood = new GameObject("Test spray").AddComponent<BoxingBlood>();
            var camera = new GameObject("Test camera").AddComponent<Camera>();
            camera.enabled = false;
            var target = new RenderTexture(256, 256, 24);
            var pixels = new Texture2D(256, 256, TextureFormat.RGB24, false);
            var white = new Material(Shader.Find("Unlit/Color")) { color = Color.white };
            var active = RenderTexture.active;
            var state = Random.state;
            var saved = UseDefaultBloodControls();
            bool show = FightSettings.ShowBlood;
            try
            {
                FightSettings.ShowBlood = true;
                FightSettings.DropSpread.Value = 0;
                Random.InitState(105);
                wall.GetComponent<MeshRenderer>().sharedMaterial = white;
                wall.transform.position = Vector3.up * 100;
                wall.transform.localScale = new Vector3(.35f, 1f, .01f);
                Physics.SyncTransforms();
                blood.EmitShot(wall.transform.position - Vector3.forward * .04f, Vector3.forward, Vector3.forward, 1f, true);
                int emitted = blood.Airborne;
                blood.Advance(.3f);
                Assert.Positive(emitted);
                Assert.Zero(blood.Airborne);
                Assert.AreEqual(emitted, blood.SurfaceStains);
                Assert.Zero(blood.GetComponent<MeshFilter>().sharedMesh.vertexCount);
                wall.transform.position += Vector3.right * 2f;
                wall.transform.rotation = Quaternion.Euler(0, 90, 0);
                blood.LowerStains(0f);
                camera.orthographic = true;
                camera.orthographicSize = .26f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.white;
                camera.transform.SetPositionAndRotation(wall.transform.position - wall.transform.forward, wall.transform.rotation);
                camera.targetTexture = target;
                blood.SendMessage("LateUpdate");
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 256, 256), 0, 0);
                int red = 0;
                foreach (var c in pixels.GetPixels32()) if (c.r > c.g + 10) red++;
                Assert.Greater(red, 10);
                Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(Resources.Load<Shader>("BoxingBlood")));
                blood.ClearStains();
                Assert.Zero(blood.Stains);
            }
            finally
            {
                FightSettings.ShowBlood = show;
                RestoreBloodControls(saved);
                Random.state = state;
                camera.targetTexture = null;
                RenderTexture.active = active;
                Object.Destroy(target);
                Object.Destroy(pixels);
                Object.Destroy(white);
                Object.Destroy(camera.gameObject);
                Object.Destroy(wall);
                Object.Destroy(blood.gameObject);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator DropsStickToDoorAndGlassAndLeaveWithBrokenPane()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            yield return null;
            var car = System.Array.Find(Object.FindObjectsByType<ParkedVehicle>(FindObjectsSortMode.None),
                v => v.name.Contains("2107")).GetComponent<VehicleInteractions>();
            var blood = new GameObject("Door spray").AddComponent<BoxingBlood>();
            var state = Random.state;
            var saved = UseDefaultBloodControls();
            bool show = FightSettings.ShowBlood;
            try
            {
                FightSettings.ShowBlood = true;
                FightSettings.DropSpread.Value = 0;
                Random.InitState(72);
                car.SetPanelProgress(0, 1f);
                car.ReleasePanel(0);
                car.StartSwing(0);
                Physics.SyncTransforms();
                var door = car.panels[0];
                var parts = door.GetComponentsInChildren<MeshRenderer>();
                var glass = System.Array.Find(parts, r => r.name == "Glass_FL_Main" && r.enabled);
                var metal = System.Array.Find(parts, r => r.name.StartsWith("Door_") && r.enabled);
                Assert.IsTrue(glass && metal);
                var direction = -Vector3.Cross(car.transform.up, metal.bounds.center - door.position).normalized;
                int metalDrops = 0;
                foreach (var part in new[] { metal, glass })
                {
                    var ray = new Ray(part.bounds.center - direction * .55f, direction);
                    float distance = 1f;
                    Assert.IsTrue(MeshPick.Closer(part, ray, ref distance));
                    blood.EmitShot(ray.GetPoint(distance - .025f), direction, direction, 1f, true);
                    int emitted = blood.Airborne;
                    blood.Advance(.25f);
                    Assert.Zero(blood.Airborne, part.name);
                    Assert.AreEqual(metalDrops + emitted, blood.SurfaceStains, part.name);
                    if (part == metal) metalDrops = emitted;
                }
                var damage = car.GetComponent<VehicleDamage>();
                Assert.Zero(damage.BrokenGlassCount);
                for (int i = 0; i < damage.temperedShatterHits; i++)
                    damage.HitGlassWithBullet(glass, glass.bounds.center, direction);
                blood.SendMessage("LateUpdate");
                Assert.IsTrue(damage.IsGlassBroken(glass));
                Assert.AreEqual(metalDrops, blood.SurfaceStains);
            }
            finally
            {
                FightSettings.ShowBlood = show;
                RestoreBloodControls(saved);
                Random.state = state;
                Object.Destroy(blood.gameObject);
            }
            yield return new ExitPlayMode();
        }

        [Test]
        public void EveryShotDropLeavesAnAdjustableStainAtItsLandingPoint()
        {
            var floor = new GameObject("Test floor");
            var blood = new GameObject("Shot spray").AddComponent<BoxingBlood>();
            var state = Random.state;
            var saved = UseDefaultBloodControls();
            bool show = FightSettings.ShowBlood;
            try
            {
                FightSettings.ShowBlood = true;
                Random.InitState(42);
                floor.transform.position = Vector3.up * 99.5f;
                floor.AddComponent<BoxCollider>().size = new Vector3(40, 1, 40);
                Physics.SyncTransforms();
                blood.EmitShot(Vector3.up * 101, Vector3.forward, Vector3.forward, .5f, true);
                int airborne = blood.Airborne;
                blood.Advance(1f / 60f);
                var flight = blood.GetComponent<MeshFilter>().sharedMesh.vertices;
                // Camera distance scales both sizes. Check the mix by their ratio.
                float smallest = float.MaxValue, largest = 0f;
                for (int i = 0; i < flight.Length; i += 8)
                {
                    float diameter = Vector3.Distance(flight[i], flight[i + 1]);
                    smallest = Mathf.Min(smallest, diameter);
                    largest = Mathf.Max(largest, diameter);
                }
                Assert.AreEqual(23, airborne);
                Assert.Greater(largest, .015f);
                Assert.Greater(largest, 4f * smallest);
                for (int step = 1; step < 180; step++) blood.Advance(1f / 60f);
                Assert.Zero(blood.Airborne);
                Assert.AreEqual(airborne, blood.Stains);
                var mesh = blood.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(blood.Stains * 4, mesh.vertexCount);
                var vertices = mesh.vertices;
                float narrow = float.MaxValue, wide = 0;
                for (int i = 0; i < vertices.Length; i += 4)
                {
                    float width = Vector3.Distance(vertices[i], vertices[i + 1]);
                    narrow = Mathf.Min(width, narrow);
                    wide = Mathf.Max(width, wide);
                    Assert.AreEqual(100.0015f, vertices[i].y, .0001f);
                }
                Assert.Greater(wide, .063f);
                Assert.Greater(wide, 2 * narrow);
                Assert.LessOrEqual(wide, .102f);
                FightSettings.BlotSize.Value = 150;
                FightSettings.BlotTail.Value = 0;
                blood.RefreshStains();
                var updated = mesh.vertices;
                var travel = mesh.uv2;
                for (int i = 0; i < vertices.Length; i += 4)
                {
                    Assert.AreEqual(Vector3.Distance(vertices[i], vertices[i + 1]) * 1.5f,
                        Vector3.Distance(updated[i], updated[i + 1]), .0001f);
                    Assert.Zero(travel[i].x);
                    var centre = (updated[i] + updated[i + 2]) * .5f;
                    var contact = (vertices[i] + vertices[i + 1]) * .5f +
                        (vertices[i + 3] - vertices[i]).normalized * (Vector3.Distance(vertices[i], vertices[i + 1]) * .5f);
                    Assert.Less(Vector3.Distance(centre, contact), .0001f);
                }
                FightSettings.FineDrops.Value = 100;
                FightSettings.EntryDrops.Value = 7;
                FightSettings.DropSpread.Value = 0;
                blood.EmitShot(Vector3.up * 101, Vector3.back, Vector3.forward, 1f, false);
                blood.Advance(.05f);
                blood.ClearStains();
                Assert.Zero(blood.Stains);
                Assert.AreEqual(7, blood.Airborne);
                blood.Advance(4f);
                Assert.AreEqual(7, blood.Stains);
                Assert.Zero(blood.Airborne);
                blood.ClearStains();
                Assert.Zero(mesh.vertexCount);
                FightSettings.EntryDrops.Value = 0;
                blood.EmitShot(Vector3.up * 101, Vector3.back, Vector3.forward, 1f, false);
                Assert.Zero(blood.Airborne);
            }
            finally
            {
                RestoreBloodControls(saved);
                Random.state = state;
                FightSettings.ShowBlood = show;
                Object.DestroyImmediate(blood.gameObject);
                Object.DestroyImmediate(floor);
            }
        }

        [Test]
        public void BloodSlideFollowsTheSurfaceAndGrowsAtShallowAngles()
        {
            var normal = new Vector3(.3f, 1, .2f).normalized;
            var tangent = Vector3.Cross(normal, Vector3.forward).normalized;
            Vector3 Trace(float angle, float speed = 5f) => BoxingBlood.Slide(
                (tangent * Mathf.Sin(angle) - normal * Mathf.Cos(angle)) * speed, normal, .01f);
            Assert.AreEqual(Vector3.zero, Trace(0));
            Assert.AreEqual(Vector3.zero, Trace(.6f, 0));
            var mild = Trace(.45f);
            var grazing = Trace(1.45f);
            Assert.Positive(Vector3.Dot(mild, tangent));
            Assert.Greater(grazing.magnitude, mild.magnitude);
            Assert.Greater(mild.magnitude, Trace(.45f, 1f).magnitude);
            Assert.Less(Mathf.Abs(Vector3.Dot(grazing, normal)), 1e-6f);
            Assert.That((Trace(-1.45f) + grazing).magnitude, Is.LessThan(1e-6f));
            Assert.LessOrEqual(BoxingBlood.Slide(tangent * 50, normal, .1f).magnitude, .14001f);
        }

        [UnityTest]
        public IEnumerator BloodStreaksLandOnSnowAndFollowTheLoweredSurface()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetSnow(25);
            var blood = new GameObject("Test drops").AddComponent<BoxingBlood>();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(blood.gameObject, arena.gameObject.scene);
            var show = FightSettings.ShowBlood;
            var state = Random.state;
            var saved = UseDefaultBloodControls();
            try
            {
                FightSettings.ShowBlood = true;
                Random.InitState(53);
                Physics.SyncTransforms();
                blood.Emit(new Vector3(-16, 1.5f, -16), Vector3.right, true);
                for (int i = 0; i < 60; i++) blood.Advance(.025f);
                Assert.Zero(blood.Airborne);
                Assert.Positive(blood.Stains);
                var mesh = blood.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(.256f, mesh.bounds.center.y, .001f);
                var vertices = mesh.vertices;
                var slides = mesh.uv2;
                for (int i = 0; i < vertices.Length; i += 4)
                {
                    var path = vertices[i+3] - vertices[i];
                    float width = Vector3.Distance(vertices[i], vertices[i+1]);
                    Assert.Positive(path.x);
                    Assert.Positive(slides[i].x);
                    Assert.AreEqual(width * (1 + slides[i].x * .5f), path.magnitude, .0001f);
                }
                arena.SetSnow(10);
                foreach (var vertex in mesh.vertices) Assert.AreEqual(.106f, vertex.y, .001f);
                Assert.AreEqual(.106f, mesh.bounds.center.y, .001f);
                arena.SetSnow(50);
                Assert.AreEqual(.106f, mesh.bounds.center.y, .001f);
                arena.SetSnow(0);
                Assert.AreEqual(.006f, mesh.bounds.center.y, .001f);

                blood.ClearStains();
                arena.SetSnow(25);
                blood.EmitShot(new Vector3(-16, 1.5f, -16), Vector3.forward, Vector3.forward, 1f, true);
                int emitted = blood.Airborne;
                for (int i = 0; i < 240; i++) blood.Advance(1f / 60f);
                Assert.AreEqual(32, emitted);
                Assert.AreEqual(emitted, blood.Stains);
                Assert.AreEqual(.2515f, mesh.bounds.center.y, .001f);
                arena.SetSnow(0);
                FightSettings.BlotSize.Value = 180;
                blood.RefreshStains();
                Assert.AreEqual(.0015f, mesh.bounds.center.y, .001f);
            }
            finally
            {
                FightSettings.ShowBlood = show;
                RestoreBloodControls(saved);
                Random.state = state;
                Object.Destroy(blood.gameObject);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator RangeRestoresSnowDepthAndBareFloorAfterReload()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            const string key = SparringArena.SnowKey;
            bool existed = PlayerPrefs.HasKey(key);
            int previous = PlayerPrefs.GetInt(key);
            try
            {
                var arena = Object.FindFirstObjectByType<SparringArena>();
                foreach (int cm in new[] { 37, 0 })
                {
                    arena.SelectSnow(cm);
                    yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(SceneModeSwitch.SparringPath);
                    yield return null;
                    arena = Object.FindFirstObjectByType<SparringArena>();
                    Assert.AreEqual(cm, PlayerPrefs.GetInt(key, -1));
                    Assert.AreEqual(cm, arena.SnowCm);
                    Assert.AreEqual(cm == 0, Camera.main.GetComponent<ArenaFloorReflection>().enabled);
                    var snow = arena.GetComponentInChildren<DeformableSnow>();
                    if (cm == 0) Assert.IsNull(snow);
                    else Assert.AreEqual(cm * .01f, snow.SnowHeight, .001f);
                }
            }
            finally
            {
                if (existed) PlayerPrefs.SetInt(key, previous);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator RangeSettingsKeepTheTargetAndToggleFightersCarsAndSnow()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var driver = arena.GetComponent<VehicleInput>();
            var spectator = arena.transform.Find("Гопник");
            var mirror = Camera.main.GetComponent<ArenaFloorReflection>();
            Assert.IsFalse(arena.Gopniks);
            Assert.IsTrue(arena.CarsVisible && spectator.gameObject.activeInHierarchy);
            Assert.AreEqual(15, driver.vehicles.Length);
            arena.SetSnow(0);
            Assert.Zero(arena.SnowCm);
            Assert.IsNull(arena.GetComponentInChildren<DeformableSnow>());

            arena.SetCars(false);
            foreach (var car in driver.vehicles) Assert.IsFalse(car.gameObject.activeInHierarchy);
            Assert.IsNull(driver.NearestVehicle());
            arena.SetGopniks(true);
            Assert.IsTrue(arena.Gopniks && driver.walker.Opponent);
            arena.ToggleGroup();
            Assert.AreEqual(3, arena.GetComponentsInChildren<BoxingOpponent>().Length);
            arena.SetGopniks(false);
            Assert.IsFalse(arena.Gopniks);
            Assert.IsNull(driver.walker.Opponent);
            Assert.IsNull(arena.Group);
            Assert.IsNull(arena.GetComponentInChildren<BoxingOpponent>());
            Assert.IsTrue(spectator.gameObject.activeInHierarchy);

            arena.SetSnow(25);
            yield return null;
            var snow = arena.GetComponentInChildren<DeformableSnow>();
            Assert.AreSame(snow, DeformableSnow.Active);
            Assert.IsTrue(snow.material && snow.material.shader.isSupported);
            Assert.AreEqual(.25f, snow.SnowHeight, .001f);
            Assert.AreEqual(.25f, snow.transform.GetChild(0).position.y, .001f);
            Assert.IsFalse(mirror.enabled);
            Assert.IsNotNull(driver.walker.GetComponent<SnowFootprints>());
            Vector3 point = new Vector3(3, 0, 3);
            snow.Stamp(point, point + Vector3.forward, Vector3.right, Vector3.right);
            snow.Flush();
            Assert.Positive(snow.SampleDepth(point));
            arena.SetSnow(50);
            Assert.AreEqual(.5f, snow.SnowHeight, .001f);
            arena.SetSnow(0);
            Assert.IsNull(DeformableSnow.Active);
            Assert.IsTrue(mirror.enabled);
            arena.SetCars(true);
            yield return null;
            foreach (var car in driver.vehicles) Assert.IsTrue(car.gameObject.activeInHierarchy);
            var bus = System.Array.Find(driver.vehicles, car => car.TryGetComponent<ArticulatedBus>(out _));
            foreach (var cap in bus.GetComponentsInChildren<MeshRenderer>())
            {
                if (cap.name is "Снег · Body" or "Снег · Bellows") Assert.IsFalse(cap.enabled, cap.name);
                if (cap.name == "Bumper snow Body") Assert.IsTrue(cap.enabled, cap.name);
            }
            arena.SetSnow(10);
            Assert.AreSame(snow, DeformableSnow.Active);
            Assert.AreEqual(.1f, snow.SnowHeight, .001f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator GrazingShotKnocksOffMilitiaCapWithoutWoundingOfficer()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var officer = arena.transform.Find("Милиционер").GetComponent<ShotReaction>();
            Assert.IsNotNull(officer);
            var cap = officer.Rig.GetComponent<LooseHat>();
            Assert.IsNotNull(cap);
            yield return EquipAndAim(arena);
            var aim = arena.Pistol;
            var view = Camera.main;
            var point = arena.GetComponent<VehicleInput>().walker.transform.position + view.transform.right * 6f;
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(point), true, true, .02f);
            aim.Pose();
            var ray = new Ray(aim.Muzzle, aim.ShotDirection);
            officer.transform.rotation = Quaternion.LookRotation(-ray.direction);
            officer.transform.position += ray.GetPoint(1.6f) - cap.hat.TransformPoint(new Vector3(.104f, 0, 0));
            Physics.SyncTransforms();
            var hits = aim.Trace.Sweep(ray, 2f, aim.Shooter);
            bool hitHat = false;
            foreach (var hit in hits)
            {
                if (hit.headwear == cap) hitHat = true;
                Assert.IsFalse(hit.skin && hit.skin.transform.IsChildOf(officer.transform));
            }
            Assert.IsTrue(hitHat);
            Assert.IsFalse(cap.Dropped);
            arena.Shots.Fire();
            arena.Shots.Advance(.05f);
            Assert.IsTrue(cap.Dropped);
            Assert.AreEqual(1f, officer.Health);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator NpcRowAndLooseHatReactToHitsAndFalls()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponent<VehicleInput>().walker;
            Assert.AreSame(arena.heroPrefab.GetComponentInChildren<Animator>().avatar, hero.animator.avatar);
            arena.SetSnow(0);
            Assert.IsNull(arena.transform.Find("ФСБ · пальто"));
            var names = new[] { "Гопник", "Гопник в кожанке", "Девушка", "Женщина", "Бабушка", "Дедушка",
                "ФСБ · пиджак", "Милиционер" };
            Assert.AreEqual(names.Length, arena.PracticeTargets.Count);
            for (int i = 0; i < names.Length; i++)
            {
                var name = names[i];
                var npc = arena.transform.Find(name);
                Assert.IsNotNull(npc, name);
                Assert.That(npc.position.x, Is.EqualTo(-.8f + i * 1.28f).Within(.01f), name);
                Assert.That(npc.position.z, Is.EqualTo(4.5f).Within(.01f), name);
                var target = npc.GetComponent<ShotReaction>();
                Assert.Contains(target, arena.PracticeTargets);
                Assert.IsNotNull(target.HeadBone, name);
                Assert.IsTrue(target.Rig.GetCurrentAnimatorStateInfo(0).IsName("Idle"), name);
                Assert.IsNull(npc.GetComponent<OpponentPistol>());
            }

            var friend = arena.transform.Find("Гопник в кожанке").GetComponent<ShotReaction>();
            Assert.AreNotSame(arena.transform.Find("Гопник").GetComponent<ShotReaction>().Rig.avatar, friend.Rig.avatar);
            Assert.AreSame(friend.Rig.avatar, Resources.Load<GameObject>("GopnikFriend").GetComponent<WalkingPlayer>().animator.avatar);
            var officer = arena.transform.Find("Милиционер").GetComponent<ShotReaction>();
            var peak = officer.Rig.GetComponent<LooseHat>();
            Assert.IsTrue(peak.hat.IsChildOf(officer.HeadBone));
            officer.TakeStrike(hero, officer.HeadBone.position, true);
            Assert.IsTrue(peak.Dropped && !officer.Dead);
            Assert.IsNotNull(peak.hat.GetComponent<Rigidbody>());
            var elder = arena.transform.Find("Дедушка").GetComponent<ShotReaction>();
            var cap = elder.Rig.GetComponent<LooseHat>();
            var hat = cap.hat;
            Assert.IsTrue(hat.IsChildOf(elder.HeadBone));
            elder.TakeStrike(hero, elder.HeadBone.position - Vector3.up * .4f, false);
            Assert.IsFalse(cap.Dropped);
            elder.TakeStrike(hero, elder.HeadBone.position, true);
            Assert.IsTrue(cap.Dropped && !elder.Dead);
            Assert.IsFalse(hat.IsChildOf(elder.transform));
            var body = hat.GetComponent<Rigidbody>();
            Assert.Greater(body.angularVelocity.magnitude, 1f);
            Assert.Greater(body.linearVelocity.y, 0f);

            var walker = Object.Instantiate(Resources.Load<GameObject>("ElderlyMan"),
                new Vector3(9, .04f, -3), Quaternion.identity, arena.transform).GetComponent<WalkingPlayer>();
            yield return null;
            var other = walker.animator.GetComponent<LooseHat>();
            var otherHat = other.hat;
            walker.ApplyBlast(Vector3.right * 2);
            Assert.IsTrue(walker.IsFallen && other.Dropped);
            Assert.IsFalse(otherHat.IsChildOf(walker.transform));
            float settleAt = Time.fixedTime + 2f;
            while (Time.fixedTime < settleAt) yield return null;
            foreach (var item in new[] { hat, otherHat })
            {
                Assert.That(item.position.y, Is.InRange(.05f, .19f));
                Assert.Less(item.GetComponent<Rigidbody>().linearVelocity.magnitude, .2f);
            }
            Object.Destroy(walker.gameObject);
            yield return null;
            yield return null;
            Assert.IsFalse(otherHat);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CityWalkersHatLandsOnSnowOnlyAfterHeadContact()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetSnow(25);
            var hero = arena.GetComponent<VehicleInput>().walker;
            var actor = Object.Instantiate(Resources.Load<GameObject>("ElderlyMan"),
                new Vector3(9, .04f, -3), Quaternion.identity, arena.transform).GetComponent<WalkingPlayer>();
            yield return null;
            var cap = actor.animator.GetComponent<LooseHat>();
            var head = actor.animator.GetBoneTransform(HumanBodyBones.Head);
            actor.TakePunch(hero, head.position - Vector3.up * .35f);
            Assert.IsFalse(cap.Dropped);
            actor.TakePunch(hero, head.position);
            Assert.IsTrue(cap.Dropped && !actor.IsFallen);
            float settleAt = Time.fixedTime + 1.5f;
            while (Time.fixedTime < settleAt) yield return null;
            var shape = cap.hat.GetComponent<BoxCollider>();
            Assert.That(shape.bounds.min.y, Is.EqualTo(.25f).Within(.035f));
            arena.SetSnow(0);
            yield return null;
            Assert.That(shape.bounds.min.y, Is.EqualTo(0f).Within(.035f));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator GopnikBeanieDropsOnceOnHeadHitOrFall()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetSnow(0);
            var hero = arena.GetComponent<VehicleInput>().walker;
            var target = arena.transform.Find("Гопник").GetComponent<ShotReaction>();
            var cap = target.Rig.GetComponent<LooseHat>();
            Assert.IsTrue(cap.hat.IsChildOf(target.HeadBone));
            Assert.IsNotNull(cap.hat.GetComponent<MeshFilter>().sharedMesh);
            target.TakeStrike(hero, target.HeadBone.position - Vector3.up * .45f, false);
            Assert.IsFalse(cap.Dropped);
            target.TakeStrike(hero, target.HeadBone.position, true);
            Assert.IsTrue(cap.Dropped && !target.Dead);
            var body = cap.hat.GetComponent<Rigidbody>();
            Assert.Greater(body.angularVelocity.magnitude, 1f);
            target.TakeStrike(hero, target.HeadBone.position, true);
            Assert.AreEqual(1, cap.hat.GetComponents<Rigidbody>().Length);
            var friend = arena.transform.Find("Гопник в кожанке").GetComponent<ShotReaction>();
            var other = friend.Rig.GetComponent<LooseHat>();
            Assert.IsFalse(other.Dropped);
            for (int i = 0; i < WalkingPlayer.DefaultHealth; i++)
                friend.TakeStrike(hero, friend.HeadBone.position - Vector3.up * .4f, false);
            Assert.IsTrue(friend.Dead && other.Dropped);
            float until = Time.fixedTime + 2f;
            while (Time.fixedTime < until) yield return null;
            foreach (var beanie in new[] { cap, other })
            {
                Assert.IsFalse(beanie.hat.IsChildOf(beanie.transform));
                Assert.That(beanie.hat.position.y, Is.InRange(.035f, .18f));
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator SpectatorsStayIdleInOneRow()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponent<VehicleInput>().walker;
            var spectators = arena.PracticeTargets.ConvertAll(target => target.transform).ToArray();
            Assert.AreEqual(8, spectators.Length);
            var starts = new Vector3[spectators.Length];
            for (int i = 0; i < spectators.Length; i++)
            {
                var spectator = spectators[i];
                Assert.IsNotNull(spectator);
                Assert.IsNotNull(spectator.GetComponentInChildren<CharacterLod>());
                starts[i] = spectator.position;
                Assert.Greater(Vector3.Distance(starts[i], hero.transform.position), 1f);
                for (int j = 0; j < i; j++)
                    Assert.Greater(Vector3.Distance(starts[i], starts[j]), 1f);
                Assert.IsNull(spectator.GetComponentInChildren<BoxingOpponent>());
                Assert.IsNull(spectator.GetComponentInChildren<WalkingPlayer>());
            }
            yield return new WaitForSeconds(1f);
            for (int i = 0; i < spectators.Length; i++)
            {
                var animator = spectators[i].GetComponentInChildren<Animator>();
                Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"));
                Assert.AreEqual(starts[i], spectators[i].position);
            }
            Assert.IsNull(hero.Opponent);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator HeroTracksActiveOpponentUntilRemoved()
        {
            yield return SceneModeSwitchTests.EnterSparring();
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
            hero.AdvancePose(.05f);
            Assert.Greater(hero.transform.forward.z, .99f);
            float deadline = Time.time + 6f;
            while (hero.HitsTaken == 0 && Time.time < deadline) yield return null;
            Assert.Greater(hero.HitsTaken, 0);
            arena.ToggleOpponent();
            Assert.IsNull(arena.GetComponentInChildren<BoxingOpponent>());
            yield return null;
            Assert.IsTrue(opponent == null);
            Assert.IsFalse(hero.FacingOpponent);
            Assert.IsTrue(arena.ActionDirection(Vector2.zero).HasValue);
            arena.ToggleOpponent();
            Assert.IsTrue(arena.GetComponentInChildren<BoxingOpponent>().CanSpar);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator FloorSwitchIsReversibleAndBlockingPreservesFacing()
        {
            yield return SceneModeSwitchTests.EnterSparring();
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
                arena.MoveAim(Vector2.left * 15);
                arena.ApplyAim(Vector2.down);
                Assert.AreEqual(123f, hero.transform.eulerAngles.y, .01f);
            }
            hero.HoldBlock(false);
            arena.Select(SparringArena.Scheme.Drag);
            hero.Strike();
            hero.transform.rotation = arena.PointerDirection(hero.transform, Camera.main.WorldToScreenPoint(hero.transform.position + Vector3.up + Vector3.right));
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
        public IEnumerator ArenaStrikeStepsTowardTheSpawnedOpponentWithoutTurning()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            arena.ToggleOpponent();
            var opponent = arena.GetComponentInChildren<BoxingOpponent>();
            var fighter = opponent.GetComponent<WalkingPlayer>();
            var start = hero.transform.position;
            hero.transform.rotation = Quaternion.identity;
            fighter.SetWalking(true, start + Vector3.forward * 1.12f);
            fighter.transform.rotation = Quaternion.Euler(0, 180, 0);
            Physics.SyncTransforms();
            hero.Strike();
            for (int i = 0; i < 16; i++)
            {
                hero.animator.Update(1f / 30f);
                fighter.animator.Update(1f / 30f);
                hero.AdvancePose(1f / 30f);
                fighter.AdvancePose(1f / 30f);
                opponent.React();
            }
            Assert.That(hero.transform.position.z - start.z, Is.EqualTo(.28f).Within(.01f));
            Assert.That(hero.transform.forward, Is.EqualTo(Vector3.forward));
            Assert.That(fighter.HitsTaken, Is.EqualTo(1));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CursorTurnsHeroOnlyWhenTheRequestedStrikeStarts()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            Vector2 Pixel(Vector3 direction) => Camera.main.WorldToScreenPoint(hero.transform.position + Vector3.up + direction);
            hero.transform.rotation = Quaternion.identity;
            hero.PlayerKickPercent = 0;
            hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true }, pointer: Pixel(Vector3.back));
            Assert.Greater(Vector3.Dot(hero.transform.forward, Vector3.back), .99f);
            hero.HandleBoxingInput(default, pointer: Pixel(Vector3.right));
            arena.ApplyAim(Vector2.zero);
            Assert.Greater(Vector3.Dot(hero.transform.forward, Vector3.back), .99f);
            hero.PlayerKickPercent = 100;
            hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true }, pointer: Pixel(Vector3.left));
            hero.AdvancePunch(.4f);
            Assert.Greater(Vector3.Dot(hero.transform.forward, Vector3.back), .99f);
            hero.HandleBoxingInput(default, pointer: Pixel(Vector3.right));
            hero.AdvancePunch(.05f);
            Assert.IsNotNull(hero.ContactBone);
            Assert.Greater(Vector3.Dot(hero.transform.forward, Vector3.back), .99f);
            hero.AdvancePunch(.05f);
            Assert.Greater(Vector3.Dot(hero.transform.forward, Vector3.left), .99f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator BlockIgnoresCursorDuringFightAndContinuesTracking()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            arena.ToggleOpponent();
            var fighter = arena.GetComponentInChildren<BoxingOpponent>().GetComponent<WalkingPlayer>();
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .82f);
            fighter.transform.rotation = Quaternion.LookRotation(Vector3.back);
            Physics.SyncTransforms();
            var cursor = Camera.main.WorldToScreenPoint(fighter.transform.position + Vector3.up);
            var away = Camera.main.WorldToScreenPoint(hero.transform.position + Vector3.up + Vector3.back);
            hero.transform.rotation = Quaternion.LookRotation(Vector3.back);
            hero.HandleBoxingInput(default, pointer: cursor);
            Assert.Less(hero.transform.forward.z, -.99f);
            hero.HandleBoxingInput(default, mouseBlockPressed: true, pointer: away);
            Assert.IsTrue(hero.Blocking);
            Assert.Greater(hero.transform.forward.z, .99f);
            hero.HandleBoxingInput(default, mouseBlockPressed: true, pointer: away);
            Assert.Greater(hero.transform.forward.z, .99f);
            fighter.SetWalking(true, hero.transform.position + Vector3.right);
            hero.AdvancePunch(.05f);
            Assert.Greater(hero.transform.forward.x, .99f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator AttacksFollowTheRivalRegardlessOfCameraSchemeAndQueuedAim()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            arena.ToggleOpponent();
            var opponent = arena.GetComponentInChildren<BoxingOpponent>();
            var fighter = opponent.GetComponent<WalkingPlayer>();
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .83f);
            Physics.SyncTransforms();
            var away = Camera.main.WorldToScreenPoint(hero.transform.position + Vector3.up + Vector3.back);
            hero.PlayerKickPercent = 0;
            hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true }, pointer: away);
            hero.PlayerKickPercent = 100;
            hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true }, pointer: away);
            foreach (SparringArena.Scheme scheme in System.Enum.GetValues(typeof(SparringArena.Scheme)))
            {
                arena.Select(scheme);
                arena.ApplyAim(Vector2.down);
                Assert.IsNull(arena.ActionDirection(away));
                Assert.Greater(hero.transform.forward.z, .99f);
            }
            for (int i = 0; i < 16; i++)
            {
                hero.animator.Update(1f / 30f);
                fighter.animator.Update(1f / 30f);
                hero.AdvancePose(1f / 30f);
                fighter.AdvancePose(1f / 30f);
                opponent.React();
            }
            Assert.AreEqual(1, fighter.HitsTaken);
            fighter.SetWalking(true, hero.transform.position + Vector3.left);
            hero.AdvancePose(.05f);
            Assert.Less(hero.transform.forward.x, -.99f);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ResumeClosesEscapeMenuAndRestoresPunchAndBlock()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponentInChildren<WalkingPlayer>();
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            var follow = Camera.main.GetComponent<TopDownCamera>();
            follow.ToggleCursorMode();
            Assert.IsTrue(follow.CursorMode);
            modes.SetPaused(true);
            yield return null;
            modes.SetPaused(false);
            Assert.IsFalse(follow.CursorMode);
            hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true });
            Assert.IsTrue(hero.Attacking);
            modes.SetPaused(true);
            yield return null;
            modes.SetPaused(false);
            hero.HandleBoxingInput(default, mouseBlockPressed: true);
            Assert.IsTrue(hero.Blocking);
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
