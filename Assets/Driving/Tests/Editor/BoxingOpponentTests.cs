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

        (float draw, float window, float spread, float recovery, float hesitation) savedTiming;

        int savedCapacity;

        [SetUp]
        public void SetUp()
        {
            savedCapacity = FightSettings.StaminaCapacity;
            FightSettings.StaminaCapacity = 4;
            savedTiming = (FightSettings.DrawTime, FightSettings.BlockWindow, FightSettings.PauseSpread, FightSettings.MissRecovery, FightSettings.BlockHesitation);
            FightSettings.DrawTime = .5f;
            FightSettings.BlockWindow = .25f;
            FightSettings.PauseSpread = 0f;
            FightSettings.MissRecovery = FightSettings.BlockHesitation = .30f;
            contacts.Clear();
            ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(500f, 99.95f, 500f);
            ground.transform.localScale = new Vector3(60, .1f, 60);
            var driver = new GameObject("Test driver").AddComponent<VehicleInput>();
            hero = driver.walker = driver.gameObject.AddComponent<WalkingPlayer>();
            hero.PlayerKickPercent = 0;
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
            (FightSettings.DrawTime, FightSettings.BlockWindow, FightSettings.PauseSpread, FightSettings.MissRecovery, FightSettings.BlockHesitation) = savedTiming;
            FightSettings.StaminaCapacity = savedCapacity;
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

        [TestCase(false, 30)]
        [TestCase(true, 60)]
        [TestCase(false, 120)]
        public void StrikeClosesAShortGapDuringWindupOnly(bool kick, int fps)
        {
            BindHero();
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * 1.16f);
            Physics.SyncTransforms();
            var start = hero.transform.position;
            hero.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            float atContact = 0f;
            for (int i = 0; i < fps; i++)
            {
                hero.animator.Update(1f / fps);
                hero.AdvancePose(1f / fps);
                opponent.React();
                float travelled = hero.transform.position.z - start.z;
                if (i == 0) Assert.That(travelled, Is.LessThan(.025f));
                if (hero.ContactBone) atContact = travelled;
                if (i == fps / 6) Assert.That(travelled, Is.InRange(.06f, .24f));
            }
            Assert.That(atContact, Is.EqualTo(.32f).Within(.012f));
            Assert.That(hero.transform.position.z - start.z, Is.EqualTo(atContact).Within(.001f));
            Assert.That(fighter.HitsTaken, Is.EqualTo(kick ? 2 : 1));
        }

        [TestCase(.79f, 0f, false)]
        [TestCase(1.9f, 0f, false)]
        [TestCase(1.6f, 0f, true)]
        [TestCase(1.1f, 90f, false)]
        [TestCase(1.1f, 180f, false)]
        [TestCase(1.1f, 0f, true)]
        public void StrikeDoesNotPullTowardUnsuitableTargets(float distance, float yaw, bool obstructed)
        {
            BindHero();
            var start = hero.transform.position;
            hero.transform.rotation = Quaternion.Euler(0, yaw, 0);
            fighter.SetWalking(true, start + Vector3.forward * distance);
            if (obstructed)
            {
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = start + Vector3.up + Vector3.forward * .55f;
                wall.transform.localScale = new Vector3(3, 2, .08f);
                wall.transform.SetParent(ground.transform, true);
            }
            Physics.SyncTransforms();
            hero.Strike();
            for (int i = 0; i < 16; i++) hero.AdvancePose(Dt);
            Assert.That(hero.transform.position, Is.EqualTo(start));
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
            Assert.AreEqual(kick ? 2 : 1, fighter.HitsTaken);
            Assert.AreEqual(1, hero.HitsTaken);
        }

        [Test]
        public void HittingPlacedWomanAlertsNearbyGopnikButNotDistantOrHiddenResidents()
        {
            BindHero();
            var driver = hero.GetComponent<VehicleInput>();
            var residents = new BoxingOpponent.ResidentFight();
            opponent.BindResident(driver, residents);
            opponent.BloodPercent = 0;
            var centre = fighter.transform.position;
            hero.SetWalking(true, centre - Vector3.forward * .79f);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Gopnik/Gopnik.prefab");
            var crowd = new GameObject("Residents");
            BoxingOpponent Place(Vector3 offset)
            {
                var root = Object.Instantiate(prefab, centre + offset, Quaternion.identity, crowd.transform);
                root.GetComponent<GopnikResident>().enabled = false;
                var npc = root.GetComponent<BoxingOpponent>();
                npc.BindResident(driver, residents);
                npc.Fighter.SetWalking(true, centre + offset);
                return npc;
            }
            try
            {
                var near = Place(Vector3.right * 3);
                var far = Place(Vector3.forward * 6);
                var hidden = Place(Vector3.left * 3);
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.SetParent(crowd.transform);
                wall.transform.position = centre + Vector3.left * 1.5f + Vector3.up;
                wall.transform.localScale = new Vector3(.1f, 2, 2);
                Physics.SyncTransforms();
                hero.Strike();
                for (int i = 0; i < 60 && fighter.HitsTaken == 0; i++)
                {
                    Assert.IsFalse(near.Retaliating);
                    Frames(1);
                    hero.animator.Update(Dt);
                    hero.AdvancePose(Dt);
                    opponent.React();
                }
                Assert.AreEqual(1, fighter.HitsTaken);
                Assert.IsTrue(opponent.Retaliating && near.Retaliating);
                Assert.IsFalse(far.Retaliating || hidden.Retaliating);
                Assert.IsNotNull(near.Group);
                Assert.AreSame(opponent.Group, near.Group);
                opponent.Defeated(hero);
                residents.Advance(driver, Dt);
                Assert.AreSame(near, near.Group.Lead);
            }
            finally { Object.DestroyImmediate(crowd); }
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
            for (int i = 0; i < 125 && contacts.Count < 3; i++) Frames(1);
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
            // Stay inside the escape distance so this tests a continuing chase.
            hero.SetWalking(true, fighter.transform.position - Vector3.forward * 6.8f);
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
            for (int i = 0; i < 200 && contacts.Count < 5; i++) Frames(1);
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

        [TestCase(false)]
        [TestCase(true)]
        public void OpponentFollowUpWaitsBeforeSwingingEvenAcrossLongFrames(bool kick)
        {
            var attack = new HeroPunch(fighter.animator, null);
            attack.PrepareOpponentStrike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            attack.Advance(.36f, false);
            Assert.That(attack.WindupRemaining, Is.EqualTo(.28f).Within(.001f));
            Assert.IsFalse(attack.StrikeSwing);
            Assert.IsNull(attack.ContactBone);
            attack.Advance(.14f, false);
            Assert.IsFalse(attack.StrikeSwing);
            Assert.IsNull(attack.ContactBone);
            attack.Advance(.1f, false);
            Assert.IsTrue(attack.StrikeSwing);
            Assert.IsNull(attack.ContactBone);
            attack.Advance(.08f, false);
            Assert.IsFalse(attack.StrikeSwing);
            Assert.AreEqual(fighter.animator.GetBoneTransform(kick ? HumanBodyBones.LeftToes :
                HumanBodyBones.LeftMiddleProximal), attack.ContactBone);
            Assert.That(attack.ContactAge, Is.EqualTo(.04f).Within(.001f));
        }

        void BindArenaOpponent()
        {
            BindHero();
            Object.DestroyImmediate(opponent.gameObject);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Gopnik/Gopnik.prefab");
            opponent = BoxingOpponent.SpawnInArena(hero, prefab.GetComponent<BoxingOpponent>());
            fighter = opponent.GetComponent<WalkingPlayer>();
            fighter.animator.Rebind();
            fighter.animator.Update(0f);
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .82f);
            fighter.transform.rotation = Quaternion.LookRotation(Vector3.back);
            Physics.SyncTransforms();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ArenaOpponentSlowsDownWithoutFreezingBeforeRelease(bool kick)
        {
            BindArenaOpponent();
            var rig = fighter.animator;
            var attack = new HeroPunch(rig, null);
            Assert.IsFalse(attack.DrawingStrike);
            attack.PrepareOpponentStrike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            Assert.IsTrue(attack.DrawingStrike);
            var tip = rig.GetBoneTransform(kick ? HumanBodyBones.LeftToes : HumanBodyBones.LeftMiddleProximal);
            float previousStep = float.PositiveInfinity;
            for (int i = 0; i < 10; i++)
            {
                Assert.IsTrue(attack.DrawingStrike);
                float before = attack.ContactAge;
                var position = tip.position;
                rig.Update(.05f);
                attack.Advance(.05f, false);
                float step = attack.ContactAge - before;
                Assert.That(step, Is.GreaterThan(0f).And.LessThan(previousStep));
                if (i >= 7)
                    Assert.That(Vector3.Distance(position, tip.position), Is.GreaterThan(.001f));
                previousStep = step;
            }
            Assert.IsFalse(attack.DrawingStrike);
            Assert.That(attack.WindupRemaining, Is.EqualTo(.14f).Within(.001f));
            Assert.IsFalse(attack.StrikeSwing);
        }

        [Test]
        public void ArenaOpponentDrawsStrikingShoulderAndElbowBackWhileGuardingWithOtherHand()
        {
            BindArenaOpponent();
            opponent.KickPercent = 0;
            var rig = fighter.animator;
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            for (int strike = 0; strike < 3; strike++)
            {
                for (int i = 0; i < 90 && Mathf.Abs(fighter.WindupRemaining - .14f) > .01f; i++)
                    Frames(1);
                Assert.That(fighter.WindupRemaining, Is.EqualTo(.14f).Within(.01f));
                foreach (bool left in new[] { true, false })
                {
                    var fist = rig.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                    var elbow = rig.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                    var offset = Quaternion.Inverse(fighter.transform.rotation) * (fist.position - head.position);
                    if (left == (strike % 2 == 0))
                    {
                        var shoulder = rig.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                        var other = rig.GetBoneTransform(left ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                        var forward = fighter.transform.forward;
                        Assert.That(Vector3.Dot(other.position - shoulder.position, forward), Is.GreaterThan(.13f));
                        Assert.That(Vector3.Dot(shoulder.position - elbow.position, forward), Is.GreaterThan(.10f));
                        Assert.That(Vector3.Dot(other.position - fist.position, forward), Is.GreaterThan(.025f));
                        Assert.That(fist.position.y, Is.GreaterThan(elbow.position.y));
                    }
                    else
                    {
                        Assert.That(left ? -offset.x : offset.x, Is.InRange(.07f, .20f));
                        Assert.That(offset.y, Is.InRange(-.07f, .09f));
                        Assert.That(offset.z, Is.InRange(.07f, .27f));
                    }
                }
                Frames(9);
            }
            Assert.AreEqual(3, contacts.Count);
        }

        [TestCase(30)]
        [TestCase(60)]
        public void OpponentKeepsMovingDuringTheBlockWindow(int fps)
        {
            BindHero();
            opponent.Retaliating = true;
            opponent.BlockPercent = 0;
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .79f);
            fighter.transform.rotation = Quaternion.LookRotation(Vector3.back);
            Physics.SyncTransforms();
            float dt = 1f / fps;
            var fist = fighter.animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var start = hero.transform.position;
            Vector3 midDraw = default;
            for (int frame = 1; frame <= Mathf.CeilToInt(.64f * fps); frame++)
            {
                hero.HandleBoxingInput(default, mouseBlockPressed: frame - 1 == fps * 2 / 5);
                opponent.Advance(dt);
                hero.animator.Update(dt);
                fighter.animator.Update(dt);
                hero.AdvancePose(dt);
                fighter.AdvancePose(dt);
                opponent.React();
                if (frame == fps / 3) midDraw = fist.position;
                if (frame == fps * 7 / 15)
                    Assert.That(Vector3.Distance(midDraw, fist.position), Is.GreaterThan(.005f));
                if (frame * dt < .64f) Assert.IsNull(fighter.ContactBone);
            }
            Assert.AreEqual(fist, fighter.ContactBone);
            hero.AdvancePose(.3f);
            Assert.That(start.z - hero.transform.position.z, Is.EqualTo(.27f).Within(.02f));
            Assert.AreEqual(0, hero.HitsTaken);
        }

        [TestCase(.2f, .1f)]
        [TestCase(1.5f, .6f)]
        public void TimingChangesApplyToTheNextStrikeAndBlock(float draw, float window)
        {
            BindArenaOpponent();
            FightSettings.DrawTime = draw;
            FightSettings.BlockWindow = window;
            fighter.Strike(StrikeKind.Punch, opponentAttack: true);
            hero.HandleBoxingInput(default, mouseBlockPressed: true);
            FightSettings.DrawTime = .5f;
            FightSettings.BlockWindow = .25f;
            Assert.That(fighter.WindupRemaining, Is.EqualTo(draw + .14f).Within(.001f));
            hero.AdvancePunch(window - .01f);
            Assert.IsTrue(hero.Blocking);
            hero.AdvancePunch(.02f);
            Assert.IsFalse(hero.Blocking);
            fighter.AdvancePunch(draw + .13f);
            Assert.IsNull(fighter.ContactBone);
            fighter.AdvancePunch(.02f);
            Assert.IsNotNull(fighter.ContactBone);
        }

        [Test]
        public void PauseSpreadVariesTheTimeBetweenRecoveredPunches()
        {
            BindArenaOpponent();
            var state = Random.state;
            try
            {
                Random.InitState(33);
                FightSettings.PauseSpread = .8f;
                float shortest = float.MaxValue, longest = 0f;
                for (int i = 0; i < 8; i++)
                {
                    int frames = 0;
                    do { Frames(1); frames++; } while (!fighter.ContactBone && frames < 100);
                    Assert.IsNotNull(fighter.ContactBone);
                    if (i < 2) continue;
                    shortest = Mathf.Min(shortest, frames * Dt);
                    longest = Mathf.Max(longest, frames * Dt);
                }
                Assert.That(shortest, Is.GreaterThan(.85f));
                Assert.That(longest, Is.LessThan(1.72f));
                Assert.That(longest - shortest, Is.GreaterThan(.15f));
            }
            finally { Random.state = state; }
        }

        [Test]
        public void BlockRaisesAndClosesBothHandsFromReadyStance()
        {
            BindArenaOpponent();
            var rig = fighter.animator;
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            var left = rig.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var right = rig.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            fighter.HoldBlock(true);
            fighter.HoldBlock(false);
            fighter.AdvancePunch(.4f);
            float spread = Vector3.Distance(left.position, right.position);
            float height = (left.position.y + right.position.y) * .5f - head.position.y;
            fighter.HoldBlock(true);
            fighter.AdvancePunch(.1f);
            Assert.That(Vector3.Distance(left.position, right.position), Is.LessThan(spread - .12f));
            Assert.That(Mathf.Min(left.position.y, right.position.y) - head.position.y, Is.GreaterThan(height + .16f));
        }

        [TestCase(.26f, false)]
        [TestCase(.25f, true)]
        [TestCase(.01f, true)]
        [TestCase(-.01f, false)]
        public void BlockWindowUsesImpactTimeEvenWhenAFrameCrossesItsEnd(float lead, bool blocked)
        {
            BindArenaOpponent();
            fighter.Strike(StrikeKind.Punch, opponentAttack: true);
            void Step(float dt)
            {
                hero.animator.Update(dt);
                fighter.animator.Update(dt);
                hero.AdvancePose(dt);
                fighter.AdvancePose(dt);
                opponent.React();
            }
            Step(.64f - lead);
            hero.HandleBoxingInput(new GamepadControls.Frame { BlockHeld = true });
            if (lead > 0f) Step(lead + .04f);
            Assert.IsNotNull(fighter.ContactBone);
            Assert.AreEqual(blocked ? 0 : 1, hero.HitsTaken);
        }

        [TestCase(.1f)]
        [TestCase(.25f)]
        [TestCase(.6f)]
        public void RepeatedPressesCannotExtendOrQueueAMissedBlock(float window)
        {
            BindHero();
            FightSettings.BlockWindow = window;
            void Tap() => hero.HandleBoxingInput(default, mouseBlockPressed: true);
            Tap();
            hero.AdvancePunch(window - .02f);
            Tap();
            hero.AdvancePunch(.03f);
            Assert.IsFalse(hero.Blocking);
            hero.HandleBoxingInput(new GamepadControls.Frame { BlockHeld = true });
            Assert.IsFalse(hero.Blocking);
            hero.AdvancePunch(.28f);
            hero.HandleBoxingInput(new GamepadControls.Frame { BlockHeld = true }, mouseBlockPressed: true);
            Assert.IsFalse(hero.Blocking);
            hero.AdvancePunch(.01f);
            hero.HandleBoxingInput(new GamepadControls.Frame { BlockHeld = true });
            Assert.IsFalse(hero.Blocking);
            hero.HandleBoxingInput(default);
            hero.HandleBoxingInput(new GamepadControls.Frame { BlockHeld = true });
            Assert.IsTrue(hero.Blocking);
        }

        [Test]
        public void MissRecoverySettingSurvivesReleasingTheButton()
        {
            BindHero();
            FightSettings.MissRecovery = .75f;
            hero.HandleBoxingInput(default, mouseBlockPressed: true);
            hero.AdvancePunch(.95f);
            hero.HandleBoxingInput(default, mouseBlockPressed: true);
            Assert.IsFalse(hero.Blocking);
            hero.AdvancePunch(.06f);
            hero.HandleBoxingInput(default, mouseBlockPressed: true);
            Assert.IsTrue(hero.Blocking);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ImpactStopsAtTheRaisedHandsAndCoverLingersWithoutExtraProtection(bool kick)
        {
            BindArenaOpponent();
            FightSettings.BlockHesitation = .9f;
            fighter.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch, opponentAttack: true);
            void Step(float dt)
            {
                hero.animator.Update(dt);
                fighter.animator.Update(dt);
                hero.AdvancePose(dt);
                fighter.AdvancePose(dt);
                opponent.React();
            }
            Step(.44f);
            hero.HandleBoxingInput(default, mouseBlockPressed: true);
            Step(.1f);
            hero.HandleBoxingInput(default);
            Step(.09f);
            var tip = fighter.animator.GetBoneTransform(kick ? HumanBodyBones.LeftToes : HumanBodyBones.LeftMiddleProximal);
            Assert.That(Vector3.Dot(tip.position - hero.GuardPoint, fighter.transform.forward), Is.LessThan(.04f));
            Step(.02f);
            Assert.IsNotNull(fighter.ContactBone);
            Assert.IsFalse(hero.Blocking);
            Assert.That(Vector3.Distance(fighter.ContactBone.position, hero.GuardPoint), Is.LessThan(.16f));
            var rig = fighter.animator;
            var top = rig.GetBoneTransform(kick ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.LeftUpperArm);
            var joint = rig.GetBoneTransform(kick ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.LeftLowerArm);
            var end = rig.GetBoneTransform(kick ? HumanBodyBones.LeftFoot : HumanBodyBones.LeftHand);
            Assert.That(Vector3.Angle(top.position - joint.position, end.position - joint.position), Is.LessThan(165f));
            Step(.12f);
            var head = hero.animator.GetBoneTransform(HumanBodyBones.Head);
            Assert.That(hero.GuardPoint.y, Is.GreaterThan(head.position.y));
            Assert.IsFalse(hero.BlockingAt(0f));
            Step(.35f);
            Assert.That(hero.GuardPoint.y, Is.LessThan(head.position.y - .1f));
            opponent.Advance(.47f);
            Assert.That(fighter.MovementAmount, Is.Zero);
            Assert.AreEqual(0, hero.HitsTaken);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SuccessfulBlockRocksAttackerBackAndAllowsImmediateNewBlock(bool kick)
        {
            BindArenaOpponent();
            var head = fighter.animator.GetBoneTransform(HumanBodyBones.Head);
            var start = fighter.transform.position;
            void Step(float dt)
            {
                hero.animator.Update(dt);
                fighter.animator.Update(dt);
                hero.AdvancePose(dt);
                fighter.AdvancePose(dt);
                opponent.React();
            }
            fighter.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch, opponentAttack: true);
            Step(.5f);
            hero.HandleBoxingInput(default, mouseBlockPressed: true);
            Step(.15f);
            Assert.IsTrue(fighter.RecoilingFromBlock);
            Assert.IsFalse(hero.Blocking);
            var atContact = head.position;
            hero.HandleBoxingInput(default, mouseBlockPressed: true);
            Assert.IsTrue(hero.Blocking);
            Step(.08f);
            Assert.That(Vector3.Dot(atContact - head.position, fighter.transform.forward), Is.GreaterThan(.05f));
            Assert.That(Vector3.Distance(fighter.transform.position, start), Is.LessThan(.01f));
            Assert.AreEqual(0, hero.HitsTaken + fighter.HitsTaken);
            Assert.IsNull(opponent.Blood);
            Step(.3f);
            Assert.IsFalse(fighter.RecoilingFromBlock);
        }

        [TestCase(0, 30)]
        [TestCase(0, 60)]
        [TestCase(1, 30)]
        [TestCase(2, 30)]
        public void GopnikChainsRightOnlyAfterCleanLeft(int blockStrike, int fps)
        {
            BindArenaOpponent();
            opponent.DoublePercent = 100;
            opponent.KickPercent = 0;
            float dt = 1f / fps;
            int first = -1, second = -1;
            bool rightDraw = false;
            for (int i = 0; i < fps * 1.23f; i++)
            {
                if (blockStrike == 1 && i == fps / 2 || blockStrike == 2 && i == first + fps / 5 && first >= 0)
                    hero.HandleBoxingInput(default, mouseBlockPressed: true);
                opponent.Advance(dt);
                hero.animator.Update(dt);
                fighter.animator.Update(dt);
                hero.AdvancePose(dt);
                fighter.AdvancePose(dt);
                opponent.React();
                if (first >= 0 && fighter.DrawingStrike) rightDraw = true;
                if (!fighter.ContactBone) continue;
                if (first < 0)
                {
                    Assert.AreSame(fighter.animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal), fighter.ContactBone);
                    first = i;
                }
                else
                {
                    Assert.AreSame(fighter.animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal), fighter.ContactBone);
                    Assert.AreEqual(-1, second);
                    second = i;
                }
            }
            Assert.GreaterOrEqual(first, 0);
            Assert.AreEqual(blockStrike != 1, rightDraw);
            if (blockStrike == 1) Assert.AreEqual(-1, second);
            else Assert.That((second - first) * dt, Is.EqualTo(.36f).Within(dt));
            int damage = blockStrike == 1 ? 0 : blockStrike == 2 ? 1 : 2;
            Assert.AreEqual(damage, hero.HitsTaken);
            Assert.That(hero.HealthFraction, Is.EqualTo(1f - damage / 10f).Within(.001f));
        }

        [Test]
        public void BlockedOpponentLeavesRoomForAnImmediateCounter()
        {
            BindArenaOpponent();
            opponent.BlockPercent = 100;
            opponent.KickPercent = 0;
            int contact = -1;
            for (int i = 0; i < 60; i++)
            {
                hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = contact >= 0 && i == contact + 4 },
                    mouseBlockPressed: i == 14);
                opponent.Advance(Dt);
                hero.animator.Update(Dt);
                fighter.animator.Update(Dt);
                hero.AdvancePose(Dt);
                fighter.AdvancePose(Dt);
                opponent.React();
                if (fighter.ContactBone) contact = i;
                if (hero.ContactBone) break;
            }
            Assert.AreEqual(0, hero.HitsTaken);
            Assert.AreEqual(1, fighter.HitsTaken);
        }

        [Test]
        public void HoldingBlockCannotProtectAgainstTheNextAttack()
        {
            BindArenaOpponent();
            opponent.KickPercent = 100;
            bool held = false;
            int impacts = 0;
            for (int i = 0; i < 120 && impacts < 2; i++)
            {
                if (fighter.WindupRemaining > 0f && fighter.WindupRemaining <= .2f) held = true;
                hero.HandleBoxingInput(new GamepadControls.Frame { BlockHeld = held });
                opponent.Advance(Dt);
                hero.animator.Update(Dt);
                fighter.animator.Update(Dt);
                hero.AdvancePose(Dt);
                fighter.AdvancePose(Dt);
                opponent.React();
                if (!fighter.ContactBone) continue;
                Assert.AreEqual(impacts == 0 ? 0 : fighter.IsKicking ? 2 : 1, hero.HitsTaken);
                impacts++;
            }
            Assert.AreEqual(2, impacts);
        }

        [Test]
        public void FreshBlockForEachImpactCoversFaceAndStepsBackWithoutDamage()
        {
            BindHero();
            opponent.Retaliating = true;
            opponent.KickPercent = 100;
            opponent.BloodPercent = 100;
            var start = hero.transform.position;
            int impacts = 0;
            for (int i = 0; i < 260 && impacts < 5; i++)
            {
                bool defend = fighter.WindupRemaining > 0f && fighter.WindupRemaining <= .23f;
                hero.HandleBoxingInput(new GamepadControls.Frame { BlockHeld = defend, AttackPressed = defend });
                opponent.Advance(Dt);
                hero.animator.Update(Dt);
                fighter.animator.Update(Dt);
                hero.AdvancePose(Dt);
                fighter.AdvancePose(Dt);
                opponent.React();
                Assert.IsNull(hero.ContactBone);
                if (fighter.ContactBone) impacts++;
                if (defend && fighter.WindupRemaining > 0f && fighter.WindupRemaining < .06f)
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
            hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true });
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

        [TestCase(HumanBodyBones.Chest, "Chest", 3)]
        [TestCase(HumanBodyBones.Hips, "Abdomen", 3)]
        [TestCase(HumanBodyBones.LeftLowerArm, "LeftArm", 2)]
        [TestCase(HumanBodyBones.RightLowerArm, "RightArm", 2)]
        [TestCase(HumanBodyBones.LeftLowerLeg, "LeftLeg", 2)]
        [TestCase(HumanBodyBones.RightLowerLeg, "RightLeg", 2)]
        public void ShotOverlaysSwingAndRestoresBasePose(HumanBodyBones part, string zone, int damage)
        {
            BindHero();
            var rig = fighter.animator;
            fighter.Strike();
            rig.Update(.16f);
            fighter.AdvancePose(.16f);
            var spine = rig.GetBoneTransform(HumanBodyBones.Spine);
            var bone = rig.GetBoneTransform(part);
            var original = spine.localRotation;
            var limb = bone.localRotation;
            var start = fighter.transform.position;
            var hit = ShotReaction.Hit(fighter, rig, hero, bone.position, -fighter.transform.forward, true);
            Assert.AreEqual(zone, hit.LastZone.ToString());
            Assert.AreEqual(damage, fighter.HitsTaken);
            ShotReaction.Hit(fighter, rig, hero, bone.position, -fighter.transform.forward, false);
            Assert.AreEqual(damage, fighter.HitsTaken);
            hit.Advance(.07f);
            Assert.IsTrue(fighter.Attacking && !fighter.Staggered);
            Assert.Greater(Quaternion.Angle(original, spine.localRotation), 4f);
            if (damage == 2) Assert.Greater(Quaternion.Angle(limb, bone.localRotation), 10f);
            Assert.AreEqual(start, fighter.transform.position);
            hit.RestoreOverlay();
            Assert.Less(Quaternion.Angle(original, spine.localRotation), .1f);
            rig.Update(.3f);
            fighter.AdvancePose(.3f);
            Assert.IsNotNull(fighter.ContactBone);
            var next = spine.localRotation;
            hit.Advance(.5f);
            Assert.Less(Quaternion.Angle(next, spine.localRotation), .1f);
            Assert.IsFalse(hit.enabled);
        }

        [Test]
        public void RepeatedShotsPreserveMovingStrideAndFadeWithoutDrift()
        {
            BindHero();
            var rig = hero.animator;
            var chest = rig.GetBoneTransform(HumanBodyBones.Chest);
            var spine = rig.GetBoneTransform(HumanBodyBones.Spine);
            var foot = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            var start = hero.transform.position;
            ShotReaction response = null;
            float peak = 0f;
            for (int i = 0; i < 45; i++)
            {
                if (response) response.RestoreOverlay();
                hero.MoveWithStick(Vector2.right, Quaternion.identity, Dt);
                rig.Update(Dt);
                hero.AdvancePose(Dt);
                var baseSpine = spine.localRotation;
                var baseFoot = foot.position;
                if (i == 9 || i == 12 || i == 15)
                    response = ShotReaction.Hit(hero, rig, fighter, chest.position, Vector3.left, true);
                if (!response) continue;
                response.Advance(Dt);
                float angle = Quaternion.Angle(baseSpine, spine.localRotation);
                peak = Mathf.Max(peak, angle);
                Assert.That(Vector3.Distance(baseFoot, foot.position), Is.LessThan(.001f));
                if (i > 30) Assert.That(angle, Is.LessThan(.1f));
            }
            Assert.That(peak, Is.InRange(12f, 30f));
            Assert.Greater(hero.transform.position.x - start.x, .5f);
            Assert.AreEqual(9, hero.HitsTaken);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FatalPistolHitTransitionsToOneDeadRagdollAndResetRestoresHealth(bool head)
        {
            BindHero();
            var rig = fighter.animator;
            var start = fighter.transform.position;
            var point = rig.GetBoneTransform(head ? HumanBodyBones.Head : HumanBodyBones.Chest).position;
            void Shoot() => ShotReaction.Hit(fighter, rig, hero, point, Vector3.forward, true);
            if (!head)
            {
                for (int i = 0; i < 3; i++) Shoot();
                Assert.That(fighter.HealthFraction, Is.EqualTo(.1f).Within(.001f));
                Assert.IsFalse(fighter.IsFallen);
            }
            Shoot();
            Assert.IsTrue(fighter.IsDead && fighter.IsFallen);
            Assert.Zero(fighter.HealthFraction);
            Assert.IsFalse(fighter.controller.enabled || rig.enabled);
            var ragdoll = fighter.CurrentRagdoll;
            Shoot();
            Assert.AreSame(ragdoll, fighter.CurrentRagdoll);
            fighter.SetWalking(true, start);
            Assert.IsFalse(fighter.IsDead || fighter.IsFallen);
            Assert.AreEqual(1f, fighter.HealthFraction);
            Assert.IsTrue(rig.enabled && fighter.controller.enabled);
        }

        [TestCase(30, null)]
        [TestCase(60, null)]
        [TestCase(120, null)]
        [TestCase(30, "Wall")]
        [TestCase(30, "Lamp")]
        [TestCase(30, "Assets/Driving/Models/WinterBirch/Winter Birch 0.prefab")]
        [TestCase(30, "Assets/Driving/Resources/WinterSpruce.prefab")]
        [TestCase(30, "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab")]
        public void PlayerKickPlaysFullBackstepWithinAvailableSpace(int fps, string obstacle)
        {
            BindHero();
            var clip = Resources.Load<AnimationClip>("BoxingKickReaction");
            Assert.IsTrue(clip && clip.humanMotion && !clip.isLooping);
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .82f);
            var start = fighter.transform.position;
            if (obstacle != null)
            {
                GameObject prop;
                if (obstacle == "Wall")
                {
                    prop = new GameObject("Wall");
                    var box = prop.AddComponent<BoxCollider>();
                    box.size = new Vector3(3, 3, .1f);
                    box.center = Vector3.up;
                }
                else if (obstacle == "Lamp")
                {
                    prop = new GameObject("Lamp");
                    PracticeLotLighting.EnsureSolidShaft(prop.transform);
                }
                else prop = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(obstacle));
                prop.transform.SetParent(ground.transform, true);
                prop.transform.position = start;
                Physics.SyncTransforms();
                var shape = prop.GetComponent<Collider>();
                prop.transform.position += Vector3.forward * (start.z + fighter.controller.radius + .3f - shape.bounds.min.z);
            }
            Physics.SyncTransforms();
            hero.Strike(StrikeKind.Kick);
            float dt = 1f / fps;
            for (int i = 0; i < fps && fighter.HitsTaken == 0; i++)
            {
                hero.animator.Update(dt);
                hero.AdvancePose(dt);
                opponent.React();
            }
            Assert.AreEqual(2, fighter.HitsTaken);
            float scale = fighter.animator.humanScale * fighter.animator.transform.lossyScale.y;
            var hips = fighter.animator.GetBoneTransform(HumanBodyBones.Hips);
            var knee = fighter.animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            var midStep = Quaternion.identity;
            for (int i = 0; i < Mathf.CeilToInt(clip.length * fps) + 2; i++)
            {
                fighter.animator.Update(dt);
                fighter.AdvancePose(dt);
                if (i + 1 == fps / 2)
                {
                    Assert.IsTrue(fighter.Staggered);
                    midStep = knee.localRotation;
                }
                Assert.That(Mathf.Abs(hips.position.z - fighter.transform.position.z), Is.LessThan(.35f),
                    "The pose must not travel a second time outside the capsule.");
            }
            float distance = fighter.transform.position.z - start.z;
            if (obstacle != null) Assert.That(distance, Is.InRange(.20f, .37f));
            else
            {
                Assert.That(distance, Is.EqualTo(1.03f * scale).Within(.05f));
                clip.SampleAnimation(fighter.animator.gameObject, .5f);
                Assert.That(Quaternion.Angle(midStep, knee.localRotation), Is.LessThan(1f));
            }
            Assert.IsFalse(fighter.Staggered);
            Assert.IsTrue(fighter.InGuard);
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

        [TestCase(0, 1, false)]
        [TestCase(0, -1, false)]
        [TestCase(1, 0, false)]
        [TestCase(-1, 0, false)]
        [TestCase(0, 1, true)]
        public void CityGuardWithoutTargetUsesScreenAxes(int x, int y, bool dodge)
        {
            BindHero();
            hero.Opponent = null;
            var camera = Quaternion.Euler(60f, 46f, 0f);
            var yaw = Quaternion.Euler(0f, 46f, 0f);
            var facing = yaw * Quaternion.Euler(0f, 135f, 0f);
            hero.transform.rotation = facing;
            hero.HoldBlock(true);
            hero.MoveKeyboard(new Vector2(x, y), camera, Dt, false, false, dodge);
            var expected = yaw * new Vector3(x, 0f, y);
            Assert.That(Vector3.Dot(hero.GroundVelocity.normalized, expected), Is.GreaterThan(.999f));
            Assert.That(Quaternion.Angle(hero.transform.rotation, facing), Is.LessThan(.1f));
        }

        [Test]
        public void KeyboardCirclesInGuardAndCanSprintSidewaysWithoutSpinning()
        {
            BindHero();
            hero.Strike();
            var start = hero.transform.position;
            hero.MoveKeyboard(Vector2.right, Quaternion.Euler(0, 45, 0), Dt, false, false, false);
            opponent.Advance(Dt);
            Assert.That(hero.transform.position.x, Is.GreaterThan(start.x));
            Assert.That(hero.transform.position.z, Is.LessThan(start.z));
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

        [TestCase(0)]
        [TestCase(100)]
        public void ExhaustionStopsBufferedAttacksButAllowsBlockingAndRest(int kickPercent)
        {
            BindHero();
            hero.PlayerKickPercent = kickPercent;
            var attack = new GamepadControls.Frame { AttackPressed = true };
            int hits = 0;
            for (int i = 0; i < 240; i++)
            {
                hero.HandleBoxingInput(attack);
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                if (hero.ContactBone) hits++;
                if (hero.Stamina == 0f && !hero.Attacking) break;
            }
            Assert.AreEqual(4, hits);
            Assert.AreEqual(0f, hero.Stamina);
            hero.HandleBoxingInput(attack);
            hero.AdvancePunch(.25f);
            Assert.IsFalse(hero.Attacking);
            Assert.AreEqual(0f, hero.Stamina);
            hero.HandleBoxingInput(default, mouseBlockPressed: true);
            Assert.IsTrue(hero.Blocking);
            hero.AdvancePunch(.9f);
            Assert.That(hero.Stamina, Is.InRange(1f, 1.2f));
            hero.HandleBoxingInput(attack);
            hero.AdvancePunch(Dt);
            Assert.IsTrue(hero.Attacking);
            Assert.Less(hero.Stamina, 1f);
            for (int i = 0; i < 150; i++) hero.AdvancePunch(Dt);
            Assert.AreEqual(WalkingPlayer.MaxStamina, hero.Stamina);
        }

        [TestCase(1)]
        [TestCase(7)]
        [TestCase(10)]
        public void StaminaSliderControlsStrikeCount(int capacity)
        {
            BindHero();
            FightSettings.StaminaCapacity = capacity;
            int hits = 0;
            for (int i = 0; i < 240; i++)
            {
                hero.Strike();
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                if (hero.ContactBone) hits++;
                if (hero.Stamina == 0 && !hero.Attacking) break;
            }
            Assert.AreEqual(capacity, hits);
            Assert.AreEqual(0f, hero.Stamina);
        }

        [Test]
        public void LoweringCapacityKeepsFillAndDropsUnaffordableStrikes()
        {
            BindHero();
            hero.Strike();
            hero.Strike();
            hero.Strike();
            FightSettings.StaminaCapacity = 2;
            Assert.AreEqual(1.5f, hero.Stamina);
            int hits = 0;
            for (int i = 0; i < 32; i++)
            {
                hero.AdvancePunch(Dt);
                if (hero.ContactBone) hits++;
            }
            Assert.AreEqual(2, hits);
            Assert.AreEqual(.5f, hero.Stamina);
        }

        [TestCase(false, 30)]
        [TestCase(true, 60)]
        [TestCase(false, 10)]
        public void BufferedStrikesChainWithoutDroppingContact(bool kick, int fps)
        {
            BindHero();
            var kind = kick ? StrikeKind.Kick : StrikeKind.Punch;
            hero.Strike(kind);
            hero.Strike(kind);
            hero.Strike(kind);
            var frames = new List<int>();
            for (int i = 0; i < fps * 2; i++)
            {
                hero.AdvancePunch(1f / fps);
                if (hero.ContactBone) frames.Add(i);
            }
            Assert.AreEqual(3, frames.Count);
            // The second strike is always a punch. A third-strike kick connects later.
            float punchContact = 13f / 30f - .19f;
            float kickContact = (19f - 3f) / 30f / 1.5f;
            float interval = .36f + (kick ? kickContact - punchContact : 0f);
            Assert.That((frames[2] - frames[1]) / (float)fps, Is.EqualTo(interval).Within(1f / fps));
        }

        [Test]
        public void CancellingBufferedAttacksOnlyCostsTheOpeningHit()
        {
            BindHero();
            hero.Strike();
            hero.Strike();
            hero.Strike();
            Assert.AreEqual(WalkingPlayer.MaxStamina - 1, hero.Stamina);
            hero.HoldBlock(true, timed: true);
            hero.AdvancePunch(.2f);
            Assert.AreEqual(WalkingPlayer.MaxStamina - 1, hero.Stamina);
        }

        [Test]
        public void ConsecutiveHandStrikesAlternateHands()
        {
            BindHero();
            int hits = 0;
            for (int i = 0; i < 110; i++)
            {
                hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = i % 16 == 0 && i < 16 * WalkingPlayer.MaxStamina });
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                if (!hero.ContactBone) continue;
                var hand = hits++ % 2 == 0 ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal;
                Assert.AreSame(hero.animator.GetBoneTransform(hand), hero.ContactBone);
            }
            Assert.AreEqual(WalkingPlayer.MaxStamina, hits);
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
                hero.PlayerKickPercent = kick ? 100 : 0;
                hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = i == 0 || i == 3 || i == 6 });
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                if (hero.ContactBone) impacts.Add(hero.ContactBone);
            }
            var left = hero.animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var right = hero.animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            var toe = hero.animator.GetBoneTransform(HumanBodyBones.LeftToes);
            CollectionAssert.AreEqual(kickFirst ? new[] { toe, left, right } : new[] { left, toe, right }, impacts);
        }

        [TestCase(3)]
        [TestCase(180)]
        public void PlayerAlternatesKicksAndPunchesEvenAtFullKickChance(int spacing)
        {
            BindHero();
            hero.PlayerKickPercent = 100;
            var impacts = new List<bool>();
            for (int i = 0; i < spacing * 2 + 90; i++)
            {
                if (i % spacing == 0 && i <= spacing * 2)
                    hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true });
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                if (hero.ContactBone) impacts.Add(hero.IsKicking);
            }
            CollectionAssert.AreEqual(new[] { true, false, true }, impacts);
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
                    if (i % 16 == 0 && i <= 48) boxer.Strike(i == 32 ? StrikeKind.Kick : StrikeKind.Punch);
                    rig.Update(Dt);
                    boxer.AdvancePose(Dt);
                    if (!boxer.ContactBone) continue;
                    impacts.Add(boxer.ContactBone);
                    if (impacts.Count != 3) continue;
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
                CollectionAssert.AreEqual(new[] { left, right, toe, left }, impacts);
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
                    Assert.AreEqual(before + 2, hero.HitsTaken);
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
        public void KnockoutKillsOnlyTheHeroAndNeitherFighterGetsUp(bool hitHero)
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
                Assert.IsTrue(receiver.IsFallen && receiver.ControlsLocked);
                Assert.AreEqual(0f, receiver.HealthFraction);
                Assert.AreEqual(hitHero, receiver.IsDead);
                if (!hitHero) Assert.IsFalse(opponent.CanSpar);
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
