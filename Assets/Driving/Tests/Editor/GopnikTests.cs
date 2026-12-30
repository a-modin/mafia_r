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
            hero.runSpeed = 5f;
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

        [Test]
        public void SimultaneousIdleStartsUseIndependentPhases()
        {
            var rig = fighter.animator;
            // Edit Mode sampling doesn't dispatch state callbacks.
            foreach (var actor in new[] { hero.animator, rig })
            {
                var state = actor.GetCurrentAnimatorStateInfo(0);
                Assert.IsTrue(state.IsName("Idle"));
                actor.GetBehaviour<IdlePhase>().OnStateEnter(actor, state, 0);
                Assert.That(actor.GetFloat("IdlePhase"), Is.InRange(0f, 1f));
            }
            Assert.AreNotSame(hero.animator.GetBehaviour<IdlePhase>(), rig.GetBehaviour<IdlePhase>());

            rig.SetFloat("IdlePhase", 0f);
            rig.Play("Idle", 0, 0f);
            rig.Update(0f);
            var hips = rig.GetBoneTransform(HumanBodyBones.Hips);
            var pose = hips.localRotation;
            rig.SetFloat("IdlePhase", .5f);
            rig.Update(0f);
            Assert.Greater(Quaternion.Angle(pose, hips.localRotation), .01f);
        }

        [Test]
        public void BeanieIsOpenBelowTheCrown()
        {
            var hat = fighter.animator.GetComponent<LooseHat>().hat;
            var mesh = hat.GetComponent<MeshFilter>().sharedMesh;
            var start = hat.TransformPoint(new Vector3(.003f, -.15f, .01f));
            var ray = new Ray(start, hat.up);
            float distance = .3f;
            Assert.IsTrue(MeshPick.Closer(mesh, hat, ray, ref distance, out _));
            // From below the first surface should be the lining near the top.
            Assert.Greater(hat.InverseTransformPoint(ray.GetPoint(distance)).y, .035f);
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
        [TestCase(true, true, true)]
        public void PursuitDetoursAndReachesMovingHero(bool snowBank, bool startAtEdge, bool sprint = false)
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
                    if (i >= 15 && i < 45)
                        hero.MoveWithStick(Vector2.right * (sprint ? 1f : .5f), Quaternion.identity, Dt, sprint);
                    if (i == 45 && sprint) hero.MoveWithStick(Vector2.zero, Quaternion.identity, Dt);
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
                    var cap = walker.animator.GetComponent<LooseHat>();
                    if (cap && !cap.Dropped)
                        foreach (var vertex in cap.hat.GetComponent<MeshFilter>().sharedMesh.vertices)
                            high = Mathf.Max(high, cap.hat.TransformPoint(vertex).y);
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

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void HitOnAnyFriendProvokesOnlyTheTrio(int index)
        {
            var gathering = new GameObject("Trio").AddComponent<GopnikGathering>();
            var car = new GameObject("Parked car");
            try
            {
                gathering.car = car.AddComponent<VehicleController>();
                car.transform.position = hero.transform.position + Vector3.right * 5f;
                gathering.driver = driver;
                gathering.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                    Driving.Editor.GopnikInstaller.PrefabPath).GetComponent<BoxingOpponent>();
                Assert.True(gathering.PlaceFriends());
                var friends = gathering.GetComponentsInChildren<BoxingOpponent>();
                Assert.That(friends, Has.Length.EqualTo(3));
                var original = friends[0].Fighter.animator.avatar;
                var friend = friends[1].Fighter.animator;
                Assert.That(friend.avatar, Is.Not.SameAs(original));
                Assert.That(friend.avatar.isHuman && friend.avatar.isValid, Is.True);
                Assert.That(friends[2].Fighter.animator.avatar, Is.SameAs(original));
                var cap = friend.GetComponent<LooseHat>().hat;
                Assert.That(cap.parent, Is.SameAs(friend.GetBoneTransform(HumanBodyBones.Head)));
                Assert.That(cap.GetComponent<MeshFilter>().sharedMesh.name, Is.EqualTo("Knit"));
                Assert.That(cap.GetComponent<MeshRenderer>().sharedMaterial.mainTexture, Is.Not.Null);
                var target = friends[index];
                foreach (var npc in friends)
                {
                    npc.BloodPercent = 0;
                    npc.Fighter.animator.Rebind();
                    npc.Fighter.animator.Update(0f);
                    Assert.False(npc.Retaliating);
                }
                hero.SetWalking(true, target.transform.position + target.transform.forward * .79f);
                hero.transform.rotation = Quaternion.LookRotation(-target.transform.forward);
                hero.Opponent = target;
                Physics.SyncTransforms();
                hero.Strike();
                for (int frame = 0; frame < 40 && !target.Retaliating; frame++)
                {
                    hero.animator.Update(Dt);
                    hero.AdvancePose(Dt);
                    foreach (var npc in friends)
                    {
                        npc.Fighter.animator.Update(Dt);
                        npc.Fighter.AdvancePose(Dt);
                        npc.React();
                    }
                }
                Assert.That(target.Fighter.HitsTaken, Is.EqualTo(1));
                Assert.That(gathering.Fight.Lead, Is.SameAs(target));
                foreach (var npc in friends) Assert.True(npc.Fighting(hero));
                Assert.False(opponent.Retaliating);

                // Both the striker and the two flanking friends must pursue past the old cutoff.
                hero.SetWalking(true, car.transform.position - Vector3.right * 12f);
                Physics.SyncTransforms();
                var starts = System.Array.ConvertAll(friends, npc => npc.transform.position);
                for (int frame = 0; frame < 60; frame++)
                {
                    gathering.Fight.Advance(Dt);
                    foreach (var npc in friends)
                    {
                        npc.Advance(Dt);
                        npc.Fighter.animator.Update(Dt);
                        npc.Fighter.AdvancePose(Dt);
                    }
                }
                for (int i = 0; i < friends.Length; i++)
                {
                    Assert.True(friends[i].Fighting(hero));
                    Assert.That(friends[i].transform.position.x, Is.LessThan(starts[i].x - 1f));
                }
                target.Defeated(hero);
                gathering.Fight.Advance(Dt);
                Assert.That(gathering.Fight.Lead, Is.Not.SameAs(target));
                Assert.True(hero.FacingOpponent);
            }
            finally
            {
                Object.DestroyImmediate(gathering.gameObject);
                Object.DestroyImmediate(car);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ThirdResidentClosesInWhenFlankIsOccupied(bool byWall)
        {
            var crowd = new GameObject("Three residents");
            var residents = new BoxingOpponent.ResidentFight();
            var centre = hero.transform.position;
            BoxingOpponent Place(Vector3 offset)
            {
                var npc = Object.Instantiate(opponent, crowd.transform);
                npc.BindResident(driver, residents);
                npc.Fighter.SetWalking(true, centre + offset);
                return npc;
            }
            try
            {
                opponent.BindResident(driver, residents);
                fighter.SetWalking(true, centre + Vector3.forward * .84f);
                var second = Place(Vector3.left);
                var third = Place(Vector3.forward * 3.2f);
                Physics.SyncTransforms();
                residents.Alert(opponent);
                Assert.IsTrue(third.Fighting(hero));
                var flank = third.Group.Flank(third);
                if (byWall)
                {
                    var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    wall.transform.SetParent(crowd.transform);
                    wall.transform.position = flank + Vector3.up;
                    wall.transform.localScale = new Vector3(.9f, 2, 1.6f);
                }
                else second.Fighter.SetWalking(true, flank);
                Physics.SyncTransforms();

                // The two nearby fighters hold their ground during the first attack turn.
                for (int i = 0; i < 60; i++)
                {
                    residents.Advance(driver, Dt);
                    third.Advance(Dt);
                }
                Assert.That(Vector3.Distance(third.transform.position, centre), Is.LessThan(2f));
                // Pass the attack turn without removing either nearby fighter.
                residents.Group.StartAttack();
                residents.Advance(driver, 2f);
                residents.Group.StartAttack();
                residents.Advance(driver, 2f);
                Assert.AreSame(third, residents.Group.Lead);
                for (int i = 0; i < 120 && !third.Fighter.Attacking; i++)
                {
                    residents.Advance(driver, Dt);
                    third.Advance(Dt);
                }
                Assert.IsTrue(third.Fighter.Attacking);
            }
            finally { Object.DestroyImmediate(crowd); }
        }

        [Test]
        public void ResidentsPursuePastParkedNineWithOpenDoors()
        {
            var centre = hero.transform.position;
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2109/VAZ2109 Parked.prefab"), centre, Quaternion.Euler(0, -12, 0));
            var residents = new BoxingOpponent.ResidentFight();
            var friend = Resources.Load<GameObject>("GopnikFriend");
            BoxingOpponent Place(float x, float z)
            {
                var npc = Object.Instantiate(friend).GetComponent<BoxingOpponent>();
                npc.BindResident(driver, residents);
                npc.Fighter.SetWalking(true, centre + new Vector3(x, 0, z));
                return npc;
            }
            var front = Place(-.69f, 2.87f);
            var side = Place(1.13f, -.60f);
            try
            {
                var panels = car.GetComponent<VehicleInteractions>();
                car.GetComponent<Rigidbody>().isKinematic = false;
                panels.RestoreParkedPanels(3);
                panels.StartSwing(0);
                panels.StartSwing(1);
                Assert.IsTrue(System.Array.Exists(car.GetComponentsInChildren<Collider>(), panels.IsSwingingDoor));
                opponent.BindResident(driver, residents);
                fighter.SetWalking(true, centre + new Vector3(.33f, 0, 2.38f));
                hero.SetWalking(true, centre + new Vector3(-2.3f, 0, 4.92f));
                Physics.SyncTransforms();
                residents.Alert(opponent);
                var trio = new[] { front, opponent, side };
                for (int i = 0; i < 180; i++)
                {
                    residents.Advance(driver, Dt);
                    foreach (var npc in trio)
                    {
                        npc.Advance(Dt);
                        npc.Fighter.animator.Update(Dt);
                        npc.Fighter.AdvancePose(Dt);
                    }
                }
                foreach (var npc in trio)
                {
                    Assert.True(npc.Retaliating);
                    Assert.Less(Vector3.Distance(npc.transform.position, hero.transform.position), 2.2f,
                        $"Still at {npc.transform.position - centre} relative to the car");
                }
            }
            finally
            {
                Object.DestroyImmediate(front.gameObject);
                Object.DestroyImmediate(side.gameObject);
                Object.DestroyImmediate(car);
            }
        }

        [TestCase(0f)]
        [TestCase(90f)]
        public void HitTurnsResidentToAttackerBeforeStaggerEnds(float yaw)
        {
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * .82f);
            fighter.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Physics.SyncTransforms();
            hero.Strike();
            for (int i = 0; i < 30 && fighter.HitsTaken == 0; i++) Frame();
            Assert.AreEqual(1, fighter.HitsTaken);
            Assert.IsTrue(fighter.Staggered);
            Assert.Greater(Vector3.Dot(fighter.transform.forward, Vector3.back), .999f);
            Frame();
            Assert.Greater(Vector3.Dot(fighter.transform.forward, Vector3.back), .999f);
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
            Assert.That(fighter.HitsTaken, Is.EqualTo(kick ? 2 : 1), "A single opening strike must land on the downloaded rig.");
            Assert.IsTrue(opponent.Retaliating);
            Assert.That(hero.HitsTaken, Is.GreaterThanOrEqualTo(1), "Resident must retaliate using the shared combat animations.");
        }

        [TestCase(false, 30)]
        [TestCase(true, 60)]
        [TestCase(false, 120)]
        public void AirStrikeRelaxesAfterGuard(bool kick, int fps)
        {
            resident.SetActive(false);
            hero.Opponent = null;
            hero.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            float dt = 1f / fps;
            var left = hero.animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var right = hero.animator.GetBoneTransform(HumanBodyBones.RightHand);
            void Tick()
            {
                hero.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                hero.animator.Update(dt);
                hero.AdvancePose(dt);
            }
            hero.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            for (int i = 0; i < fps * 2 && hero.Attacking; i++) Tick();
            Assert.IsFalse(hero.Attacking);
            for (int i = 0; i < fps * 2 - 2; i++) Tick();
            Assert.IsTrue(hero.InGuard, "Keep the two-second follow-up window");
            for (int i = 0; i < fps; i++)
            {
                var l = left.position;
                var r = right.position;
                Tick();
                Assert.Less(Vector3.Distance(l, left.position), 3f * dt, "Left hand snapped");
                Assert.Less(Vector3.Distance(r, right.position), 3f * dt, "Right hand snapped");
                if (i == fps / 3)
                {
                    Assert.IsFalse(hero.InGuard);
                    Assert.Greater(Mathf.Min(left.position.y, right.position.y) - hero.transform.position.y, 1.03f);
                }
            }
            Assert.Less(Mathf.Max(left.position.y, right.position.y) - hero.transform.position.y, 1f);
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void LastHitRetractsBeforeHandsSettleAtSides(bool kick, bool fromGuard)
        {
            hero.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            hero.animator.applyRootMotion = false;
            hero.animator.Rebind();
            hero.animator.Update(0f);
            opponent.BlockPercent = 0;
            fighter.boxingKnockdownHits = 1;
            hero.SetWalking(true, fighter.transform.position - Vector3.forward * .79f);
            Physics.SyncTransforms();
            if (fromGuard)
            {
                hero.HoldBlock(true);
                for (int i = 0; i < 9; i++) Frame();
                hero.HoldBlock(false);
                for (int i = 0; i < 8; i++) Frame();
            }
            hero.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            hero.Strike();
            for (int i = 0; i < 24 && !fighter.IsFallen; i++) Frame();
            Assert.IsTrue(fighter.IsFallen);
            var hand = hero.animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var other = hero.animator.GetBoneTransform(HumanBodyBones.RightHand);
            var foot = hero.animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            float Height(Transform bone) => bone.position.y - hero.transform.position.y;
            for (int i = 1; i <= 42; i++)
            {
                var previous = hand.position;
                var previousOther = other.position;
                hero.MoveWithStick(Vector2.zero, Quaternion.identity, Dt);
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
                Assert.IsFalse(hero.InGuard || hero.Attacking || hero.FacingOpponent);
                Assert.IsNull(hero.ContactBone);
                Assert.Less(Vector3.Distance(previous, hand.position), .26f, "Hand jumped at frame " + i);
                Assert.Less(Vector3.Distance(previousOther, other.position), .26f, "Other hand jumped at frame " + i);
                if (i == 7) Assert.Greater(Height(hand), 1.05f, "Hands dropped straight from impact to idle");
                if (i == 15) Assert.Greater(Mathf.Min(Height(hand), Height(other)), 1.12f, "Guard dropped before recovery");
            }
            Assert.Less(Height(hand), 1f);
            Assert.Less(Height(other), 1f);
            Assert.Less(Height(foot), .22f);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NewActionDuringVictoryStartsFromVisiblePose(bool block)
        {
            opponent.BlockPercent = 0;
            fighter.boxingKnockdownHits = 1;
            hero.SetWalking(true, fighter.transform.position - Vector3.forward * .79f);
            Physics.SyncTransforms();
            hero.Strike();
            for (int i = 0; i < 24 && !fighter.IsFallen; i++) Frame();
            Assert.IsTrue(fighter.IsFallen);
            for (int i = 0; i < 8; i++)
            {
                hero.animator.Update(Dt);
                hero.AdvancePose(Dt);
            }
            var hand = hero.animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var previous = hand.position;
            if (block) hero.HoldBlock(true, timed: true);
            else hero.Strike();
            hero.animator.Update(Dt);
            hero.AdvancePose(Dt);
            Assert.IsTrue(block ? hero.Blocking : hero.Attacking);
            Assert.Less(Vector3.Distance(previous, hand.position), .16f, "New input snapped the arm to idle");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void KnockoutKeepsGuardOnlyForAnotherActiveRival(bool anotherFighter)
        {
            var other = BoxingOpponent.Spawn(driver);
            try
            {
                other.Retaliating = anotherFighter;
                opponent.BlockPercent = 0;
                opponent.Retaliating = true;
                fighter.boxingKnockdownHits = 1;
                hero.SetWalking(true, fighter.transform.position - Vector3.forward * .79f);
                hero.Opponent = opponent;
                Physics.SyncTransforms();
                hero.Strike();
                hero.Strike();
                for (int i = 0; i < 20 && !fighter.IsFallen; i++) Frame();
                Assert.IsTrue(fighter.IsFallen);
                Assert.AreEqual(anotherFighter, hero.InGuard);
                Assert.AreEqual(anotherFighter, hero.FacingOpponent);
                if (anotherFighter) Assert.AreSame(other, hero.Opponent);
                else
                {
                    Assert.IsFalse(hero.Attacking);
                    for (int i = 0; i < 20; i++)
                    {
                        hero.animator.Update(Dt);
                        hero.AdvancePose(Dt);
                        Assert.IsFalse(hero.InGuard);
                        Assert.IsNull(hero.ContactBone);
                    }
                }
            }
            finally { if (other) Object.DestroyImmediate(other.gameObject); }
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

        [TestCase(30, false)]
        [TestCase(60, true)]
        [TestCase(120, false)]
        public void SprintBlendsGuardIntoRun(int fps, bool blocking)
        {
            float dt = 1f / fps;
            hero.walkSpeed = 1.1f;
            hero.runSpeed = 5f;
            hero.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            hero.animator.applyRootMotion = false;
            opponent.Retaliating = true;
            hero.HoldBlock(true);
            for (int i = 0; i < fps / 2; i++)
            {
                if (!blocking && i == fps / 4) hero.HoldBlock(false);
                hero.animator.Update(dt);
                hero.AdvancePose(dt);
            }
            var left = hero.animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var right = hero.animator.GetBoneTransform(HumanBodyBones.RightHand);
            var foot = hero.animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Vector3 Local(Transform bone) => hero.transform.InverseTransformPoint(bone.position);
            var start = hero.transform.position;
            for (int i = 0; i < fps / 2; i++)
            {
                var l = Local(left);
                var r = Local(right);
                hero.MoveKeyboard(Vector2.down, Quaternion.identity, dt, true, false, false);
                Assert.IsTrue(hero.IsRunning && !hero.InGuard && !hero.Blocking);
                Assert.Less(hero.transform.position.z, start.z);
                hero.animator.Update(dt);
                var runningArm = Local(left);
                var runningFoot = Local(foot);
                hero.AdvancePose(dt);
                Assert.IsNull(hero.ContactBone);
                if (i == 0)
                {
                    Assert.Less(Vector3.Distance(l, Local(left)), .04f, "Left hand snapped on Shift");
                    Assert.Less(Vector3.Distance(r, Local(right)), .04f, "Right hand snapped on Shift");
                }
                if (i == fps / 10) Assert.Greater(Vector3.Distance(runningArm, Local(left)), .12f);
                if (i >= fps / 4) Assert.Less(Vector3.Distance(runningFoot, Local(foot)), .001f);
                if (i == fps / 2 - 1) Assert.Less(Vector3.Distance(runningArm, Local(left)), .001f);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SprintTurnsAwayFromRivalAndWalkingRestoresFacing(bool keyboard)
        {
            opponent.Retaliating = true;
            hero.runSpeed = 5f;
            hero.HoldBlock(true);
            var start = hero.transform.position;
            for (int i = 0; i < 45; i++)
            {
                if (keyboard) hero.MoveKeyboard(Vector2.down, Quaternion.identity, Dt, true, false, false);
                else hero.MoveWithStick(Vector2.down, Quaternion.identity, Dt, true);
                Frame();
            }
            Assert.IsTrue(hero.IsRunning);
            Assert.IsFalse(hero.Blocking);
            Assert.That(hero.transform.forward.z, Is.LessThan(-.99f));
            Assert.That(hero.transform.position.z, Is.LessThan(start.z - 3f));
            Assert.That(BoxingOpponent.Nearest(driver), Is.SameAs(opponent));
            hero.MoveWithStick(Vector2.down, Quaternion.identity, Dt, false);
            Frame();
            Assert.That(hero.transform.forward.z, Is.GreaterThan(.99f));
        }

        [TestCase(true, 27)]
        [TestCase(false, 12)]
        public void HeadKickSpraysExtraDropsAlongStrike(bool kick, int count)
        {
            opponent.BloodPercent = kick ? 0 : 100;
            hero.SetWalking(true, fighter.transform.position - Vector3.forward * .79f);
            Physics.SyncTransforms();
            hero.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            for (int i = 0; i < 45 && fighter.HitsTaken == 0; i++) Frame();
            Assert.That(fighter.HitsTaken, Is.EqualTo(kick ? 2 : 1));
            var blood = opponent.Blood;
            Assert.IsNotNull(blood);
            Assert.That(blood.Airborne, Is.EqualTo(count));
            if (!kick) return;
            blood.Advance(.01f);
            var mesh = blood.GetComponent<MeshFilter>().sharedMesh;
            var start = mesh.bounds.center;
            blood.Advance(.15f);
            var travel = mesh.bounds.center - start;
            Assert.That(Vector3.Dot(travel, hero.transform.forward), Is.GreaterThan(.15f));
            Assert.That(Mathf.Abs(Vector3.Dot(travel, hero.transform.right)), Is.LessThan(.12f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FightCameraFramesBothFromOpenSideAndRestoresZoom(bool blockNearSide)
        {
            bool savedCamera = FightSettings.AutoCamera;
            var cameraObject = new GameObject("Fight view");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                wall.transform.position = hero.transform.position + new Vector3(-3, 5, 2.8f);
                wall.transform.localScale = new Vector3(.2f, 12, 1.6f);
                wall.SetActive(blockNearSide);
                Physics.SyncTransforms();
                var view = cameraObject.AddComponent<Camera>();
                var follow = cameraObject.AddComponent<TopDownCamera>();
                follow.target = hero.transform;
                typeof(TopDownCamera).GetMethod("Start", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(follow, null);
                void Step(int frames)
                {
                    for (int i = 0; i < frames; i++) follow.FollowStep(Dt);
                }
                float Height() => view.transform.position.y - hero.transform.position.y;
                Step(10);
                Assert.That(Height(), Is.EqualTo(20f).Within(.01f));
                FightSettings.AutoCamera = false;
                var initial = view.transform.position;
                opponent.Retaliating = true;
                Step(90);
                Assert.That(Vector3.Distance(initial, view.transform.position), Is.LessThan(.01f));
                FightSettings.AutoCamera = true;
                Step(1);
                Assert.That(Height(), Is.InRange(18.01f, 19.99f));
                Step(120);
                Assert.That(Height(), Is.EqualTo(18f).Within(.02f));
                var heading = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
                Assert.That(heading.x * (blockNearSide ? -1f : 1f), Is.GreaterThan(.99f));
                var a = view.WorldToViewportPoint(hero.transform.position + Vector3.up);
                var b = view.WorldToViewportPoint(fighter.transform.position + Vector3.up);
                Assert.That(a.y, Is.EqualTo(b.y).Within(.01f));
                Assert.That(a.x + b.x, Is.EqualTo(1f).Within(.01f));
                float yaw = view.transform.eulerAngles.y;
                follow.ApplyMouseLook(new Vector2(10, 0), 1f, true);
                Step(30);
                Assert.That(Mathf.DeltaAngle(yaw, view.transform.eulerAngles.y), Is.EqualTo(30f).Within(.01f));
                Assert.That(Height(), Is.EqualTo(16.2f).Within(.05f));
                FightSettings.AutoCamera = false;
                Step(90);
                Assert.That(Height(), Is.EqualTo(20f).Within(.01f));
                follow.ApplyMouseLook(Vector2.zero, 2f);
                Step(90);
                float customHeight = Height();
                FightSettings.AutoCamera = true;
                Step(90);
                Assert.That(Height(), Is.EqualTo(customHeight * .9f).Within(.02f));
                opponent.Retaliating = false;
                Step(90);
                Assert.That(Height(), Is.EqualTo(customHeight).Within(.01f));
            }
            finally
            {
                FightSettings.AutoCamera = savedCamera;
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(wall);
            }
        }

        [TestCase(.10f)]
        [TestCase(.21f)]
        public void ShortAdvanceFinishesBothFootfallsInGuard(float gap)
        {
            fighter.SetWalking(true, hero.transform.position + Vector3.forward * (.655f + gap));
            fighter.HoldBlock(true);
            for (int i = 0; i < 12; i++) Frame();
            fighter.HoldBlock(false);
            opponent.Retaliating = true;
            var start = fighter.transform.position;
            var lead = fighter.animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            var rear = fighter.animator.GetBoneTransform(HumanBodyBones.RightFoot);
            float initialSpread = rear.position.z - lead.position.z;
            float maxSpread = 0f;
            int movingFrames = 0;
            for (int i = 0; i < 16 && !fighter.Attacking; i++)
            {
                float before = fighter.transform.position.z;
                Frame();
                float step = before - fighter.transform.position.z;
                if (step > .0001f) movingFrames++;
                Assert.That(step, Is.InRange(-.001f, .04f));
                Assert.IsTrue(fighter.InGuard);
                Assert.IsFalse(fighter.IsRunning);
                maxSpread = Mathf.Max(maxSpread, rear.position.z - lead.position.z - initialSpread);
            }
            Assert.That(movingFrames, Is.GreaterThanOrEqualTo(6));
            Assert.That(start.z - fighter.transform.position.z, Is.EqualTo(gap).Within(.005f));
            Assert.That(maxSpread, Is.InRange(gap * .4f, gap + .08f));
            Assert.That(rear.position.z - lead.position.z, Is.EqualTo(initialSpread).Within(.08f));
            Assert.IsTrue(fighter.Attacking);
        }

        [Test]
        public void AngryGopnikKeepsPaceBeyondSevenMetresAndAttacksWhenHeroStops()
        {
            opponent.Retaliating = true;
            hero.SetWalking(true, fighter.transform.position - Vector3.forward * 9f);
            Physics.SyncTransforms();
            var start = fighter.transform.position;
            for (int i = 0; i < 90; i++)
            {
                hero.MoveKeyboard(Vector2.down, Quaternion.identity, Dt, true, false, false);
                Frame();
            }
            Assert.IsTrue(opponent.Retaliating);
            Assert.IsTrue(fighter.IsRunning);
            Assert.That(start.z - fighter.transform.position.z, Is.GreaterThan(13f));
            Assert.That(fighter.transform.position.z - hero.transform.position.z, Is.InRange(7f, 10f));
            hero.MoveKeyboard(Vector2.zero, Quaternion.identity, Dt, false, false, false);
            for (int i = 0; i < 120 && !fighter.Attacking; i++) Frame();
            Assert.IsTrue(fighter.Attacking);
            Assert.That(Vector3.Distance(hero.transform.position, fighter.transform.position), Is.LessThan(1.4f));
        }

        [Test]
        public void StickStrikesRememberCameraRelativeAimUntilEachSwingStarts()
        {
            var original = Camera.main;
            if (original) original.enabled = false;
            var view = new GameObject("Stick camera").AddComponent<Camera>();
            try
            {
                view.tag = "MainCamera";
                view.transform.rotation = Quaternion.Euler(60f, 90f, 0f);
                hero.PlayerKickPercent = 0;
                hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true, Move = Vector2.up });
                hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true, Move = Vector2.down });
                view.transform.rotation = Quaternion.identity;
                for (int i = 0; i < 6; i++) Frame();
                Assert.Greater(hero.transform.forward.x, .99f);
                for (int i = 0; i < 18; i++) Frame();
                Assert.Less(hero.transform.forward.x, -.99f);
                Assert.IsFalse(opponent.Retaliating);
            }
            finally
            {
                Object.DestroyImmediate(view.gameObject);
                if (original) original.enabled = true;
            }
        }

        [TestCase(0, 1.55f)]
        [TestCase(100, 1.55f)]
        [TestCase(0, .9f)]
        [TestCase(100, .9f)]
        public void StickStrikeCorrectsNearMissAndLandsBeforeResidentRetaliates(int kickPercent, float distance)
        {
            var camera = Camera.main ? Camera.main.transform.rotation : Quaternion.identity;
            var right = Quaternion.Euler(0, camera.eulerAngles.y, 0) * Vector3.right;
            fighter.SetWalking(true, hero.transform.position + right * distance);
            fighter.transform.rotation = Quaternion.LookRotation(-right);
            hero.transform.rotation = Quaternion.LookRotation(-right);
            hero.PlayerKickPercent = kickPercent;
            Physics.SyncTransforms();
            var stick = new Vector2(.85f, .5f);
            hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true, Move = stick });
            Assert.AreSame(opponent, hero.ApproachTarget);
            Assert.IsFalse(hero.FacingOpponent);
            for (int i = 0; i < 30 && !hero.ContactBone; i++)
            {
                hero.MoveWithStick(stick, camera, Dt);
                Frame();
            }
            Assert.AreEqual(kickPercent == 100 ? 2 : 1, fighter.HitsTaken);
            Assert.IsTrue(hero.FacingOpponent);
        }

        [Test]
        public void StickStrikeSwitchesOnlyBetweenActiveRivalsEvenWhenAimingBetweenThem()
        {
            var side = BoxingOpponent.Spawn(driver);
            try
            {
                var yaw = Camera.main ? Camera.main.transform.eulerAngles.y : 0f;
                var basis = Quaternion.Euler(0, yaw, 0);
                fighter.SetWalking(true, hero.transform.position + basis * Vector3.forward);
                side.Fighter.SetWalking(true, hero.transform.position + basis * Vector3.right);
                Physics.SyncTransforms();
                opponent.Retaliating = true;
                hero.Opponent = opponent;
                hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true, Move = Vector2.right });
                Assert.AreSame(opponent, hero.ApproachTarget);
                side.Retaliating = true;
                hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true, Move = new Vector2(.8f, -.6f) });
                Assert.AreSame(side, hero.Opponent);
                Assert.AreSame(side, hero.ApproachTarget);
                hero.AdvancePunch(Dt);
                Assert.Greater(Vector3.Dot(hero.transform.forward, basis * Vector3.right), .99f);
            }
            finally { Object.DestroyImmediate(side.gameObject); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CityClicksRedirectSuccessivePunchesUntilFightStarts(bool bystander)
        {
            var originalCamera = Camera.main;
            if (originalCamera) originalCamera.enabled = false;
            var view = new GameObject("Aim camera").AddComponent<Camera>();
            try
            {
                view.tag = "MainCamera";
                view.pixelRect = new Rect(0, 0, 1280, 720);
                view.transform.rotation = Quaternion.Euler(60f, 35f, 0f);
                var pivot = hero.transform.position + Vector3.up;
                view.transform.position = pivot - view.transform.forward * 15f;
                Vector2 Pixel(Vector3 axis) => view.WorldToScreenPoint(pivot + axis * 2f);
                if (!bystander) hero.Opponent = null;
                hero.PlayerKickPercent = 0;
                var click = new GamepadControls.Frame { AttackPressed = true };
                hero.HandleBoxingInput(click, pointer: Pixel(Vector3.right));
                for (int i = 0; i < 6; i++) Frame();
                Assert.That(hero.transform.forward.x, Is.GreaterThan(.99f));
                hero.HandleBoxingInput(click, pointer: Pixel(Vector3.left));
                hero.HandleBoxingInput(default, pointer: Pixel(Vector3.back));
                Assert.That(hero.transform.forward.x, Is.GreaterThan(.99f));
                for (int i = 0; i < 18; i++) Frame();
                Assert.IsTrue(hero.InGuard);
                Assert.That(hero.transform.forward.x, Is.LessThan(-.99f));
                hero.Opponent = opponent;
                opponent.Retaliating = true;
                hero.HandleBoxingInput(click, pointer: Pixel(Vector3.back));
                for (int i = 0; i < 8; i++) Frame();
                Assert.That(hero.transform.forward.z, Is.GreaterThan(.99f));
            }
            finally
            {
                Object.DestroyImmediate(view.gameObject);
                if (originalCamera) originalCamera.enabled = true;
            }
        }

        [TestCase(false, 30)]
        [TestCase(true, 60)]
        [TestCase(false, 120)]
        public void CityClickStepsToGrandmaInsteadOfCloserBystander(bool kick, int fps)
        {
            var grandma = BoxingOpponent.Spawn(driver);
            var originalCamera = Camera.main;
            if (originalCamera) originalCamera.enabled = false;
            var view = new GameObject("Aim camera").AddComponent<Camera>();
            try
            {
                var target = grandma.GetComponent<WalkingPlayer>();
                var start = hero.transform.position;
                target.SetWalking(true, start + Vector3.right * 1.65f);
                grandma.transform.rotation = Quaternion.LookRotation(Vector3.left);
                fighter.SetWalking(true, start + Vector3.forward * 1.05f);
                hero.controller.minMoveDistance = .001f;
                hero.PlayerKickPercent = kick ? 100 : 0;
                view.tag = "MainCamera";
                view.pixelRect = new Rect(0, 0, 1280, 720);
                view.transform.rotation = Quaternion.Euler(58f, 35f, 0f);
                var pivot = start + Vector3.up;
                view.transform.position = pivot - view.transform.forward * 15f;
                Physics.SyncTransforms();
                Assert.AreSame(opponent, BoxingOpponent.Nearest(driver));
                var aim = Quaternion.Euler(0, 18f, 0) * Vector3.right;
                hero.HandleBoxingInput(new GamepadControls.Frame { AttackPressed = true },
                    pointer: view.WorldToScreenPoint(pivot + aim * 1.65f));
                float dt = 1f / fps;
                for (int i = 0; i < fps && !hero.ContactBone; i++)
                {
                    hero.Opponent = BoxingOpponent.Nearest(driver);
                    opponent.Advance(dt);
                    grandma.Advance(dt);
                    hero.animator.Update(dt);
                    hero.AdvancePose(dt);
                    opponent.React();
                    grandma.React();
                    if (i == 0) Assert.Less(Vector3.Distance(start, hero.transform.position), .04f);
                }
                Assert.That(Vector3.Distance(hero.transform.position, target.transform.position), Is.EqualTo(.84f).Within(.02f));
                Assert.AreEqual(kick ? 2 : 1, target.HitsTaken);
                Assert.AreEqual(0, fighter.HitsTaken);
                Assert.AreSame(grandma, hero.Opponent);
            }
            finally
            {
                Object.DestroyImmediate(view.gameObject);
                if (originalCamera) originalCamera.enabled = true;
                Object.DestroyImmediate(grandma.gameObject);
            }
        }

        [Test]
        public void GameKeepsRivalWhenAnotherCharacterIsCloser()
        {
            var passerby = BoxingOpponent.Spawn(driver);
            try
            {
                passerby.GetComponent<WalkingPlayer>().SetWalking(true, hero.transform.position - Vector3.right);
                opponent.Retaliating = true;
                Assert.That(BoxingOpponent.Nearest(driver), Is.SameAs(opponent));
                hero.Opponent = opponent;
                hero.HoldBlock(true);
                var start = hero.transform.position;
                hero.MoveKeyboard(Vector2.up, Quaternion.Euler(0, 90, 0), Dt, false, false, false);
                Frame();
                Assert.That(hero.transform.position.x, Is.GreaterThan(start.x));
                var direction = Vector3.ProjectOnPlane(fighter.transform.position - hero.transform.position, Vector3.up);
                Assert.That(Vector3.Dot(hero.transform.forward, direction.normalized), Is.GreaterThan(.999f));
                passerby.Retaliating = true;
                Assert.That(BoxingOpponent.Nearest(driver), Is.SameAs(opponent));
                opponent.enabled = false;
                Assert.That(hero.FacingOpponent, Is.False);
                Assert.That(BoxingOpponent.Nearest(driver), Is.SameAs(passerby));
            }
            finally { if (passerby) Object.DestroyImmediate(passerby.gameObject); }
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
