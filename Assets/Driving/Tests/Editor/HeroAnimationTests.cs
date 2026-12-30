using System.Linq;
using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;
using UnityEditor;
namespace Driving.Tests
{
    public class HeroAnimationTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void DeepSnowLeansForwardAndLiftsOnlyTheSwingLeg(bool run)
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            const float dt = 1f / 60f;
            var root = new GameObject("Walker");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var snow = new GameObject("Snow").AddComponent<DeformableSnow>();
            try
            {
                ground.transform.position = Vector3.down * .5f;
                ground.transform.localScale = new Vector3(30, 1, 30);
                snow.Initialize();
                var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"), root.transform);
                hero.transform.localScale = Vector3.one * 1.8f;
                var rig = hero.GetComponent<Animator>();
                rig.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                rig.applyRootMotion = false;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                rig.Rebind();
                rig.Update(0);
                var walker = root.AddComponent<WalkingPlayer>();
                root.AddComponent<SnowFootprints>().StreetSnow = snow;
                walker.animator = rig;
                walker.walkSpeed = 1.5f;
                walker.runSpeed = 5f;
                var capsule = root.GetComponent<CharacterController>();
                capsule.height = 1.8f;
                capsule.radius = .29f;
                capsule.center = Vector3.up * .9f;
                capsule.skinWidth = .025f;
                walker.SetWalking(true, Vector3.up * .025f);
                Physics.SyncTransforms();

                var spine = rig.GetBoneTransform(HumanBodyBones.Spine);
                var head = rig.GetBoneTransform(HumanBodyBones.Head);
                var left = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
                var right = rig.GetBoneTransform(HumanBodyBones.RightFoot);
                var leftHand = rig.GetBoneTransform(HumanBodyBones.LeftHand);
                var rightHand = rig.GetBoneTransform(HumanBodyBones.RightHand);
                float leftLift = 0f, rightLift = 0f;
                for (int frame = 0; frame < 160; frame++)
                {
                    if (frame == 0) snow.SetSnowHeight(.48f);
                    if (frame == 30) snow.SetSnowHeight(.85f);
                    // A brief compacted patch underfoot should not straighten the torso.
                    if (frame == 68) snow.SetSnowHeight(.48f);
                    if (frame == 71) snow.SetSnowHeight(.85f);
                    if (frame == 84) snow.SetSnowHeight(.96f);
                    if (frame == 120) snow.SetSnowHeight(.3f);
                    walker.MoveWithStick(Vector2.up, Quaternion.identity, dt, run);
                    rig.Update(dt);
                    var back = spine.rotation;
                    float leftY = leftHand.position.y, rightY = rightHand.position.y;
                    float z = head.position.z;
                    var a = left.position;
                    var b = right.position;
                    walker.AdvancePose(dt);
                    float lean = Quaternion.Angle(back, spine.rotation);
                    if (frame < 30 || frame >= 142) Assert.Less(lean, .1f);
                    if (frame == 34 || frame == 131) Assert.That(lean, Is.InRange(1f, 8.5f));
                    if (frame == 29 || frame >= 146)
                    {
                        Assert.AreEqual(leftY, leftHand.position.y, .001f);
                        Assert.AreEqual(rightY, rightHand.position.y, .001f);
                    }
                    if (frame < 48 || frame >= 120) continue;
                    Assert.AreEqual(10f, lean, .05f, "Torso pitch must not follow the swing leg");
                    Assert.Greater(leftHand.position.y, snow.SnowHeight + .05f, $"Left wrist, frame {frame}");
                    Assert.Greater(rightHand.position.y, snow.SnowHeight + .05f, $"Right wrist, frame {frame}");
                    Assert.Greater(head.position.z, z);
                    Assert.Less(Vector3.Distance(a.y < b.y ? a : b, a.y < b.y ? left.position : right.position), .001f);
                    leftLift = Mathf.Max(leftLift, left.position.y - a.y);
                    rightLift = Mathf.Max(rightLift, right.position.y - b.y);
                }
                Assert.Greater(leftLift, .03f);
                Assert.Greater(rightLift, .03f);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(ground);
                Object.DestroyImmediate(snow.gameObject);
            }
        }

        [TestCase(1.1f, 60, 40, false, .18f, .22f)]
        [TestCase(1.5f, 30, 20, false, .25f, .29f)]
        [TestCase(1.5f, 120, 80, false, .25f, .29f)]
        [TestCase(1.5f, 60, 3, false, .02f, .08f)]
        [TestCase(1.5f, 30, 45, true, 1.05f, 1.15f)]
        [TestCase(1.1f, 60, 90, true, 1.05f, 1.15f)]
        [TestCase(1.5f, 120, 180, true, 1.05f, 1.15f)]
        public void ReleaseFinishesStrideAndSlowsAnimation(float speed, int fps, int frames,
            bool run, float minDistance, float maxDistance)
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            float dt = 1f / fps;
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                ground.transform.position = new Vector3(0f, 99.5f, 0f);
                ground.transform.localScale = new Vector3(30f, 1f, 30f);
                var rig = hero.GetComponent<Animator>();
                rig.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                rig.applyRootMotion = false;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                rig.Rebind();
                rig.Update(0);
                var walker = hero.AddComponent<WalkingPlayer>();
                walker.animator = rig;
                walker.walkSpeed = speed;
                walker.runSpeed = 5f;
                walker.controller = walker.GetComponent<CharacterController>();
                walker.controller.center = Vector3.up;
                walker.SetWalking(true, Vector3.up * 100.04f);
                Physics.SyncTransforms();
                for (int i = 0; i < frames; i++)
                {
                    walker.MoveWithStick(Vector2.up, Quaternion.identity, dt, run);
                    rig.Update(dt);
                }
                float releaseZ = hero.transform.position.z;
                var ankle = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
                var lastStride = ankle.position;
                walker.MoveWithStick(Vector2.zero, Quaternion.identity, 0f, false);
                rig.Update(0f);
                Assert.Less(Vector3.Distance(lastStride, ankle.position), .001f, "Release snapped the foot");
                float previous = run ? walker.runSpeed : speed;
                for (int i = 0; i < fps / 2; i++)
                {
                    walker.MoveWithStick(Vector2.zero, Quaternion.Euler(0, 90, 0), dt, false);
                    rig.Update(dt);
                    walker.AdvancePose(dt);
                    float current = walker.GroundVelocity.z;
                    Assert.That(current, Is.InRange(-.001f, previous + .001f));
                    if (i == 0) Assert.Greater(current, previous * .5f);
                    Assert.AreEqual(current / (run ? walker.runSpeed : speed), walker.MovementAmount, .01f);
                    previous = current;
                }
                Assert.That(hero.transform.position.z - releaseZ, Is.InRange(minDistance, maxDistance));
                Assert.AreEqual(0f, hero.transform.position.x, .001f);
                Assert.IsTrue(rig.GetCurrentAnimatorStateInfo(0).IsName("Idle") && !rig.IsInTransition(0));
            }
            finally
            {
                Object.DestroyImmediate(hero);
                Object.DestroyImmediate(ground);
            }
        }

        [TestCase(20)]
        [TestCase(40)]
        [TestCase(60)]
        [TestCase(90)]
        [TestCase(110)]
        [TestCase(130)]
        [TestCase(90, true)]
        [TestCase(90, false, true)]
        [TestCase(98, false, true)]
        [TestCase(106, false, true)]
        [TestCase(114, false, true)]
        [TestCase(98, true, true)]
        [TestCase(98, false, true, true)]
        public void StopPlantsOneFootAndSettlesWithoutSnapping(int releaseFrame, bool restart = false, bool run = false, bool strike = false)
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            const float dt = 1f / 60f;
            var root = new GameObject("Stopping walker");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                ground.transform.position = new Vector3(0f, 99.5f, 0f);
                ground.transform.localScale = new Vector3(30f, 1f, 30f);
                var walker = root.AddComponent<WalkingPlayer>();
                walker.walkSpeed = 1.5f;
                walker.runSpeed = 5f;
                walker.controller = root.GetComponent<CharacterController>();
                walker.controller.center = Vector3.up * .9f;
                walker.controller.height = 1.8f;
                walker.controller.minMoveDistance = 0f;
                walker.controller.skinWidth = .025f;
                walker.visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"), root.transform).transform;
                walker.visual.localScale = Vector3.one * 1.8f;
                var rig = walker.animator = walker.visual.GetComponent<Animator>();
                rig.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                rig.applyRootMotion = false;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                rig.Rebind();
                rig.Update(0f);
                walker.SetWalking(true, Vector3.up * 100.04f);
                Physics.SyncTransforms();
                void Frame(Vector2 input)
                {
                    walker.MoveWithStick(input, Quaternion.identity, dt, run && input != Vector2.zero);
                    rig.Update(dt);
                    walker.AdvancePose(dt);
                }
                for (int i = 0; i < releaseFrame; i++) Frame(Vector2.up);
                var left = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
                var right = rig.GetBoneTransform(HumanBodyBones.RightFoot);
                var hips = rig.GetBoneTransform(HumanBodyBones.Hips);
                var startL = left.position;
                var startR = right.position;
                float driftL = 0f, driftR = 0f, maxLateStep = 0f;
                for (int i = 0; i < 48; i++)
                {
                    var l = left.position;
                    var r = right.position;
                    float previousHipY = hips.position.y;
                    if (strike && i == 6)
                    {
                        float z = root.transform.position.z;
                        walker.Strike();
                        Frame(Vector2.zero);
                        Assert.IsTrue(walker.Attacking);
                        Assert.AreEqual(z, root.transform.position.z, .001f);
                        return;
                    }
                    if (restart && i == 6)
                    {
                        Frame(run ? Vector2.right : Vector2.up);
                        Assert.Greater(run ? walker.GroundVelocity.x : walker.GroundVelocity.z, 1f);
                        Assert.Less(Vector3.Distance(l, left.position), .09f, "Left foot snapped on restart");
                        Assert.Less(Vector3.Distance(r, right.position), .09f, "Right foot snapped on restart");
                        return;
                    }
                    Frame(Vector2.zero);
                    if (run) Assert.Less(Mathf.Abs(hips.position.y - previousHipY), .04f, "Pelvis snapped during landing");
                    // At speed the first foot may be airborne. Check the next plant.
                    if (run && i == 15)
                    {
                        startL = left.position;
                        startR = right.position;
                    }
                    if (run ? i >= 15 && i < 22 : i < 8)
                    {
                        driftL = Mathf.Max(driftL, Mathf.Abs(left.position.z - startL.z));
                        driftR = Mathf.Max(driftR, Mathf.Abs(right.position.z - startR.z));
                    }
                    if (i >= (run ? 27 : 20))
                        maxLateStep = Mathf.Max(maxLateStep, Mathf.Max(Vector3.Distance(l, left.position), Vector3.Distance(r, right.position)));
                }
                Assert.Less(Mathf.Min(driftL, driftR), .025f, "Both feet slid during braking");
                Assert.Less(maxLateStep, .045f, "Foot snapped into idle after movement stopped");
                Assert.IsTrue(rig.GetCurrentAnimatorStateInfo(0).IsName("Idle"));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(ground);
            }
        }

        [Test]
        public void WeightShiftIdleLoopsInPlaceAndTransitionsToWalking()
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(folder + "Hero.controller");
            var idle = controller.layers[0].stateMachine.states.Single(s => s.state.name == "Idle").state;
            var clip = idle.motion as AnimationClip;
            Assert.That(AssetDatabase.GetAssetPath(clip), Is.EqualTo(folder + "Weight Shift.fbx"));
            Assert.That(clip.humanMotion && clip.isLooping, Is.True);
            Assert.That(idle.speed, Is.EqualTo(1f));
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            try
            {
                var rig = hero.GetComponent<Animator>();
                rig.runtimeAnimatorController = controller;
                rig.applyRootMotion = false;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                rig.Rebind();
                rig.Update(0f);
                var start = hero.transform.position;
                var hand = rig.GetBoneTransform(HumanBodyBones.LeftHand);
                var initialHand = hand.position;
                float maxMotion = 0f;
                for (int i = 0; i < 120; i++)
                {
                    rig.Update(clip.length / 60f);
                    maxMotion = Mathf.Max(maxMotion, Vector3.Distance(initialHand, hand.position));
                }
                Assert.That(rig.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True);
                Assert.That(rig.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.GreaterThan(1.9f));
                Assert.That(maxMotion, Is.GreaterThan(.005f), "Idle must animate the hero.");
                Assert.That(Vector3.Distance(start, hero.transform.position), Is.LessThan(.001f));
                rig.SetFloat("Speed", 1f);
                for (int i = 0; i < 30; i++) rig.Update(1f / 60f);
                Assert.That(rig.GetCurrentAnimatorStateInfo(0).IsName("Walk"), Is.True);
                rig.SetFloat("Speed", 0f);
                for (int i = 0; i < 30; i++) rig.Update(1f / 60f);
                Assert.That(rig.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True);
            }
            finally { Object.DestroyImmediate(hero); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StrikeSwingOccursOnceBeforeContactEvenWithoutTarget(bool kick)
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            try
            {
                var rig = hero.GetComponent<Animator>();
                rig.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                rig.Rebind();
                rig.Update(0f);
                var strike = new HeroPunch(rig, kick ? StrikeKind.Kick : StrikeKind.Punch);
                int swings = 0, contacts = 0;
                for (int i = 0; i < 40; i++)
                {
                    rig.Update(1f / 60f);
                    strike.Advance(1f / 60f, false);
                    if (strike.StrikeSwing) { swings++; Assert.That(contacts, Is.Zero); }
                    if (strike.ContactBone) contacts++;
                }
                Assert.That(swings, Is.EqualTo(1));
                Assert.That(contacts, Is.EqualTo(1));
            }
            finally { Object.DestroyImmediate(hero); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StraightPunchKeepsJacketOverShoulder(bool right)
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            try
            {
                hero.transform.localScale = Vector3.one * 1.8f;
                var skin = hero.GetComponentInChildren<SkinnedMeshRenderer>();
                var rig = hero.GetComponent<Animator>();
                rig.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                rig.applyRootMotion = false;
                rig.Rebind();
                rig.Update(0f);
                var punch = new HeroPunch(rig);
                if (right) punch.Strike();
                var knuckle = rig.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
                for (int i = 0; i < 60 && punch.ContactBone != knuckle; i++)
                {
                    rig.Update(1f / 60f);
                    punch.Advance(1f / 60f, false);
                }
                Assert.AreSame(knuckle, punch.ContactBone);

                // Measure the sleeve itself. The bones can line up even when the seam collapses.
                Assert.That(skin.quality, Is.EqualTo(SkinQuality.Bone4),
                    "The default High preset drops two of the jacket's four influences.");
                var shoulder = rig.GetBoneTransform(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                var mesh = skin.sharedMesh;
                var bones = skin.bones;
                var matrices = mesh.bindposes;
                var centre = matrices[System.Array.IndexOf(bones, shoulder)].inverse.MultiplyPoint3x4(Vector3.zero);
                for (int i = 0; i < bones.Length; i++)
                    matrices[i] = bones[i].localToWorldMatrix * matrices[i];
                var weights = mesh.boneWeights;
                var rest = mesh.vertices;
                var posed = new Vector3[rest.Length];
                var triangles = mesh.triangles;
                float height = 0f, stretch = 0f;
                for (int i = 0; i < rest.Length; i++)
                {
                    var v = rest[i];
                    rest[i] = skin.transform.TransformVector(v - centre);
                    if (rest[i].magnitude > .17f) continue;
                    var w = weights[i];
                    posed[i] = matrices[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0
                             + matrices[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1
                             + matrices[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2
                             + matrices[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3;
                    var offset = posed[i] - shoulder.position;
                    if (Mathf.Abs(offset.x) < .065f && Mathf.Abs(offset.z) < .016f)
                        height = Mathf.Max(height, offset.y);
                }
                for (int i = 0; i < triangles.Length; i++)
                {
                    int a = triangles[i], b = triangles[i % 3 == 2 ? i - 2 : i + 1];
                    if (rest[a].magnitude > .17f || rest[b].magnitude > .17f) continue;
                    float length = Vector3.Distance(rest[a], rest[b]);
                    if (length < .003f) continue;
                    stretch = Mathf.Max(stretch, Vector3.Distance(posed[a], posed[b]) / length);
                }
                Assert.That(height, Is.GreaterThan(.04f), $"Shoulder cover in metres, max stretch {stretch:F2}");
                Assert.That(stretch, Is.LessThan(2.6f), "Jacket seam stretch at contact");
            }
            finally { Object.DestroyImmediate(hero); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BoxingAlternatesFromGuardAndReturnsToLocomotion(bool running)
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var clip = Resources.Load<AnimationClip>("Boxing");
            Assert.That(clip && clip.humanMotion && !clip.isLooping, Is.True);
            Assert.That(AssetDatabase.GetAssetPath(clip), Is.EqualTo(folder + "Resources/Boxing.fbx"));
            var rightClip = Resources.Load<AnimationClip>("BoxingRight");
            Assert.That(rightClip && rightClip.humanMotion && !rightClip.isLooping, Is.True);
            var bounce = Resources.Load<AnimationClip>("BoxingBounce");
            Assert.That(bounce && bounce.humanMotion && bounce.isLooping, Is.True);
            float contact = 13f / clip.frameRate;
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            try
            {
                hero.transform.localScale = Vector3.one * 1.8f;
                hero.transform.SetPositionAndRotation(new Vector3(4, 1, -3), Quaternion.Euler(0, 117, 0));
                var rig = hero.GetComponent<Animator>();
                rig.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                rig.applyRootMotion = false;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                rig.Rebind();
                rig.SetFloat("Speed", running ? 1 : 0);
                rig.SetBool("Running", running);
                rig.SetFloat("RunBlend", 1);
                for (int i = 0; i < 50; i++) rig.Update(1f / 60);
                var strike = new HeroPunch(rig);
                var wrist = rig.GetBoneTransform(HumanBodyBones.LeftHand);
                var elbow = rig.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                var knuckle = rig.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
                var foot = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
                var rearFoot = rig.GetBoneTransform(HumanBodyBones.RightFoot);
                var forward = hero.transform.forward;
                var start = hero.transform.position;
                rig.Update(contact);
                var support = foot.position;
                var rear = rearFoot.position;
                Assert.That(strike.Advance(contact, running), Is.False);
                Assert.That(Vector3.Dot(wrist.position - start, forward), Is.GreaterThan(.55f));
                Assert.That(Vector3.Angle(wrist.position - elbow.position, knuckle.position - wrist.position),
                    Is.LessThan(3f), "The wrist should stay straight through contact.");
                if (running)
                {
                    Assert.That(Vector3.Distance(foot.position, support), Is.LessThan(.001f));
                    Assert.That(Vector3.Distance(rearFoot.position, rear), Is.LessThan(.001f));
                }
                else
                {
                    Assert.That(Vector3.Dot(foot.position - support, forward), Is.GreaterThan(.5f));
                    Assert.That(Vector3.Dot(rear - rearFoot.position, forward), Is.GreaterThan(.1f));
                }
                Assert.That(hero.transform.position, Is.EqualTo(start));
                Assert.That(Vector3.Angle(hero.transform.forward, forward), Is.LessThan(.1f));

                var hips = rig.GetBoneTransform(HumanBodyBones.Hips);
                float lowest = float.MaxValue, highest = float.MinValue;
                void GuardFrame(float dt)
                {
                    rig.Update(dt);
                    var stride = foot.position;
                    Assert.That(strike.Advance(dt, running), Is.False);
                    if (running) Assert.That(Vector3.Distance(foot.position, stride), Is.LessThan(.001f));
                    Assert.That(wrist.position.y - hips.position.y, Is.GreaterThan(.28f));
                    Assert.That(Vector3.Dot(wrist.position - start, forward), Is.LessThan(.55f));
                    Assert.That(hero.transform.position, Is.EqualTo(start));
                    lowest = Mathf.Min(lowest, hips.position.y);
                    highest = Mathf.Max(highest, hips.position.y);
                }
                GuardFrame(clip.length - contact + .001f);
                for (int frame = 0; frame < 30; frame++) GuardFrame(1f / 30);
                if (!running) Assert.That(highest - lowest, Is.GreaterThan(.035f));

                var otherWrist = rig.GetBoneTransform(HumanBodyBones.RightHand);
                strike.Strike();
                rig.Update(.24f);
                var stride = foot.position;
                Assert.That(strike.Advance(.24f, running), Is.False);
                Assert.That(Vector3.Dot(otherWrist.position - wrist.position, forward), Is.GreaterThan(.45f));
                if (running) Assert.That(Vector3.Distance(foot.position, stride), Is.LessThan(.001f));
                GuardFrame(.3f);
                strike.Strike();
                strike.LeaveGuard();
                rig.Update(.30f);
                var relaxed = wrist.position;
                Assert.That(strike.Advance(.30f, running), Is.True);
                Assert.That(wrist.position, Is.EqualTo(relaxed));
            }
            finally { Object.DestroyImmediate(hero); }
        }

        [Test]
        public void RapidPressesGiveFourAlternatingHitsThenTwoSecondsOfGuard()
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            int capacity = FightSettings.StaminaCapacity;
            try
            {
                FightSettings.StaminaCapacity = 4;
                hero.transform.localScale = Vector3.one * 1.8f;
                var rig = hero.GetComponent<Animator>();
                rig.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                rig.applyRootMotion = false;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                rig.Rebind();
                rig.Update(0f);
                var left = rig.GetBoneTransform(HumanBodyBones.LeftHand);
                var right = rig.GetBoneTransform(HumanBodyBones.RightHand);
                var lead = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
                var rear = rig.GetBoneTransform(HumanBodyBones.RightFoot);
                var boxing = hero.AddComponent<WalkingPlayer>();
                boxing.animator = rig;
                boxing.SetWalking(true, Vector3.zero);
                boxing.Strike();
                const float dt = 1f / 60;
                int hits = 0, guardStart = 0, release = 0;
                for (int frame = 1; frame <= 320; frame++)
                {
                    // Two taps arrive before the opening arm retracts.
                    if (frame == 10 || frame == 20 || frame == 84) boxing.Strike();
                    rig.Update(dt);
                    var relaxed = left.position;
                    boxing.AdvancePose(dt);
                    // Use the contact frame of each swing, even if the combo cadence changes.
                    if (boxing.ContactBone)
                    {
                        float reach = left.position.z - right.position.z;
                        Assert.That(hits % 2 == 0 ? reach : -reach, Is.GreaterThan(.45f));
                        hits++;
                    }
                    if (hits > 0 && boxing.InGuard)
                        Assert.That(lead.position.z, Is.GreaterThan(rear.position.z));
                    if (hits == 4 && !boxing.Attacking && guardStart == 0) guardStart = frame;
                    if (guardStart > 0 && boxing.InGuard)
                    {
                        Assert.That(left.position.y, Is.GreaterThan(1.15f));
                        Assert.That(right.position.y, Is.GreaterThan(1.15f));
                        Assert.That(Mathf.Max(left.position.z, right.position.z), Is.LessThan(.5f));
                    }
                    if (boxing.InGuard) continue;
                    Assert.AreEqual(4, hits);
                    if (release == 0)
                    {
                        release = frame;
                        Assert.That((release - guardStart) * dt, Is.EqualTo(2f).Within(dt));
                    }
                    if (frame - release == 18) Assert.Greater(left.position.y, relaxed.y + .12f);
                    if (frame - release < 48) continue;
                    // WalkingPlayer adds the relaxed arm pose on top of the raw idle clip.
                    var settled = left.position;
                    rig.Update(0f);
                    new RelaxedHands(rig).Apply(1f, 0f);
                    Assert.Less(Vector3.Distance(settled, left.position), .001f);
                    return;
                }
                Assert.Fail("Idle guard did not release the animator.");
            }
            finally
            {
                FightSettings.StaminaCapacity = capacity;
                Object.DestroyImmediate(hero);
            }
        }

        [Test]
        public void RunStartsGentlyThenReachesFullSpeedAndResetsOnStop()
        {
            var player = new GameObject("Gradual run test");
            try
            {
                var walker = player.AddComponent<WalkingPlayer>();
                walker.SetWalking(true, new Vector3(0, 100, 0));
                walker.Move(Vector2.up, .1f, true);
                float initialSpeed = player.transform.position.z / .1f;
                Assert.That(initialSpeed, Is.GreaterThan(walker.walkSpeed).And.LessThan(walker.runSpeed));
                for (int i = 0; i < 15; i++) walker.Move(Vector2.up, .1f, true);
                float before = player.transform.position.z;
                walker.Move(Vector2.up, .1f, true);
                Assert.That((player.transform.position.z - before) / .1f, Is.EqualTo(walker.runSpeed).Within(.01f));
                walker.Move(Vector2.zero, .1f, true);
                before = player.transform.position.z;
                walker.Move(Vector2.up, .1f, true);
                Assert.That((player.transform.position.z - before) / .1f,
                    Is.EqualTo(initialSpeed).Within(.01f), "Stopping must reset the run-up.");
            }
            finally { Object.DestroyImmediate(player); }
        }

        [Test]
        public void RunBlendsNewHumanoidJogIntoExistingFastRun()
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var clip = AssetDatabase.LoadAllAssetsAtPath(folder + "Running.fbx")
                .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            Assert.That(clip, Is.Not.Null);
            Assert.That(clip.humanMotion && clip.isLooping, Is.True);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(folder + "Hero.controller");
            var state = controller.layers[0].stateMachine.states.Single(s => s.state.name == "Run").state;
            var tree = state.motion as BlendTree;
            Assert.That(tree, Is.Not.Null, "Run needs a continuous jog-to-sprint blend.");
            Assert.That(tree.children.First().motion, Is.EqualTo(clip));
            Assert.That(AssetDatabase.GetAssetPath(tree.children.Last().motion), Is.EqualTo(folder + "Fast Run.fbx"));
            Assert.That(tree.children.Select(c => c.threshold), Is.EqualTo(new[] { 0f, 1f }));
        }

        [Test]
        public void AnimationHoldsLightRunBeforeSprintAndClearsWhenControlsLock()
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            try
            {
                var animator = hero.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                var walker = hero.AddComponent<WalkingPlayer>();
                walker.animator = animator;
                walker.SetWalking(true, Vector3.up * 100);
                walker.MoveWithStick(Vector2.up, Quaternion.identity, .3f, true);
                Assert.That(animator.GetFloat("RunBlend"), Is.Zero);
                Assert.That(animator.GetBool("Running"), Is.True);
                walker.MoveWithStick(Vector2.up, Quaternion.identity, .3f, true);
                Assert.That(animator.GetFloat("RunBlend"), Is.InRange(.1f, .9f));
                walker.MoveWithStick(Vector2.up, Quaternion.identity, .6f, true);
                Assert.That(animator.GetFloat("RunBlend"), Is.EqualTo(1).Within(.001f));
                walker.MoveWithStick(Vector2.up, Quaternion.identity, .1f, false);
                Assert.That(animator.GetFloat("RunBlend"), Is.InRange(.1f, .9f));
                walker.SetControlsLocked(true);
                Assert.That(animator.GetBool("Running"), Is.False);
                Assert.That(animator.GetFloat("RunBlend"), Is.Zero);
                Assert.That(animator.GetFloat("Speed"), Is.Zero);
            }
            finally { Object.DestroyImmediate(hero); }
        }

        [TestCase(0f)]
        [TestCase(.5f)]
        [TestCase(1f)]
        public void HeldRunFinishesTransitionAndKeepsLegsAnimating(float blend)
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            try
            {
                var animator = hero.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = false;
                animator.Rebind();
                animator.SetFloat("Speed", 1f);
                for (int i = 0; i < 30; i++) animator.Update(1f / 60);
                animator.SetFloat("RunBlend", blend);
                animator.SetBool("Running", true);
                for (int i = 0; i < 90; i++) animator.Update(1f / 60);
                Assert.That(animator.IsInTransition(0), Is.False, "Held run must finish the walk-to-run transition.");
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Run"), Is.True);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.GreaterThan(1f), "Run playback must advance beyond its first cycle.");
                var leg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                var pose = leg.localRotation;
                for (int i = 0; i < 10; i++) animator.Update(1f / 60);
                Assert.That(Quaternion.Angle(pose, leg.localRotation), Is.GreaterThan(2f), "The leg must keep moving while run is held.");
            }
            finally { Object.DestroyImmediate(hero); }
        }

        [TestCase(7, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, -.41f, -.55f, .73f)]
        [TestCase(14, HumanBodyBones.RightFoot, HumanBodyBones.RightToes, .19f, -.57f, .80f)]
        public void FastRunRetainsSourceFootDirectionAtSupport(int frame, HumanBodyBones ankle,
            HumanBodyBones toes, float x, float y, float z)
        {
            const string folder = "Assets/Driving/Models/TripoHero/";
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"));
            try
            {
                var animator = hero.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = false;
                animator.Rebind();
                animator.SetBool("Running", true);
                animator.SetFloat("RunBlend", 1f);
                animator.Play("Run", 0, frame / 16f);
                animator.Update(0f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Run"), Is.True);
                var direction = animator.GetBoneTransform(toes).position - animator.GetBoneTransform(ankle).position;
                // Reference directions sampled from the original FBX before humanoid conversion.
                Assert.That(Vector3.Angle(hero.transform.InverseTransformDirection(direction), new Vector3(x, y, z)),
                    Is.LessThan(18f));
            }
            finally { Object.DestroyImmediate(hero); }
        }

        [Test]
        public void KeyboardMoveAcceleratesWhileShiftIsHeldAndReturnsToWalking()
        {
            var player = new GameObject("Keyboard sprint test");
            try
            {
                var walker = player.AddComponent<WalkingPlayer>();
                walker.SetWalking(true, new Vector3(0, 100, 0));
                walker.Move(Vector2.up, .10f, true);
                Assert.That(walker.IsRunning, Is.True);
                Assert.That(player.transform.position.z, Is.GreaterThan(walker.walkSpeed * .10f).And.LessThan(walker.runSpeed * .10f));
                float before = player.transform.position.z;
                walker.Move(Vector2.up, .10f, false);
                Assert.That(walker.IsRunning, Is.False);
                Assert.That(player.transform.position.z - before, Is.InRange(walker.walkSpeed * .10f - .01f, walker.runSpeed * .10f));
            }
            finally { Object.DestroyImmediate(player); }
        }

        [Test] public void RunningOnlyWhileMovingAndStickHeld()
        {
            var player=new GameObject("Running test player");
            try
            {
                var walker=player.AddComponent<WalkingPlayer>();
                var move=typeof(WalkingPlayer).GetMethod("MoveWithStick",new[]{typeof(Vector2),typeof(Quaternion),typeof(float),typeof(bool)});
                var running=typeof(WalkingPlayer).GetProperty("IsRunning");
                Assert.That(move,Is.Not.Null,"Movement must accept a held run button.");
                Assert.That(running,Is.Not.Null);
                walker.SetWalking(true,Vector3.zero);
                move.Invoke(walker,new object[]{Vector2.up,Quaternion.identity,.2f,false});
                var walkingDistance=player.transform.position.z;
                Assert.That((bool)running.GetValue(walker),Is.False);
                move.Invoke(walker,new object[]{Vector2.up,Quaternion.identity,.2f,true});
                Assert.That((bool)running.GetValue(walker),Is.True);
                Assert.That(player.transform.position.z-walkingDistance,Is.GreaterThan(walkingDistance));
                move.Invoke(walker,new object[]{Vector2.zero,Quaternion.identity,.2f,true});
                Assert.That((bool)running.GetValue(walker),Is.False);
                walker.SetWalking(false,Vector3.zero);
                Assert.That((bool)running.GetValue(walker),Is.False);
            }
            finally { Object.DestroyImmediate(player); }
        }
        [Test] public void WalkingAnimationTracksMovementAndStopsOnExit()
        {
            var player=new GameObject("Animation test player");
            try
            {
                var walker=player.AddComponent<WalkingPlayer>();
                var movement=typeof(WalkingPlayer).GetProperty("MovementAmount");
                Assert.That(movement,Is.Not.Null,"Walking animation must expose its movement amount.");
                walker.SetWalking(true,Vector3.zero);
                walker.Move(Vector2.up,0.1f);
                Assert.That((float)movement.GetValue(walker),Is.EqualTo(1f).Within(0.001f));
                walker.Move(Vector2.right,0.1f);
                Assert.That((float)movement.GetValue(walker),Is.Zero);
                walker.MoveWithStick(Vector2.right*.5f,Quaternion.identity,0.1f);
                Assert.That((float)movement.GetValue(walker),Is.EqualTo(.5f).Within(0.001f));
                walker.SetWalking(false,Vector3.zero);
                Assert.That((float)movement.GetValue(walker),Is.Zero);
            }
            finally { Object.DestroyImmediate(player); }
        }
    }
}
