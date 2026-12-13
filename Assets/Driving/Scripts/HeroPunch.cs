using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    internal enum StrikeKind { Punch, Kick }

    // First strike enters the fight. Subsequent strikes blend over the looping guard.
    internal sealed class HeroPunch
    {
        const float OpeningDuration = 1.08f;
        const float FollowUpDuration = .48f;
        const float GuardDuration = 2f;
        const float ExitDuration = .28f;
        // Mma Kick at 30 fps. Trim the idle ends and keep the step and recovery.
        const float KickStart = 3f / 30f, KickSpeed = 1.5f;
        const float KickDuration = (40f / 30f - KickStart) / KickSpeed;
        const float KickContact = (19f / 30f - KickStart) / KickSpeed;
        readonly AnimationClip left, right, kick, bounce, headHit, bodyHit;
        readonly AnimationClip[] steps;
        const float StepsPerSecond = 2.1f;
        readonly float strideScale;
        float stepPhase;
        Vector4 stepWeights;
        AnimationClip reaction;
        readonly Transform root, hips, spine, rearToe;
        readonly HumanoidLimb leadLeg, rearLeg;
        readonly Transform[] bones = new Transform[(int)LastBone];
        readonly Quaternion[] locomotion = new Quaternion[(int)LastBone];
        float openingTime, elapsed, stance, guardTime, guardBlend = 1f;
        readonly Queue<StrikeKind> pending = new(2);
        int strikeNumber;
        bool firstStrike = true, useRight, leaving;
        internal Transform ContactBone { get; private set; }
        internal bool StrikeSwing { get; private set; }
        internal float ContactAge => elapsed - ContactTime;
        internal bool Attacking => !Blocking && elapsed < Duration;
        internal float WindupRemaining => Attacking ? Mathf.Max(0f, -ContactAge) : 0f;
        Vector3? contactTarget;
        bool IsKick { get; set; }
        float Duration => firstStrike ? OpeningDuration : IsKick ? KickDuration : FollowUpDuration;
        float ContactTime => IsKick ? KickContact : 13f / 30f - (firstStrike ? 0f : .19f);
        readonly HumanoidLimb leftArm, rightArm;
        internal bool Blocking { get; private set; }
        float blockWeight, retreatProgress = 1f;
        Vector3 retreat;
        const float RecoveryTime = .38f;
        float recovery;
        Quaternion[] interruptedPose;
        Vector3 interruptedHips;
        internal bool Staggered => recovery > 0f;
        internal bool SteppingBack => retreatProgress < 1f;
        internal bool RecoveryOnly { get; set; }

        public HeroPunch(Animator rig, StrikeKind? opening = StrikeKind.Punch)
        {
            left = Resources.Load<AnimationClip>("Boxing");
            right = Resources.Load<AnimationClip>("BoxingRight");
            kick = Resources.Load<AnimationClip>("BoxingKick");
            bounce = Resources.Load<AnimationClip>("BoxingBounce");
            strideScale = rig.humanScale * rig.transform.lossyScale.y;
            steps = new[] {
                Resources.Load<AnimationClip>("BoxingStepForward"),
                Resources.Load<AnimationClip>("BoxingStepBack"),
                Resources.Load<AnimationClip>("BoxingStepLeft"),
                Resources.Load<AnimationClip>("BoxingStepRight")
            };
            headHit = Resources.Load<AnimationClip>("BoxingHeadHit");
            bodyHit = Resources.Load<AnimationClip>("BoxingBodyHit");
            strikeNumber = opening.HasValue ? 1 : 0;
            IsKick = opening == StrikeKind.Kick;
            root = rig.transform;
            for (int i = 0; i < bones.Length; i++)
                bones[i] = rig.GetBoneTransform((HumanBodyBones)i);
            hips = bones[(int)Hips];
            spine = bones[(int)Spine];
            rearToe = bones[(int)RightToes];
            leadLeg = new HumanoidLimb(rig, LeftUpperLeg, LeftLowerLeg, LeftFoot);
            rearLeg = new HumanoidLimb(rig, RightUpperLeg, RightLowerLeg, RightFoot);
            // Solve to the same knuckle that registers the hit, including when the elbow bends.
            leftArm = new HumanoidLimb(rig, LeftUpperArm, LeftLowerArm, bones[(int)LeftMiddleProximal] ? LeftMiddleProximal : LeftHand);
            rightArm = new HumanoidLimb(rig, RightUpperArm, RightLowerArm, bones[(int)RightMiddleProximal] ? RightMiddleProximal : RightHand);
            stance = rig.GetCurrentAnimatorStateInfo(0).IsName("Idle") && !rig.IsInTransition(0) ? 1f : 0f;
            if (!opening.HasValue || IsKick)
            {
                // Skip the opening lunge. The first punch will still be a left.
                firstStrike = false;
                useRight = true;
                openingTime = OpeningDuration;
                elapsed = IsKick ? 0f : FollowUpDuration;
                guardBlend = 0f;
            }
        }

        static bool LowerBody(HumanBodyBones bone) =>
            bone <= RightFoot || bone == LeftToes || bone == RightToes;

        public void Strike(StrikeKind kind = StrikeKind.Punch)
        {
            if (!leaving && !Blocking && !Staggered && pending.Count < 2) pending.Enqueue(kind);
        }

        public void Interrupt(Vector3 direction, Vector3 point)
        {
            // Cancel both the current swing and buffered input, but blend from the
            // actual pose at impact so an extended arm doesn't snap to guard.
            interruptedPose ??= new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                if (bones[i]) interruptedPose[i] = bones[i].localRotation;
            interruptedHips = hips.localPosition;
            reaction = IsHeadHit(bones[(int)Head].position, point) ? headHit : bodyHit;
            retreat = direction * .23f;
            retreatProgress = 0f;
            recovery = RecoveryTime;
            pending.Clear();
            IsKick = false;
            strikeNumber = 0;
            ContactBone = null;
            contactTarget = null;
            leaving = firstStrike = false;
            useRight = true;
            openingTime = OpeningDuration;
            elapsed = FollowUpDuration;
            guardBlend = 1f;
        }

        internal static bool IsHeadHit(Vector3 head, Vector3 point) => point.y >= head.y - .10f;

        void Recover(float dt)
        {
            recovery = Mathf.Max(0f, recovery - dt);
            float time = RecoveryTime - recovery;
            float blend = Mathf.SmoothStep(0f, 1f, time / .16f);
            if (blend < 1f)
            {
                hips.localPosition = Vector3.Lerp(interruptedHips, hips.localPosition, blend);
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i]) bones[i].localRotation = Quaternion.Slerp(interruptedPose[i], bones[i].localRotation, blend);
            }
            // Both recordings start in guard. Play the impact and fold over the
            // existing backstep, blending out before the recorded return to idle.
            float recoil = Mathf.SmoothStep(0f, 1f, time / .075f) * Mathf.SmoothStep(0f, 1f, recovery / .19f);
            if (reaction && recoil > 0f)
                Apply(reaction, time * 1.9f, recoil * .8f, 0f);
        }

        public void HoldBlock(bool held)
        {
            if (RecoveryOnly) return;
            Blocking = held;
            if (!held) return;
            leaving = false;
            pending.Clear();
            contactTarget = null;
            elapsed = Mathf.Min(elapsed, Duration);
        }

        public void Absorb(Vector3 direction)
        {
            retreat = Vector3.ProjectOnPlane(direction, Vector3.up).normalized * .27f;
            retreatProgress = 0f;
        }

        public Vector3 Retreat(float dt)
        {
            if (retreatProgress >= 1f) return Vector3.zero;
            float before = retreatProgress;
            retreatProgress = Mathf.Min(1f, before + dt / .26f);
            return retreat * (Mathf.SmoothStep(0, 1, retreatProgress) - Mathf.SmoothStep(0, 1, before));
        }

        public void LeaveGuard()
        {
            if (leaving || Staggered) return;
            pending.Clear();
            leaving = true;
            elapsed = Mathf.Min(elapsed, Duration);
        }

        // Each clip contains one complete shuffle. Use its recorded displacement
        // to keep the controller and the feet at the same cadence on diagonals.
        float StepRate(Vector3 velocity, out Vector4 weights)
        {
            int side = velocity.x < 0 ? 2 : 3;
            int straight = velocity.z < 0 ? 1 : 0;
            float Stride(int i) => steps[i].averageSpeed.magnitude * steps[i].length * strideScale;
            weights = Vector4.zero;
            weights[side] = Mathf.Abs(velocity.x) / Stride(side);
            weights[straight] = Mathf.Abs(velocity.z) / Stride(straight);
            float rate = weights[side] + weights[straight];
            if (rate > 0f) weights /= rate;
            return rate;
        }

        public float StepSpeed(Vector3 direction) => StepsPerSecond / StepRate(direction.normalized, out _);

        void ApplySteps(float dt, Vector3 velocity, float weight)
        {
            if (weight <= 0f || (stance >= 1f && velocity == Vector3.zero))
            {
                stepWeights = Vector4.zero;
                stepPhase = 0f;
                return;
            }
            float rate = StepRate(velocity, out var target);
            if (rate > .01f)
            {
                stepWeights = stepWeights == Vector4.zero ? target :
                    Vector4.MoveTowards(stepWeights, target, dt * 10f);
                stepPhase = Mathf.Repeat(stepPhase + rate * dt, 1f);
            }
            // Blend the clips at a shared phase, including during a direction reversal.
            float total = 1f - weight;
            for (int i = 0; i < steps.Length; i++)
            {
                if (stepWeights[i] <= .001f) continue;
                float contribution = weight * stepWeights[i];
                total += contribution;
                var clip = steps[i];
                Apply(clip, stepPhase * clip.length, contribution / total, 1f, stepping: true);
            }
        }

        public bool Advance(float dt, bool moving, Vector3 localVelocity = default)
        {
            ContactBone = null;
            StrikeSwing = false;
            if (RecoveryOnly)
            {
                // Blend the last part of the hit directly into locomotion.
                Recover(dt);
                return !Staggered;
            }
            if (!left || !right || !bounce) return true;
            openingTime = Mathf.Min(OpeningDuration, openingTime + dt);
            // Once the lead arm has extended, the other hand can start while the
            // feet are still recovering from the opening step.
            float interval = firstStrike ? .52f : Duration;
            if (pending.Count > 0) elapsed = Mathf.Min(elapsed, interval);
            float previous = elapsed;
            elapsed += dt;
            while (pending.Count > 0 && elapsed >= interval)
            {
                elapsed -= interval;
                contactTarget = null;
                previous = 0f;
                IsKick = pending.Dequeue() == StrikeKind.Kick;
                strikeNumber++;
                firstStrike = false;
                if (!IsKick) useRight = !useRight;
                interval = Duration;
            }
            guardTime = Mathf.Repeat(guardTime + dt, bounce.length);
            guardBlend = Mathf.Min(1f, guardBlend + dt / .22f);
            StrikeSwing = !Blocking && previous < ContactTime - .12f && elapsed >= ContactTime - .12f;
            // Frame 13 of the recording is the impact, even at a low frame rate.
            if (!Blocking && elapsed >= ContactTime && previous < ContactTime)
                ContactBone = bones[(int)(IsKick ? LeftToes : useRight ? RightMiddleProximal : LeftMiddleProximal)];
            stance = Mathf.MoveTowards(stance, moving ? 0f : 1f, dt / (moving ? .13f : .22f));
            float idle = elapsed - Duration;
            float exit = Mathf.Max(0f, idle - (leaving ? 0f : GuardDuration));
            if (exit >= ExitDuration) return true;

            float guardWeight = guardBlend * Mathf.SmoothStep(1, 0, exit / ExitDuration);
            ApplySteps(dt, moving ? localVelocity : Vector3.zero, guardWeight);
            float opening = Mathf.SmoothStep(0, 1, openingTime / .20f)
                          * Mathf.SmoothStep(0, 1, (OpeningDuration - openingTime) / .46f);
            if (opening < 1f && openingTime > .20f)
                Apply(bounce, guardTime, guardWeight, stance);
            if (opening > 0f) Apply(left, openingTime, opening, stance);
            if (IsKick && elapsed < KickDuration)
            {
                float weight = Mathf.SmoothStep(0, 1, elapsed / .13f)
                             * Mathf.SmoothStep(0, 1, (KickDuration - elapsed) / .17f);
                Apply(kick, KickStart + elapsed * KickSpeed, weight, 1f);
                // Straighten the knee through the peak even when sparring in the air.
                leadLeg.Extend(root.forward + root.up * .65f, KickExtension);
            }
            else if (!firstStrike && elapsed < FollowUpDuration)
            {
                // Use just the fast part of the straight. Mirroring the legs as
                // well would switch the lead foot on every punch.
                float weight = Mathf.SmoothStep(0, 1, elapsed / .19f)
                             * Mathf.SmoothStep(0, 1, (FollowUpDuration - elapsed) / .19f);
                ApplyFollowUp(weight);
            }
            if (!IsKick && !Blocking && Attacking) ShapePunch();
            // Finish the withdrawal even when the other boxer has already fallen.
            if (contactTarget.HasValue) GuideStrike(contactTarget.Value);
            if (Staggered) Recover(dt);
            blockWeight = Mathf.MoveTowards(blockWeight, Blocking ? 1f : 0f, dt / .14f);
            if (blockWeight > 0f) CoverFace();
            if (SteppingBack && stance > 0f) StepBack();
            return false;
        }

        void CoverFace()
        {
            float impact = Mathf.Sin(Mathf.PI * Mathf.Sqrt(retreatProgress));
            spine.rotation = Quaternion.AngleAxis(8f * blockWeight - 6f * impact, root.right) * spine.rotation;
            var head = bones[(int)Head];
            head.rotation = Quaternion.AngleAxis(5f * blockWeight, root.right) * head.rotation;
            var guard = head.position + root.forward * (.21f - .045f * impact) + root.up * .055f;
            var spread = root.right * .095f;
            leftArm.Reach(guard - spread, -root.up - root.right * .18f, blockWeight);
            rightArm.Reach(guard + spread, -root.up + root.right * .18f, blockWeight);
        }

        void StepBack()
        {
            // The back boot lands first, then the lead boot catches up with the capsule.
            void Step(HumanoidLimb leg, float phase)
            {
                var boot = leg.EndPose;
                boot.position += retreat * (Mathf.SmoothStep(0f, 1f, phase) - Mathf.SmoothStep(0f, 1f, retreatProgress));
                boot.position += Vector3.up * (.055f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(phase)));
                leg.KeepContact(boot, root.forward, 0f, stance);
            }
            Step(rearLeg, retreatProgress * 2f);
            Step(leadLeg, retreatProgress * 2f - 1f);
        }

        // Match different heights and shorten the reach if the other boxer steps in.
        internal void AimAt(Vector3 head, Vector3 chest, bool blocked)
        {
            if (contactTarget.HasValue || (elapsed > ContactTime && !ContactBone)) return;
            var target = !IsKick && !blocked && strikeNumber % 3 == 0 ? chest : head;
            if (ContactBone) contactTarget = target;
            GuideStrike(target);
        }

        float KickExtension => ContactBone ? 1f :
            Mathf.SmoothStep(1f, 0f, (Mathf.Abs(elapsed - KickContact) - .025f) / .125f);

        void GuideKick(Vector3 target)
        {
            float blend = Mathf.SmoothStep(1f, 0f, Mathf.Abs(elapsed - KickContact) / .21f);
            if (ContactBone) blend = 1f;
            if (blend <= 0f) return;
            var thigh = bones[(int)LeftUpperLeg];
            var boot = leadLeg.EndPose;
            var toe = bones[(int)LeftToes];
            var goal = target - root.forward * .12f - root.up * .06f;
            var ankle = goal - (toe.position - boot.position);

            // At close range sit back over the supporting foot instead of
            // folding the kicking knee or pushing the boot through the head.
            var support = rearLeg.EndPose;
            var leg = boot.position - thigh.position;
            var knee = bones[(int)LeftLowerLeg];
            float length = Vector3.Distance(thigh.position, knee.position) + Vector3.Distance(knee.position, boot.position);
            var delta = ankle - thigh.position;
            float reach = Mathf.Sqrt(Mathf.Max(0f, length * length -
                Vector3.ProjectOnPlane(delta, root.forward).sqrMagnitude));
            float shift = Mathf.Clamp(Vector3.Dot(delta, root.forward) - reach, -.31f, .14f);
            hips.position += root.forward * (shift * blend);
            rearLeg.KeepContact(support, root.forward, 0f, 1f);
            var turn = Quaternion.FromToRotation(leg, ankle - thigh.position);
            thigh.rotation = Quaternion.Slerp(Quaternion.identity, turn, KickExtension) * thigh.rotation;
            bones[(int)LeftFoot].rotation = boot.rotation;
        }

        float PunchPhase => ContactBone ? 0f : elapsed - ContactTime;
        Transform PunchShoulder => bones[(int)(useRight ? RightUpperArm : LeftUpperArm)];
        Vector3 ElbowBend => -root.up + root.right * (useRight ? .55f : -.55f);
        Vector3 LoadedFist => PunchShoulder.position + root.right * (useRight ? .095f : -.095f)
                            + root.forward * .16f + root.up * .12f;

        void ShapePunch()
        {
            float phase = PunchPhase;
            if (phase < -.24f || phase > .14f) return;
            var arm = useRight ? rightArm : leftArm;
            float side = useRight ? 1f : -1f;
            // Draw the striking shoulder and fist back together for a beat,
            // keeping the other hand up. Both the opener and combos use this.
            float load = Mathf.SmoothStep(0f, 1f, (phase + .24f) / .10f)
                       * Mathf.SmoothStep(0f, 1f, (-phase - .035f) / .10f);
            if (load > 0f)
            {
                spine.rotation = Quaternion.AngleAxis(side * 12f * load, root.up) * spine.rotation;
                arm.Reach(LoadedFist, ElbowBend, load);
            }
            // The arm also follows through when there is no target.
            float extension = Mathf.SmoothStep(1f, 0f, (Mathf.Abs(phase) - .02f) / .105f);
            arm.Extend(root.forward + root.up * .13f, extension);
        }

        void GuideStrike(Vector3 target)
        {
            if (IsKick)
            {
                GuideKick(target);
                return;
            }
            float phase = PunchPhase;
            float progress = Mathf.SmoothStep(1f, 0f, Mathf.Abs(phase) / (phase < 0f ? .135f : .19f));
            float weight = Mathf.SmoothStep(1f, 0f, (Mathf.Abs(phase) - .105f) /
                (phase < 0f ? .055f : firstStrike ? .29f : .12f));
            if (weight <= 0f) return;
            var toward = Vector3.ProjectOnPlane(target - root.position, Vector3.up).normalized;
            if (Vector3.Dot(root.forward, toward) < .9f) return;
            var arm = useRight ? rightArm : leftArm;
            var knuckle = target - toward * .14f;
            var shoulder = PunchShoulder;
            var elbow = bones[(int)(useRight ? RightLowerArm : LeftLowerArm)];
            float reach = Vector3.Distance(shoulder.position, elbow.position)
                        + Vector3.Distance(elbow.position, arm.EndPose.position);
            // Fit the reach by shifting weight between planted boots. At short
            // range the shoulder moves back instead of folding the elbow.
            var lead = leadLeg.EndPose;
            var rear = rearLeg.EndPose;
            var offset = knuckle - shoulder.position;
            float along = Vector3.Dot(offset, toward);
            float depth = Mathf.Sqrt(Mathf.Max(0f, reach * reach - (offset.sqrMagnitude - along * along)));
            float shift = Mathf.Clamp(along - depth, -.36f, .14f) * progress;
            float tilt = Mathf.Clamp(shift * 44f, -12f, 6f);
            var before = shoulder.position;
            spine.rotation = Quaternion.AngleAxis(tilt, root.right) * spine.rotation;
            float hipShift = shift - Vector3.Dot(shoulder.position - before, toward);
            hips.position += toward * Mathf.Clamp(hipShift, -.25f, .14f);
            leadLeg.KeepContact(lead, root.forward, 0f, 1f);
            rearLeg.KeepContact(rear, root.forward, 0f, 1f);
            // Guide the fist up to the target on the way out, rather than
            // swinging an already straight arm up through the opponent.
            arm.Reach(Vector3.Lerp(LoadedFist, knuckle, progress), ElbowBend, weight);
            arm.Extend(knuckle - shoulder.position, Mathf.SmoothStep(1f, 0f, Mathf.Abs(phase) / .045f));
        }

        void ApplyFollowUp(float weight)
        {
            var lead = leadLeg.EndPose;
            var rear = rearLeg.EndPose;
            Apply(useRight ? right : left, .19f + elapsed, weight, 0f);

            // Share the shoulder turn with the pelvis without dragging the boots
            // or overwriting the running stride.
            float turn = weight * stance;
            if (turn > 0f)
            {
                var chest = spine.rotation;
                hips.rotation = Quaternion.AngleAxis((useRight ? -27f : 12f) * turn, root.up) * hips.rotation;
                spine.rotation = chest;
                leadLeg.KeepContact(lead, root.forward, 0f, 1f);
                rearLeg.KeepContact(rear, root.forward, 0f, 1f);
            }

            // The recording aims across a long step. In guard the feet stay closer together.
            var arm = bones[(int)(useRight ? RightUpperArm : LeftUpperArm)];
            arm.rotation = Quaternion.AngleAxis((useRight ? 9f : -9f) * weight, root.up)
                         * Quaternion.AngleAxis(-8f * weight, root.right) * arm.rotation;
        }

        void Apply(AnimationClip motion, float time, float weight, float legWeight, bool stepping = false)
        {
            var position = hips.position;
            var spineRotation = spine.rotation;
            for (int i = 0; i < bones.Length; i++)
                if (bones[i]) locomotion[i] = bones[i].localRotation;

            // Sample the humanoid clip on the hero without changing the controller state.
            root.GetLocalPositionAndRotation(out var localPosition, out var localRotation);
            motion.SampleAnimation(root.gameObject, time);
            root.SetLocalPositionAndRotation(localPosition, localRotation);
            if (motion == bounce)
            {
                // The hero's longer forearms bring both fists together after retargeting.
                var open = Quaternion.AngleAxis(12f, root.forward);
                bones[(int)LeftLowerArm].rotation = open * bones[(int)LeftLowerArm].rotation;
                bones[(int)RightLowerArm].rotation = Quaternion.Inverse(open) * bones[(int)RightLowerArm].rotation;
            }
            CloseFist(LeftHand, LeftLowerArm, LeftThumbProximal, -1f);
            CloseFist(RightHand, RightLowerArm, RightThumbProximal, 1f);
            var strikeRotation = spine.rotation;
            // Centre the step around the capsule. The rear toe supports the lunge.
            // Offsets are in the unscaled hero's model space.
            // Keep the bounce's recorded vertical motion, including heel lifts.
            float lift = rearToe ? .025f - root.InverseTransformPoint(rearToe.position).y : .042f;
            var offset = motion == bounce ? new Vector3(0, .007f, -.022f) : new Vector3(0, lift, -.135f);
            // SampleAnimation includes the FBX translation. The controller already
            // traveled this distance, so retain only the within-step sway.
            if (stepping)
            {
                offset = new Vector3(0, .023f, -.09f);
                offset -= motion.averageSpeed * (time * strideScale / root.lossyScale.y);
            }
            // Shorten the recorded step into the kick to fit close sparring range.
            if (motion == kick)
                offset.z = -.035f - .12f * Mathf.SmoothStep(0, 1, (time - .16f) / .18f)
                                        * Mathf.SmoothStep(0, 1, (1.24f - time) / .22f);
            if (motion == bounce) offset.y += .065f * (1f - weight);
            var planted = hips.position + root.TransformVector(offset);
            hips.position = Vector3.Lerp(position, planted, weight * legWeight);
            for (int i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                if (!bone || bone == spine) continue;
                float blend = LowerBody((HumanBodyBones)i) ? weight * legWeight : weight;
                // The source neck snaps much farther back on the retargeted rigs.
                if (motion == headHit && (bone == bones[(int)Neck] || bone == bones[(int)Head]))
                    blend *= .60f;
                bone.localRotation = Quaternion.Slerp(locomotion[i], bone.localRotation, blend);
            }
            // The hips keep turning with the stride. Preserve the clip's upper-body heading.
            spine.rotation = Quaternion.Slerp(spineRotation, strikeRotation, weight);
            if (legWeight > 0f && weight < 1f && (motion == bounce || openingTime < .20f))
            {
                // Lift the trailing boot while stepping into and out of the wider stance.
                var boot = rearLeg.EndPose;
                boot.position += root.TransformVector(0, .14f * weight * (1f - weight) * stance, 0);
                rearLeg.KeepContact(boot, root.forward, 0f, 1f);
            }
        }

        // The retargeted wrists bend down on TripoHero. Keep the forearm roll
        // from the recording and line up the middle knuckle with the forearm.
        void CloseFist(HumanBodyBones wrist, HumanBodyBones elbow, HumanBodyBones thumb, float side)
        {
            var hand = bones[(int)wrist];
            int first = (int)thumb;
            var index = bones[first + 3];
            var middle = bones[first + 6];
            var little = bones[first + 12];
            if (!index || !middle || !little) return;
            var axis = (hand.position - bones[(int)elbow].position).normalized;
            hand.rotation = Quaternion.FromToRotation(middle.position - hand.position, axis) * hand.rotation;
            var across = Vector3.ProjectOnPlane(little.position - index.position, axis).normalized;
            var hinge = hand.InverseTransformDirection(across) * side;
            for (int i = 3; i < 15; i++)
            {
                var joint = bones[first + i];
                if (!joint) continue;
                float curl = i % 3 == 0 ? 85f : i % 3 == 1 ? 97f : 63f;
                joint.localRotation = Quaternion.AngleAxis(curl, hinge);
            }
            var inward = Vector3.Cross(across, axis) * side;
            for (int i = 0; i < 3; i++)
            {
                var joint = bones[first + i];
                if (!joint) continue;
                var dir = i == 0 ? inward + .78f * axis - .35f * across : across + .2f * axis;
                joint.rotation = Quaternion.FromToRotation(joint.up, dir) * joint.rotation;
            }
        }
    }
}
