using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class BoxingOpponentTests
    {
        const float Dt = 1f / 30f;
        GameObject ground;
        WalkingPlayer hero, fighter;
        BoxingOpponent opponent;
        readonly List<HumanBodyBones> contacts = new();

        [SetUp]
        public void SetUp()
        {
            contacts.Clear();
            ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(500f, 99.95f, 500f);
            ground.transform.localScale = new Vector3(60, .1f, 60);
            var driver = new GameObject("Test driver").AddComponent<VehicleInput>();
            hero = driver.walker = driver.gameObject.AddComponent<WalkingPlayer>();
            hero.controller = hero.GetComponent<CharacterController>();
            hero.controller.center = Vector3.up * .9f;
            hero.controller.height = 1.8f;
            hero.controller.radius = .29f;
            hero.controller.skinWidth = .025f;
            hero.SetWalking(true, ground.transform.position + Vector3.up * .08f);
            Physics.SyncTransforms();
            opponent = BoxingOpponent.Spawn(driver);
            Assert.IsNotNull(opponent);
            fighter = opponent.GetComponent<WalkingPlayer>();
            Assert.IsTrue(fighter.animator.isHuman);
            Assert.IsTrue(fighter.stationaryPedestrian);
            Assert.IsEmpty(fighter.patrolWaypoints);
            fighter.animator.Rebind();
            fighter.animator.Update(0);
        }

        [TearDown]
        public void TearDown()
        {
            if (opponent) Object.DestroyImmediate(opponent.gameObject);
            if (hero) Object.DestroyImmediate(hero.gameObject);
            Object.DestroyImmediate(ground);
        }

        float Distance => Vector3.Distance(hero.transform.position, fighter.transform.position);

        [TestCase(false)]
        [TestCase(true)]
        public void GuardedFighterSlidingOnSnowLeavesMarksWithoutWalkingInput(bool useOpponent)
        {
            BindHero();
            var boxer = useOpponent ? fighter : hero;
            var feet = boxer.GetComponent<SnowFootprints>() ?? boxer.gameObject.AddComponent<SnowFootprints>();
            var snowObject = new GameObject("Combat snow");
            var snow = snowObject.AddComponent<DeformableSnow>();
            try
            {
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                typeof(SnowFootprints).GetMethod("Awake", flags).Invoke(feet, null);
                if (DeformableSnow.Active != snow) typeof(DeformableSnow).GetMethod("Awake", flags).Invoke(snow, null);
                ground.transform.position = new Vector3(0f, -.05f, 0f);
                boxer.SetWalking(true, Vector3.up * .04f);
                boxer.HoldBlock(true);
                Physics.SyncTransforms();
                boxer.Move(Vector2.zero, Dt);
                boxer.animator.Update(Dt);
                boxer.AdvancePose(Dt);
                var sample = typeof(SnowFootprints).GetMethod("LateUpdate", flags);
                sample.Invoke(feet, null);
                Assert.IsTrue(boxer.controller.isGrounded);
                Assert.That(boxer.MovementAmount, Is.Zero);
                for (int i = 0; i < 12; i++)
                {
                    boxer.controller.Move(Vector3.forward * .025f + Vector3.down * .01f);
                    sample.Invoke(feet, null);
                }
                Assert.That(feet.FootprintCount, Is.GreaterThan(0), "A grounded guard sliding over fresh snow should leave marks.");
            }
            finally { Object.DestroyImmediate(snowObject); }
        }

        void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                opponent.Advance(Dt);
                fighter.animator.Update(Dt);
                fighter.AdvancePunch(Dt);
                if (!fighter.ContactBone) continue;
                var rig = fighter.animator;
                contacts.Add(fighter.ContactBone == rig.GetBoneTransform(HumanBodyBones.LeftToes)
                    ? HumanBodyBones.LeftFoot
                    : fighter.ContactBone == rig.GetBoneTransform(HumanBodyBones.LeftMiddleProximal)
                        ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            }
        }

        [Test]
        public void ApproachAndMissDoNotStartAFight()
        {
            BindHero();
            var start = fighter.transform.position;
            hero.Strike();
            for (int i = 0; i < 60; i++)
            {
                Frames(1);
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                opponent.React();
            }
            Assert.AreEqual(0, fighter.HitsTaken);
            Assert.AreEqual(start, fighter.transform.position);

            hero.SetWalking(true, start - Vector3.forward * .79f);
            Physics.SyncTransforms();
            Frames(90);
            Assert.AreEqual(start, fighter.transform.position);
            Assert.IsFalse(fighter.InGuard);
            Assert.IsEmpty(contacts);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FirstLandedStrikeStartsRetaliation(bool kick)
        {
            BindHero();
            opponent.BlockPercent = 100;
            opponent.BloodPercent = 0;
            hero.SetWalking(true, fighter.transform.position - Vector3.forward * .79f);
            Physics.SyncTransforms();
            hero.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            for (int i = 0; i < 90 && hero.HitsTaken == 0; i++)
            {
                opponent.Advance(Dt);
                if (fighter.HitsTaken == 0) Assert.IsFalse(fighter.InGuard);
                fighter.animator.Update(Dt);
                hero.animator.Update(Dt);
                fighter.AdvancePose(Dt);
                hero.AdvancePose(Dt);
                opponent.React();
            }
            Assert.AreEqual(1, fighter.HitsTaken);
            Assert.AreEqual(1, hero.HitsTaken);
        }

        [Test]
        public void RunsInAlternatesAndFollowsAgainWhenPlayerRetreats()
        {
            opponent.Retaliating = true;
            opponent.KickPercent = 0;
            Assert.That(Distance, Is.InRange(1.5f, 3f));
            Frames(15);
            Assert.That(Distance, Is.InRange(1.1f, 2.3f));
            Assert.IsTrue(fighter.IsRunning);
            Assert.IsFalse(fighter.InGuard);
            for (int i = 0; i < 100 && contacts.Count < 3; i++) Frames(1);
            Assert.That(Distance, Is.InRange(.64f, .72f));
            Assert.That(fighter.MovementAmount, Is.Zero);
            CollectionAssert.AreEqual(new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
                HumanBodyBones.LeftHand }, contacts);

            hero.SetWalking(true, hero.transform.position + Vector3.right * 3f);
            Physics.SyncTransforms();
            Frames(30);
            Assert.That(contacts.Count, Is.EqualTo(3));
            Assert.That(Distance, Is.InRange(1.2f, 2.5f));
            Frames(45);
            Assert.That(contacts.Count, Is.GreaterThan(3));
            Assert.That(Vector3.Angle(fighter.transform.forward, hero.transform.position - fighter.transform.position),
                Is.LessThan(5f));
        }

        [Test]
        public void BreakingAwayFromGuardStartsARunThatStopsInStrikingRange()
        {
            opponent.Retaliating = true;
            opponent.KickPercent = 0;
            Frames(115);
            Assert.IsTrue(fighter.InGuard);
            hero.SetWalking(true, hero.transform.position - Vector3.forward * 8f);
            Physics.SyncTransforms();

            Frames(50);
            Assert.IsTrue(fighter.IsRunning);
            Assert.IsTrue(fighter.animator.GetCurrentAnimatorStateInfo(0).IsName("Run"));
            Assert.That(fighter.GroundVelocity.magnitude, Is.EqualTo(fighter.runSpeed).Within(.05f));

            int hits = contacts.Count;
            Frames(60);
            Assert.IsFalse(fighter.IsRunning);
            Assert.IsTrue(fighter.InGuard);
            Assert.That(Distance, Is.InRange(.64f, .91f));
            Assert.That(contacts.Count, Is.GreaterThan(hits));
        }

        [Test]
        public void KicksCanComeEarlyButNeverTwiceInARow()
        {
            opponent.Retaliating = true;
            opponent.KickPercent = 100;
            Frames(150);
            CollectionAssert.AreEqual(new[] { HumanBodyBones.LeftHand, HumanBodyBones.LeftFoot,
                HumanBodyBones.RightHand, HumanBodyBones.LeftFoot, HumanBodyBones.LeftHand }, contacts);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OpponentCanBlockOneIncomingStrikeThenLowersGuardAndPursues(bool kick)
        {
            BindHero();
            opponent.Retaliating = true;
            opponent.BlockPercent = 100;
            opponent.BloodPercent = 100;
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .79f);
            var start = fighter.transform.position;
            Physics.SyncTransforms();
            hero.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            float retreat = 0f;
            for (int i = 0; i < 24; i++)
            {
                opponent.Advance(Dt);
                fighter.animator.Update(Dt);
                hero.animator.Update(Dt);
                fighter.AdvancePose(Dt);
                hero.AdvancePose(Dt);
                opponent.React();
                if (hero.ContactBone) Assert.IsTrue(fighter.Blocking);
                retreat = Mathf.Max(retreat, fighter.transform.position.z - start.z);
                Assert.IsNull(fighter.ContactBone);
            }
            Assert.IsFalse(fighter.Blocking);
            Assert.That(retreat, Is.EqualTo(.27f).Within(.015f));
            var sound = fighter.transform.Find("Strike impact").GetComponent<AudioSource>();
            Assert.That(sound.spatialBlend, Is.EqualTo(1f));
            Assert.That(sound.rolloffMode, Is.EqualTo(AudioRolloffMode.Linear));
            Assert.That(sound.volume, Is.InRange(.01f, .4f));
            Assert.AreEqual(0, fighter.HitsTaken);
            Assert.IsNull(opponent.Blood);
            Frames(45);
            Assert.IsNotEmpty(contacts);
        }

        [Test]
        public void DeclinedBlockIsNotRolledAgainAndDryHitStillInterrupts()
        {
            BindHero();
            opponent.Retaliating = true;
            opponent.BlockPercent = 0;
            opponent.BloodPercent = 0;
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * 1.1f);
            Physics.SyncTransforms();
            hero.Strike();
            for (int i = 0; i < 14; i++)
            {
                opponent.Advance(Dt);
                opponent.BlockPercent = 100;
                fighter.animator.Update(Dt);
                hero.animator.Update(Dt);
                fighter.AdvancePose(Dt);
                hero.AdvancePose(Dt);
                opponent.React();
                Assert.IsFalse(fighter.Blocking);
            }
            Assert.AreEqual(1, fighter.HitsTaken);
            Assert.IsTrue(fighter.Staggered);
            Assert.IsNull(opponent.Blood);
        }

        [Test]
        public void SidestepDelaysPursuitAndReturningToRangeCancelsIt()
        {
            opponent.Retaliating = true;
            Frames(115);
            var start = hero.transform.position;
            var waiting = fighter.transform.position;
            void Sidestep(float x)
            {
                hero.SetWalking(true, start + Vector3.right * x);
                Physics.SyncTransforms();
            }
            Sidestep(.6f);
            Frames(6);
            Assert.That(Vector3.Distance(waiting, fighter.transform.position), Is.LessThan(.01f));
            Sidestep(0);
            Frames(6);
            Assert.That(Vector3.Distance(waiting, fighter.transform.position), Is.LessThan(.01f));
            Sidestep(1.4f);
            Frames(7);
            Assert.That(Vector3.Distance(waiting, fighter.transform.position), Is.LessThan(.01f));
            Frames(8);
            Assert.That(fighter.transform.position.x, Is.GreaterThan(waiting.x + .15f));
            Assert.IsTrue(fighter.IsRunning);
            float distance = Distance;
            Frames(5);
            Assert.That(Distance, Is.LessThan(distance - .15f));
            Assert.That(Distance, Is.InRange(.85f, .91f));
            Assert.IsFalse(fighter.IsRunning);
        }

        [Test]
        public void NoPunchesThroughWallsOrWhileBoarding()
        {
            opponent.Retaliating = true;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.localScale = new Vector3(12, 2, .08f);
            wall.transform.position = hero.transform.position + Vector3.up + Vector3.forward * .45f;
            wall.transform.SetParent(ground.transform, true);
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .92f);
            Physics.SyncTransforms();
            Frames(35);
            Assert.IsFalse(fighter.InGuard);
            Object.DestroyImmediate(wall);
            hero.SetControlsLocked(true);
            var position = fighter.transform.position;
            Frames(60);
            Assert.That(Vector3.Distance(position, fighter.transform.position), Is.LessThan(.04f));
            Assert.IsEmpty(contacts);
            hero.SetControlsLocked(false);
            Frames(90);
            Assert.IsNotEmpty(contacts);
        }

        [TestCase(1, 0)]
        [TestCase(-1, 0)]
        [TestCase(0, 1)]
        [TestCase(0, -1)]
        [TestCase(1, -1)]
        public void GuardStepsLoopWithoutTurningOrDraggingTheBody(int x, int z)
        {
            BindHero();
            opponent.enabled = false;
            hero.HoldBlock(true);
            hero.transform.rotation = Quaternion.Euler(0, 60, 0);
            var heading = hero.transform.rotation;
            var direction = heading * new Vector3(x, 0, z).normalized;
            var hips = hero.animator.GetBoneTransform(HumanBodyBones.Hips);
            var left = hero.animator.GetBoneTransform(HumanBodyBones.LeftToes);
            var right = hero.animator.GetBoneTransform(HumanBodyBones.RightToes);
            var previous = Vector3.zero;
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            for (int i = -10; i < 55; i++)
            {
                hero.Move(i < 0 || i >= 45 ? Vector2.zero : new Vector2(x, z), Dt);
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                if (i < 0 || i >= 45) continue;
                Assert.That(Quaternion.Angle(heading, hero.transform.rotation), Is.LessThan(.1f));
                Assert.That(Vector3.Dot(direction, hero.GroundVelocity.normalized), Is.GreaterThan(.99f));
                var offset = hips.position - hero.transform.position;
                if (i > 0) Assert.That((offset - previous).magnitude, Is.LessThan(.12f), $"frame {i}");
                previous = offset;
                if (i < 6) continue;
                float spread = Vector3.Dot(left.position - right.position, direction);
                min = Mathf.Min(min, spread);
                max = Mathf.Max(max, spread);
            }
            Assert.That(max - min, Is.GreaterThan(.09f));
            Assert.That(hero.GroundVelocity.magnitude, Is.LessThan(.01f));
            Assert.IsTrue(hero.Blocking);
        }

        void BindHero()
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            hero.visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"),
                hero.transform).transform;
            hero.visual.localScale = Vector3.one * 1.8f;
            hero.animator = hero.visual.GetComponent<Animator>();
            hero.animator.runtimeAnimatorController =
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
            hero.animator.applyRootMotion = false;
            hero.animator.Rebind();
            hero.animator.Update(0f);
        }

        [Test]
        public void HeldBlockCoversFaceAndEachImpactStepsBackWithoutDamage()
        {
            BindHero();
            opponent.Retaliating = true;
            opponent.KickPercent = 100;
            opponent.BloodPercent = 100;
            var start = hero.transform.position;
            int impacts = 0;
            for (int i = 0; i < 177 && impacts < 5; i++)
            {
                hero.HandleBoxingInput(new GamepadControls.Frame { BlockHeld = true, PunchPressed = i == 35, KickPressed = i == 60 });
                opponent.Advance(Dt);
                hero.animator.Update(Dt);
                fighter.animator.Update(Dt);
                hero.AdvancePose(Dt);
                fighter.AdvancePose(Dt);
                opponent.React();
                Assert.IsTrue(hero.Blocking);
                Assert.IsNull(hero.ContactBone);
                if (fighter.ContactBone) impacts++;
                if (i == 30)
                {
                    var head = hero.animator.GetBoneTransform(HumanBodyBones.Head);
                    foreach (var hand in new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal })
                    {
                        var offset = hero.animator.GetBoneTransform(hand).position - head.position;
                        Assert.That(offset.y, Is.InRange(-.08f, .16f));
                        Assert.That(offset.z, Is.InRange(.1f, .32f));
                    }
                }
            }
            Assert.AreEqual(5, impacts);
            hero.AdvancePose(.3f); // Finish the last blocked step before measuring displacement.
            Assert.That(start.z - hero.transform.position.z, Is.EqualTo(impacts * .27f).Within(.02f));
            Assert.IsFalse(hero.IsFallen);
            Assert.AreEqual(0, hero.HitsTaken);
            Assert.IsNull(opponent.Blood);
            hero.HandleBoxingInput(new GamepadControls.Frame { PunchPressed = true });
            hero.animator.Update(.26f);
            hero.AdvancePose(.26f);
            Assert.IsFalse(hero.Blocking);
            Assert.IsNotNull(hero.ContactBone);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RetreatCannotPushTheHeroThroughAWall(bool blocked)
        {
            BindHero();
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.localScale = new Vector3(5f, 3f, .1f);
            wall.transform.position = hero.transform.position + Vector3.up - Vector3.forward * .45f;
            wall.transform.SetParent(ground.transform, true);
            Physics.SyncTransforms();
            float start = hero.transform.position.z;
            if (blocked)
            {
                hero.HandleBoxingInput(new GamepadControls.Frame { BlockHeld = true });
                hero.AbsorbPunch(Vector3.back);
            }
            else hero.TakePunch(fighter, hero.animator.GetBoneTransform(HumanBodyBones.Head).position);
            for (int i = 0; i < 12; i++)
            {
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
            }
            Assert.That(start - hero.transform.position.z, Is.InRange(.06f, .16f));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HitInterruptsTheSwingAndDiscardsQueuedPunches(bool hitHero)
        {
            BindHero();
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .82f);
            Physics.SyncTransforms();
            var receiver = hitHero ? hero : fighter;
            var attacker = hitHero ? fighter : hero;
            void Tick(WalkingPlayer boxer, float dt)
            {
                boxer.animator.Update(dt);
                boxer.AdvancePose(dt);
            }
            receiver.Strike();
            receiver.Strike();
            receiver.Strike();
            Tick(receiver, .32f);
            attacker.Strike();
            Tick(attacker, 13f / 30f);
            opponent.React();
            Assert.IsTrue(receiver.Staggered);
            Assert.AreEqual(1, receiver.HitsTaken);
            var start = receiver.transform.position;
            for (int i = 0; i < 30; i++)
            {
                if (i < 11) receiver.Strike();
                Tick(receiver, Dt);
                Assert.IsNull(receiver.ContactBone, "An interrupted or buffered attack connected");
                if (i == 9) Assert.IsTrue(receiver.Staggered);
                if (i == 12) Assert.IsFalse(receiver.Staggered);
            }
            var away = (start - attacker.transform.position).normalized;
            Assert.That(Vector3.Dot(receiver.transform.position - start, away), Is.EqualTo(.23f).Within(.015f));
            receiver.Strike();
            Tick(receiver, .26f);
            Assert.IsNotNull(receiver.ContactBone);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GuardTracksOpponentThroughSidestepsAndBackpedalling(bool kick)
        {
            BindHero();
            hero.transform.rotation = Quaternion.Euler(0, 180, 0);
            hero.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            float FacingError() => Vector3.Angle(hero.transform.forward,
                Vector3.ProjectOnPlane(fighter.transform.position - hero.transform.position, Vector3.up));
            for (int i = 0; i < 44; i++)
            {
                // Rotate the camera so pushing up on the stick moves right.
                var input = i < 10 ? Vector2.zero : i < 27 ? Vector2.up : Vector2.right;
                hero.MoveWithStick(input, Quaternion.Euler(45, 90, 0), Dt);
                opponent.Advance(Dt);
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                Assert.IsFalse(hero.Blocking);
                if (i == 0) Assert.That(FacingError(), Is.LessThan(170f));
                if (i >= 8) Assert.That(FacingError(), Is.LessThan(5f));
                if (i == 15) Assert.That(hero.GroundVelocity.x, Is.Positive);
                if (i == 33) Assert.That(hero.GroundVelocity.z, Is.Negative);
            }
            Assert.IsTrue(hero.InGuard);
        }

        [Test]
        public void MovingRunBreaksEvenHeldBlockAndDoesNotRetargetOnStop()
        {
            BindHero();
            var pad = new GamepadControls.Frame { BlockHeld = true, RunHeld = true };
            hero.HandleBoxingInput(pad);
            hero.MoveWithStick(pad.Move, Quaternion.identity, Dt, pad.RunHeld);
            opponent.Advance(Dt);
            Assert.IsTrue(hero.Blocking);
            pad.Move = Vector2.down;
            // Allow the full eased half-turn before checking that stopping preserves heading.
            for (int i = 0; i < Mathf.CeilToInt(.7f / Dt); i++)
            {
                hero.HandleBoxingInput(pad);
                hero.MoveWithStick(pad.Move, Quaternion.identity, Dt, pad.RunHeld);
                opponent.Advance(Dt);
                Assert.IsFalse(hero.InGuard);
                Assert.IsTrue(hero.IsRunning);
            }
            hero.HandleBoxingInput(default);
            hero.MoveWithStick(Vector2.zero, Quaternion.identity, Dt);
            opponent.Advance(Dt);
            Assert.That(Vector3.Dot(hero.transform.forward, Vector3.back), Is.GreaterThan(.99f));
            Assert.IsFalse(hero.InGuard);
        }

        [Test]
        public void DodgeRequiresGuardAndDefaultsToOneShortBackstep()
        {
            BindHero();
            var start = hero.transform.position;
            void Step(bool pressed) => hero.MoveKeyboard(Vector2.zero, Quaternion.identity, Dt, false, false, pressed);
            Step(true);
            Assert.That(hero.transform.position.z, Is.EqualTo(start.z).Within(.01f));
            hero.HoldBlock(true);
            for (int i = 0; i < 12; i++) Step(i == 0 || i == 8);
            Assert.That(start.z - hero.transform.position.z, Is.EqualTo(.9f).Within(.03f));
            Assert.IsTrue(hero.Blocking);
        }

        [Test]
        public void KeyboardCirclesInGuardAndCanSprintSidewaysWithoutSpinning()
        {
            BindHero();
            hero.Strike();
            var start = hero.transform.position;
            hero.MoveKeyboard(Vector2.right, Quaternion.Euler(0, 90, 0), Dt, false, false, false);
            opponent.Advance(Dt);
            Assert.That(hero.transform.position.x, Is.GreaterThan(start.x));
            Assert.That(hero.transform.forward.x, Is.Negative);
            var right = hero.transform.right;
            for (int i = 0; i < 15; i++)
            {
                hero.MoveKeyboard(Vector2.right, Quaternion.identity, Dt, true, false, false);
                opponent.Advance(Dt);
                Assert.IsTrue(hero.IsRunning);
                Assert.IsFalse(hero.InGuard);
                Assert.That(Vector3.Dot(hero.GroundVelocity.normalized, right), Is.GreaterThan(.99f));
            }
            Assert.That(Vector3.Dot(hero.transform.forward, right), Is.GreaterThan(.99f));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void StartingRunDropsGuardAndQueuedPunchesInTheSameFrame(bool stick)
        {
            BindHero();
            hero.Strike();
            hero.Strike();
            hero.AdvancePose(.20f);
            hero.MoveWithStick(Vector2.right, Quaternion.identity, Dt, false);
            Assert.IsTrue(hero.InGuard);
            if (stick) hero.MoveWithStick(Vector2.left, Quaternion.identity, Dt, true);
            else hero.Move(Vector2.up, Dt, true);
            Assert.IsTrue(hero.IsRunning);
            Assert.IsFalse(hero.InGuard);
            hero.Move(Vector2.zero, Dt);
            hero.AdvancePose(.30f);
            Assert.IsNull(hero.ContactBone);
            Assert.IsFalse(hero.InGuard);
        }

        [Test]
        public void RunningAfterBackstepDropsGuardWithoutShorteningHitRecovery()
        {
            BindHero();
            hero.TakePunch(fighter, hero.animator.GetBoneTransform(HumanBodyBones.Chest).position);
            hero.AdvancePose(.27f);
            hero.MoveWithStick(Vector2.right, Quaternion.identity, Dt, true);
            Assert.IsTrue(hero.IsRunning);
            Assert.IsFalse(hero.InGuard);
            hero.Strike();
            hero.AdvancePose(Dt);
            Assert.IsTrue(hero.Staggered);
            hero.Move(Vector2.zero, Dt);
            hero.AdvancePose(.10f);
            Assert.IsFalse(hero.Staggered);
            Assert.IsFalse(hero.InGuard);
            hero.AdvancePose(.30f);
            Assert.IsNull(hero.ContactBone);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ImportedReactionsBendBothRigsInOppositeDirections(bool hitHero)
        {
            BindHero();
            var receiver = hitHero ? hero : fighter;
            var attacker = hitHero ? fighter : hero;
            var rig = receiver.animator;
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            var hips = rig.GetBoneTransform(HumanBodyBones.Hips);
            Vector3 Sample(string name, HumanBodyBones bone, float time)
            {
                var clip = Resources.Load<AnimationClip>(name);
                Assert.IsTrue(clip && clip.humanMotion && !clip.isLooping);
                receiver.SetWalking(true, receiver.transform.position);
                rig.Rebind();
                rig.Update(0f);
                receiver.TakePunch(attacker, rig.GetBoneTransform(bone).position + receiver.transform.forward * .14f);
                rig.Update(time);
                receiver.AdvancePose(time);
                return receiver.transform.InverseTransformDirection(head.position - hips.position);
            }
            var upper = Sample("BoxingHeadHit", HumanBodyBones.Head, .145f);
            var lower = Sample("BoxingBodyHit", HumanBodyBones.Chest, .215f);
            Assert.That(upper.z, Is.LessThan(-.10f));
            Assert.That(lower.z, Is.GreaterThan(.18f));
            Assert.That(lower.y, Is.LessThan(upper.y));
        }

        [Test]
        public void OnlyAHeadHitAddsNeckRecoilAwayFromTheBlow()
        {
            BindHero();
            var head = hero.animator.GetBoneTransform(HumanBodyBones.Head);
            Quaternion Sample(HumanBodyBones bone)
            {
                hero.SetWalking(true, hero.transform.position);
                hero.animator.Rebind();
                hero.animator.Update(0f);
                var point = hero.animator.GetBoneTransform(bone).position + Vector3.forward * .14f;
                hero.TakePunch(fighter, point);
                hero.animator.Update(.08f);
                hero.AdvancePose(.08f);
                return head.rotation;
            }
            var bodyHit = Sample(HumanBodyBones.Chest);
            var headHit = Sample(HumanBodyBones.Head);
            var delta = headHit * Quaternion.Inverse(bodyHit);
            Assert.That(Vector3.Dot(delta * Vector3.up, Vector3.back), Is.GreaterThan(.19f));
        }

        [Test]
        public void SixSquarePressesOnlyAlternateHands()
        {
            BindHero();
            int hits = 0;
            for (int i = 0; i < 110; i++)
            {
                hero.HandleBoxingInput(new GamepadControls.Frame { PunchPressed = i % 16 == 0 && i <= 80 });
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                if (!hero.ContactBone) continue;
                var hand = hits++ % 2 == 0 ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal;
                Assert.AreSame(hero.animator.GetBoneTransform(hand), hero.ContactBone);
            }
            Assert.AreEqual(6, hits);
        }

        [TestCase(true, true)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(false, false)]
        public void BothHandsWindUpThenFullyExtendEvenOnAMiss(bool player, bool aimed)
        {
            BindHero();
            var boxer = player ? hero : fighter;
            var rig = boxer.animator;
            var origin = boxer.transform;
            var target = origin.position + origin.forward * .76f;
            int contactsSeen = 0;
            float loadedReach = 0f;
            for (int frame = 0; frame < 115; frame++)
            {
                if (frame == 0 || frame == 10 || frame == 20) boxer.Strike();
                rig.Update(Dt / 2);
                boxer.AdvancePose(Dt / 2);
                if (aimed) boxer.AimStrike(target + Vector3.up * (player ? 1.36f : 1.54f),
                    target + Vector3.up * 1.1f, false);
                bool left = contactsSeen != 1;
                var shoulder = rig.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var elbow = rig.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var wrist = rig.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                var fist = rig.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                float reach = Vector3.Distance(shoulder.position, fist.position);
                if (Mathf.Abs(boxer.WindupRemaining - .14f) < .009f) loadedReach = reach;
                if (!boxer.ContactBone) continue;
                Assert.AreSame(fist, boxer.ContactBone);
                Assert.That(loadedReach, Is.InRange(.16f, .31f));
                Assert.That(reach - loadedReach, Is.GreaterThan(.25f));
                Assert.That(Vector3.Angle(shoulder.position - elbow.position, wrist.position - elbow.position),
                    Is.GreaterThan(179f));
                loadedReach = 0f;
                contactsSeen++;
            }
            Assert.AreEqual(3, contactsSeen);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MixedComboPlaysThreeQuickPressesInOrder(bool kickFirst)
        {
            BindHero();
            var impacts = new List<Transform>();
            for (int i = 0; i < 90; i++)
            {
                bool kick = i == (kickFirst ? 0 : 3);
                hero.HandleBoxingInput(new GamepadControls.Frame
                {
                    KickPressed = kick,
                    PunchPressed = !kick && (i == 0 || i == 3 || i == 6)
                });
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                if (hero.ContactBone) impacts.Add(hero.ContactBone);
            }
            var left = hero.animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var right = hero.animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            var toe = hero.animator.GetBoneTransform(HumanBodyBones.LeftToes);
            CollectionAssert.AreEqual(kickFirst ? new[] { toe, left, right } : new[] { left, toe, right }, impacts);
        }

        [Test]
        public void ExplicitKickUsesTheBootAndTheNextPunchKeepsTheHandOrder()
        {
            BindHero();
            var kick = Resources.Load<AnimationClip>("BoxingKick");
            Assert.IsTrue(kick && kick.humanMotion && !kick.isLooping);
            foreach (var boxer in new[] { hero, fighter })
            {
                var rig = boxer.animator;
                var impacts = new List<Transform>();
                for (int i = 0; i < 120; i++)
                {
                    if (i % 16 == 0 && i <= 80) boxer.Strike(i == 64 ? StrikeKind.Kick : StrikeKind.Punch);
                    rig.Update(Dt);
                    boxer.AdvancePose(Dt);
                    if (!boxer.ContactBone) continue;
                    impacts.Add(boxer.ContactBone);
                    if (impacts.Count != 5) continue;
                    var boot = boxer.transform.InverseTransformPoint(boxer.ContactBone.position);
                    Assert.That(boot.y, Is.GreaterThan(1.15f));
                    Assert.That(boot.z, Is.GreaterThan(.52f));
                    AssertStraightLeg(rig);
                    var support = rig.GetBoneTransform(HumanBodyBones.RightToes);
                    Assert.That(support.position.y - boxer.transform.position.y, Is.InRange(0f, .09f));
                }
                var left = rig.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
                var right = rig.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                var toe = rig.GetBoneTransform(HumanBodyBones.LeftToes);
                CollectionAssert.AreEqual(new[] { left, right, left, right, toe, left }, impacts);
            }
        }

        static void AssertStraightLeg(Animator rig)
        {
            var hip = rig.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;
            var knee = rig.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position;
            var ankle = rig.GetBoneTransform(HumanBodyBones.LeftFoot).position;
            Assert.That(Vector3.Angle(hip - knee, ankle - knee), Is.GreaterThan(179.5f));
        }

        [Test]
        public void SustainedFightKeepsBothBoxersOnTheirFeet()
        {
            BindHero();
            opponent.Retaliating = true;
            opponent.KickPercent = 100;
            int kicks = 0;
            for (int i = 0; i < 300; i++)
            {
                opponent.Advance(Dt);
                hero.animator.Update(Dt);
                fighter.animator.Update(Dt);
                hero.AdvancePose(Dt);
                fighter.AdvancePose(Dt);
                int before = hero.HitsTaken;
                opponent.React();
                if (fighter.ContactBone == fighter.animator.GetBoneTransform(HumanBodyBones.LeftToes))
                {
                    kicks++;
                    AssertStraightLeg(fighter.animator);
                    var head = hero.animator.GetBoneTransform(HumanBodyBones.Head);
                    Assert.That(fighter.ContactBone.position.y, Is.GreaterThan(head.position.y - .1f));
                    Assert.AreEqual(before + 1, hero.HitsTaken);
                }
                Assert.IsFalse(hero.IsFallen || fighter.IsFallen);
            }
            Assert.GreaterOrEqual(kicks, 1);
            Assert.GreaterOrEqual(hero.HitsTaken, 5);
            for (int i = 0; i < 6; i++)
                fighter.TakePunch(hero, fighter.animator.GetBoneTransform(HumanBodyBones.Head).position);
            Assert.AreEqual(6, fighter.HitsTaken);
            Assert.IsFalse(fighter.IsFallen);
        }

        [Test]
        public void OpponentAimsTwiceAtHeadThenAtBodyAndStopsAfterKnockdown()
        {
            BindHero();
            opponent.Retaliating = true;
            opponent.KickPercent = 0;
            hero.boxingKnockdownHits = 3;
            int strikes = 0;
            for (int i = 0; i < 180; i++)
            {
                opponent.Advance(Dt);
                if (hero.animator.enabled) hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                fighter.animator.Update(Dt);
                fighter.AdvancePose(Dt);
                opponent.React();
                if (!fighter.ContactBone) continue;
                strikes++;
                var target = hero.animator.GetBoneTransform(strikes == 3 ? HumanBodyBones.Chest : HumanBodyBones.Head);
                Assert.That(Vector3.Distance(fighter.ContactBone.position, target.position), Is.LessThan(.25f));
            }
            Assert.AreEqual(3, strikes);
            Assert.IsTrue(hero.IsFallen);
            Assert.IsFalse(fighter.IsFallen);
        }

        [Test]
        public void ThirdCleanHitAlwaysProducesDropsAfterTwoDryHits()
        {
            BindHero();
            opponent.BloodPercent = 0;
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .83f);
            Physics.SyncTransforms();
            for (int i = 1; i <= 3; i++)
            {
                hero.SetWalking(true, hero.transform.position);
                hero.Strike();
                hero.animator.Update(13f / 30f);
                hero.AdvancePunch(13f / 30f);
                opponent.React();
                Assert.AreEqual(i, fighter.HitsTaken);
                if (i < 3) Assert.IsNull(opponent.Blood);
            }
            Assert.That(opponent.Blood.Airborne, Is.Positive);
            opponent.Blood.Advance(Dt);
            Assert.That(opponent.Blood.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.Positive);
        }

        [Test]
        public void MissesCauseNoDamageAndHitsLeaveStainsOnlyAfterLanding()
        {
            BindHero();
            opponent.BloodPercent = 100;
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .83f);
            hero.transform.rotation = Quaternion.Euler(0, 180, 0);
            Physics.SyncTransforms();
            void Punch()
            {
                hero.Strike();
                hero.animator.Update(13f / 30f);
                hero.AdvancePunch(13f / 30f);
                opponent.React();
            }
            Punch();
            Assert.That(fighter.HitsTaken, Is.Zero);
            Assert.That(opponent.Blood, Is.Null);
            hero.SetWalking(true, hero.transform.position);
            hero.transform.rotation = Quaternion.identity;
            Physics.SyncTransforms();
            Punch();
            Assert.That(fighter.HitsTaken, Is.EqualTo(1));
            var blood = opponent.Blood;
            Assert.That(blood.Airborne, Is.Positive);
            Assert.That(blood.Stains, Is.Zero);
            for (int i = 0; i < 40; i++) blood.Advance(Dt);
            Assert.That(blood.Airborne, Is.Zero);
            Assert.That(blood.Stains, Is.Positive);
            var mesh = blood.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh.bounds.center.y, Is.EqualTo(100f).Within(.02f));
            var centre = mesh.bounds.center;
            hero.SetWalking(true, hero.transform.position + Vector3.left * 4);
            blood.Advance(60f);
            Assert.That(mesh.bounds.center, Is.EqualTo(centre));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ThreeHitsKnockDownEitherBoxerThenRestoreGuardAndControl(bool hitHero)
        {
            BindHero();
            var receiver = hitHero ? hero : fighter;
            var attacker = hitHero ? fighter : hero;
            receiver.boxingKnockdownHits = 3;
            var previous = Physics.simulationMode;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var point = receiver.animator.GetBoneTransform(HumanBodyBones.Head).position;
                receiver.TakePunch(attacker, point);
                receiver.TakePunch(attacker, point);
                Assert.That(receiver.IsFallen, Is.False);
                receiver.TakePunch(attacker, point);
                Assert.That(receiver.IsFallen && receiver.ControlsLocked, Is.True);
                Assert.That(receiver.controller.enabled || receiver.animator.enabled, Is.False);
                receiver.TakePunch(attacker, point);
                Assert.That(receiver.HitsTaken, Is.Zero);
                Assert.That(attacker.HitsTaken, Is.Zero);
                for (float elapsed = 0; elapsed < 5f; elapsed += Time.fixedDeltaTime)
                {
                    receiver.FixedUpdate();
                    Physics.Simulate(Time.fixedDeltaTime);
                    if (receiver.animator.enabled) receiver.animator.Update(Time.fixedDeltaTime);
                    receiver.AdvancePose(Time.fixedDeltaTime);
                    if (elapsed < 2f) Assert.IsTrue(receiver.IsFallen);
                    Assert.IsNull(receiver.ContactBone, "Getting up must not trigger a free strike");
                }
                Assert.IsFalse(receiver.IsFallen || receiver.ControlsLocked);
                Assert.IsTrue(receiver.controller.enabled && receiver.animator.enabled && receiver.InGuard);
                receiver.Strike();
                receiver.animator.Update(.26f);
                receiver.AdvancePose(.26f);
                Assert.IsNotNull(receiver.ContactBone);
            }
            finally { Physics.simulationMode = previous; }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyRejoinsAfterDriveIfAlreadyFighting(bool fighting)
        {
            opponent.Retaliating = fighting;
            var driver = hero.GetComponent<VehicleInput>();
            var car = new GameObject("Car");
            car.transform.SetParent(ground.transform);
            driver.vehicle = car.AddComponent<VehicleController>();
            var start = fighter.transform.position;
            hero.SetWalking(false, hero.transform.position + Vector3.right * 20f);
            Frames(60);
            Assert.That(fighter.transform.position, Is.EqualTo(start));
            Assert.IsEmpty(contacts);
            driver.vehicle = null;
            hero.SetWalking(true, hero.transform.position);
            Physics.SyncTransforms();
            Frames(1);
            if (!fighting)
            {
                Frames(55);
                Assert.That(fighter.transform.position, Is.EqualTo(start));
                Assert.IsEmpty(contacts);
                return;
            }
            Assert.That(Distance, Is.InRange(1.5f, 3f));
            Frames(55);
            Assert.That(contacts.Count, Is.EqualTo(1));
        }
    }
}
