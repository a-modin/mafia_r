using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;

namespace Driving.Tests
{
    public class SparringArenaTests
    {
        [UnityTest]
        public IEnumerator PistolRoundTravelsFromMuzzleToReticleAndStopsAtCover()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var aim = arena.Pistol;
            var view = Camera.main;
            var hero = arena.GetComponent<VehicleInput>().walker.transform;
            var point = hero.position + view.transform.right * 5f;
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(point), true, true, .02f);
            aim.Pose();
            var origin = aim.Muzzle;
            var target = aim.Target;
            Assert.That(target.y, Is.EqualTo(0f).Within(.01f));
            arena.Shots.Fire();
            var trail = arena.transform.Find("Пуля").GetComponent<LineRenderer>();
            Assert.Less(Vector3.Distance(origin, trail.GetPosition(0)), .001f);
            arena.Shots.Advance(.01f);
            Assert.That(Vector3.Distance(origin, trail.GetPosition(1)), Is.InRange(.1f, 1f));
            hero.Rotate(0, 90, 0);
            arena.Shots.Advance(.2f);
            Assert.Less(Vector3.Distance(target, trail.GetPosition(1)), .01f);
            arena.Shots.Advance(.1f);
            Assert.IsFalse(trail.enabled);

            var cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cover.transform.position = (origin + target) * .5f;
            cover.transform.localScale = new Vector3(.06f, 1f, .06f);
            Physics.SyncTransforms();
            aim.Aim(view, Vector2.zero, view.WorldToScreenPoint(point), true, true, .02f);
            aim.Pose();
            arena.Shots.Fire();
            arena.Shots.Advance(.2f);
            Assert.Less(Vector3.Distance(cover.transform.position, trail.GetPosition(1)), .08f);
            cover.SetActive(false);
            Object.Destroy(cover);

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
            yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var hero = arena.GetComponent<VehicleInput>().walker;
            var view = Camera.main;
            var aim = arena.Pistol;
            Assert.IsTrue(arena.AimingPistol);
            Assert.IsTrue(aim.Weapon.gameObject.activeInHierarchy);
            Assert.IsNull(aim.Weapon.GetComponentInChildren<Collider>());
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
            yield return null;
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
            Assert.AreEqual(42, crates.Length);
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
            Assert.AreEqual(42, arena.GetComponentsInChildren<CrateImpact>().Length);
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
        public IEnumerator CanDriveEachArenaCarAndReturnToSparring()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            for (int i = 0; i < 20; i++) yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            var driver = arena.GetComponent<VehicleInput>();
            var hero = driver.walker;
            Assert.AreEqual(5, driver.vehicles.Length);
            foreach (var car in driver.vehicles)
            {
                var door = car.transform.TransformPoint(-1.35f, 0f, .3f);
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
            Assert.AreEqual(1, right.Fighter.HitsTaken);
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
