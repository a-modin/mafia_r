using UnityEngine;

namespace Driving
{
    // Trial retarget of Entering Car.fbx. The take carries its own body translation
    // and turn, baked into the pose; anchor its final pelvis to the actual seat.
    [RequireComponent(typeof(Animator))]
    public sealed class MixamoCarEntry : MonoBehaviour
    {
        public const string State = "MixamoEnterCar";
        // Door-only track in the source take's frame numbers (30 fps).
        // Keys follow the palm's horizontal sweep about the hinge. Values are
        // panel progress, accounting for the easing in VehicleInteractions.
        const float LastFrame = 164f;
        const float GripFrame = 30f, ReleaseFrame = 46f;
        static readonly AnimationCurve DoorTravel = new AnimationCurve(
            new Keyframe(30, 0), new Keyframe(36, .192f, .049f, .049f),
            new Keyframe(42, .501f, .060f, .060f), new Keyframe(47, .823f, .057f, .057f),
            new Keyframe(51, 1), new Keyframe(108, 1),
            new Keyframe(112, 0.759f, -0.066f, -0.066f),
            new Keyframe(116, .501f, -.065f, -.065f), new Keyframe(121, .184f, -.045f, -.045f),
            new Keyframe(127, 0));

        // Relative to the car, independent of the authored hand and foot targets.
        Vector3 seatedBodyOffset, hipAdjustment, wheelWristOffset;
        Transform wheelHub;
        float backrestAngle;
        bool uaz;

        Animator animator;
        WalkingPlayer walker;
        Transform car, driverDoor, hips, spine, neck, head, shoulder, upperArm, elbow, hand, knuckles, gripPoint;
        HumanoidLimb leftArm, rightArm, fingerReach;
        FootPlant leftFoot, rightFoot;
        Vector3 handleInDoor, insideWristInDoor, wheelWristFromHip;
        Quaternion pullRotationInDoor, wheelHandInCar, carAxesInDoor;
        Quaternion handRotationInDoor, gripAxesInHand;
        readonly Transform[] fingerJoints = new Transform[12];
        float armLength;
        Vector3 start, origin, seat;
        Vector3 reachStart, gripHip, standingHip, standingHipLocal;
        float closerStance, reachDuration, reachWeight;
        Quaternion startFacing, reachFacing;
        bool walkingToDoor, enteringOpenDoor, missingDoor;
        const float BeforePull = 90f, DoorlessEnd = 110f;
        float StartFrame => enteringOpenDoor ? 60f : GripFrame;
        readonly Transform[] blendBones = new Transform[(int)HumanBodyBones.LastBone];
        readonly Quaternion[] standingRotations = new Quaternion[(int)HumanBodyBones.LastBone];
        static readonly Quaternion Facing = Quaternion.Euler(0, 90, 0);
        float approach, duration, seatedRootY, progress;
        AnimatorCullingMode previousCulling;

        BlenderEntryPlayback blender;
        internal bool DirectPlayback => blender != null && blender.PlayingClip;
        internal float Progress => progress;

        internal float GripTime => approach + reachDuration;
        public bool Seated => progress >= .6f;
        internal bool SeatContact => blender != null ? blender.SeatContact : Seated;
        public bool Finished { get; private set; }

        public bool Begin(Transform vehicle, Transform door, WalkingPlayer player, Vector3 seatOffset, bool useBlender = false, bool doorAlreadyOpen = false, bool doorMissing = false)
        {
            missingDoor = doorMissing;
            enteringOpenDoor = doorAlreadyOpen || doorMissing;
            animator = player.animator;
            if (!animator || !animator.isHuman || !animator.HasState(0, Animator.StringToHash(State))) return false;
            AnimationClip doorClip = null;
            AnimationClip clip = null;
            if (useBlender)
            {
                clip = CarAccessClips.EntryBody;
                doorClip = CarAccessClips.EntryDoor;
                if (!doorClip) return false;
            }
            else foreach (var candidate in animator.runtimeAnimatorController.animationClips)
                if (candidate && candidate.name == "Entering Car") { clip = candidate; break; }
            if (!clip) return false;
            car = vehicle;
            walker = player;
            duration = clip.length;
            previousCulling = animator.cullingMode;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (useBlender)
            {
                if (animator.TryGetComponent<EntryFootLift>(out var lift)) lift.Weight = 0;
                blender = new BlenderEntryPlayback(walker, car, door, clip, doorClip, doorAlreadyOpen, doorMissing, seatOffset.z);
                Sample(0);
                return true;
            }
            start = car.InverseTransformPoint(walker.transform.position);
            startFacing = Quaternion.Inverse(car.rotation) * walker.transform.rotation;
            // Measure on the target avatar, so different body proportions and scales work.
            animator.speed = 0;
            animator.Update(0);
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            for (int i = 0; i < blendBones.Length; i++)
                blendBones[i] = animator.GetBoneTransform((HumanBodyBones)i);
            RememberStandingPose();
            if (animator.TryGetComponent<EntryFootLift>(out var footLift)) footLift.Weight = 0;
            driverDoor = door;
            bool vaz = vehicle.TryGetComponent<VehicleInteractions>(out var panels) && panels.useZhiguliDrivingPose;
            // The W140 backrest slopes away from the cushion. Settle the pelvis
            // farther back without moving the wheel, door or pedal targets.
            bool w140 = panels && panels.useW140DrivingPose;
            uaz = panels && panels.useUazDrivingPose;
            seatedBodyOffset = new Vector3(0f, vaz ? -.025f : -.08f, w140 ? .105f : .16f);
            if (uaz) seatedBodyOffset = Vector3.down * .04f;
            backrestAngle = uaz ? 5f : w140 ? 19f : 8f;
            hipAdjustment = panels ? panels.seatedHipAdjustment : Vector3.zero;
            wheelHub = panels ? panels.driverWheel : null;
            wheelWristOffset = panels ? panels.wheelWristOffset : Vector3.zero;
            // Underside of the exterior pull, measured from each closed door mesh.
            var handle = vaz ? new Vector3(-.061f, .115f, -.84f) : new Vector3(-.185f, .059f, -.93f);
            bool zaz = panels && panels.rearEngine && car.Find("ZAZ968M");
            bool cruiser = panels && car.Find("LC80");
            bool zj = panels && car.Find("ZJ");
            bool audi80 = panels && car.Find("Audi80");
            if (audi80) handle = new Vector3(-.014f, -.06f, -.971f);
            if (zj) handle = new Vector3(-.028f, .036f, -.939f);
            if (cruiser) handle = new Vector3(-.03f, .014f, -.84f);
            if (zaz) handle = new Vector3(-.009f, .058f, -.802f);
            handleInDoor = door.InverseTransformPoint(door.position + car.rotation * handle);
            animator.Play(State, 0, StartFrame / LastFrame);
            animator.Update(0);
            gripHip = walker.transform.InverseTransformPoint(hips.position);
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            shoulder = animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
            upperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            elbow = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            knuckles = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            gripPoint = animator.GetBoneTransform(HumanBodyBones.LeftMiddleDistal);
            if (!gripPoint) gripPoint = hand;
            rightArm = new HumanoidLimb(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            leftArm = new HumanoidLimb(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            if (knuckles && gripPoint != hand)
                fingerReach = new HumanoidLimb(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftMiddleDistal);
            armLength = Vector3.Distance(upperArm.position, elbow.position) + Vector3.Distance(elbow.position, hand.position);
            var index = animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
            var little = animator.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
            carAxesInDoor = Quaternion.Inverse(door.rotation) * car.rotation;
            handRotationInDoor = carAxesInDoor * Facing * Quaternion.Inverse(walker.transform.rotation) * hand.rotation;
            pullRotationInDoor = handRotationInDoor;
            if (knuckles && index && little)
            {
                var palm = Quaternion.LookRotation(knuckles.position - hand.position, index.position - little.position);
                var boneInPalm = Quaternion.Inverse(palm) * hand.rotation;
                // Knuckles span the exterior handle. The inside pull faces into the cabin.
                handRotationInDoor = carAxesInDoor * Quaternion.LookRotation(new Vector3(1f, -.32f, .12f), Vector3.forward) * boneInPalm;
                pullRotationInDoor = carAxesInDoor * Quaternion.LookRotation(new Vector3(-.72f, -.32f, .72f), Vector3.up) * boneInPalm;
            }
            var insideWrist = vaz ? new Vector3(.159f, .075f, -.58f) : new Vector3(.045f, .02f, -.64f);
            insideWristInDoor = door.InverseTransformPoint(door.position + car.rotation * insideWrist);
            gripAxesInHand = Quaternion.Inverse(handRotationInDoor) * carAxesInDoor;
            for (int i = 0; i < fingerJoints.Length; i++)
                fingerJoints[i] = animator.GetBoneTransform((HumanBodyBones)((int)HumanBodyBones.LeftIndexProximal + i));
            animator.Play(State, 0, 1f);
            animator.Update(0);
            var wheelAxes = Facing * Quaternion.Inverse(walker.transform.rotation);
            wheelWristFromHip = wheelAxes * (hand.position - animator.GetBoneTransform(HumanBodyBones.Hips).position);
            wheelHandInCar = wheelAxes * hand.rotation;
            var endHip = walker.transform.InverseTransformPoint(animator.GetBoneTransform(HumanBodyBones.Hips).position);
            var hinge = car.InverseTransformPoint(door.position);
            seat = hinge + new Vector3(.34f, -.115f, -.79f) + seatOffset;
            // Floor heights below the hinge at the left and right heel of each model.
            // The W140 cushion extends farther into the footwell.
            var footwellOrigin = seat + Vector3.forward * (vaz ? .20f : .28f);
            if (cruiser)
            {
                leftFoot = new FootPlant(animator, true, new Vector3(-.553f, 0, .39f), wheelAxes, hips, .57f, 30f, true);
                rightFoot = new FootPlant(animator, false, new Vector3(-.339f, 0, .39f), wheelAxes, hips, .57f, 27f, true);
            }
            else if (audi80)
            {
                leftFoot = new FootPlant(animator, true, new Vector3(-.47f, 0, .40f), wheelAxes, hips, .275f, 23f, true);
                rightFoot = new FootPlant(animator, false, new Vector3(-.25f, 0, .40f), wheelAxes, hips, .275f, 20f, true);
            }
            else if (zj)
            {
                leftFoot = new FootPlant(animator, true, new Vector3(-.516f, 0, .39f), wheelAxes, hips, .465f, 27f, true);
                rightFoot = new FootPlant(animator, false, new Vector3(-.305f, 0, .39f), wheelAxes, hips, .465f, 24f, true);
            }
            else if (zaz)
            {
                // Pedal pads at x = -413/-217 mm, mat at 265 mm above the road.
                leftFoot = new FootPlant(animator, true, new Vector3(-.413f, 0, .396f), wheelAxes, hips, .265f, 23f, true);
                rightFoot = new FootPlant(animator, false, new Vector3(-.217f, 0, .396f), wheelAxes, hips, .265f, 20f, true);
            }
            else if (uaz)
            {
                // The sedan take extends beyond the UAZ firewall. Plant each heel
                // on the raised mat and aim the boots at the clutch and accelerator.
                leftFoot = new FootPlant(animator, true, new Vector3(-.564f, 0, .287f), wheelAxes, hips, .546f, 35f, true);
                rightFoot = new FootPlant(animator, false, new Vector3(-.312f, 0, .282f), wheelAxes, hips, .546f, 33f, true);
            }
            else
            {
                leftFoot = new FootPlant(animator, true, footwellOrigin + (vaz ? .02f * Vector3.right : Vector3.zero), wheelAxes, hips, hinge.y - (vaz ? .312f : .471f), vaz ? 22f : 39f);
                rightFoot = new FootPlant(animator, false, footwellOrigin, wheelAxes, hips, hinge.y - (vaz ? .310f : .440f), vaz ? 9f : 33f);
            }
            origin = seat - Facing * endHip;
            seatedRootY = origin.y;
            origin.y = start.y;
            // The clip's first stride is baked into the hips. Its frame of handle
            // contact gives us the actual standing position next to this vehicle.
            var grip = origin + Facing * gripHip;
            float handleX = car.InverseTransformPoint(door.TransformPoint(handleInDoor)).x;
            float roomToPull = Mathf.Max(0f, handleX - grip.x - .72f);
            closerStance = Mathf.Clamp(start.x - grip.x, 0f, enteringOpenDoor ? .3f : Mathf.Min(.20f, roomToPull));
            var stance = new Vector3(grip.x + closerStance, start.y, grip.z);
            // Approach from farther away or along the car. When already close,
            // the transfer of weight outward happens during the reach for the handle.
            reachStart = new Vector3(Mathf.Max(start.x, stance.x), start.y, stance.z);
            float walkDistance = Vector3.Distance(start, reachStart);
            walkingToDoor = walkDistance > .25f;
            approach = walkingToDoor ? walkDistance / Mathf.Max(.4f, walker.walkSpeed) : 0f;
            if (!walkingToDoor) reachStart = start;
            reachFacing = walkingToDoor ? Facing : startFacing;
            reachDuration = enteringOpenDoor ? .18f : Mathf.Clamp(.24f + .36f * Vector3.Distance(reachStart, stance), .24f, .48f);
            if (walkingToDoor)
            {
                animator.Play("Walk", 0, 0);
                animator.SetFloat("Speed", 1);
                animator.speed = 1;
                animator.Update(0);
            }
            Sample(0);
            return true;
        }

        void RememberStandingPose()
        {
            standingHipLocal = hips.localPosition;
            standingHip = walker.transform.InverseTransformPoint(hips.position);
            for (int i = 0; i < blendBones.Length; i++)
                if (blendBones[i]) standingRotations[i] = blendBones[i].localRotation;
        }

        static float Ease(float value, float from, float to) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, value));

        public float Sample(float elapsed)
        {
            if (!car) return 0;
            if (blender != null)
            {
                float doorProgress = blender.Sample(elapsed);
                progress = blender.Progress;
                Finished = progress >= 1f;
                return doorProgress;
            }
            if (elapsed < approach)
            {
                progress = 0f;
                Finished = false;
                float along = elapsed / approach;
                var direction = Vector3.ProjectOnPlane(reachStart - start, Vector3.up);
                var walkFacing = direction.sqrMagnitude > .001f ? Quaternion.LookRotation(direction) : Facing;
                var rotation = Quaternion.Slerp(startFacing, walkFacing, Ease(along, 0, .3f));
                rotation = Quaternion.Slerp(rotation, Facing, Ease(along, .65f, 1));
                walker.transform.SetPositionAndRotation(car.TransformPoint(Vector3.Lerp(start, reachStart, along)), car.rotation * rotation);
                return enteringOpenDoor ? 1f : 0f;
            }
            if (walkingToDoor)
            {
                RememberStandingPose();
                walkingToDoor = false;
            }
            reachWeight = Ease(elapsed, approach, GripTime);
            progress = Mathf.Min(1f, StartFrame / LastFrame + Mathf.Max(0f, elapsed - GripTime) / duration);
            var root = origin;
            float stanceBlend = enteringOpenDoor ? Ease(progress * LastFrame, StartFrame, 82f)
                                                 : Ease(progress * LastFrame, GripFrame, ReleaseFrame);
            root.x += closerStance * (1f - stanceBlend);
            root.y = Mathf.Lerp(start.y, seatedRootY, Ease(progress, .33f, .62f));
            walker.transform.SetPositionAndRotation(car.TransformPoint(root), car.rotation * Facing);
            animator.speed = 0;
            animator.SetFloat("Speed", 0);
            SampleClipPose();
            Finished = progress * LastFrame >= (missingDoor ? DoorlessEnd : LastFrame);
            return DoorTravel.Evaluate(progress * LastFrame);
        }

        void SampleClipPose()
        {
            if (missingDoor && progress * LastFrame > BeforePull)
            {
                // Skip the authored pull as well as the hand correction for it.
                animator.Play(State, 0, BeforePull / LastFrame);
                animator.Update(0);
                RememberStandingPose();
                animator.Play(State, 0, 1f);
                animator.Update(0);
                BlendPose(Ease(progress * LastFrame, BeforePull, DoorlessEnd));
                return;
            }
            animator.Play(State, 0, progress);
            animator.Update(0);
            if (reachWeight >= 1f) return;

            // Rotate about the visible pelvis, not the distant origin of the FBX.
            // Moving the pose and root together avoids a backwards snap on E.
            var firstHip = reachStart + reachFacing * standingHip;
            var lastHip = origin + Facing * gripHip + Vector3.right * closerStance;
            var desiredHip = car.TransformPoint(Vector3.Lerp(firstHip, lastHip, reachWeight));
            walker.transform.rotation = car.rotation * Quaternion.Slerp(reachFacing, Facing, reachWeight);
            BlendPose(reachWeight);
            walker.transform.position += desiredHip - hips.position;
        }

        void BlendPose(float weight)
        {
            hips.localPosition = Vector3.Lerp(standingHipLocal, hips.localPosition, weight);
            for (int i = 0; i < blendBones.Length; i++)
                if (blendBones[i]) blendBones[i].localRotation = Quaternion.Slerp(
                    standingRotations[i], blendBones[i].localRotation, weight);
        }

        void LateUpdate() => ApplyEntryPose();

        internal void ApplyEntryPose()
        {
            if (blender != null) return;
            float frame = progress * LastFrame;
            bool opening = frame > 16f && frame < 53f;
            bool closing = !missingDoor && frame > 91f && frame < 149f;
            bool stepping = frame > 60f;
            if (!car || !driverDoor || !(opening || closing || stepping)) return;
            // Resample the authored pose so paused frames can be evaluated repeatedly.
            SampleClipPose();
            if (closing) ApplyClosingPull(frame);
            else if (opening) ApplyOpeningGrip(frame);
            if (stepping) SettleOnSeat(frame);
            if (enteringOpenDoor)
            {
                float release = missingDoor ? Ease(frame, BeforePull, DoorlessEnd) : Ease(frame, 87f, 103f);
                float tuck = Ease(frame, 60f, 76f) * (1f - release);
                var wrist = leftArm.EndPose;
                wrist.position = hips.position + car.rotation * new Vector3(-.25f, .08f, .19f);
                leftArm.KeepContact(wrist, -car.up - .4f * car.forward, .8f * tuck, tuck);
            }
        }

        void SettleOnSeat(float frame)
        {
            float settled = Ease(frame, 87f, 108f);
            var bodyShift = seatedBodyOffset * settled;
            // Lower the head as it crosses the roof rail, before sliding fully onto the seat.
            bodyShift.y = seatedBodyOffset.y * Ease(frame, 72f, 90f);
            // Settle onto the right hip while the left arm draws the door past the ribs.
            if (!missingDoor) bodyShift.x = .045f * Ease(frame, 111f, 120f) * (1f - Ease(frame, 127f, 139f));
            // Move onto the cushion only after ducking under the roof rail.
            bodyShift += hipAdjustment * settled;
            if (bodyShift.sqrMagnitude > 0f)
            {
                var leftContact = leftArm.EndPose;
                var rightContact = rightArm.EndPose;
                hips.position += car.TransformVector(bodyShift);
                // Keep the original foot timing while settling the upper body earlier.
                float torsoFrame = missingDoor ? Mathf.Lerp(116f, 145f, Mathf.InverseLerp(BeforePull, DoorlessEnd, frame)) : frame;
                var recline = Quaternion.AngleAxis(-backrestAngle * Ease(torsoFrame, 116f, 145f), car.right);
                spine.rotation = recline * spine.rotation;
                if (neck) neck.rotation = Quaternion.Inverse(recline) * neck.rotation;

                var tuckedElbow = car.TransformDirection(new Vector3(.18f, -1f, -.30f));
                float atWheel = Ease(torsoFrame, 125f, 142f);
                if (head) head.rotation = Quaternion.AngleAxis(9f * atWheel, car.right) * head.rotation;
                if (wheelHub && wheelWristOffset != Vector3.zero)
                {
                    // Track the inside door pull until the left hand is free.
                    var left = wheelWristOffset;
                    left.x = -left.x;
                    // The two hands in the source clip have different finger curls.
                    if (uaz) left += new Vector3(.012f, -.012f, .015f);
                    leftContact.position = Vector3.Lerp(leftContact.position,
                        wheelHub.position + car.TransformVector(left), atWheel);
                    rightContact.position = wheelHub.position + car.TransformVector(wheelWristOffset);
                    if (uaz)
                    {
                        leftContact.rotation = Quaternion.AngleAxis(-32f * atWheel, car.forward)
                            * Quaternion.AngleAxis(-18f * atWheel, car.right) * leftContact.rotation;
                        rightContact.rotation = Quaternion.AngleAxis(45f * atWheel, car.forward)
                            * Quaternion.AngleAxis(-9f * atWheel, car.right) * rightContact.rotation;
                    }
                }
                leftArm.KeepContact(leftContact, tuckedElbow, .65f * atWheel, Ease(frame, 87f, 92f));
                rightArm.KeepContact(rightContact, -car.up - .30f * car.forward, .65f * atWheel, atWheel);
            }
            rightFoot.Place(car, frame, 61f, 82f, start.y, settled, bodyShift);
            leftFoot.Place(car, frame, 87f, 107f, start.y, settled, bodyShift);
        }

        struct FootPlant
        {
            readonly HumanoidLimb leg;
            readonly Transform thigh, knee, ankle;
            readonly Vector3 planted;
            readonly Quaternion plantedRotation;
            readonly float soleHeight;
            readonly float lateralKneeBend;

            public FootPlant(Animator rig, bool left, Vector3 footwellOrigin, Quaternion avatarToCar, Transform hips, float floor, float toeLift, bool useAnkleTarget = false)
            {
                var upper = left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg;
                var lower = left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg;
                var foot = left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;
                // There is less room on the door side than towards the console.
                lateralKneeBend = useAnkleTarget ? (left ? -.085f : .085f) : (left ? -.32f : .55f);
                thigh = rig.GetBoneTransform(upper);
                knee = rig.GetBoneTransform(lower);
                ankle = rig.GetBoneTransform(foot);
                var toes = rig.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                // Heel-to-ankle offset of the retargeted boot, scaled with its foot.
                soleHeight = toes ? .75f * Vector3.Distance(ankle.position, toes.position) : .14f;
                planted = useAnkleTarget ? footwellOrigin : footwellOrigin + avatarToCar * (ankle.position - hips.position);
                // Boot pitch changes how far the heel lies below the ankle.
                planted.y = floor + (useAnkleTarget ? (left ? .123f : .121f) : soleHeight);
                plantedRotation = Quaternion.AngleAxis(-toeLift, Vector3.right) * avatarToCar * ankle.rotation;
                leg = new HumanoidLimb(rig, upper, lower, foot);
            }

            public void Place(Transform vehicle, float frame, float lift, float land, float ground, float settled, Vector3 bodyShift)
            {
                var source = vehicle.InverseTransformPoint(ankle.position) - bodyShift;
                float advance = Ease(frame, lift, land);
                var target = Vector3.Lerp(source, planted, advance);
                // Lead with the toe through the doorway, then settle the heel.
                target.z = Mathf.Lerp(source.z, planted.z, Ease(frame, lift, land - 5f));
                target.z -= .20f * advance * (1f - settled);
                float crest = planted.y + .17f;
                float height = Mathf.Lerp(ground + soleHeight, crest, Ease(frame, lift, lift + 8f));
                height = Mathf.Lerp(height, planted.y, Ease(frame, lift + 10f, land));
                target.y = Mathf.Max(target.y, height);
                if (advance <= 0f && target.y <= source.y && bodyShift == Vector3.zero) return;

                var originalRotation = ankle.rotation;
                var originalBend = knee.position - (thigh.position + ankle.position) * .5f;
                // Let the bent knees sit on either side of the steering column.
                float spread = lateralKneeBend * settled;
                var seatedBend = vehicle.TransformDirection(new Vector3(spread, 1f, .25f));
                var bend = Vector3.Slerp(originalBend.normalized, seatedBend.normalized, advance);
                leg.Reach(vehicle.TransformPoint(target), bend, Ease(frame, 60f, 65f));
                ankle.rotation = Quaternion.Slerp(originalRotation, vehicle.rotation * plantedRotation, advance);
            }
        }

        void ApplyClosingPull(float frame)
        {
            float approachWeight = Ease(frame, 91f, 103f);
            float weight = approachWeight * (1f - Ease(frame, 141f, 149f));
            // Start releasing as the latch catches. Bypass the source take's
            // extended hold and join its seated pose once the hand is at the wheel.
            float release = Ease(frame, 125f, 143f);
            var wheelWrist = car.TransformPoint(seat) + car.rotation * wheelWristFromHip;
            var pull = driverDoor.TransformPoint(insideWristInDoor);
            // Approach from inside before the fingers have turned to meet the trim.
            var inward = driverDoor.rotation * carAxesInDoor * Vector3.right;
            float clearance = .09f * Mathf.Sin(Mathf.PI * approachWeight) + .024f * (1f - Ease(frame, 102f, 108f));
            pull += inward * clearance;
            var target = Vector3.Lerp(pull, wheelWrist, release);
            var rotation = Quaternion.Slerp(driverDoor.rotation * pullRotationInDoor, car.rotation * wheelHandInCar, release);
            // A wider doorway needs a small reach from the shoulder before the pull.
            BringShoulderWithinReach(shoulder, target, 20f, weight * (1f - release));
            BringShoulderWithinReach(spine, target, 13f, weight * (1f - release));
            var reachable = upperArm.position + Vector3.ClampMagnitude(target - upperArm.position, armLength * .955f);
            var authoredHand = hand.rotation;
            var pole = car.TransformDirection(new Vector3(.09f, -1f, -.52f));
            leftArm.Reach(reachable, pole, weight);
            hand.rotation = Quaternion.Slerp(authoredHand, rotation, weight);
        }

        void ApplyOpeningGrip(float frame)
        {
            float weight = reachWeight * (1f - Ease(frame, ReleaseFrame, 53f));
            var rotation = driverDoor.rotation * handRotationInDoor;
            ShapeOpeningFingers(hand.rotation * gripAxesInHand, Ease(frame, 23f, GripFrame), weight);
            var fingers = Quaternion.Inverse(hand.rotation) * (gripPoint.position - hand.position);
            var contact = driverDoor.TransformPoint(handleInDoor);
            var wrist = contact - rotation * fingers;
            // Lead with the torso. Keep a little flexion in the elbow as the fingers arrive.
            BringShoulderWithinReach(spine, wrist, 30f, weight);
            BringShoulderWithinReach(shoulder, wrist, 30f, weight);
            var pole = car.TransformDirection(new Vector3(-.45f, -1f, -.20f));
            var originalUpper = upperArm.localRotation;
            var originalElbow = elbow.localRotation;
            var originalHand = hand.localRotation;
            // Stay just short of full extension while approaching the moving handle.
            var reachable = upperArm.position + Vector3.ClampMagnitude(wrist - upperArm.position, armLength * .98f);
            leftArm.Reach(reachable, pole, 1f);
            hand.rotation = rotation;
            if (knuckles && gripPoint != hand)
            {
                var palm = (knuckles.position - hand.position).normalized;
                var forearm = (hand.position - elbow.position).normalized;
                if (Vector3.Angle(forearm, palm) > 40f)
                {
                    // Near the end of the pull the wrist turns with the forearm.
                    // Use the same reachable contact when adjusting the elbow for that turn.
                    var heldContact = gripPoint.position;
                    var direction = Vector3.RotateTowards(forearm, palm, 40f * Mathf.Deg2Rad, 0);
                    hand.rotation = Quaternion.FromToRotation(palm, direction) * hand.rotation;
                    fingerReach.Reach(heldContact, pole, 1f);
                }
            }
            // Supination belongs partly to the forearm. Share the axial turn while
            // keeping the hand at the handle and the wrist joint in place.
            var gripRotation = hand.rotation;
            var forearmAxis = (hand.position - elbow.position).normalized;
            var wristDelta = gripRotation * Quaternion.Inverse(hand.parent.rotation * originalHand);
            float twist = Vector3.Dot(new Vector3(wristDelta.x, wristDelta.y, wristDelta.z), forearmAxis);
            float roll = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(twist, wristDelta.w) * Mathf.Rad2Deg);
            elbow.rotation = Quaternion.AngleAxis(Mathf.Clamp(.55f * roll, -32f, 32f), forearmAxis) * elbow.rotation;
            hand.rotation = gripRotation;
            upperArm.localRotation = Quaternion.Slerp(originalUpper, upperArm.localRotation, weight);
            elbow.localRotation = Quaternion.Slerp(originalElbow, elbow.localRotation, weight);
            hand.localRotation = Quaternion.Slerp(originalHand, hand.localRotation, weight);
        }

        void ShapeOpeningFingers(Quaternion axes, float curl, float weight)
        {
            // Keep each finger in its own plane across the lip. The imported
            // distal joints curl sideways across the neighbouring fingers.
            for (int i = 0; i < fingerJoints.Length; i += 3)
            {
                var proximal = fingerJoints[i];
                var middle = fingerJoints[i + 1];
                var distal = fingerJoints[i + 2];
                if (!proximal || !middle || !distal || distal.childCount == 0) continue;
                var tip = distal.GetChild(0);
                AimFinger(proximal, middle, axes * new Vector3(1f, -.25f, 0), weight);
                AimFinger(middle, distal, axes * new Vector3(1f - .38f * curl, .16f + .68f * curl, 0), weight);
                AimFinger(distal, tip, axes * new Vector3(.8f - .58f * curl, .35f + .65f * curl, 0), weight);
            }
        }

        static void AimFinger(Transform joint, Transform end, Vector3 direction, float weight)
        {
            var swing = Quaternion.FromToRotation(end.position - joint.position, direction);
            joint.rotation = Quaternion.Slerp(Quaternion.identity, swing, weight) * joint.rotation;
        }

        void BringShoulderWithinReach(Transform pivot, Vector3 wrist, float limit, float weight)
        {
            if (!pivot) return;
            var lever = upperArm.position - pivot.position;
            var target = wrist - pivot.position;
            float reach = .925f * armLength;
            if ((wrist - upperArm.position).sqrMagnitude <= reach * reach) return;
            float denominator = 2 * lever.magnitude * target.magnitude;
            if (denominator < .0001f) return;
            float cosine = (lever.sqrMagnitude + target.sqrMagnitude - reach * reach) / denominator;
            float needed = Vector3.Angle(lever, target) - Mathf.Acos(Mathf.Clamp(cosine, -1, 1)) * Mathf.Rad2Deg;
            var axis = Vector3.Cross(lever, target);
            pivot.rotation = Quaternion.AngleAxis(Mathf.Clamp(needed, 0, limit) * weight, axis.normalized) * pivot.rotation;
        }

        public void HoldDrivingPose()
        {
            float speed = animator.speed;
            if (blender != null)
            {
                blender.SampleLastFrame();
                blender.ResetDoor();
                blender = null;
                animator.enabled = false;
                animator.speed = speed;
                StopMotion();
                return;
            }
            Sample(GripTime + duration);
            walker.transform.position += car.TransformPoint(seat) - animator.GetBoneTransform(HumanBodyBones.Hips).position;
            ApplyEntryPose();
            animator.enabled = false;
            animator.speed = speed;
            StopMotion();
        }

        public void StopMotion(bool leaveDoorOpen = false)
        {
            if (blender != null)
            {
                if (!leaveDoorOpen) blender.ResetDoor();
                animator.enabled = true;
                animator.Rebind();
                blender = null;
            }
            car = null;
            if (animator) animator.cullingMode = previousCulling;
        }
    }
}
