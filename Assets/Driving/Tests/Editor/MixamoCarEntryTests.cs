using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class MixamoCarEntryTests
    {
        GameObject car, root;
        WalkingPlayer walker;
        VehicleInteractions panels;
        MixamoCarEntry entry;
        float duration;

        void Create(string model, Vector3? start = null, string variant = "Parked", bool enter = true)
        {
            car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/{model}/{model} {variant}.prefab"));
            car.transform.SetPositionAndRotation(new Vector3(400, .65f, 400), Quaternion.Euler(0, 37, 0));
            car.GetComponent<Rigidbody>().isKinematic = true;
            panels = car.GetComponent<VehicleInteractions>();
            root = new GameObject("Imported entry contact test");
            walker = root.AddComponent<WalkingPlayer>();
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/TripoHero/Hero.fbx"), root.transform);
            hero.transform.localScale = Vector3.one * 1.8f;
            walker.visual = hero.transform;
            walker.animator = hero.GetComponent<Animator>();
            walker.animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Driving/Models/TripoHero/Hero.controller");
            walker.SetWalking(true, car.transform.TransformPoint(start ?? new Vector3(-1.8f, -.04f, -.2f)));
            walker.controller.enabled = false;
            walker.animator.Rebind();
            walker.animator.Update(0);
            if (!enter) return;
            entry = hero.AddComponent<MixamoCarEntry>();
            Assert.That(entry.Begin(car.transform, panels.panels[0], walker, panels.driverSeatOffset), Is.True);
            duration = walker.animator.runtimeAnimatorController.animationClips.Single(c => c.name == "Entering Car").length;
        }

        float AtFrame(float frame) => entry.GripTime + (frame - 30f) * duration / 164f;

        [TestCase("VAZ2107", false)]
        [TestCase("VAZ2107", true)]
        [TestCase("VAZ2109", true)]
        [TestCase("MercedesW140", false)]
        [TestCase("MercedesW140", true)]
        public void WalkingCancelsOnlyBeforeTheRightFootEnters(string model, bool footInside)
        {
            Create(model, new Vector3(-1.35f, -.04f, -.15f), enter: false);
            var driver = root.AddComponent<VehicleInput>();
            driver.walker = walker;
            driver.vehicles = new[] { car.GetComponent<VehicleController>() };
            Assert.IsTrue(driver.BeginEnterNearestVehicle());
            var motion = walker.animator.GetComponent<MixamoCarEntry>();
            float Depth(HumanBodyBones bone) => Vector3.Dot(car.transform.right,
                walker.animator.GetBoneTransform(bone).position - panels.panels[0].position);
            const float dt = 1f / 60f;
            for (int tick = 0; tick < 240; tick++)
            {
                driver.AdvanceDoorTransition(dt);
                motion.ApplyEntryPose();
                if (panels.IsPanelOpen(0) && (!footInside || Depth(HumanBodyBones.RightFoot) > 0f))
                    break;
            }
            Assert.IsTrue(panels.IsPanelOpen(0));
            Assert.That(Depth(HumanBodyBones.RightFoot) > 0f, Is.EqualTo(footInside));
            Assert.That(Depth(HumanBodyBones.Hips), Is.LessThan(0f));

            for (int tick = 0; tick < 360 && driver.IsTransitioning; tick++)
            {
                driver.AdvanceDoorTransition(dt, wantsToWalk: true);
                if (driver.IsTransitioning) motion.ApplyEntryPose();
            }
            Assert.IsFalse(driver.IsTransitioning);
            Assert.That(driver.vehicle, Is.SameAs(footInside ? driver.vehicles[0] : null));
            Assert.That(walker.IsWalking, Is.EqualTo(!footInside));
            Assert.That(panels.IsPanelOpen(0), Is.EqualTo(!footInside));
        }

        [TestCase("VAZ2107")]
        [TestCase("MercedesW140")]
        public void MissingDoorSkipsThePullAndBlendsIntoDrivingPose(string model)
        {
            Create(model, new Vector3(-1.35f, -.04f, -.15f), enter: false);
            var door = panels.panels[0];
            panels.SetPanelProgress(0, .8f);
            door.gameObject.SetActive(false);
            var driver = root.AddComponent<VehicleInput>();
            driver.walker = walker;
            driver.vehicles = new[] { car.GetComponent<VehicleController>() };
            var wrist = walker.animator.GetBoneTransform(HumanBodyBones.LeftHand);
            var foot = walker.animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            var hip = walker.animator.GetBoneTransform(HumanBodyBones.Hips);
            Assert.IsTrue(driver.BeginEnterNearestVehicle());
            var motion = walker.animator.GetComponent<MixamoCarEntry>();
            bool seated = false;
            for (int tick = 0; tick < 240 && driver.IsTransitioning; tick++)
            {
                var lastWrist = wrist.position;
                var lastFoot = foot.position;
                driver.AdvanceDoorTransition(1f / 60f);
                motion.ApplyEntryPose();
                if (seated)
                {
                    Assert.That(Vector3.Distance(lastWrist, wrist.position), Is.LessThan(.09f), "Hand snapped to wheel");
                    Assert.That(Vector3.Distance(lastFoot, foot.position), Is.LessThan(.09f), "Foot snapped to pedal");
                    Assert.That(car.transform.InverseTransformPoint(wrist.position).x, Is.GreaterThan(-.9f), "Reached out for a missing door");
                }
                seated |= car.transform.InverseTransformPoint(hip.position).x > -.5f;
            }
            Assert.IsTrue(seated);
            Assert.That(driver.vehicle, Is.SameAs(driver.vehicles[0]));
            Assert.IsTrue(panels.IsDoorDetached(0));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SamaraDriverMatchesSeatAndWheelAndStartsExitWithoutSnapping(bool animated)
        {
            Create("VAZ2109", enter: false);
            var rig = walker.animator;
            if (animated)
            {
                entry = rig.gameObject.AddComponent<MixamoCarEntry>();
                Assert.That(entry.Begin(car.transform, panels.panels[0], walker, panels.driverSeatOffset, useBlender: true));
                entry.Sample(10f);
            }
            walker.SitIn(car.GetComponent<VehicleController>(), null, entry);
            Vector3 Local(HumanBodyBones bone) =>
                car.transform.InverseTransformPoint(rig.GetBoneTransform(bone).position);
            var hip = Local(HumanBodyBones.Hips);
            Assert.That(hip.z, Is.EqualTo(.036f).Within(.003f));
            var hub = car.transform.InverseTransformPoint(panels.driverWheel.position);
            Assert.That(hub.y, Is.EqualTo(.793f).Within(.001f));
            foreach (var finger in new[] { HumanBodyBones.LeftMiddleDistal, HumanBodyBones.RightMiddleDistal })
            {
                // A curled fingertip should reach the tilted rim, not float above it.
                var delta = Local(finger) - hub;
                var axis = new Vector3(0, .136f, -.338f).normalized;
                Assert.That(Mathf.Abs(Vector3.Dot(delta, axis)), Is.LessThan(.032f));
                Assert.That(Vector3.ProjectOnPlane(delta, axis).magnitude, Is.EqualTo(.174f).Within(.025f));
            }
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            var facing = head.rotation;
            var exit = BlenderExitPlayback.Begin(walker, car.transform, panels);
            Assert.That(Vector3.Distance(hip, Local(HumanBodyBones.Hips)), Is.LessThan(.002f));
            Assert.That(Quaternion.Angle(head.rotation, facing), Is.LessThan(.1f));
            exit.Sample(.12f);
            exit.RestoreSeat();
            Assert.That(Quaternion.Angle(head.rotation, facing), Is.LessThan(.1f));
            CarAccessClips.EntryBody.SampleAnimation(rig.gameObject, CarAccessClips.EntryBody.length);
            Assert.That(Quaternion.Angle(Quaternion.AngleAxis(17f, car.transform.right) * head.rotation, facing), Is.LessThan(.1f));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void W140FiveSpokeDriverSitsAgainstTheBackrestAndFacesTheWheel(bool animated)
        {
            Create("MercedesW140", variant: "FiveSpoke", enter: animated);
            if (animated) entry.Sample(AtFrame(164f));
            walker.SitIn(car.GetComponent<VehicleController>(), null, entry);
            Vector3 Local(HumanBodyBones bone) =>
                car.transform.InverseTransformPoint(walker.animator.GetBoneTransform(bone).position);
            var hip = Local(HumanBodyBones.Hips);
            var head = Local(HumanBodyBones.Head);
            Assert.That(hip.x, Is.InRange(-.44f, -.37f), "centre of the driver's cushion");
            Assert.That(hip.z, Is.InRange(.21f, .26f));
            Assert.That(head.x, Is.EqualTo(hip.x).Within(.025f));
            Assert.That(head.z, Is.InRange(.03f, .10f), "clearance in front of the headrest");
            Assert.That(Local(HumanBodyBones.LeftHand).x, Is.EqualTo(-.57f).Within(.025f));
            Assert.That(Local(HumanBodyBones.RightHand).x, Is.EqualTo(-.27f).Within(.025f));
            foreach (var foot in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
                Assert.That(Local(foot).z, Is.EqualTo(.99f).Within(.015f), "boot at pedals");

            var exit = BlenderExitPlayback.Begin(walker, car.transform, panels);
            Assert.That(Vector3.Distance(hip, Local(HumanBodyBones.Hips)), Is.LessThan(.002f));
            exit.RestoreSeat();
            Assert.That(Vector3.Distance(head, Local(HumanBodyBones.Head)), Is.LessThan(.002f));
        }

        [TestCase("VAZ2107", -1.12f)]
        [TestCase("VAZ2107", -1.72f)]
        [TestCase("MercedesW140", -1.22f)]
        [TestCase("MercedesW140", -1.76f)]
        [TestCase("VAZ2107", -2.7f)]
        public void EntryStartsAtReachDistanceWithoutWalkingBackAndForth(string model, float x)
        {
            var start = new Vector3(x, -.04f, .01f);
            Create(model, start);
            var rig = walker.animator;
            var door = panels.panels[0];
            var handleOffset = model == "VAZ2107" ? new Vector3(-.061f, .115f, -.84f) : new Vector3(-.185f, .059f, -.93f);
            var handle = door.InverseTransformPoint(door.position + car.transform.rotation * handleOffset);
            var hip = rig.GetBoneTransform(HumanBodyBones.Hips);
            var finger = rig.GetBoneTransform(HumanBodyBones.LeftMiddleDistal);
            float HipX() => car.transform.InverseTransformPoint(hip.position).x;
            float first = HipX(), last = first, distance = 0f;
            Assert.That(first, Is.EqualTo(x).Within(.075f), "visible pose at button press");
            if (x > -2f) Assert.That(entry.GripTime, Is.LessThan(.5f), "reach starts beside the door");
            for (int tick = 0; tick <= 45; tick++)
            {
                panels.SetPanelProgress(0, entry.Sample(entry.GripTime * tick / 45f));
                entry.ApplyEntryPose();
                var placed = finger.position;
                entry.ApplyEntryPose();
                Assert.That(Vector3.Distance(placed, finger.position), Is.LessThan(.001f), "paused reach");
                float current = HipX();
                distance += Mathf.Abs(current - last);
                last = current;
            }
            Assert.That(distance - Mathf.Abs(last - first), Is.LessThan(.055f), "out-and-back before contact");
            float gap = car.transform.InverseTransformPoint(door.TransformPoint(handle)).x - last;
            Assert.That(gap, Is.InRange(.70f, 1.04f), "pelvis to handle at contact");
            for (int frame = 30; frame <= 46; frame++)
            {
                panels.SetPanelProgress(0, entry.Sample(AtFrame(frame)));
                entry.ApplyEntryPose();
                Assert.That(Vector3.Distance(finger.position, door.TransformPoint(handle)), Is.LessThan(.005f), $"handle at frame {frame}");
            }
        }

        [TearDown] public void Cleanup()
        {
            if (root) Object.DestroyImmediate(root);
            if (car) Object.DestroyImmediate(car);
        }

        [TestCase("VAZ2107")]
        [TestCase("MercedesW140")]
        public void DoorAngleTracksBothHandStrokes(string model)
        {
            Create(model);
            var door = panels.panels[0];
            var palm = walker.animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var closed = door.localRotation;
            panels.SetPanelProgress(0, 1);
            float travel = Quaternion.Angle(closed, door.localRotation);
            var handAngles = new float[165];
            var doorAngles = new float[165];
            for (int frame = 30; frame < handAngles.Length; frame++)
            {
                panels.SetPanelProgress(0, entry.Sample(AtFrame(frame)));
                var radial = car.transform.InverseTransformDirection(palm.position - door.position);
                handAngles[frame] = Mathf.Atan2(-radial.x, -radial.z) * Mathf.Rad2Deg;
                doorAngles[frame] = Quaternion.Angle(closed, door.localRotation);
            }
            for (int frame = 30; frame < doorAngles.Length; frame++)
            {
                float fraction;
                if (frame >= 127) fraction = 0;
                else if (frame <= 51) fraction = Mathf.InverseLerp(handAngles[30], handAngles[51], handAngles[frame]);
                else if (frame <= 108) fraction = 1;
                else fraction = Mathf.InverseLerp(handAngles[127], handAngles[108], handAngles[frame]);
                Assert.That(doorAngles[frame], Is.EqualTo(travel * fraction).Within(2f), $"{model}, frame {frame}");
            }
        }

        [TestCase("VAZ2107", -.061f, .115f, -.84f)]
        [TestCase("MercedesW140", -.185f, .059f, -.93f)]
        public void OpeningGripFollowsExteriorHandle(string model, float x, float y, float z)
        {
            Create(model);
            var door = panels.panels[0];
            var handle = door.InverseTransformPoint(door.position + car.transform.rotation * new Vector3(x, y, z));
            var rig = walker.animator;
            var finger = rig.GetBoneTransform(HumanBodyBones.LeftMiddleDistal);
            var knuckles = rig.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var wrist = rig.GetBoneTransform(HumanBodyBones.LeftHand);
            var elbow = rig.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            var shoulder = rig.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var index = rig.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
            var little = rig.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
            var fingers = new[] { HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftMiddleIntermediate,
                HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftLittleIntermediate }.Select(rig.GetBoneTransform).ToArray();
            var forwardInDoor = door.InverseTransformDirection(car.transform.forward);
            var support = new[] { HumanBodyBones.Hips, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot }
                .Select(rig.GetBoneTransform).ToArray();

            for (int frame = 30; frame <= 52; frame++)
            {
                panels.SetPanelProgress(0, entry.Sample(AtFrame(frame)));
                var supportPositions = support.Select(b => b.position).ToArray();
                entry.ApplyEntryPose();
                for (int i = 0; i < support.Length; i++)
                    Assert.That(Vector3.Distance(supportPositions[i], support[i].position), Is.LessThan(.001f), support[i].name);

                if (frame >= 24 && frame <= 36)
                {
                    float bend = Vector3.Angle(elbow.position - shoulder.position, wrist.position - elbow.position);
                    Assert.That(bend, Is.GreaterThan(12f), $"locked elbow at frame {frame}");
                    var midpoint = (shoulder.position + wrist.position) * .5f;
                    Assert.That(Vector3.Dot(elbow.position - midpoint, car.transform.up), Is.LessThan(-.008f), $"raised elbow at frame {frame}");
                }
                if (frame >= 30 && frame <= 36)
                {
                    var alongHandle = door.TransformDirection(forwardInDoor);
                    foreach (var joint in fingers)
                    {
                        var distal = joint.GetChild(0);
                        var tip = distal.GetChild(0);
                        Assert.That(Mathf.Abs(Vector3.Dot(tip.position - joint.position, alongHandle)), Is.LessThan(.012f), $"sideways curl of {joint.name} at frame {frame}");
                        Assert.That(Vector3.Dot(tip.position - distal.position, car.transform.up), Is.GreaterThan(.008f), $"finger below lip at frame {frame}");
                    }
                    var thumbSide = Vector3.ProjectOnPlane(index.position - little.position, knuckles.position - wrist.position);
                    Assert.That(Vector3.Angle(thumbSide, alongHandle), Is.LessThan(20f), $"palm rolled sideways at frame {frame}");
                }
                if (frame >= 30 && frame <= 46)
                {
                    Assert.That(Vector3.Distance(finger.position, door.TransformPoint(handle)), Is.LessThan(.005f), $"contact frame {frame}");
                    Assert.That(Vector3.Angle(wrist.position - elbow.position, knuckles.position - wrist.position), Is.LessThan(41f), $"wrist frame {frame}");
                }

                var beforePause = finger.position;
                entry.ApplyEntryPose();
                Assert.That(Vector3.Distance(finger.position, beforePause), Is.LessThan(.001f), $"paused frame {frame}");
            }
        }

        [TestCase("VAZ2107", .064f)]
        [TestCase("MercedesW140", -.055f)]
        public void ClosingArmStaysInsideAndReturnsInFrontOfDriver(string model, float trim)
        {
            Create(model);
            var door = panels.panels[0];
            var inwardInDoor = door.InverseTransformDirection(car.transform.right);
            var rig = walker.animator;
            var upper = rig.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var elbow = rig.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            var wrist = rig.GetBoneTransform(HumanBodyBones.LeftHand);
            var chest = rig.GetBoneTransform(HumanBodyBones.Chest);
            var digits = Enumerable.Range((int)HumanBodyBones.LeftThumbProximal, 15)
                .Select(i => rig.GetBoneTransform((HumanBodyBones)i)).Where(b => b)
                .SelectMany(b => b.childCount > 0 ? new[] { b, b.GetChild(0) } : new[] { b }).Distinct().ToArray();
            Vector3 previous = Vector3.zero, latched = Vector3.zero;
            for (int step = 92 * 2; step <= 151 * 2; step++)
            {
                float frame = step * .5f;
                panels.SetPanelProgress(0, entry.Sample(AtFrame(frame)));
                entry.ApplyEntryPose();
                var inward = door.TransformDirection(inwardInDoor);
                float depth(Transform bone) => Vector3.Dot(bone.position - door.position, inward);
                Assert.That(digits.Min(depth), Is.GreaterThan(trim - .005f), $"fingers through trim at {frame}");
                Assert.That(depth(elbow), Is.GreaterThan(trim + .035f), $"sleeve through trim at {frame}");
                Assert.That(depth(wrist), Is.GreaterThan(trim + .032f), $"wrist through trim at {frame}");
                float extension = Vector3.Distance(upper.position, wrist.position) /
                    (Vector3.Distance(upper.position, elbow.position) + Vector3.Distance(elbow.position, wrist.position));
                if (frame >= 106 && frame <= 137)
                    Assert.That(extension, Is.LessThan(.97f), $"arm locked at {frame}");
                Assert.That(Vector3.Distance(wrist.position, chest.position), Is.GreaterThan(.225f), $"hand against torso at {frame}");
                if (step > 184) Assert.That(Vector3.Distance(previous, wrist.position), Is.LessThan(.055f), $"wrist jumped at {frame}");
                previous = wrist.position;
                if (frame == 127) latched = wrist.position;
                if (frame == 137) Assert.That(Vector3.Dot(wrist.position - latched, car.transform.forward),
                    Is.GreaterThan(.04f), "hand should release and move forward after the latch");
                entry.ApplyEntryPose();
                Assert.That(Vector3.Distance(previous, wrist.position), Is.LessThan(.001f), $"drift on pause at {frame}");
            }
        }

        [TestCase("VAZ2107", .372f, .375f)]
        [TestCase("MercedesW140", .360f, .392f)]
        public void BothBootsClearTheSillAndRemainOnTheCabinFloor(string model, float leftFloor, float rightFloor)
        {
            Create(model);
            var rig = walker.animator;
            var left = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            var right = rig.GetBoneTransform(HumanBodyBones.RightFoot);
            var hips = rig.GetBoneTransform(HumanBodyBones.Hips);
            var hinge = car.transform.InverseTransformPoint(panels.panels[0].position);
            Vector3 InCar(Transform bone) => car.transform.InverseTransformPoint(bone.position);
            Vector3 leftPlant = default, rightPlant = default;
            for (int frame = 60; frame <= 164; frame++)
            {
                panels.SetPanelProgress(0, entry.Sample(AtFrame(frame)));
                var sourceHip = InCar(hips);
                entry.ApplyEntryPose();
                var l = InCar(left);
                var r = InCar(right);
                if (frame >= 145)
                {
                    var expectedHip = sourceHip + new Vector3(0, model == "VAZ2107" ? -.025f : -.08f, .16f);
                    Assert.That(Vector3.Distance(InCar(hips), expectedHip), Is.LessThan(.001f), $"seated body offset at {frame}");
                }
                if (frame == 70)
                {
                    Assert.That(r.y, Is.GreaterThan(rightFloor + .21f), "leading boot clears sill");
                    Assert.That(l.x, Is.LessThan(hinge.x - .20f), "trailing foot still outside");
                }
                if (frame == 96) Assert.That(l.y, Is.GreaterThan(leftFloor + .21f), "trailing boot clears sill");
                if (frame == 108)
                {
                    rightPlant = r;
                    leftPlant = l;
                }
                if (frame >= 108) Assert.That(Vector3.Distance(r, rightPlant), Is.LessThan(.003f), $"right foot sliding at {frame}");
                if (frame >= 108) Assert.That(Vector3.Distance(l, leftPlant), Is.LessThan(.003f), $"left foot sliding at {frame}");
            }

            walker.SitIn(car.GetComponent<VehicleController>(), null, entry);
            Assert.That(rig.enabled, Is.False);
            car.transform.SetPositionAndRotation(new Vector3(2, 3, 4), Quaternion.Euler(9, 121, 3));
            Assert.That(Vector3.Distance(InCar(left), leftPlant), Is.LessThan(.003f), "left foot after animator stops");
            Assert.That(Vector3.Distance(InCar(right), rightPlant), Is.LessThan(.003f), "right foot after animator stops");
            foreach (var foot in new[] { left, right })
            {
                bool isLeft = foot == left;
                float floor = isLeft ? leftFloor : rightFloor;
                var ankle = InCar(foot);
                var toe = InCar(rig.GetBoneTransform(isLeft ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes));
                var knee = InCar(rig.GetBoneTransform(isLeft ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg));
                float expectedZ = (model == "VAZ2107" ? .898f : .988f) + (isLeft ? 0 : .004f);
                Assert.That(ankle.z, Is.EqualTo(expectedZ).Within(.005f), "boot at pedals");
                Assert.That(ankle.y - floor, Is.InRange(.123f, .16f), "boot heel on floor");
                Assert.That(toe.y, Is.GreaterThan(floor + .035f), "toe above floor");
                Assert.That(knee.y, Is.GreaterThan(ankle.y + .12f), "knee bent");
            }
        }

        [Test]
        public void VolgaDriverSitsOnCushionWithBothHandsAtRim()
        {
            Create("GAZ3102");
            entry.Sample(AtFrame(164f) + .001f);
            walker.SitIn(car.GetComponent<VehicleController>(), null, entry);
            Vector3 Bone(HumanBodyBones bone) =>
                car.transform.InverseTransformPoint(walker.animator.GetBoneTransform(bone).position);
            var hip = Bone(HumanBodyBones.Hips);
            // The seat surface at the driver's hip is 0.533 m above the car origin.
            Assert.That(hip.y, Is.InRange(.53f, .56f));
            var hub = car.transform.InverseTransformPoint(panels.driverWheel.position);
            Assert.That(hip.x, Is.EqualTo(hub.x).Within(.015f));
            foreach (var hand in new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal })
            {
                var grip = Bone(hand) - hub;
                Assert.That(grip.magnitude, Is.EqualTo(.182f).Within(.035f), hand.ToString());
                Assert.That(grip.z, Is.EqualTo(grip.y * .51f).Within(.035f), hand.ToString());
            }
            var skinMesh = new Mesh();
            try
            {
                float top = 0;
                foreach (var skin in walker.visual.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.BakeMesh(skinMesh);
                    top = Mathf.Max(top, skinMesh.vertices.Max(v => car.transform.InverseTransformPoint(
                        skin.transform.position + skin.transform.rotation * v).y));
                }
                Assert.That(1.424f - top, Is.InRange(.05f, .10f), "clearance to the roof lining");
            }
            finally { Object.DestroyImmediate(skinMesh); }
        }

        [TestCase("VAZ2107", 1.347f)]
        [TestCase("MercedesW140", 1.402f)]
        public void SeatedDriverClearsMeasuredRoofLining(string model, float liningHeight)
        {
            Create(model);
            entry.Sample(AtFrame(164f) + .001f);
            walker.SitIn(car.GetComponent<VehicleController>(), null, entry);
            var baked = new Mesh();
            try
            {
                foreach (var skin in walker.visual.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.BakeMesh(baked);
                    // BakeMesh already includes the avatar scale in these vertices.
                    float top = baked.vertices.Max(v => car.transform.InverseTransformPoint(
                        skin.transform.position + skin.transform.rotation * v).y);
                    Assert.That(top, Is.LessThan(liningHeight - .012f), "hair clearance under the roof lining");
                }
            }
            finally { Object.DestroyImmediate(baked); }
        }

        [TestCase("VAZ2107")]
        [TestCase("MercedesW140")]
        public void EntryPreservesTheImportedPoseOutsideDoorInteraction(string model)
        {
            Create(model);
            var rig = walker.animator;
            var bones = Enumerable.Range(0, (int)HumanBodyBones.LastBone)
                .Select(i => rig.GetBoneTransform((HumanBodyBones)i)).Where(b => b).ToArray();
            var legBones = new[] {HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
                HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot}.Select(rig.GetBoneTransform).ToArray();
            var arms = new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand }.Select(rig.GetBoneTransform).ToArray();
            var hips = rig.GetBoneTransform(HumanBodyBones.Hips);
            foreach (float t in new[] { .33f, .5f, .55f, .92f, 1f })
            {
                panels.SetPanelProgress(0, entry.Sample(AtFrame(t * 164f)));
                entry.ApplyEntryPose();
                var wrists = new[] { arms[2].position, arms[5].position };
                var rotations = bones.Select(b => b.localRotation).ToArray();
                var positions = bones.Select(b => b.localPosition).ToArray();
                Assert.That(rig.GetCurrentAnimatorClipInfo(0).Single().clip.name, Is.EqualTo("Entering Car"));
                rig.Play(MixamoCarEntry.State, 0, t);
                rig.Update(0);
                if (t >= .92f)
                {
                    Assert.That(Vector3.Distance(wrists[0], arms[2].position), Is.LessThan(.002f), "left hand at wheel");
                    Assert.That(Vector3.Distance(wrists[1], arms[5].position), Is.LessThan(.002f), "right hand at wheel");
                }
                for (int i = 0; i < bones.Length; i++)
                {
                    if ((bones[i] == rig.GetBoneTransform(HumanBodyBones.Spine) || bones[i] == rig.GetBoneTransform(HumanBodyBones.Neck)) && t * 164f >= 145f)
                        Assert.That(Quaternion.Angle(rotations[i], bones[i].localRotation), Is.EqualTo(8f).Within(.1f), "resting against backrest");
                    else if (bones[i] == rig.GetBoneTransform(HumanBodyBones.Head) && t * 164f >= 142f)
                        Assert.That(Quaternion.Angle(rotations[i], bones[i].localRotation), Is.EqualTo(9f).Within(.1f), "look down the road");
                    else if ((t * 164f <= 60f || !legBones.Contains(bones[i])) && (t * 164f <= 87f || !arms.Contains(bones[i])))
                        Assert.That(Quaternion.Angle(rotations[i], bones[i].localRotation), Is.LessThan(.1f), bones[i].name);
                    if (bones[i] != hips || t * 164f <= 72f)
                        Assert.That(Vector3.Distance(positions[i], bones[i].localPosition), Is.LessThan(.001f), bones[i].name);
                }
            }
        }
    }
}
