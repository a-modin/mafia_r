using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    internal enum StrikeKind { Punch, Kick }

    // First strike enters the fight. Subsequent strikes blend over the looping guard.
    internal sealed class HeroPunch
    {
        // Guard animations can be recreated between strikes. Only started attacks count.
        internal sealed class StrikeHistory
        {
            bool lastWasKick;

            internal bool Begin(StrikeKind kind)
            {
                lastWasKick = kind == StrikeKind.Kick && !lastWasKick;
                return lastWasKick;
            }

            internal void Reset() => lastWasKick = false;
        }

        readonly StrikeHistory history;

        const float OpeningDuration = 1.08f;
        const float FollowUpDuration = .48f;
        const float ReleaseTime = .14f;
        float drawTime;
        float opponentTime = -1f;
        const float GuardDuration = 2f;
        const float ExitDuration = .28f;
        // Mma Kick at 30 fps. Trim the idle ends and keep the step and recovery.
        const float KickStart = 3f / 30f, KickSpeed = 1.5f;
        const float KickDuration = (40f / 30f - KickStart) / KickSpeed;
        const float KickContact = (19f / 30f - KickStart) / KickSpeed;
        readonly AnimationClip left, right, kick, bounce, headHit, bodyHit, kickReaction;
        readonly AnimationClip[] steps;
        const float StepsPerSecond = 2.1f;
        readonly float strideScale;
        float stepPhase;
        Vector3 stepIn;
        float stepInPhase;
        internal void SetStepIn(Vector3 stride, float phase)
        {
            stepIn = stride;
            stepInPhase = phase;
        }
        Vector4 stepWeights;
        AnimationClip reaction;
        readonly Transform root, hips, spine, rearToe;
        readonly HumanoidLimb leadLeg, rearLeg;
        readonly Transform[] bones = new Transform[(int)LastBone];
        readonly Quaternion[] locomotion = new Quaternion[(int)LastBone];
        float openingTime, elapsed, stance, guardTime, guardBlend = 1f;
        readonly Queue<(StrikeKind kind, Quaternion? facing, bool quickRight)> pending = new(2);
        internal int QueuedPlayerStrikes => pending.Count > 0 && pending.Peek().quickRight ? 0 : pending.Count;
        const float LeftRetraction = .09f, RightDraw = .13f;
        internal const float DoubleInterval = LeftRetraction + RightDraw + ReleaseTime;
        internal Quaternion? FollowUpFacing { get; private set; }
        int strikeNumber;
        bool firstStrike = true, useRight, leaving;
        internal Transform ContactBone { get; private set; }
        internal bool StrikeSwing { get; private set; }
        internal float ApproachFraction { get; private set; }
        internal float ContactAge => elapsed - ContactTime;
        internal float AttackRemaining => !Attacking ? 0f : opponentTime >= 0f
            ? WindupRemaining + Duration - ContactTime : Duration - elapsed;
        internal bool Attacking => !Blocking && elapsed < Duration;
        internal bool DrawingStrike => Attacking && opponentTime >= 0f && opponentTime < drawTime;
        internal float WindupRemaining => !Attacking ? 0f : opponentTime >= 0f
            ? Mathf.Max(0f, drawTime + ReleaseTime - opponentTime)
            : Mathf.Max(0f, -ContactAge);
        Vector3? contactTarget;
        VehicleDamage.StrikeHit vehicleHit;
        bool checkedVehicle;
        internal bool IsKick { get; private set; }
        float Duration => firstStrike ? OpeningDuration : IsKick ? KickDuration : FollowUpDuration;
        float ContactTime => IsKick ? KickContact : 13f / 30f - (firstStrike ? 0f : .19f);
        readonly HumanoidLimb leftArm, rightArm;
        float blockWindow;
        float? blockAge;
        internal bool Blocking { get; private set; }

        // Impact may precede the end of the window even if the frame ends after it.
        internal bool BlockingAt(float contactAge)
        {
            if (!blockAge.HasValue) return Blocking;
            float age = blockAge.Value - contactAge;
            return age >= -1e-6f && age <= blockWindow + 1e-6f;
        }
        const float SuccessfulCoverTime = .16f;
        float coverRemaining;
        Vector3 stoppedAt;
        internal Vector3 GuardPoint => (leftArm.EndPose.position + rightArm.EndPose.position) * .5f
                                      - root.up * .07f + root.forward * .04f;
        float blockWeight, retreatProgress = 1f;
        Vector3 retreat;
        const float BlockRecoilTime = .36f;
        float blockRecoil, headDepthAtBlock;
        internal bool RecoilingFromBlock => blockRecoil > 0f;
        const float RecoveryTime = .38f;
        // Approximate the clip's RootT.z travel in humanoid units, before the final reset to guard.
        const float KickRetreatTime = 1f, KickRetreatDistance = 1.03f;
        float kickStoppedAt;
        bool PlayingKickReaction => kickReaction && reaction == kickReaction;
        float recovery;
        Quaternion[] interruptedPose;
        Vector3 interruptedHips;
        internal bool Staggered => recovery > 0f;
        internal bool SteppingBack => retreatProgress < 1f;
        internal bool RecoveryOnly { get; set; }

        public HeroPunch(Animator rig, StrikeKind? opening = StrikeKind.Punch, StrikeHistory history = null)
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
            kickReaction = Resources.Load<AnimationClip>("BoxingKickReaction");
            strikeNumber = opening.HasValue ? 1 : 0;
            this.history = history ?? new StrikeHistory();
            IsKick = opening.HasValue && this.history.Begin(opening.Value);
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

        public void Strike(StrikeKind kind = StrikeKind.Punch, Quaternion? facing = null)
        {
            if (!leaving && !Blocking && !Staggered && pending.Count < 2) pending.Enqueue((kind, facing, false));
        }

        // A new target supersedes taps buffered for the old one. Before contact
        // redirect the paid swing. After contact start the next strike immediately.
        internal bool Redirect(StrikeKind kind)
        {
            if (leaving || Blocking || Staggered || RecoveryOnly) return false;
            pending.Clear();
            BlendInFromCurrentPose();
            if (ContactAge >= 0f) BeginFollowUp(kind);
            else firstStrike = false;
            openingTime = OpeningDuration;
            elapsed = 0f;
            ContactBone = null;
            return true;
        }

        // The left has already connected. Start drawing the right as the left retracts.
        internal void QueueRight()
        {
            pending.Enqueue((StrikeKind.Punch, null, true));
        }

        // A lower stamina setting can invalidate one or both buffered player attacks.
        internal void LimitQueuedStrikes(int available)
        {
            if (available == 0) pending.Clear();
            else if (available == 1 && pending.Count == 2)
            {
                var first = pending.Dequeue();
                pending.Clear();
                pending.Enqueue(first);
            }
        }

        // Only shorten recovery when another strike was requested.
        float ComboInterval => firstStrike ? .49f : IsKick ? .62f : .36f;

        void BeginFollowUp(StrikeKind kind)
        {
            checkedVehicle = false;
            vehicleHit = default;
            coverRemaining = blockRecoil = 0f;
            contactTarget = null;
            IsKick = history.Begin(kind);
            strikeNumber++;
            firstStrike = false;
            if (!IsKick) useRight = !useRight;
        }

        internal void PrepareOpponentStrike(StrikeKind kind)
        {
            if (leaving || Blocking || Staggered) return;
            if (!Attacking)
            {
                BeginFollowUp(kind);
                elapsed = 0f;
            }
            drawTime = FightSettings.DrawTime;
            opponentTime = 0f;
        }

        // Slow the windup from 1.5 to 0.5 times its average speed, without stopping.
        float DrawProgress
        {
            get
            {
                float t = Mathf.Clamp01(opponentTime / drawTime);
                return t * (1.5f - .5f * t);
            }
        }

        // Carry any part of the frame past the windup into the full-speed release.
        // The clip clock also drives the swing sound and hit registration.
        float StrikeDelta(float dt)
        {
            if (opponentTime < 0f) return dt;
            opponentTime += dt;
            float clipTime = (ContactTime - ReleaseTime) * DrawProgress
                           + Mathf.Max(0f, opponentTime - drawTime);
            if (opponentTime >= drawTime + ReleaseTime) opponentTime = -1f;
            return clipTime - elapsed;
        }

        const float ReturnToAction = .14f;
        float finishTime, entryRemaining, withdrawal;
        bool animateGuard, blendToRun;

        internal bool GuardExpiresAfterStrike(float dt) =>
            strikeNumber > 0 && !leaving && !Blocking && !Staggered && !RecoveryOnly &&
            pending.Count == 0 && elapsed + dt >= Duration + GuardDuration;

        internal void BlendInFromCurrentPose()
        {
            CapturePose();
            entryRemaining = ReturnToAction;
        }

        internal void BeginFinish(bool sprinting)
        {
            pending.Clear();
            blendToRun = sprinting;
            if (blendToRun)
            {
                // Capture the visible pose, even mid-block or mid-swing.
                CapturePose();
                return;
            }
            withdrawal = ContactBone ? (IsKick ? .52f : .42f) : 0f;
            animateGuard = withdrawal > 0f || (elapsed >= Duration && !Blocking && !Staggered);
            if (!animateGuard) CapturePose();
        }

        // A knockout still needs the withdrawal. After a miss the strike has
        // already retracted, so go straight into the same animated guard release.
        internal bool AdvanceFinish(float dt, bool moving)
        {
            if (blendToRun)
            {
                // Let the first running stride take over before the arms have fully lowered.
                const float strideTime = .18f, upperBodyTime = .43f;
                finishTime += dt;
                BlendFromPose(finishTime / upperBodyTime, finishTime / strideTime);
                return finishTime >= upperBodyTime;
            }
            finishTime += dt * (moving ? 1.8f : 1f);
            // Let the strike return to the moving guard before relaxing the shoulders.
            float progress = Mathf.InverseLerp(withdrawal, withdrawal + .78f, finishTime);
            if (progress >= 1f) return true;
            if (animateGuard)
            {
                // The captured pose is locomotion. Bring the stance back under
                // the hips a little before the hands reach the sides.
                float legs = Mathf.InverseLerp(Mathf.Max(0f, withdrawal - .1f), withdrawal + .58f, finishTime);
                CapturePose();
                Advance(dt, moving);
                BlendFromPose(1f - progress, 1f - legs);
            }
            else BlendFromPose(progress);
            return false;
        }

        void CapturePose()
        {
            interruptedPose ??= new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                if (bones[i]) interruptedPose[i] = bones[i].localRotation;
            interruptedHips = hips.localPosition;
        }

        public void Interrupt(Vector3 direction, Vector3 point, bool jab = false, bool kicked = false)
        {
            entryRemaining = 0f;
            CapturePose();
            reaction = kicked && kickReaction ? kickReaction :
                IsHeadHit(bones[(int)Head].position, point) ? headHit : bodyHit;
            retreat = direction * (PlayingKickReaction ? KickRetreatDistance * strideScale : jab ? .06f : .23f);
            retreatProgress = 0f;
            kickStoppedAt = float.PositiveInfinity;
            HoldBlock(false);
            coverRemaining = blockRecoil = 0f;
            recovery = PlayingKickReaction ? kickReaction.length : RecoveryTime;
            opponentTime = -1f;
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

        void BlendFromPose(float progress, float? legProgress = null)
        {
            float blend = Mathf.SmoothStep(0f, 1f, progress);
            float legs = legProgress.HasValue ? Mathf.SmoothStep(0f, 1f, legProgress.Value) : blend;
            if (blend >= 1f && legs >= 1f) return;
            hips.localPosition = Vector3.Lerp(interruptedHips, hips.localPosition, legs);
            for (int i = 0; i < bones.Length; i++)
                if (bones[i]) bones[i].localRotation = Quaternion.Slerp(interruptedPose[i], bones[i].localRotation,
                    LowerBody((HumanBodyBones)i) ? legs : blend);
        }

        void Recover(float dt)
        {
            recovery = Mathf.Max(0f, recovery - dt);
            float time = (PlayingKickReaction ? kickReaction.length : RecoveryTime) - recovery;
            BlendFromPose(time / .16f);
            if (PlayingKickReaction)
            {
                float weight = Mathf.SmoothStep(0f, 1f, time / .09f) * Mathf.SmoothStep(0f, 1f, recovery / .24f);
                // Plant the feet again instead of walking in place against a solid object.
                float legs = Mathf.SmoothStep(1f, 0f, (time - kickStoppedAt) / .16f);
                if (weight > 0f) Apply(kickReaction, time, weight, legs);
                if (!Staggered) reaction = null;
                return;
            }
            // Both recordings start in guard. Play the impact and fold over the
            // existing backstep, blending out before the recorded return to idle.
            float recoil = Mathf.SmoothStep(0f, 1f, time / .075f) * Mathf.SmoothStep(0f, 1f, recovery / .19f);
            if (reaction && recoil > 0f)
                Apply(reaction, time * 1.9f, recoil * .8f, 0f);
        }

        public void HoldBlock(bool held, bool timed = false)
        {
            if (RecoveryOnly) return;
            if (held && timed) blockWindow = FightSettings.BlockWindow;
            blockAge = held && timed ? 0f : null;
            Blocking = held;
            if (!held) return;
            leaving = false;
            pending.Clear();
            contactTarget = null;
            elapsed = timed ? Duration : Mathf.Min(elapsed, Duration);
            if (timed) openingTime = OpeningDuration;
        }

        public void Absorb(Vector3 direction)
        {
            if (blockAge.HasValue)
            {
                // Hold only the pose. A new block or counter still works immediately.
                HoldBlock(false);
                coverRemaining = SuccessfulCoverTime;
                if (blockWeight < 1f)
                {
                    float remaining = 1f - blockWeight;
                    blockWeight = 1f;
                    CoverFace(remaining);
                }
            }
            retreat = Vector3.ProjectOnPlane(direction, Vector3.up).normalized * .27f;
            retreatProgress = 0f;
        }

        internal void RecoilFromBlock(Vector3 point)
        {
            stoppedAt = point;
            StopAtGuard(point, 1f);
            blockRecoil = Mathf.Max(0f, BlockRecoilTime - ContactAge);
            headDepthAtBlock = Vector3.Dot(bones[(int)Head].position - root.position, root.forward);
        }

        // Keep the joint bent at the guard. The contact frame is corrected only after hit detection.
        void StopAtGuard(Vector3 point, float weight)
        {
            if (IsKick)
            {
                var boot = leadLeg.EndPose;
                boot.position += point - bones[(int)LeftToes].position;
                var hip = bones[(int)LeftUpperLeg].position;
                var knee = bones[(int)LeftLowerLeg].position;
                float length = Vector3.Distance(hip, knee) + Vector3.Distance(knee, leadLeg.EndPose.position);
                boot.position = hip + Vector3.ClampMagnitude(boot.position - hip, length * .93f);
                leadLeg.KeepContact(boot, root.up + root.forward * .25f, 1f, weight);
            }
            else
            {
                var arm = useRight ? rightArm : leftArm;
                var shoulder = PunchShoulder.position;
                var elbow = bones[(int)(useRight ? RightLowerArm : LeftLowerArm)].position;
                float length = Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, arm.EndPose.position);
                arm.Reach(shoulder + Vector3.ClampMagnitude(point - shoulder, length * .88f), ElbowBend, weight);
            }
        }

        // Rock back over the supporting foot, leaving the fighter within counter range.
        void ApplyBlockRecoil(float dt)
        {
            blockRecoil = Mathf.Max(0f, blockRecoil - dt);
            float elapsedSinceBlock = BlockRecoilTime - blockRecoil;
            float weight = Mathf.SmoothStep(0f, 1f, elapsedSinceBlock / .09f)
                         * Mathf.SmoothStep(0f, 1f, blockRecoil / .27f);
            spine.rotation = Quaternion.AngleAxis((IsKick ? -12f : -19f) * weight, root.right) * spine.rotation;
            // Near the defender, the clip normally surges forward as reach correction fades.
            // Ease out of the actual contact pose, preserving the planted feet.
            float depth = Vector3.Dot(bones[(int)Head].position - root.position, root.forward);
            float shift = Mathf.Min(0f, headDepthAtBlock - .10f * weight - depth);
            if (shift < 0f)
            {
                var lead = leadLeg.EndPose;
                var rear = rearLeg.EndPose;
                hips.position += root.forward * (Mathf.Max(-.31f, shift) * Mathf.SmoothStep(0f, 1f, blockRecoil / .25f));
                if (!IsKick) leadLeg.KeepContact(lead, root.forward, 0f, 1f);
                rearLeg.KeepContact(rear, root.forward, 0f, 1f);
            }
            if (elapsedSinceBlock < .10f)
                StopAtGuard(stoppedAt - root.forward * (.22f * weight), 1f - Mathf.SmoothStep(0f, 1f, elapsedSinceBlock / .10f));
            if (!IsKick)
            {
                var arm = useRight ? rightArm : leftArm;
                var target = PunchShoulder.position + root.forward * .22f + root.right * (PunchSide * .1f);
                arm.Reach(target, ElbowBend, weight);
            }
        }

        internal void StopKickRetreat()
        {
            if (!PlayingKickReaction) return;
            kickStoppedAt = kickReaction.length - recovery;
            retreat = Vector3.zero;
        }

        public Vector3 Retreat(float dt)
        {
            if (retreatProgress >= 1f) return Vector3.zero;
            float before = retreatProgress;
            retreatProgress = Mathf.Min(1f, before + dt / (PlayingKickReaction ? KickRetreatTime : .26f));
            return retreat * (Mathf.SmoothStep(0, 1, retreatProgress) - Mathf.SmoothStep(0, 1, before));
        }

        internal void MaintainGuard()
        {
            if (elapsed > Duration) elapsed = Duration;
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
            FollowUpFacing = null;
            StrikeSwing = false;
            ApproachFraction = 0f;
            if (RecoveryOnly)
            {
                // Blend the last part of the hit directly into locomotion.
                Recover(dt);
                return !Staggered;
            }
            if (!left || !right || !bounce) return true;
            if (blockAge.HasValue)
            {
                if (!Blocking) blockAge = null;
                else
                {
                    blockAge += dt;
                    Blocking = BlockingAt(0f);
                }
            }
            float strikeDt = StrikeDelta(dt);
            openingTime = Mathf.Min(OpeningDuration, openingTime + strikeDt);
            // Once the lead arm has extended, the other hand can start while the
            // feet are still recovering from the opening step.
            float interval = pending.Count > 0 && pending.Peek().quickRight
                ? ContactTime + LeftRetraction : ComboInterval;
            if (pending.Count > 0) elapsed = Mathf.Min(elapsed, interval);
            float previous = elapsed;
            elapsed += strikeDt;
            // Preserve the impact frame even if a slow frame spans both contact and recovery.
            if (pending.Count > 0 && elapsed >= interval && previous >= ContactTime)
            {
                elapsed -= interval;
                previous = 0f;
                var next = pending.Dequeue();
                FollowUpFacing = next.facing;
                BeginFollowUp(next.kind);
                if (next.quickRight)
                {
                    float carry = elapsed;
                    elapsed = opponentTime = 0f;
                    drawTime = RightDraw;
                    elapsed = StrikeDelta(carry);
                }
            }
            // Integrate only the windup of the current strike, including queued follow-ups.
            if (!Blocking && !Staggered && !leaving && previous < ContactTime)
            {
                float progress = Mathf.SmoothStep(0f, 1f, elapsed / ContactTime);
                ApproachFraction = progress - Mathf.SmoothStep(0f, 1f, previous / ContactTime);
            }
            guardTime = Mathf.Repeat(guardTime + dt, bounce.length);
            guardBlend = Mathf.Min(1f, guardBlend + dt / .22f);
            StrikeSwing = !Blocking && previous < ContactTime - .12f && elapsed >= ContactTime - .12f;
            // Frame 13 of the recording is the impact, even at a low frame rate.
            if (!Blocking && elapsed >= ContactTime && previous < ContactTime)
                ContactBone = bones[(int)(IsKick ? LeftToes : useRight ? RightMiddleProximal : LeftMiddleProximal)];
            stance = Mathf.MoveTowards(stance, moving ? 0f : 1f, dt / (moving ? .13f : .22f));
            float idle = elapsed - Duration;
            // AdvanceFinish supplies its own blend over the full guard animation.
            float exit = animateGuard ? 0f : Mathf.Max(0f, idle - (leaving ? 0f : GuardDuration));
            if (exit >= ExitDuration) return true;

            float guardWeight = guardBlend * Mathf.SmoothStep(1, 0, exit / ExitDuration);
            ApplySteps(dt, moving ? localVelocity : Vector3.zero, guardWeight);
            float opening = Mathf.SmoothStep(0, 1, openingTime / .20f)
                          * Mathf.SmoothStep(0, 1, (OpeningDuration - openingTime) / .46f);
            if (opening < 1f && openingTime > .20f)
            {
                Apply(bounce, guardTime, guardWeight, stance);
                // Blend subsequent strikes over the lower ready pose, keeping the high cover distinct.
                var ready = bones[(int)Head].position - root.up * .16f;
                leftArm.Reach(ready + root.forward * .31f - root.right * .19f, -root.up - root.right * .3f, guardWeight);
                rightArm.Reach(ready + root.forward * .21f + root.right * .18f, -root.up + root.right * .3f, guardWeight);
            }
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
            if (RecoilingFromBlock) ApplyBlockRecoil(dt);
            if (Staggered) Recover(dt);
            coverRemaining = Mathf.Max(0f, coverRemaining - dt);
            bool covering = Blocking || coverRemaining > 0f;
            blockWeight = Mathf.MoveTowards(blockWeight, covering ? 1f : 0f, dt / (covering ? .08f : .14f));
            if (blockWeight > 0f) CoverFace(blockWeight);
            if (SteppingBack && stance > 0f && !PlayingKickReaction) Shuffle(retreat, retreatProgress, .055f, rearLeg, leadLeg);
            else if (stepIn != Vector3.zero)
                Shuffle(stepIn, stepInPhase, Mathf.Min(.045f, stepIn.magnitude * .2f), leadLeg, rearLeg);
            if (dt > 0f) stepIn = Vector3.zero;
            if (entryRemaining > 0f)
            {
                entryRemaining = Mathf.Max(0f, entryRemaining - dt);
                BlendFromPose(1f - entryRemaining / ReturnToAction);
            }
            return false;
        }

        void CoverFace(float turn)
        {
            float impact = Mathf.Sin(Mathf.PI * Mathf.Sqrt(retreatProgress));
            spine.rotation = Quaternion.AngleAxis(16f * turn - 6f * impact, root.right) * spine.rotation;
            var head = bones[(int)Head];
            head.rotation = Quaternion.AngleAxis(9f * turn, root.right) * head.rotation;
            var guard = head.position + root.forward * (.18f - .035f * impact) + root.up * .105f;
            var spread = root.right * .075f;
            leftArm.Reach(guard - spread, -root.up - root.right * .18f, blockWeight);
            rightArm.Reach(guard + spread, -root.up + root.right * .18f, blockWeight);
        }

        void Shuffle(Vector3 stride, float progress, float lift, HumanoidLimb first, HumanoidLimb second)
        {
            // Each boot travels the full stride in its own half of the controller's motion.
            void Step(HumanoidLimb leg, float phase)
            {
                var boot = leg.EndPose;
                boot.position += stride * (Mathf.SmoothStep(0f, 1f, phase) - Mathf.SmoothStep(0f, 1f, progress));
                boot.position += Vector3.up * (lift * Mathf.Sin(Mathf.PI * Mathf.Clamp01(phase)));
                leg.KeepContact(boot, root.forward, 0f, stance);
            }
            Step(first, progress * 2f);
            Step(second, progress * 2f - 1f);
        }

        internal void AimAtVehicle(Transform actor)
        {
            if (!ContactBone && (WindupRemaining <= 0f || WindupRemaining > .21f)) return;
            // Sample once to guide the animation, then check again at impact in case the car moved.
            if (!checkedVehicle || ContactBone)
            {
                vehicleHit = VehicleDamage.FindStrike(actor, IsKick);
                checkedVehicle = true;
            }
            if (!vehicleHit.Valid) return;
            var point = vehicleHit.Point;
            var target = point + actor.forward * (IsKick ? .12f : .14f);
            if (IsKick) target += Vector3.up * .06f;
            AimAt(target, target, false);
            // At point blank the animated hand or boot can already be inside the panel.
            // Check the swept reach along the strike instead of just the final fingertip.
            if (!ContactBone) return;
            var delta = point - ContactBone.position;
            if (Vector3.Dot(delta, actor.forward) < .22f &&
                Vector3.ProjectOnPlane(delta, actor.forward).sqrMagnitude < .23f * .23f)
                vehicleHit.Apply(actor.forward, IsKick);
        }

        // Match different heights and shorten the reach if the other boxer steps in.
        internal void AimAt(Vector3 head, Vector3 chest, bool blocked)
        {
            if (contactTarget.HasValue || (elapsed > ContactTime && !ContactBone)) return;
            var target = !IsKick && !blocked && strikeNumber % 3 == 0 ? chest : head;
            if (ContactBone) contactTarget = target;
            GuideStrike(target);
            // Ease into the guard before the contact frame instead of snapping back
            // from an already extended limb. Keep the actual hit test unchanged.
            if (blocked && !ContactBone && ContactAge > -.08f)
                StopAtGuard(head - root.forward * .08f, Mathf.SmoothStep(0f, 1f, 1f + ContactAge / .08f));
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
        float PunchSide => useRight ? 1f : -1f;
        Vector3 ElbowBend => opponentTime >= 0f
            ? -root.forward - root.up * .75f + root.right * (PunchSide * .5f)
            : -root.up + root.right * (PunchSide * .55f);
        Vector3 LoadedFist => opponentTime >= 0f
            ? PunchShoulder.position + root.right * (PunchSide * .12f) + root.forward * .12f - root.up * .07f
            : PunchShoulder.position + root.right * (useRight ? .095f : -.095f)
                            + root.forward * .16f + root.up * .12f;

        void DrawShoulderBack(float load)
        {
            // The opening and mirrored clips start with different shoulder angles.
            // Turn to a common stance while keeping the gaze on the opponent.
            var across = bones[(int)RightUpperArm].position - bones[(int)LeftUpperArm].position;
            var target = Quaternion.AngleAxis(PunchSide * 36f, root.up) * root.right;
            float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(across, root.up), target, root.up);
            var head = bones[(int)Head];
            var gaze = head.rotation;
            spine.rotation = Quaternion.AngleAxis(yaw * load, root.up) * spine.rotation;
            head.rotation = gaze;

            var guard = head.position + root.forward * .22f - root.right * (PunchSide * .11f);
            var otherArm = useRight ? leftArm : rightArm;
            otherArm.Reach(guard, -root.up - root.right * (PunchSide * .18f), load);
        }

        void ShapePunch()
        {
            float phase = PunchPhase;
            if ((opponentTime < 0f && phase < -.24f) || phase > .14f) return;
            var arm = useRight ? rightArm : leftArm;
            // Draw the striking shoulder and fist back together for a beat,
            // keeping the other hand up. Both the opener and combos use this.
            // Ease the shoulder into the draw without flattening the last part of the motion.
            float draw = DrawProgress;
            float load = opponentTime >= 0f ? draw * draw * (2f - draw)
                                           : Mathf.SmoothStep(0f, 1f, (phase + .24f) / .10f);
            load *= Mathf.SmoothStep(0f, 1f, (-phase - .035f) / .10f);
            if (load > 0f)
            {
                if (opponentTime >= 0f) DrawShoulderBack(load);
                else spine.rotation = Quaternion.AngleAxis(PunchSide * 12f * load, root.up) * spine.rotation;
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
            if (!vehicleHit.Valid)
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
            if (motion == kickReaction)
            {
                // MoveBoxingStep owns travel, even when an obstacle stops the capsule.
                // Remove that same curve from the pose and let both feet lift freely.
                float travel = Mathf.SmoothStep(0f, KickRetreatDistance, retreatProgress) * strideScale;
                offset = new Vector3(0, .007f, travel / root.lossyScale.y - .022f);
            }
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
