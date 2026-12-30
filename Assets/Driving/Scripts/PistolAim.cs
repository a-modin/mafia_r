using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // Solve after the locomotion clip and camera follow have both advanced.
    internal sealed class PistolAim
    {
        const float BarrelHeight = 1.4f;
        readonly Transform root, hand, index, middle, little;
        readonly HumanoidLimb arm, support;
        readonly PistolLeg leftLeg, rightLeg;
        readonly Transform leftHand, leftIndex, leftLittle, leftMiddle;
        readonly Animator animator;
        readonly WalkingPlayer hero;
        float lowered;
        Vector3 localSight;
        const float LowerSeconds = .10f, RaiseSeconds = .18f;
        const float EdgeSeconds = .06f, EdgePixels = 5f;
        Vector2 lastContact;
        float contactHeight, poseHeight, fromHeight, blendTime, blendDuration, offTargetTime;
        bool poseLevel, blending;
        const float Grasp = .26f;
        internal bool InHand => hero.Gun.DrawAmount >= Grasp;
        internal bool TurningToAim { get; private set; }
        internal bool ReadyToAim => hero.Gun.WantsAim && !hero.Gun.SwitchingWeapon && !TurningToAim && lowered == 0f;
        readonly Transform hips, spine, leftShoulder, rightShoulder, head;
        readonly Quaternion headRest;
        readonly int layer;
        static readonly int Side = Animator.StringToHash("AimSide");
        static readonly int Forward = Animator.StringToHash("AimForward");
        static readonly int Rate = Animator.StringToHash("AimRate");
        readonly Transform[] fingers = new Transform[12], supportFingers = new Transform[12];
        internal readonly Transform Weapon;
        readonly Transform muzzle, slide;
        const float Recovery = .26f;
        float recoilTime = Recovery;
        float kick, armKick;
        bool levelAim;
        internal Vector3 ShotDirection
        {
            get
            {
                if (!hasTarget) return Weapon.forward;
                if (levelAim)
                {
                    var heading = Vector3.ProjectOnPlane(Target - Pivot, Vector3.up);
                    return heading.sqrMagnitude > .001f ? heading.normalized : root.forward;
                }
                var toTarget = Target - Muzzle;
                return (blending || kick > 0f) && Vector3.Dot(toTarget, Weapon.forward) > 0f
                    ? toTarget.normalized : Weapon.forward;
            }
        }
        internal Transform Shooter => root;
        internal Vector3 Pivot => root.position + Vector3.up * BarrelHeight;
        internal Vector3 Muzzle => muzzle.position;
        internal Vector3 Target { get; private set; }
        bool hasTarget;
        readonly System.Collections.Generic.List<MeshRenderer> doorParts = new();
        internal readonly BulletTrace Trace = new();
        RaycastHit[] hits = new RaycastHit[8];
        internal Vector2 Reticle { get; private set; }
        bool stick;
        internal bool AimAhead { get; private set; }

        internal void ResetSight()
        {
            AimAhead = true;
            stick = true;
            TurningToAim = hasTarget = blending = false;
            blendDuration = 0f;
        }

        const float ScreenHeightsPerSecond = 1.2f;

        internal PistolAim(WalkingPlayer hero, GameObject prefab)
        {
            this.hero = hero;
            root = hero.transform;
            var rig = animator = hero.animator;
            layer = rig.GetLayerIndex("Pistol");
            leftLeg = new PistolLeg(rig, LeftUpperLeg, LeftLowerLeg, LeftFoot, LeftToes);
            rightLeg = new PistolLeg(rig, RightUpperLeg, RightLowerLeg, RightFoot, RightToes);
            hips = rig.GetBoneTransform(Hips);
            spine = rig.GetBoneTransform(Spine);
            leftShoulder = rig.GetBoneTransform(LeftUpperArm);
            rightShoulder = rig.GetBoneTransform(RightUpperArm);
            head = rig.GetBoneTransform(Head);
            headRest = Quaternion.Inverse(root.rotation) * head.rotation;
            arm = new HumanoidLimb(rig, RightUpperArm, RightLowerArm, RightHand);
            support = new HumanoidLimb(rig, LeftUpperArm, LeftLowerArm, LeftHand);
            leftHand = rig.GetBoneTransform(LeftHand);
            leftIndex = rig.GetBoneTransform(LeftIndexProximal);
            leftLittle = rig.GetBoneTransform(LeftLittleProximal);
            leftMiddle = rig.GetBoneTransform(LeftMiddleProximal);
            hand = rig.GetBoneTransform(RightHand);
            for (int i = 0; i < fingers.Length; i++)
            {
                fingers[i] = rig.GetBoneTransform(RightIndexProximal + i);
                supportFingers[i] = rig.GetBoneTransform(LeftIndexProximal + i);
            }
            index = fingers[0];
            middle = fingers[3];
            little = fingers[9];

            Weapon = CreateWeapon(prefab, root);
            muzzle = Weapon.Find("Muzzle");
            slide = Weapon.Find("Slide");
        }

        internal static readonly Vector3 GripOffset = new(-.035f, .072f, .089f);

        internal static Transform CreateWeapon(GameObject prefab, Transform owner)
        {
            var weapon = Object.Instantiate(prefab, owner, false).transform;
            // Fit the TT to the hands without changing its size in the model viewer.
            weapon.localScale = Vector3.one * 1.2f;
            return weapon;
        }

        internal static void Grip(Transform[] joints, Vector3 hinge, float indexCurl, float weight = 1f)
        {
            for (int i = 0; i < joints.Length; i++)
            {
                if (!joints[i]) continue;
                float bend = i < 3 ? (i == 0 ? 20 : 54) * indexCurl : (i % 3 == 1 ? 90 : 65);
                var curl = Quaternion.AngleAxis(bend, hinge);
                joints[i].localRotation = weight >= 1f ? curl : Quaternion.Slerp(joints[i].localRotation, curl, weight);
            }
        }

        internal void Aim(Camera view, Vector2 look, Vector2 pointer, bool mouseMoved, bool mouseAvailable, float dt)
        {
            if (hero.RunningWithPistol) return;
            var bounds = view.pixelRect;
            if (AimAhead)
            {
                // Project at barrel height so camera tilt and follow lag cannot
                // turn the player toward the previous screen-space cursor.
                float reach = Mathf.Clamp(view.orthographicSize * .45f, 1.5f, 6f);
                Target = Pivot + root.forward * reach;
                Reticle = view.WorldToScreenPoint(Target);
                if (look.sqrMagnitude <= .01f && !(mouseMoved && mouseAvailable))
                {
                    levelAim = poseLevel = hasTarget = true;
                    localSight = Vector3.forward * reach;
                    poseHeight = 0f;
                    return;
                }
                AimAhead = false;
            }
            if (look.sqrMagnitude > .01f)
            {
                if (!stick) Reticle = mouseAvailable ? pointer : bounds.center;
                stick = true;
                // Keep small corrections slow and allow a fast sweep at full deflection.
                var input = Vector2.ClampMagnitude(look, 1f);
                Reticle += input * (input.magnitude * ScreenHeightsPerSecond * bounds.height * dt);
            }
            else if (mouseMoved && mouseAvailable) stick = false;

            if (stick)
                Reticle = new Vector2(Mathf.Clamp(Reticle.x, bounds.xMin, bounds.xMax - 1f),
                    Mathf.Clamp(Reticle.y, bounds.yMin, bounds.yMax - 1f));
            else if (mouseAvailable) Reticle = pointer;

            var pivot = Pivot;
            if (!stick && !mouseAvailable) return;
            var ray = view.ScreenPointToRay(Reticle);
            Target = Cast(ray, view.farClipPlane, out var hit, out _) ? hit.point : ray.GetPoint(view.farClipPlane);
            // The W140 chassis box sits about 20 cm above the bonnet. Aiming at
            // that box sends shallow shots over the surface visible under the cursor.
            if (hit.collider && !hit.collider.isTrigger && hit.collider.GetComponentInParent<VehicleInteractions>() is { } car &&
                car.panels.Length > 4 && car.panels[4])
            {
                var panel = car.panels[4];
                if (!panel.gameObject.activeInHierarchy && car.TryGetComponent<VehicleDamage>(out var damage) && damage.PhysicalHood)
                    panel = damage.PhysicalHood.transform;
                float distance = hit.distance + .65f;
                if (panel.TryGetComponent<MeshRenderer>(out var hood) && !TrafficBodyBatch.Hidden(hood) && MeshPick.Closer(hood, ray, ref distance) &&
                    distance >= hit.distance - .25f) Target = ray.GetPoint(distance);
            }
            // Aim at the visible pose, including limbs outside the movement capsule.
            var aimedCar = hit.collider ? hit.collider.GetComponentInParent<VehicleController>() : null;
            var people = Trace.Sweep(ray, Vector3.Distance(ray.origin, Target), root, peopleOnly: true, aimedCar: aimedCar);
            if (people.Count != 0) Target = people[0].hit.point;
            // Empty terrain sets the heading only. Intersect at gun height so the
            // sight line passes through the cursor even with a tilted camera.
            levelAim = people.Count == 0 && hit.collider && IsGround(hit.collider);
            if (levelAim && new Plane(Vector3.up, pivot).Raycast(ray, out float distanceToSight))
                Target = ray.GetPoint(distanceToSight);
            UpdateSight(ray, pivot, dt);
            hasTarget = true;
        }

        // Keep the actual hit for the shot. Only the animated sight moves between
        // depths on the camera ray, so lateral input is never buffered.
        void UpdateSight(Ray ray, Vector3 pivot, float dt)
        {
            if (!levelAim)
            {
                lastContact = Reticle;
                contactHeight = Target.y - pivot.y;
                offTargetTime = 0f;
            }
            else offTargetTime += dt;
            bool hold = levelAim && hasTarget && !poseLevel && offTargetTime < EdgeSeconds &&
                (Reticle - lastContact).sqrMagnitude <= EdgePixels * EdgePixels;
            bool nextLevel = levelAim && !hold;
            float height = nextLevel ? 0f : contactHeight;
            if (hasTarget && nextLevel != poseLevel)
            {
                fromHeight = poseHeight;
                blendDuration = height < fromHeight ? LowerSeconds : RaiseSeconds;
                blendTime = 0f;
            }
            poseLevel = nextLevel;
            blendTime += dt;
            bool moving = blendTime < blendDuration;
            poseHeight = moving ? Mathf.SmoothStep(fromHeight, height, blendTime / blendDuration) : height;
            blending = hold || moving;
            var sight = Target - pivot;
            if (blending)
            {
                float delta = poseHeight - sight.y;
                sight += Mathf.Abs(ray.direction.y) > .05f ? ray.direction * (delta / ray.direction.y) : Vector3.up * delta;
                // A virtual point passing inside the arms must not flip the barrel.
                if (sight.sqrMagnitude < 1f) sight = sight.normalized;
            }
            FaceSight(sight, dt);
        }

        void FaceSight(Vector3 sight, float dt)
        {
            var facing = Vector3.ProjectOnPlane(sight, Vector3.up);
            if (facing.sqrMagnitude > .001f && (hero.Gun.SwitchingWeapon || lowered > 0f || TurningToAim))
            {
                // Keep the arms in front of the turning torso even when the reticle is behind it.
                // Finish a late change of heading before allowing a shot.
                TurningToAim = hero.TurnForWeapon(facing, dt) > 0f;
                localSight = new Vector3(0f, sight.y, facing.magnitude);
                return;
            }
            TurningToAim = false;
            if (facing.sqrMagnitude > .001f) root.rotation = Quaternion.LookRotation(facing);
            localSight = root.InverseTransformDirection(sight);
        }

        internal void AlignCloseShot()
        {
            // A target at the player's feet can still be behind the muzzle during
            // the first frames of lowering. Finish the pose before emitting that shot.
            if (!blending || levelAim || Vector3.Dot(Target - Muzzle, Weapon.forward) > 0f) return;
            blending = false;
            blendDuration = 0f;
            poseHeight = contactHeight;
            FaceSight(Target - Pivot, 0f);
            Pose();
        }

        bool IsGround(Collider surface)
        {
            if (hero.Arena && hero.Arena.IsFloor(surface)) return true;
            // StreetGround builds its paving and snow tiles directly under the workshop.
            return surface is MeshCollider && surface.transform.parent &&
                surface.transform.parent.TryGetComponent<Streets.StreetWorkshop>(out _);
        }

        // Both the camera ray and the moving bullet must skip the shooter's capsule.
        internal bool Cast(Ray ray, float distance, out RaycastHit nearest, out MeshRenderer doorPart, bool doors = true)
        {
            // PhysX omits sensors containing the ray origin. Look back one door
            // diagonal for the broad phase only, then test the actual flight segment.
            float back = doors ? 2f : 0f;
            var probe = new Ray(ray.GetPoint(-back), ray.direction);
            int count;
            while ((count = Physics.RaycastNonAlloc(probe, hits, distance + back, Physics.DefaultRaycastLayers,
                doors ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore)) == hits.Length)
                System.Array.Resize(ref hits, hits.Length * 2);
            nearest = default;
            doorPart = null;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                hit.distance -= back;
                Component panelRoot = hit.collider.GetComponentInParent<PhysicalLid>();
                if (!panelRoot) panelRoot = BulletTrace.Substation(hit.collider);
                if (hit.distance < 0 && !hit.collider.isTrigger && !panelRoot) continue;
                if (hit.collider.transform.IsChildOf(root)) continue;
                if (nearest.collider && hit.distance >= nearest.distance) continue;
                if (doors && BulletTrace.Person(hit.collider)) continue;
                MeshRenderer part = null;
                if (hit.collider.isTrigger || panelRoot)
                {
                    // Door sensors and bent lid boxes enclose empty space.
                    if (!panelRoot)
                    {
                        var car = hit.collider.GetComponentInParent<VehicleInteractions>();
                        if (!car || !car.IsSwingingDoor(hit.collider)) continue;
                    }
                    Transform panel = panelRoot ? panelRoot.transform : hit.collider.transform;
                    panel.GetComponentsInChildren(doorParts);
                    float limit = nearest.collider ? nearest.distance : distance + .00001f;
                    foreach (var candidate in doorParts)
                    {
                        if (panelRoot is CourtyardPropSnow && candidate.TryGetComponent<SubstationApron>(out _)) continue;
                        if (TrafficBodyBatch.Hidden(candidate) || BulletMarks.IsGlassFilm(candidate)) continue;
                        if (!MeshPick.Closer(candidate, ray, ref limit, out var normal)) continue;
                        hit.normal = normal;
                        part = candidate;
                    }
                    if (!part) continue;
                    hit.distance = limit;
                    hit.point = ray.GetPoint(limit);
                }
                nearest = hit;
                doorPart = part;
            }
            return nearest.collider;
        }

        internal bool ShowReticle(bool mouseAvailable) => stick || mouseAvailable;

        internal void ReleasePose()
        {
            if (!animator.isActiveAndEnabled || !animator.isInitialized || layer < 0) return;
            if (!Weapon.gameObject.activeSelf && animator.GetLayerWeight(layer) == 0f) return;
            animator.SetLayerWeight(layer, 0f);
            // Restore the base pose now, including bones adjusted by aiming IK last frame.
            animator.Update(0f);
        }

        internal void AnimateMovement(bool active, Vector3 velocity, float walkSpeed, float dt)
        {
            if (!active)
            {
                hasTarget = blending = false;
                blendDuration = 0f;
                localSight = Vector3.zero;
            }
            bool lower = !hero.Gun.WantsAim;
            if (lower) TurningToAim = false;
            lowered = active ? Mathf.MoveTowards(lowered, lower ? 1f : 0f, dt / (lower ? .16f : .2f)) : 0f;
            if (!animator.isActiveAndEnabled || !animator.isInitialized) return;
            // Fade to the exact same base layer as unarmed locomotion.
            float weight = active ? Ease(.18f, .9f) * (1f - Mathf.SmoothStep(0f, 1f, lowered)) : 0f;
            animator.SetLayerWeight(layer, weight);
            if (weight == 0f) return;

            // The input axes follow the camera, but the clips are relative to the gun.
            bool stopped = velocity.sqrMagnitude < .0001f;
            var local = stopped ? Vector3.zero : root.InverseTransformDirection(velocity);
            var stride = Vector2.ClampMagnitude(new Vector2(local.x, local.z) / walkSpeed, 1f);
            animator.SetFloat(Side, stride.x, .06f, dt);
            animator.SetFloat(Forward, stride.y, .06f, dt);
            // Use actual ground speed so acceleration, braking and walls affect both gait and cadence.
            float speed = velocity.magnitude;
            float longitudinal = Mathf.Abs(stride.normalized.y);
            float walkStride = Mathf.Lerp(1.2f, local.z > 0f ? 1.85f : 1.45f, longitudinal);
            float cadence = Mathf.Clamp(Mathf.Min(speed, walkSpeed) / walkStride, .6f, 2.4f);
            // The retargeted idle shifts both feet. Hold its phase while the
            // direction weights blend back to idle. Aim and recoil still run in Pose.
            if (stopped) animator.SetFloat(Rate, 0f);
            else animator.SetFloat(Rate, Mathf.Lerp(1f, cadence, stride.magnitude), .06f, dt);
        }

        internal PistolReload Reload { get; private set; }
        internal void BindReload(PistolAmmo ammo, Transform parent) =>
            Reload = new PistolReload(ammo, parent, Weapon, animator.GetBoneTransform(Hips), slide);

        internal void Recoil() => recoilTime = 0f;

        internal void AdvanceRecoil(float dt, bool slideLocked)
        {
            if (recoilTime >= Recovery && !slideLocked && slide.localPosition == Vector3.zero) return;
            recoilTime = Mathf.Min(recoilTime + dt, Recovery);
            // The slide closes while the arms are still recovering.
            float Pulse(float peak, float end) => recoilTime < peak
                ? Mathf.SmoothStep(0f, 1f, recoilTime / peak)
                : Mathf.SmoothStep(1f, 0f, (recoilTime - peak) / (end - peak));
            // The muzzle rises first. Both elbows absorb the impulse a beat later.
            kick = Pulse(.041f, Recovery);
            armKick = Pulse(.064f, .235f);
            float travel = slideLocked && recoilTime >= .035f ? 1f : Pulse(.035f, .115f);
            var position = Vector3.back * (.036f * travel);
            slide.localPosition = recoilTime < Recovery || slideLocked ? position :
                Vector3.MoveTowards(slide.localPosition, position, dt * .9f);
        }

        // Some retargeted strides bend the knee behind the hip-to-ankle line.
        // Keep the clip's ankle position and correct only the bend plane and toe direction.
        sealed class PistolLeg
        {
            readonly HumanoidLimb leg;
            readonly Transform hip, knee, foot, toe;

            internal PistolLeg(Animator rig, HumanBodyBones upper, HumanBodyBones lower,
                HumanBodyBones ankle, HumanBodyBones toes)
            {
                leg = new HumanoidLimb(rig, upper, lower, ankle);
                hip = rig.GetBoneTransform(upper);
                knee = rig.GetBoneTransform(lower);
                foot = rig.GetBoneTransform(ankle);
                toe = rig.GetBoneTransform(toes);
            }

            internal void Correct(Transform root)
            {
                var axis = (foot.position - hip.position).normalized;
                var forward = Vector3.ProjectOnPlane(root.forward, axis).normalized;
                var bend = Vector3.ProjectOnPlane(knee.position - hip.position, axis).normalized;
                var rotation = foot.rotation;
                float alignment = Vector3.Dot(bend, forward);
                if (alignment < .65f)
                {
                    var side = bend - forward * alignment;
                    leg.Reach(foot.position, forward * Mathf.Max(.86f, -alignment) + side, 1f);
                    foot.rotation = rotation;
                }
                if (!toe) return;
                // The toe joint is below the ankle even with the sole level.
                var direction = root.InverseTransformDirection((toe.position - foot.position).normalized);
                var flat = new Vector2(direction.x, direction.z);
                float yaw = Mathf.Atan2(flat.x, Mathf.Max(.2f, flat.y)) * Mathf.Rad2Deg;
                float pitch = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
                var limited = Quaternion.Euler(-Mathf.Min(pitch, -6f), Mathf.Clamp(yaw, -48f, 48f), 0f) * Vector3.forward;
                foot.rotation = root.rotation * Quaternion.FromToRotation(direction, limited) * Quaternion.Inverse(root.rotation) * rotation;
            }
        }

        float Ease(float from, float to) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, hero.Gun.DrawAmount));

        // Clear the belt vertically before rotating the muzzle forward. The same
        // hip-relative arc runs backwards when holstering, even during a stride.
        void DrawFromBelt(ref Vector3 grip, ref Quaternion rotation, float present)
        {
            float lift = Ease(Grasp, .64f);
            float turn = Ease(.41f, .73f);
            var belt = hips.position + root.rotation * new Vector3(
                .235f + .035f * Mathf.Sin(Mathf.PI * lift) - .085f * turn,
                .075f + .215f * lift, .065f + .045f * lift + .185f * turn);
            var angle = root.rotation * Quaternion.Euler(82f - 63f * turn, 9f - 12f * turn, -9f + 6f * turn);
            grip = Vector3.Lerp(belt, grip, present);
            rotation = Quaternion.Slerp(angle, rotation, present);
        }

        internal void Pose()
        {
            float carry = Mathf.SmoothStep(0f, 1f, lowered);
            float present = Ease(.52f, 1f);
            float poseWeight = 1f - carry * (1f - Reload.Weight);
            float bodyWeight = Ease(.12f, .84f) * poseWeight;
            if (carry < 1f && InHand)
            {
                leftLeg.Correct(root);
                rightLeg.Correct(root);
            }
            var pivot = Pivot;
            var baseSpine = spine.rotation;
            // Lower from the previous sight angle, even if the sprint starts while looking down.
            var poseTarget = pivot + root.TransformDirection(localSight);
            // A cursor between the shooter and muzzle must never turn the gun backwards.
            bool tracking = hasTarget && (!levelAim || blending) && poseTarget != pivot;
            var forward = tracking ? (poseTarget - pivot).normalized : root.forward;
            // Correct the animated shoulder line before solving either arm. Measure
            // the current lean so extra pose evaluations cannot accumulate pitch.
            var across = rightShoulder.position - leftShoulder.position;
            spine.rotation = Quaternion.FromToRotation(across, root.right) * spine.rotation;
            float down = Mathf.Clamp01(-forward.y);
            var torso = (leftShoulder.position + rightShoulder.position) * .5f - spine.position;
            float pitch = Mathf.Atan2(Vector3.Dot(torso, root.forward), torso.y) * Mathf.Rad2Deg;
            float lean = 4f + 18f * down * down;
            spine.rotation = Quaternion.AngleAxis(lean - pitch, root.right) * spine.rotation;

            spine.rotation = Quaternion.Slerp(baseSpine, spine.rotation, bodyWeight);

            // Look from the head, independently of weapon recoil and locomotion.
            var sight = tracking ? poseTarget - head.position : root.forward;
            float gaze = Mathf.Atan2(-sight.y, Mathf.Max(.01f, Vector3.Dot(sight, root.forward))) * Mathf.Rad2Deg;
            gaze = Mathf.Lerp(gaze, 0f, carry);
            gaze = Mathf.Lerp(gaze, 34f, Reload.Glance * .52f);
            // This rig's neutral face points slightly above the horizon.
            const float faceOffset = 14f;
            var look = root.rotation * Quaternion.Euler(faceOffset + Mathf.Clamp(gaze, -35f, 72f), 0f, 0f) * headRest;
            head.rotation = Quaternion.Slerp(head.rotation, look, bodyWeight);

            // On a steep shot, put the elbows ahead of the chest and aim the
            // forearms from there. The grip sits above the line of the wrists.
            float close = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, .95f, down));
            var gripTarget = pivot + forward * .54f;
            if (close > 0f)
            {
                var shoulders = (leftShoulder.position + rightShoulder.position) * .5f;
                var elbows = shoulders + root.forward * .245f - Vector3.up * .175f;
                var line = (poseTarget - elbows).normalized;
                var raised = elbows + Vector3.Cross(line, root.right) * .08f;
                gripTarget = Vector3.Lerp(gripTarget, raised + (poseTarget - raised).normalized * .36f, close);
            }
            var aimLine = tracking ? poseTarget - gripTarget : forward;
            if (aimLine.sqrMagnitude < .0001f) aimLine = forward;
            var rotation = Quaternion.LookRotation(aimLine, Vector3.Cross(aimLine, root.right));
            var handOffset = Vector3.Lerp(GripOffset,
                new Vector3(-.022f, .072f, .106f), Reload.Weight);
            var lift = Quaternion.Euler(-13f * kick, 0f, 0f);
            gripTarget += rotation * new Vector3(0f, .041f * kick + .032f * armKick, -.065f * armKick);
            rotation *= lift;
            // Let both arms swing with the locomotion clip. Only orient the grip at the right wrist.
            var forearm = hand.position - animator.GetBoneTransform(RightLowerArm).position;
            float swing = Mathf.Clamp(Vector3.Dot(forearm.normalized, root.forward), 0f, 1f);
            var carryRotation = root.rotation * Quaternion.Euler(78f - 35f * swing, 8f, -8f);
            rotation = Quaternion.Slerp(rotation, carryRotation, carry);
            Reload.Hold(ref gripTarget, ref rotation);
            if (present < 1f) DrawFromBelt(ref gripTarget, ref rotation, present);
            var wrist = gripTarget - rotation * handOffset;
            var elbowBend = Vector3.Lerp(Vector3.down - root.forward * (down * down),
                -(rotation * Vector3.forward), close);
            float relaxed = Mathf.Max(carry, Reload.Weight);
            float aimBlend = Mathf.Max(1f - present, relaxed);
            elbowBend = Vector3.Lerp(elbowBend, Vector3.down - root.forward * .45f, relaxed);
            var outward = root.right * (Mathf.Lerp(.6f, .32f, close * (1f - carry)) + .18f * armKick);
            var tucked = -root.forward + root.right * .48f - Vector3.up * .32f;
            float reach = Ease(0f, Grasp);
            arm.Reach(wrist, Vector3.Lerp(tucked, elbowBend + outward, present),
                reach * Mathf.Lerp(1f, poseWeight, present));
            if (middle && index && little)
            {
                var palm = Quaternion.LookRotation(middle.position - hand.position, index.position - little.position);
                hand.rotation = Quaternion.Slerp(hand.rotation, rotation * Quaternion.Inverse(palm) * hand.rotation, reach);
                var hinge = hand.InverseTransformDirection(rotation * Vector3.down);
                Grip(fingers, hinge, 1f - .9f * aimBlend, Ease(.12f, Grasp));
            }
            var grip = hand.position + rotation * handOffset;
            if (tracking && (poseTarget - grip).sqrMagnitude > .0001f)
                rotation = Quaternion.Slerp(Quaternion.LookRotation(poseTarget - grip, rotation * Vector3.up) * lift,
                    rotation, aimBlend);
            Weapon.SetPositionAndRotation(grip, rotation);
            var supportWrist = grip + rotation * new Vector3(-.063f, -.092f, -.074f);
            var supportPalm = rotation * Quaternion.Euler(0, 9, 0);
            Reload.Support(ref supportWrist, ref supportPalm);
            // Bring the free hand to the chest first, then meet the moving grip.
            float join = Ease(.52f, .82f);
            var chest = hips.position + root.rotation * new Vector3(-.14f, .265f, .25f);
            supportWrist = Vector3.Lerp(chest, supportWrist, join);
            float supportWeight = Ease(.18f, .56f) * Mathf.Lerp(1f, poseWeight, present);
            var supportBend = Vector3.Lerp(Vector3.down - root.right * .55f, elbowBend - outward, join);
            support.Reach(supportWrist, supportBend, supportWeight);
            float palmWeight = supportWeight * join;
            if (palmWeight == 0f) return;
            if (leftIndex && leftLittle && leftMiddle)
            {
                var palm = Quaternion.LookRotation(leftMiddle.position - leftHand.position,
                    leftIndex.position - leftLittle.position);
                leftHand.rotation = Quaternion.Slerp(leftHand.rotation, supportPalm * Quaternion.Inverse(palm) * leftHand.rotation, palmWeight);
                var hinge = leftHand.InverseTransformDirection(supportPalm * Vector3.up);
                float curl = Reload.FingerCurl;
                for (int i = 0; i < supportFingers.Length; i++)
                    if (supportFingers[i]) supportFingers[i].localRotation = Quaternion.Slerp(supportFingers[i].localRotation,
                        Quaternion.AngleAxis((i % 3 == 0 ? 16 : 54) * curl, hinge), palmWeight);
            }
        }

        internal void Draw()
        {
            if (Event.current.type != EventType.Repaint) return;
            float x = Mathf.Round(Reticle.x), y = Mathf.Round(Screen.height - Reticle.y);
            var old = GUI.color;
            void Bar(float dx, float dy, float w, float h)
            {
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(x+dx-1,y+dy-1,w+2,h+2), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(x+dx,y+dy,w,h), Texture2D.whiteTexture);
            }
            Bar(-11,-1,7,2);
            Bar(4,-1,7,2);
            Bar(-1,-11,2,7);
            Bar(-1,4,2,7);
            Bar(-1,-1,2,2);
            GUI.color = old;
        }
    }
}
