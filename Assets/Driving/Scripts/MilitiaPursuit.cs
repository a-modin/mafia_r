using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(VehicleController))]
    public sealed class MilitiaPursuit : MonoBehaviour
    {
        VehicleInput player;
        VehicleController car;
        Transform lastTarget;
        readonly List<Vector3> trail = new(96);
        readonly RaycastHit[] hits = new RaycastHit[24];
        float stalled, reverseTime, reverseSteer, passSide, contactRecovery;

        internal MilitiaPursuit Partner { get; private set; }
        internal bool Interceptor { get; private set; }
        MilitiaPursuit primary;
        int slot;
        bool SecondPass => slot == 2 && primary;
        const float PassingOffset = 3.3f;
        const float AttackSpeed = 10f; // m/s
        float normalTorque;
        float laneSide, catchUp, restartDelay;
        bool merging;
        float waiting, blockedTime, lostTime, rejoinGrace;
        readonly Plane[] viewPlanes = new Plane[6];
        Vector3 bypassPoint, bypassForward;
        float bypassTime;

        static Transform Target(VehicleInput driver) =>
            driver.vehicle ? driver.vehicle.transform : driver.walker ? driver.walker.transform : null;

        static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

        internal static bool TryFindSpawn(VehicleInput driver, out Pose pose, int slot = 1, Pose[] reserved = null,
            Plane[] outsideView = null, float maxReturn = 70f)
        {
            pose = default;
            var target = Target(driver);
            if (!target) return false;
            Physics.SyncTransforms();
            bool returning = outsideView != null;
            Vector3 forward = Flat(target.forward).normalized;
            if (returning && driver.vehicle)
            {
                // Re-enter behind the direction of travel, including a drift or a reverse.
                var motion = Flat(driver.vehicle.body.linearVelocity);
                if (motion.sqrMagnitude > 9f) forward = motion.normalized;
            }
            if (forward == Vector3.zero) forward = Vector3.forward;
            var side = Vector3.Cross(Vector3.up, forward) * PassingOffset;
            if (returning)
            {
                // Sweep out from the player. The camera may be zoomed out, rotated,
                // or looking ahead, so use its actual frustum for every candidate.
                for (int meters = 14; meters <= maxReturn; meters += 2)
                {
                    var approach = target.position - forward * meters;
                    // Give the two attackers separate run-ups before either needs to steer.
                    var flank = slot == 0 || slot == 3 ? -side : side;
                    // Stagger support behind them when the camera leaves enough room.
                    float stagger = slot == 2 || slot == 3 ? 12f : 6f;
                    if (slot >= 2 && meters + 2 <= maxReturn && InView(outsideView, approach + forward * stagger)) continue;
                    if ((slot == 2 || slot == 3) && TrySpot(approach + flank * 1.9f, forward, meters, out pose)) return true;
                    if (slot >= 2 && TrySpot(approach, forward, meters, out pose)) return true;
                    if (TrySpot(approach + flank, forward, meters, out pose) ||
                        TrySpot(approach - flank, forward, meters, out pose)) return true;
                    if (slot < 2 && TrySpot(approach, forward, meters, out pose)) return true;
                    // Find a way around traffic or a bend before trying farther out.
                    for (int i = 1; i <= 6; i++)
                    {
                        float yaw = ((i + 1) / 2) * (i % 2 == 0 ? -22.5f : 22.5f);
                        var direction = Quaternion.AngleAxis(yaw, Vector3.up) * forward;
                        if (TrySpot(target.position - direction * meters, direction, meters, out pose)) return true;
                    }
                }
                return false;
            }
            // Stagger the two flanks and leave the centre for the rear car.
            if (slot == 0 || slot == 2 || slot == 3)
            {
                float depth = slot == 3 ? 18f : 10f;
                var behind = target.position - forward * depth;
                var offset = slot == 2 ? side : -side;
                if (TrySpot(behind + offset, forward, depth, out pose) ||
                    TrySpot(behind - offset, forward, depth, out pose)) return true;
            }
            if (slot == 4 && TrySpot(target.position - forward * 24f, forward, 24f, out pose)) return true;
            foreach (float radius in new[] { 14f, 9f, 21f })
            for (int i = 0; i < 16; i++)
            {
                float yaw = ((i + 1) / 2) * (i % 2 == 0 ? -22.5f : 22.5f);
                var direction = Quaternion.AngleAxis(yaw, Vector3.up) * forward;
                if (TrySpot(target.position - direction * radius, direction, radius, out pose)) return true;
            }
            return false;

            bool TrySpot(Vector3 point, Vector3 direction, float distance, out Pose spot)
            {
                spot = default;
                if (returning && InView(outsideView, point)) return false;
                if (reserved != null)
                    for (int j = 0; j < slot; j++)
                        if (Flat(reserved[j].position - point).sqrMagnitude < 25f) return false;
                if (!Physics.Raycast(point + Vector3.up * 2, Vector3.down, out var floor, 4,
                        ~0, QueryTriggerInteraction.Ignore) || floor.rigidbody || floor.normal.y < .94f ||
                    Mathf.Abs(floor.point.y - target.position.y) > 1f) return false;
                if (returning && InView(outsideView, floor.point)) return false;
                var rotation = Quaternion.LookRotation(direction);
                var center = floor.point + Vector3.up * 1.05f;
                if (Physics.CheckBox(center, new Vector3(1.15f, .83f, 2.5f), rotation, ~0,
                        QueryTriggerInteraction.Ignore)) return false;
                if (Physics.BoxCast(center, new Vector3(.88f, .65f, .1f), direction, rotation,
                        !returning && slot >= 2 ? 4f : distance - (driver.vehicle ? 3f : 1f), ~0, QueryTriggerInteraction.Ignore)) return false;
                spot = new Pose(floor.point + Vector3.up * .08f, rotation);
                return true;
            }
        }

        internal static MilitiaPursuit Create(CourtyardObjectEditor editor, Pose pose, bool interceptor)
        {
            // Register the lights and snow tracks once. The patrol is never a
            // selectable car and is not part of the saved courtyard layout.
            var root = Instantiate(editor.PatrolPrefab(interceptor), pose.position, pose.rotation);
            root.name = interceptor ? "ВАЗ-2109 · Милиция" : "ВАЗ-2106 · Милиция";
            root.GetComponent<ParkedVehicle>().enabled = false;
            root.GetComponent<VehicleSnowCover>().covered = false;
            root.GetComponent<VehiclePaint>().ApplyLightbarPaint();
            // Tune patrol instances only. The 2106 drives the rear axle.
            var vehicle = root.GetComponent<VehicleController>();
            vehicle.maxSpeedKph = 195f;
            vehicle.TopGearRatio = .78f;
            vehicle.rearWheelTorque = vehicle.frontWheelDrive ? 2600f : 2550f;
            vehicle.rearGrip = 1.95f;
            vehicle.lockedWheelGrip = 1f;
            vehicle.handbrakeGrip = 1.5f;
            int axle = vehicle.frontWheelDrive ? 0 : 2;
            for (int i = axle; i < axle + 2; i++)
            {
                var wheel = vehicle.wheels[i];
                var grip = wheel.forwardFriction;
                grip.stiffness = 2.3f;
                wheel.forwardFriction = grip;
            }
            editor.RegisterVehicle(vehicle);
            TrafficOccupant.Seat(root.transform, true);
            var unit = root.AddComponent<MilitiaPursuit>();
            unit.normalTorque = vehicle.rearWheelTorque;
            return unit;
        }

        internal void SetFormation(MilitiaPursuit first) => primary = first;

        internal void SetPartner(MilitiaPursuit partner)
        {
            Partner = partner;
            if (!partner) Interceptor = true;
        }

        internal void Begin(VehicleInput driver, Pose pose, int index)
        {
            slot = index;
            Partner = null;
            Interceptor = slot == 0;
            player = driver;
            car = GetComponent<VehicleController>();
            Deploy(pose);
        }

        void Deploy(Pose pose, bool returning = false)
        {
            merging = false;
            laneSide = 0;
            rejoinGrace = returning ? .35f : 0f;
            var driver = player;
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            gameObject.SetActive(true);
            car.CaptureSpawnPose();
            car.ResetVehicle();
            car.SetEngineRunning(true);
            // Give the overtakers a rolling start on the moving player's flanks.
            if (driver.vehicle)
            {
                float speed = Vector3.Dot(driver.vehicle.body.linearVelocity, transform.forward);
                float lead = returning ? 5f : 3f * Mathf.InverseLerp(20f, 30f, speed);
                if ((Interceptor || slot == 2) && speed > AttackSpeed)
                    lead = returning ? 10f : 7.5f;
                else if (returning && Partner && speed > AttackSpeed)
                    lead = primary ? 8.5f : 7.5f;
                float rolling = Mathf.Clamp(speed + lead, 0f, car.maxSpeedKph / 3.6f);
                car.body.linearVelocity = transform.forward * rolling;
                if ((Interceptor || slot == 2) && speed > AttackSpeed) car.MatchRollingGear(rolling);
            }
            GetComponent<VehicleInteractions>().StartEngineWithHeadlights();
            GetComponent<VehiclePaint>().Lightbar.SetFlashing(true);
            lastTarget = null;
            lostTime = waiting = blockedTime = catchUp = restartDelay = bypassTime = stalled = reverseTime = 0;
            car.rearWheelTorque = normalTorque;
        }

        void OnEnable()
        {
            // Scene switching and solo driving suspend and resume the same car.
            if (player) GetComponent<VehiclePaint>().Lightbar.SetFlashing(true);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (player && player.vehicle && collision.rigidbody == player.vehicle.body)
                contactRecovery = .85f;
        }

        static bool InView(Plane[] planes, Vector3 point) =>
            GeometryUtility.TestPlanesAABB(planes, new Bounds(point + Vector3.up, new Vector3(9f, 5f, 9f)));

        // A wreck or a unit cut off by buildings must not end half the pursuit.
        // Reuse its existing slot, lights and tracks only when both ends are off camera.
        bool TryRejoin(Transform target, float dt)
        {
            var delta = Flat(target.position - transform.position);
            bool disabled = car.EquipmentDisabled || car.Fault == EngineFault.Critical || transform.up.y < .4f;
            bool stuck = delta.sqrMagnitude > 12f * 12f && car.SpeedKph < 4f;
            // A distant unit still needs a way back if it is gaining slowly.
            // Keep the longer grace period for local collisions and stalls.
            bool far = delta.sqrMagnitude > 50f * 50f;
            if (!far && !disabled && !stuck)
            {
                lostTime = 0;
                return false;
            }
            float delay = far ? 1f : 5f;
            lostTime += dt;
            if (lostTime < delay) return false;
            lostTime = delay - .25f;
            var camera = Camera.main;
            if (!camera) return false;
            GeometryUtility.CalculateFrustumPlanes(camera, viewPlanes);
            // With a very wide view, wait for a useful drop in distance.
            float maxReturn = far ? Mathf.Min(70f, delta.magnitude - 10f) : 50f;
            int formation = Interceptor ? 0 : Partner ? 1 : slot;
            if (primary && player.vehicle && player.vehicle.body.linearVelocity.sqrMagnitude > AttackSpeed * AttackSpeed)
            {
                // Reserve both passing lanes for the overtakers, with the PIT car behind.
                if (SecondPass) formation = 1;
                else if (!Interceptor && Partner) formation = 4;
                else if (slot == 4) formation = 2;
            }
            if (InView(viewPlanes, transform.position) ||
                !TryFindSpawn(player, out var pose, formation, outsideView: viewPlanes, maxReturn: maxReturn)) return false;
            Deploy(pose, returning: true);
            return true;
        }

        void FixedUpdate() => DriveStep(Time.fixedDeltaTime);

        internal void DriveStep(float dt)
        {
            if (car.DriverDown) { car.ParkWithCurrentSteering(); return; }
            var target = player ? Target(player) : null;
            if (target && player.isActiveAndEnabled && TryRejoin(target, dt)) return;
            if (!target || !player.isActiveAndEnabled || !car.EngineRunning)
            {
                car.ParkWithCurrentSteering();
                if (target && !car.EngineRunning && !car.EquipmentDisabled && car.Fault != EngineFault.Critical)
                {
                    restartDelay += dt;
                    if (restartDelay > .7f && !car.EngineStarting) car.BeginIgnition();
                }
                return;
            }
            restartDelay = 0;
            Vector3 delta = Flat(target.position - transform.position);
            float distance = delta.magnitude;
            var velocity = player.vehicle ? Flat(player.vehicle.body.linearVelocity) : Vector3.zero;
            float escapeSpeed = Vector3.Dot(velocity, delta.normalized);
            bool pursuingCar = escapeSpeed > 3f;
            float gap = distance - (pursuingCar ? 4f : player.vehicle ? 5f : 4.2f);
            if (lastTarget != target || (trail.Count > 0 && (target.position - trail[^1]).sqrMagnitude > 400))
            {
                trail.Clear();
                lastTarget = target;
                reverseTime = stalled = passSide = contactRecovery = laneSide = bypassTime = catchUp = 0;
                merging = false;
                waiting = blockedTime = 0;
            }
            waiting = player.vehicle && velocity.sqrMagnitude < .64f ? waiting + dt : 0;
            blockedTime = distance > 7f && car.SpeedKph < 3f ? blockedTime + dt : 0;
            rejoinGrace = Mathf.Max(0, rejoinGrace - dt);
            contactRecovery = Mathf.Max(0, contactRecovery - dt);
            // The rear car eases off near the bumper. The passing cars keep
            // accelerating on an open straight until they can cut in.
            float behind = velocity.sqrMagnitude > 1f ? Vector3.Dot(delta, velocity.normalized) : 0;
            float losing = Vector3.Dot(velocity - Flat(car.body.linearVelocity), delta.normalized);
            float boost = Mathf.InverseLerp(7f, 19f, behind) * Mathf.InverseLerp(-3f, 1f, losing);
            if ((Interceptor || SecondPass) && !merging && velocity.sqrMagnitude > AttackSpeed * AttackSpeed &&
                Vector3.Dot(transform.forward, velocity.normalized) > .9f)
            {
                // Maintain the power advantage until clear of the player's front bumper.
                float gain = car.ForwardSpeed - velocity.magnitude;
                boost = Mathf.Max(boost, Mathf.InverseLerp(6f, 0f, -behind) * Mathf.InverseLerp(13f, 8f, gain));
            }
            catchUp = Mathf.MoveTowards(catchUp, boost, dt * 3f);
            float power = .75f;
            if (Interceptor || SecondPass)
                power = Mathf.Lerp(.75f, 2.6f, Mathf.InverseLerp(20f, 35f, velocity.magnitude));
            car.rearWheelTorque = normalTorque * (1 + power * catchUp);

            if (((player.vehicle || gap > .1f) && TryBypass(target, distance, dt)) ||
                (player.vehicle && TryBlock(target, velocity, -delta)))
            {
                trail.Clear();
                reverseTime = stalled = passSide = 0;
                return;
            }
            if (!pursuingCar && gap <= .1f)
            {
                trail.Clear();
                car.SetInput(0, 0, car.SpeedKph < 2f, serviceBrake: 1f);
                stalled = reverseTime = 0;
                return;
            }

            var aim = FollowTrail(target.position);
            if (pursuingCar && distance < 35f)
            {
                // Cut across open bends, but keep the trail for blind corners.
                var intercept = delta + velocity * .3f;
                if (Clearance(intercept, intercept.magnitude, target) >= intercept.magnitude)
                {
                    trail.Clear();
                    aim = intercept;
                }
            }
            float speed = car.ForwardSpeed;
            if (reverseTime > 0 && Clearance(-transform.forward, 3f, null) >= 3f)
            {
                reverseTime -= dt;
                car.SetInput(Mathf.Clamp((-3f - speed) * .5f, -1, 1), reverseSteer, false);
                return;
            }

            reverseTime = 0;
            var local = transform.InverseTransformDirection(SteerAroundObstacle(aim, target));
            float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float steer = Mathf.Clamp(angle / Mathf.Lerp(36, 65, car.SpeedKph / 90), -1, 1);

            // Close on a fleeing car with a small speed advantage at contact.
            // Ease off after a bump so the cars can separate before the next run.
            float desired;
            if (pursuingCar)
            {
                desired = contactRecovery > 0 && gap < 4f
                    ? escapeSpeed - 1.6f
                    : escapeSpeed + Mathf.Sqrt(11f * Mathf.Max(0, gap - 1f));
                float turn = Mathf.InverseLerp(2f, 28f, Mathf.Abs(angle));
                desired = Mathf.Min(desired, Mathf.SmoothStep(car.maxSpeedKph / 3.6f, 4f, turn));
            }
            else
            {
                desired = Mathf.Min(Mathf.Sqrt(9f * gap), 1.5f * gap) + Mathf.Max(0, escapeSpeed);
                desired = Mathf.Min(desired, Mathf.Lerp(32f, 3f, Mathf.Sqrt(Mathf.Abs(steer))));
            }
            float scan = Mathf.Min(distance, 4f + speed * speed / 9f);
            float clear = Clearance(transform.forward, scan, target);
            if (clear < scan)
                desired = Mathf.Min(desired, Mathf.Sqrt(8f * Mathf.Max(0, clear - 2.6f)));

            // Back out with opposite lock if blocked or the player doubles back.
            stalled = Mathf.Abs(speed) < .5f && gap > 1f ? stalled + dt : 0;
            if ((stalled > 1f || (Mathf.Abs(angle) > 115 && speed < 1)) &&
                Clearance(-transform.forward, 5.5f, null) >= 5.5f)
            {
                reverseSteer = steer >= 0 ? -1 : 1;
                reverseTime = 1.4f;
                stalled = 0;
            }
            Drive(desired, steer);
        }

        void Drive(float desired, float steer)
        {
            float demand = Mathf.Clamp((desired - car.ForwardSpeed) * .65f, -1, 1);
            car.SetInput(Mathf.Max(0, demand), steer, false, serviceBrake: Mathf.Max(0, -demand));
        }

        // Use a point beyond the obstruction, not just a momentary steering
        // deflection: the rear axle needs to clear it before turning back.
        bool TryBypass(Transform target, float distance, float dt)
        {
            var forward = Flat(transform.forward).normalized;
            var center = transform.position + Vector3.up * .9f;
            if (bypassTime <= 0)
            {
                if (merging && distance < 12f) return false;
                // The rear car only needs the space up to the player's bumper.
                // A detached bonnet beyond it mustn't trigger another pass.
                bool closingRear = player.vehicle && !Interceptor && Partner && Partner.merging;
                float scan = Mathf.Min(12f, closingRear ? distance - 2f : distance + 1f);
                if (scan <= 0) return false;
                float hit = ClearanceFrom(center, forward, scan, target, out var body);
                if (hit >= scan || (body && Vector3.Dot(body.linearVelocity, forward) > 2f)) return false;
                // A wall alongside the route need not trigger a reversing manoeuvre.
                if (hit > 3f && player.vehicle && laneSide != 0 &&
                    Clearance(Flat(target.forward), scan, target) >= scan) return false;
                if (body && slot >= 2 && body.TryGetComponent<MilitiaPursuit>(out _)) return false;
                if (body && Partner && body == Partner.car.body && Partner.bypassTime > 0)
                {
                    Drive(0, 0);
                    return true;
                }
                var right = Vector3.Cross(Vector3.up, forward);
                float side = laneSide != 0 ? laneSide : Interceptor ? -1f : 1f;
                float length = hit + 2.5f;
                for (int i = 0; i < 6; i++)
                {
                    float shift = (2.65f + i / 2 * 1.5f) * (i % 2 == 0 ? side : -side);
                    var start = center + right * shift;
                    if (ClearanceFrom(start, forward, length, null) < length ||
                        !GroundAhead(start + forward * length)) continue;
                    bypassForward = forward;
                    bypassPoint = start + forward * length;
                    bypassTime = 5f;
                    break;
                }
                if (bypassTime <= 0) return false;
            }

            var delta = Flat(bypassPoint - transform.position);
            float remaining = Vector3.Dot(delta, bypassForward);
            bypassTime -= dt;
            if (remaining < .6f || Vector3.Dot(forward, bypassForward) < .2f)
            {
                bypassTime = 0;
                return false;
            }
            var sideAxis = Vector3.Cross(Vector3.up, bypassForward);
            float lateral = Vector3.Dot(delta, sideAxis);
            // A pedestrian right against the bumper leaves no turning radius.
            if (remaining < 8.5f && Mathf.Abs(lateral) > 2.1f &&
                Clearance(forward, 4.6f, target) < 4.6f && Clearance(-forward, 3.2f, null) >= 3.2f)
            {
                car.SetInput(-.55f, -Mathf.Sign(lateral) * .35f, false);
                return true;
            }
            var aim = bypassForward * Mathf.Min(remaining, 4f) + sideAxis * lateral;
            float turn = Vector3.SignedAngle(forward, aim, Vector3.up);
            Drive(Mathf.Abs(turn) > 24f ? 3.8f : 7f, Mathf.Clamp(turn / 32f, -1f, 1f));
            return true;
        }

        static bool GroundAhead(Vector3 center) =>
            Physics.Raycast(center + Vector3.up, Vector3.down, out var floor, 3.5f, ~0,
                QueryTriggerInteraction.Ignore) && !floor.rigidbody && floor.normal.y > .7f;

        // A stationary driver leaves time for a tight turn across the bonnet.
        // Aim at the bumper, not at a point another car length down the road.
        void CloseExit(Vector3 forward, Vector3 right, float ahead, float lateral)
        {
            // Centre the rear bumper across the bonnet. With a diagonal
            // approach, stopping the car's centre here leaves a wedge to escape.
            float bumper = lateral - 1.2f * Vector3.Dot(transform.forward, right);
            if (Mathf.Abs(bumper) < .65f && ahead > 2f && ahead < 5.0f)
            {
                car.SetInput(0, 0, car.SpeedKph < 2f, serviceBrake: 1f);
                return;
            }
            var delta = forward * (3.95f - ahead) - right * bumper;
            bool reverse = Vector3.Dot(delta, transform.forward) < 0;
            var direction = reverse ? -transform.forward : transform.forward;
            float angle = Vector3.SignedAngle(direction, delta, Vector3.up);
            float steer = Mathf.Clamp(angle / 30f, -1, 1);
            float clear = Clearance(direction, 5f, player.vehicle.transform);
            float space = Mathf.Min(delta.magnitude, Mathf.Max(0, clear - 2.4f));
            float desired = Mathf.Min(reverse ? 4f : 6f, Mathf.Sqrt(11f * space));
            if (reverse)
                car.SetInput(Mathf.Clamp((-desired - car.ForwardSpeed) * .7f, -1f, 1f), -steer, false);
            else
                Drive(desired, steer);
        }

        bool PartnerUnavailable(Vector3 forward, float ahead)
        {
            if (!Partner.isActiveAndEnabled || !Partner.car.EngineRunning || Partner.car.Fault == EngineFault.Critical)
                return true;
            // Two cars may rejoin on consecutive physics ticks. Don't take the
            // other lane while the leader is still returning off camera.
            if (rejoinGrace > 0f && Partner.lostTime > 0f) return false;
            if (blockedTime > .45f || Vector3.Dot(transform.forward, forward) < .55f) return false;
            if (Partner.blockedTime > .65f) return true;
            if (Partner.merging) return false;
            float lead = Vector3.Dot(transform.position - Partner.transform.position, forward);
            if (lead < 0 || ahead > 2f) return false;
            return Vector3.Dot(Partner.transform.forward, forward) < .25f ||
                   (Partner.lastTarget == lastTarget && lead > 10f) ||
                   (Partner.bypassTime > 0 && lead > 6f);
        }

        // Flank cars contain lateral escapes. The last car leaves the rear
        // blocker room to reverse instead of pushing it into the player.
        bool CoverExit(Transform target, Vector3 forward, Vector3 right, float speed, float ahead, float lateral)
        {
            float side = slot == 2 ? 1f : slot == 3 ? -1f : 0f;
            float gap = slot == 4 ? 11f : 1.2f;
            float error = -gap - ahead;
            if (error < .25f && speed < 1f)
            {
                car.SetInput(0, 0, car.SpeedKph < 2f, serviceBrake: 1f);
                return true;
            }
            float look = Mathf.Clamp(4f + .36f * car.ForwardSpeed, 4f, 16f);
            float across = side * PassingOffset - lateral;
            float angle = Vector3.SignedAngle(Flat(transform.forward), forward * look + right * across, Vector3.up);
            float desired = Mathf.Max(0, speed + Mathf.Clamp(1.4f * error, -9f, 12f));
            if (Mathf.Abs(angle) > 35f) desired = Mathf.Min(desired, 6f);
            float range = 5f + car.ForwardSpeed * car.ForwardSpeed / 12f;
            float clear = BrakingClearance(range, slot == 4 ? null : target, speed);
            if (clear < range) desired = Mathf.Min(desired, Mathf.Sqrt(10f * Mathf.Max(0, clear - 3f)));
            Drive(desired, Mathf.Clamp(angle / 38f, -1, 1));
            return true;
        }

        // At low speed the nose of the player's car still defines the exit
        // to close. A small shove sideways must not reverse the plan.
        bool TryBlock(Transform target, Vector3 velocity, Vector3 offset)
        {
            float speed = velocity.magnitude;
            if (offset.sqrMagnitude > 45f * 45f)
            {
                laneSide = 0;
                merging = false;
                return false;
            }
            var forward = Flat(target.forward).normalized;
            if (speed > 3f) forward = velocity / speed;
            var right = Vector3.Cross(Vector3.up, forward);
            float ahead = Vector3.Dot(offset, forward);
            float lateral = Vector3.Dot(offset, right);
            // Let the other car attack as soon as the leader is pinned, facing
            // the wrong way or losing ground. Don't wait for its engine to die.
            if (!Interceptor && Partner && PartnerUnavailable(forward, ahead))
            {
                Interceptor = true;
                Partner.merging = false;
                Partner.Interceptor = false;
            }
            if (merging && ahead < -1f)
            {
                merging = false;
                laneSide = 0;
                if (Partner && !PartnerUnavailable(forward, ahead))
                {
                    Partner.Interceptor = true;
                    Interceptor = false;
                }
            }
            // Leave room for the player to cross our nose on a sharp turn.
            // Otherwise the rear unit clips the inside corner and gets pinned.
            if (!merging && speed > 3f && Mathf.Abs(ahead) < 3f &&
                Mathf.Abs(lateral) < 6f && Mathf.Abs(Vector3.Dot(transform.forward, forward)) < .35f)
            {
                car.SetInput(0, Mathf.Sign(Vector3.Dot(transform.right, forward)), false, serviceBrake: 1f);
                return true;
            }
            if (Mathf.Abs(lateral) > 12f || (!merging && Vector3.Dot(transform.forward, forward) < .35f))
                return false;

            bool second = SecondPass && speed > AttackSpeed;
            if (slot >= 2 && !second)
            {
                merging = false;
                laneSide = 0;
                return CoverExit(target, forward, right, speed, ahead, lateral);
            }
            bool passing = Interceptor || second;
            float look = Mathf.Clamp(4.3f + car.ForwardSpeed * .36f, 4.3f, 17f);
            bool stopped = waiting > .35f;
            // Stagger the two cut-ins, leaving room behind the second car for the first.
            float lead = speed > AttackSpeed ? (second ? 13f : 6f) : Mathf.Max(6f, 4.3f + .18f * speed);
            if (passing && ahead > (stopped ? -.8f : lead)) merging = true;
            if (merging && (stopped || (speed < 3f && ahead > 1f && ahead < 5.3f)))
            {
                CloseExit(forward, right, ahead, lateral);
                return true;
            }
            bool boxedIn = !Interceptor && Partner && Partner.merging && speed < 5f;
            if (boxedIn && ahead < 0 && ahead > -4.55f && Mathf.Abs(lateral) < 1.5f)
            {
                car.SetInput(0, 0, true, serviceBrake: 1f);
                return true;
            }
            if (!merging)
            {
                // Back away from the player's bumper before applying steering lock.
                if (!boxedIn && (Interceptor || !stopped) && ahead < 0 && ahead > -7.5f && Mathf.Abs(lateral) < 1.8f &&
                    (laneSide == 0 || (ahead > -5f && Mathf.Abs(car.ForwardSpeed) < .5f)))
                {
                    laneSide = 0;
                    if (speed < 3.5f && Clearance(-transform.forward, 3.2f, null) >= 3.2f)
                        car.SetInput(-.55f, 0f, false);
                    else Drive(Mathf.Max(0, speed - 4f), 0);
                    return true;
                }
                if (laneSide == 0)
                {
                    float side = Mathf.Abs(lateral) > 1.6f ? Mathf.Sign(lateral) : Interceptor ? -1f : 1f;
                    if (second)
                    {
                        var leader = primary.Interceptor ? primary : primary.Partner;
                        if (leader && leader.laneSide != 0 && !leader.merging && Mathf.Abs(lateral) < 1.6f)
                            side = -leader.laneSide;
                    }
                    else if (Partner && Partner.laneSide != 0) side = -Partner.laneSide;
                    if (LaneOpen(side)) laneSide = side;
                    else if (ahead < -6f && LaneOpen(-side)) laneSide = -side;
                    else return false;
                }
            }

            float desired;
            float across;
            if (merging)
            {
                // Turn across the exit at parking speed, or cut in and brake at speed.
                bool slow = speed < 1f;
                // Hold the brakes through a shove, even if the impact moves
                // our nose slightly off the centre line.
                if ((slow && Mathf.Abs(lateral) < .65f) ||
                    (ahead > 2.5f && ahead < 5.3f && Mathf.Abs(lateral) < 1f))
                {
                    car.SetInput(0, 0, car.SpeedKph < 2f, serviceBrake: 1f);
                    return true;
                }
                if (slow) look = 1.3f;
                if (speed > AttackSpeed) look = Mathf.Min(look, 10f);
                // Unwind the steering before the wheels reach the centre line.
                // On snow the car keeps sliding sideways after we turn back.
                float drift = Vector3.Dot(car.body.linearVelocity, right);
                float correction = slow ? 0f : Mathf.InverseLerp(15f, 10f, speed);
                across = -lateral - (speed > AttackSpeed ? .22f : .45f * correction) * drift;
                desired = slow ? 4.2f : Mathf.Abs(lateral) < .75f ? speed * .48f : speed + 1f + correction;
            }
            else
            {
                // Keep the run-up clear for both passing cars.
                if (passing)
                {
                    across = laneSide * PassingOffset - lateral;
                    // Arrive alongside at turning speed instead of crawling all the way.
                    desired = stopped
                        ? Mathf.Min(13f, Mathf.Sqrt(36f + 14f * Mathf.Max(0, -ahead - .8f)))
                        : speed + Mathf.Clamp(8f + speed * .4f, 8f, 15f);
                }
                else
                {
                    bool attack = speed > AttackSpeed && Partner && Partner.lastTarget == target &&
                        contactRecovery <= 0 && ahead < -.5f && Vector3.Dot(target.forward, forward) > .9f;
                    if (attack)
                    {
                        // Aim the front corner at the rear quarter. Start turning early
                        // enough for the tyres to take a set at the current closing speed.
                        float closing = Mathf.Max(0, Vector3.Dot(car.body.linearVelocity, forward) - speed);
                        bool turnIn = ahead + .45f * closing > -3.1f && laneSide * lateral > 1.4f;
                        across = laneSide * (turnIn ? .4f : 2.6f) - lateral;
                        if (turnIn) look = 6f;
                        desired = speed + Mathf.Clamp(-ahead, 4f, 10f);
                    }
                    else
                    {
                        float followGap = stopped ? 4.4f : Partner && Partner.merging ? 4.65f : 6f;
                        across = laneSide * (stopped ? 0f : boxedIn ? .6f : 2.5f) - lateral;
                        desired = Mathf.Max(0, speed + Mathf.Clamp((-followGap - ahead) * 1.5f, -6f, 12f));
                    }
                }
                if (boxedIn && ahead < -4.5f && Mathf.Abs(lateral) >= 1.5f)
                {
                    look = 1.6f;
                    desired = Mathf.Max(desired, 2.2f);
                }
                if (Mathf.Abs(lateral) < 2f && ahead < 0 && ahead > -8f)
                {
                    look = Mathf.Min(look, 3.8f);
                    desired = Mathf.Min(desired, speed + 4f);
                }
            }
            var aim = forward * look + right * across;
            float angle = Vector3.SignedAngle(Flat(transform.forward), aim, Vector3.up);
            float steer = Mathf.Clamp(angle / 38f, -1, 1);
            float range = Mathf.Max(look, 4f + car.ForwardSpeed * car.ForwardSpeed / 13f);
            float clear = BrakingClearance(range, target, speed);
            if (clear < 3f && Mathf.Abs(car.ForwardSpeed) < .5f)
            {
                laneSide = 0;
                return false;
            }
            if (clear < range)
                desired = Mathf.Min(desired, Mathf.Sqrt(10f * Mathf.Max(0, clear - 2.6f)));
            Drive(desired, steer);
            return true;

            bool LaneOpen(float side)
            {
                var center = target.position + right * (side * PassingOffset) + forward * ahead + Vector3.up * .9f;
                float length = Mathf.Clamp(look, 6f, 12f);
                float clear = ClearanceFrom(center, forward, length, target, out var obstruction);
                bool following = primary && !passing && speed > AttackSpeed && clear > 4f &&
                    obstruction && obstruction.TryGetComponent<MilitiaPursuit>(out _) &&
                    Vector3.Dot(obstruction.linearVelocity, forward) > speed;
                return (clear >= length || following) && GroundAhead(center + forward * length);
            }
        }

        // Follow the player's recent path around corners instead of aiming through buildings.
        Vector3 FollowTrail(Vector3 position)
        {
            if (trail.Count == 0 || (position - trail[^1]).sqrMagnitude >= 4f)
            {
                if (trail.Count == trail.Capacity) trail.RemoveAt(0);
                trail.Add(position);
            }
            float lookAhead = Mathf.Clamp(4f + car.SpeedKph * .085f, 4f, 11f);
            while (trail.Count > 0 && Flat(trail[0] - transform.position).sqrMagnitude < lookAhead * lookAhead)
                trail.RemoveAt(0);
            return Flat((trail.Count > 0 ? trail[0] : position) - transform.position);
        }

        Vector3 SteerAroundObstacle(Vector3 aim, Transform target)
        {
            float range = Mathf.Min(aim.magnitude, 12f);
            if (Clearance(aim, range, target) >= range)
            {
                passSide = 0;
                return aim;
            }
            // Keep the chosen side until the path opens to avoid weaving.
            for (int angle = 15; angle <= 75; angle += 15)
            {
                var right = Quaternion.AngleAxis(angle, Vector3.up) * aim;
                var left = Quaternion.AngleAxis(-angle, Vector3.up) * aim;
                if (passSide >= 0 && Clearance(right, range, target) >= range)
                {
                    passSide = 1;
                    return right;
                }
                if (passSide <= 0 && Clearance(left, range, target) >= range)
                {
                    passSide = -1;
                    return left;
                }
            }
            passSide = 0;
            return aim;
        }

        float BrakingClearance(float range, Transform ignore, float pursuitSpeed) =>
            ClearanceFrom(transform.position + Vector3.up * .9f, transform.forward, range, ignore, out _, braking: pursuitSpeed > AttackSpeed);

        float Clearance(Vector3 direction, float range, Transform ignore) =>
            ClearanceFrom(transform.position + Vector3.up * .9f, direction, range, ignore);

        float ClearanceFrom(Vector3 center, Vector3 direction, float range, Transform ignore) =>
            ClearanceFrom(center, direction, range, ignore, out _);

        float ClearanceFrom(Vector3 center, Vector3 direction, float range, Transform ignore, out Rigidbody obstacle, bool braking = false)
        {
            obstacle = null;
            if (direction.sqrMagnitude < .0001f) return range;
            int count = Physics.BoxCastNonAlloc(center,
                new Vector3(.87f, .49f, .1f), direction.normalized, hits, Quaternion.LookRotation(direction), range,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.rigidbody == car.body || hit.normal.y > .65f ||
                    (ignore && hit.collider.transform.IsChildOf(ignore))) continue;
                float distance = hit.distance;
                if (braking && hit.rigidbody && distance > 3f)
                {
                    // The braking model uses v² = 2as with a = 5 m/s². A car
                    // pulling away has its own stopping distance. Keep the
                    // physical distances for lane probes and obstacle avoidance.
                    float speed = Mathf.Max(0, Vector3.Dot(hit.rigidbody.linearVelocity, direction));
                    distance += speed * speed / 10f;
                }
                if (distance >= range) continue;
                range = distance;
                obstacle = hit.rigidbody;
            }
            return range;
        }
    }
}
