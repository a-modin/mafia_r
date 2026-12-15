using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class GopnikTests
    {
        GameObject ground, resident;
        VehicleInput driver;
        WalkingPlayer hero, fighter;
        BoxingOpponent opponent;
        const float Dt = 1f / 30f;

        [SetUp]
        public void SetUp()
        {
            ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(500f, 99.95f, 500f);
            ground.transform.localScale = new Vector3(60f, .1f, 60f);
            driver = new GameObject("Gopnik test driver").AddComponent<VehicleInput>();
            hero = driver.walker = driver.gameObject.AddComponent<WalkingPlayer>();
            hero.controller = hero.GetComponent<CharacterController>();
            hero.controller.height = 1.8f;
            hero.controller.center = Vector3.up * .9f;
            hero.controller.radius = .29f;
            hero.controller.skinWidth = .025f;
            hero.visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/TripoHero/Hero.fbx"), hero.transform).transform;
            hero.visual.localScale = Vector3.one * 1.8f;
            hero.animator = hero.visual.GetComponent<Animator>();
            hero.animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                "Assets/Driving/Models/TripoHero/Hero.controller");
            hero.SetWalking(true, new Vector3(500f, 100.04f, 500f));
            resident = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Driving.Editor.GopnikInstaller.PrefabPath));
            fighter = resident.GetComponent<WalkingPlayer>();
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * 2.8f);
            resident.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            opponent = resident.GetComponent<BoxingOpponent>();
            opponent.Bind(driver);
            driver.opponent = hero.Opponent = opponent;
            opponent.BloodPercent = 0;
            foreach (var rig in new[] { hero.animator, fighter.animator }) { rig.Rebind(); rig.Update(0f); }
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(resident);
            Object.DestroyImmediate(driver.gameObject);
            Object.DestroyImmediate(ground);
        }

        void Frame()
        {
            opponent.Advance(Dt);
            hero.animator.Update(Dt);
            fighter.animator.Update(Dt);
            hero.AdvancePose(Dt);
            fighter.AdvancePose(Dt);
            opponent.React();
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void PursuitDetoursAndReachesMovingHero(bool snowBank, bool startAtEdge)
        {
            var centre = new Vector3(28f, 0, -48f);
            ground.transform.position = centre - Vector3.up * .05f;
            var obstacle = snowBank ? new GameObject("Bank") : GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                if (snowBank)
                {
                    var snow = obstacle.AddComponent<DeformableSnow>();
                    snow.courtyardRoadSnow = AssetDatabase.LoadAssetAtPath<Material>(
                        "Assets/Driving/Materials/Courtyard Road Snow.mat");
                    snow.SetSnowHeight(.8f);
                    var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                    typeof(DeformableSnow).GetMethod("Awake", flags).Invoke(snow, null);
                    Assert.That(DeformableSnow.Active, Is.EqualTo(snow));
                    var point = new Vector2(centre.x, centre.z);
                    snow.ApplyTerrainEdits(new[] { new GroundEdit { tool = GroundTool.ClearSnow,
                        from = point, to = point, radius = 8f } });
                    snow.ApplyTerrainEdits(new[] { new GroundEdit { tool = GroundTool.PileSnow,
                        from = point - Vector2.right * 1.5f, to = point + Vector2.right * 1.5f,
                        radius = 1.2f, snowHeight = 1.5f } });
                    Assert.That(snow.SnowSurfaceY(point), Is.GreaterThan(1.1f));
                }
                else
                {
                    obstacle.transform.position = centre + Vector3.up;
                    obstacle.transform.localScale = new Vector3(4f, 2f, .15f);
                }
                hero.SetWalking(true, centre + Vector3.back * 3f + Vector3.up * .04f);
                fighter.SetWalking(true, centre + Vector3.forward * 2.7f + Vector3.up * .04f);
                Physics.SyncTransforms();
                if (startAtEdge)
                {
                    fighter.MoveWithStick(Vector2.down, Quaternion.identity, 1f);
                    Assert.That(fighter.transform.position.z - centre.z, Is.InRange(.2f, 2f));
                }
                opponent.Retaliating = true;
                float deviation = 0;
                for (int i = 0; i < 240; i++)
                {
                    if (i >= 15 && i < 45) hero.MoveWithStick(Vector2.right * .5f, Quaternion.identity, Dt);
                    opponent.Advance(Dt);
                    deviation = Mathf.Max(deviation, Mathf.Abs(fighter.transform.position.x - centre.x));
                    if (Vector3.Distance(fighter.transform.position, hero.transform.position) < .95f) break;
                }
                Assert.That(deviation, Is.GreaterThan(1.5f));
                Assert.That(Vector3.Distance(fighter.transform.position, hero.transform.position), Is.LessThan(.95f));
            }
            finally { Object.DestroyImmediate(obstacle); }
        }

        [Test]
        public void PatrolGoesAroundWallToOriginalWaypoint()
        {
            var start = fighter.transform.position;
            var end = start + Vector3.forward * 6f;
            fighter.patrolWaypoints = new[] { end, start };
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = start + Vector3.forward * 2f + Vector3.up;
            wall.transform.localScale = new Vector3(4f, 2f, .15f);
            wall.transform.SetParent(ground.transform, true);
            Physics.SyncTransforms();
            for (int i = 0; i < 300; i++)
            {
                fighter.FixedUpdate();
                if (Vector3.Distance(fighter.transform.position, end) < .16f) return;
            }
            Assert.Fail("Patrol did not reach the waypoint beyond the wall");
        }

        [TestCase("Idle")]
        [TestCase("Walk")]
        public void PalmsFaceThighsThroughoutCycle(string state)
        {
            foreach (var walker in new[] { hero, fighter })
            {
                var rig = walker.animator;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                rig.SetFloat("Speed", state == "Walk" ? 1f : 0f);
                for (int frame = 0; frame < 24; frame++)
                {
                    rig.Play(state, 0, frame / 24f);
                    rig.Update(.001f);
                    Assert.That(rig.GetCurrentAnimatorStateInfo(0).IsName(state));
                    var left = rig.GetBoneTransform(HumanBodyBones.LeftHand).position;
                    var right = rig.GetBoneTransform(HumanBodyBones.RightHand).position;
                    walker.AdvancePose(.001f);
                    foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 Bone(HumanBodyBones left, HumanBodyBones right) =>
                            rig.GetBoneTransform(side < 0 ? left : right).position;
                        var shoulder = Bone(HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm);
                        var elbow = Bone(HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm);
                        var wrist = Bone(HumanBodyBones.LeftHand, HumanBodyBones.RightHand);
                        var index = Bone(HumanBodyBones.LeftIndexProximal, HumanBodyBones.RightIndexProximal);
                        var pinky = Bone(HumanBodyBones.LeftLittleProximal, HumanBodyBones.RightLittleProximal);
                        var axis = (index + pinky) * .5f - wrist;
                        var normal = Vector3.Cross(pinky - index, axis).normalized * side;
                        Assert.That(Vector3.Dot(normal, -side * rig.transform.right), Is.GreaterThan(.8f), rig.name);
                        if (state == "Idle")
                            Assert.That(Vector3.Angle(elbow - shoulder, wrist - elbow), Is.InRange(8f, 45f), rig.name);
                        else
                            Assert.That(Vector3.Distance(wrist, side < 0 ? left : right), Is.LessThan(.001f), rig.name);
                        Assert.That(Vector3.Angle(wrist - elbow, axis), Is.LessThan(20f), rig.name);
                    }
                }
            }
        }

        [TestCase("Idle")]
        [TestCase("Walk")]
        public void FingersCurlTowardsBothPalmsOnBothRigs(string state)
        {
            foreach (var walker in new[] { hero, fighter })
            foreach (int side in new[] { -1, 1 })
            {
                var rig = walker.animator;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                rig.SetFloat("Speed", state == "Walk" ? 1f : 0f);
                rig.Play(state, 0, 0f);
                var first = side < 0 ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal;
                var wrist = rig.GetBoneTransform(side < 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                for (int frame = 0; frame < 12; frame++)
                {
                    rig.Update(.17f);
                    walker.AdvancePose(.17f);
                    var index = rig.GetBoneTransform(first).position;
                    var pinky = rig.GetBoneTransform(first + 9).position;
                    var along = ((index + pinky) * .5f - wrist.position).normalized;
                    var inward = Vector3.Cross(pinky - index, along).normalized * side;
                    for (int i = 0; i < 12; i += 3)
                    {
                        var baseJoint = rig.GetBoneTransform(first + i);
                        var tip = rig.GetBoneTransform(first + i + 2).GetChild(0);
                        var direction = (tip.position - baseJoint.position).normalized;
                        Assert.That(Vector3.Dot(direction, inward), Is.InRange(.25f, .85f), baseJoint.name);
                        Assert.That(Vector3.Dot(direction, along), Is.GreaterThan(.55f), baseJoint.name);
                    }
                }
            }
        }

        [Test]
        public void AnimatedHeightMatchesThePlayer()
        {
            var mesh = new Mesh();
            try
            {
                float Height(WalkingPlayer walker)
                {
                    float low = float.PositiveInfinity, high = float.NegativeInfinity;
                    foreach (var skin in walker.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        skin.BakeMesh(mesh);
                        foreach (var vertex in mesh.vertices)
                        {
                            float y = (skin.transform.position + skin.transform.rotation * vertex).y;
                            low = Mathf.Min(low, y);
                            high = Mathf.Max(high, y);
                        }
                    }
                    return high - low;
                }
                float heroHeight = Height(hero), residentHeight = Height(fighter);
                Assert.That(residentHeight, Is.EqualTo(heroHeight).Within(.025f),
                    $"The NPC must match the player's visible animated height: hero={heroHeight:F3}m, resident={residentHeight:F3}m.");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void EntrancePlacementSettlesVisibleSolesOnTheGround()
        {
            var facade = new GameObject("Test entrance facade");
            var door = new GameObject("Test entrance").AddComponent<EntranceDoor>();
            door.transform.SetParent(facade.transform);
            door.transform.position = new Vector3(500f, 100f, 500f);
            var mesh = new Mesh();
            try
            {
                Physics.SyncTransforms();
                Assert.IsTrue(resident.GetComponent<GopnikResident>().PlaceAtEntrance(door.transform.position));
                fighter.animator.Update(0f);
                float sole = float.PositiveInfinity;
                foreach (var skin in fighter.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.BakeMesh(mesh);
                    foreach (var vertex in mesh.vertices)
                        sole = Mathf.Min(sole, (skin.transform.position + skin.transform.rotation * vertex).y);
                }
                Assert.That(sole - 100f, Is.InRange(-.025f, .015f), "Boot soles must touch the floor after entrance placement.");
            }
            finally { Object.DestroyImmediate(mesh); Object.DestroyImmediate(facade); }
        }

        [Test]
        public void AnimatedBootSolesStayAtTheCapsuleContactPlane()
        {
            var mesh = new Mesh();
            try
            {
                for (int frame = 0; frame < 90; frame++)
                {
                    fighter.animator.Update(Dt);
                    float bottom = float.PositiveInfinity;
                    foreach (var skin in fighter.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        skin.BakeMesh(mesh);
                        foreach (var vertex in mesh.vertices)
                            bottom = Mathf.Min(bottom, (skin.transform.position + skin.transform.rotation * vertex).y);
                    }
                    float contactPlane = fighter.transform.position.y - fighter.controller.skinWidth;
                    float gap = bottom - contactPlane;
                    Assert.That(gap, Is.InRange(-.025f, .045f),
                        $"Animated soles must meet the capsule contact plane; frame={frame}, gap={gap:F4}m, visual offset={fighter.visual.localPosition.y:F4}m.");
                }
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void IdleAndMissDoNotProvokeResident()
        {
            Assert.IsTrue(fighter.animator.isHuman);
            Assert.IsTrue(fighter.stationaryPedestrian);
            Assert.IsTrue(opponent.placedResident);
            Assert.IsEmpty(fighter.patrolWaypoints);
            var start = fighter.transform.position;
            hero.Strike();
            for (int i = 0; i < 90; i++) Frame();
            Assert.IsFalse(opponent.Retaliating);
            Assert.That(fighter.HitsTaken, Is.Zero);
            Assert.That(hero.HitsTaken, Is.Zero);
            Assert.That(fighter.transform.position, Is.EqualTo(start));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OneLandedHitStartsFightAndResidentStrikesBack(bool kick)
        {
            opponent.BlockPercent = 100;
            hero.SetWalking(true, fighter.transform.position - Vector3.forward * .79f);
            Physics.SyncTransforms();
            hero.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            for (int i = 0; i < 150 && hero.HitsTaken == 0; i++) Frame();
            Assert.That(fighter.HitsTaken, Is.EqualTo(1), "A single opening strike must land on the downloaded rig.");
            Assert.IsTrue(opponent.Retaliating);
            Assert.That(hero.HitsTaken, Is.GreaterThanOrEqualTo(1), "Resident must retaliate using the shared combat animations.");
        }

        [Test]
        public void NearestTargetSwitchesBetweenGrandmaAndGopnik()
        {
            var grandma = BoxingOpponent.Spawn(driver);
            try
            {
                hero.SetWalking(true, fighter.transform.position - Vector3.forward * .8f);
                Assert.That(BoxingOpponent.Nearest(driver), Is.SameAs(opponent));
                hero.SetWalking(true, grandma.transform.position - Vector3.forward * .8f);
                Assert.That(BoxingOpponent.Nearest(driver), Is.SameAs(grandma));
            }
            finally { if (grandma) Object.DestroyImmediate(grandma.gameObject); }
        }

        [Test]
        public void PlacedResidentDoesNotTeleportAfterDrive()
        {
            opponent.Retaliating = true;
            var car = new GameObject("Test car");
            try
            {
                driver.vehicle = car.AddComponent<VehicleController>();
                hero.SetWalking(false, hero.transform.position + Vector3.right * 25f);
                opponent.Advance(Dt);
                var start = fighter.transform.position;
                driver.vehicle = null;
                hero.SetWalking(true, hero.transform.position);
                opponent.Advance(Dt);
                Assert.That(Vector3.Distance(start, fighter.transform.position), Is.LessThan(.2f));
            }
            finally { Object.DestroyImmediate(car); }
        }
    }
}
