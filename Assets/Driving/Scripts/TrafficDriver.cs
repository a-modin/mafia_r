using UnityEngine;
using UnityEngine.SceneManagement;
namespace Driving
{
    [RequireComponent(typeof(VehicleController))]
    public sealed partial class TrafficDriver : MonoBehaviour
    {
        public VehicleController vehicle;
        public Vector3[] waypoints;
        public TrafficStopLine[] stopLines;
        public float cruisingSpeed=60f;
        public int CompletedLaps {get;private set;}
        internal bool FollowRingLane { get; set; }
        internal bool StreetRoute { get; private set; }
        internal bool Arrived { get; private set; }
        int waypoint;
        internal float RemainingMetres { get; private set; } = float.PositiveInfinity;

        internal static float TrafficGain(float age, float remaining)
        {
            float fadeIn = Mathf.SmoothStep(0f, 1f, (age - .35f) / 2f);
            float fadeOut = Mathf.SmoothStep(0f, 1f, (remaining - 4f) / 9f);
            return fadeIn * fadeOut;
        }


        float[] streetSpeeds, streetWidths, streetOffsets;
        readonly Collider[] clearance = new Collider[32];
        float passOffset, retryDelay;
        Vector3 passEnd, passAxis;
        Collider waitingFor;
        float waitingTime;

        internal static float[] StreetSpeeds(Vector3[] route, System.Collections.Generic.List<float> widths, float pace)
        {
            var speeds = new float[route.Length];
            // Keep each driver's pace consistent across streets. Work backwards so
            // the car can reach a narrower street at its lower speed (3 m/s²).
            for (int i = route.Length - 1; i >= 0; i--)
            {
                float width = widths[i];
                float limit = width < 5.6f ? 18f :
                    Mathf.Lerp(28f, 46f, Mathf.InverseLerp(5.6f, 8f, width)) + 6f * pace;
                if (i + 1 < route.Length && limit > speeds[i + 1])
                {
                    float next = speeds[i + 1] / 3.6f;
                    float distance = Vector3.Distance(route[i], route[i + 1]);
                    limit = Mathf.Min(limit, Mathf.Sqrt(next * next + 6f * distance) * 3.6f);
                }
                speeds[i] = limit;
            }
            return speeds;
        }

        internal float SpawnSpeedMps() =>
            Mathf.Min(7.5f, CornerSpeed(Vector3.Distance(waypoints[0], waypoints[1])) / 3.6f);

        internal void FollowStreet(Vector3[] route, float speed, float[] speeds = null, float[] widths = null,
            float[] offsets = null)
        {
            waypoints = route;
            streetSpeeds = speeds;
            streetWidths = widths;
            streetOffsets = offsets;
            passOffset = retryDelay = waitingTime = closeRemaining = 0;
            waitingFor = null;
            cruisingSpeed = speed;
            StreetRoute = true;
            Arrived = false;
            RemainingMetres = float.PositiveInfinity;
            waypoint = 1;
        }

        // City routes are open. Never steer from a dead end back to the spawn.
        Vector3 StreetGoal(out float distance, out float remaining)
        {
            var p = transform.position;
            p.y = 0;
            int last = waypoints.Length - 1;
            while (waypoint < last && Vector3.Dot(p - waypoints[waypoint],
                       waypoints[waypoint] - waypoints[waypoint - 1]) >= 0) waypoint++;
            var axis = (waypoints[waypoint] - waypoints[waypoint - 1]).normalized;
            distance = Mathf.Max(0, Vector3.Dot(waypoints[waypoint] - p, axis));
            remaining = distance;
            var goal = waypoints[waypoint] - axis * distance;
            float look = Mathf.Lerp(3.5f, 6f, vehicle.SpeedKph / 35f);
            if (bus) look += 5f;
            for (int i = waypoint; i <= last && (look > 0 || remaining < 40f); i++)
            {
                if (i > waypoint) remaining += Vector3.Distance(waypoints[i-1], waypoints[i]);
                if (look <= 0) continue;
                float length = Vector3.Distance(goal, waypoints[i]);
                goal = Vector3.MoveTowards(goal, waypoints[i], look);
                look -= length;
            }
            RemainingMetres = remaining;
            if (remaining < 3f) Arrived = true;
            return goal;
        }
        bool initialized;
        VehicleInput player;
        TrafficStopLine committedAmber;
        readonly RaycastHit[] obstacles=new RaycastHit[24];
        [SerializeField, HideInInspector] GameObject occupant;
        ArticulatedBus bus;
        [SerializeField, HideInInspector] internal bool awaitingFirstTrip;

        // Run the same setup as Start while the loading screen is still up.
        // No physics step or active traffic route is needed to prepare the meshes.
        internal void PrepareForStreet()
        {
            if (TryGetComponent<VehicleDamage>(out var damage)) damage.Prepare();
            if (!TryGetComponent<VehicleLod>(out var lod)) lod = gameObject.AddComponent<VehicleLod>();
            lod.Prepare();
            SeatDriver();
            preparedRevision = TrafficProfile.Revision;
            awaitingFirstTrip = true;
        }

        [SerializeField, HideInInspector] internal int citySlot;
        [SerializeField, HideInInspector] internal string trafficId;
        [SerializeField, HideInInspector] string driverModel;

        int preparedRevision;
        internal void RefreshCityDriver()
        {
            if (awaitingFirstTrip && preparedRevision == TrafficProfile.Revision) return;
            var model = TrafficProfile.City ? TrafficProfile.City.Driver(trafficId) : null;
            if (occupant && model == driverModel) return;
            if (occupant)
            {
                occupant.SetActive(false);
                Destroy(occupant);
                occupant = null;
            }
            driverModel = model;
            SeatDriver();
        }

        void Start() => SeatDriver();
        void SeatDriver()
        {
            if (!occupant && (bus || GetComponent<VehicleInteractions>()))
            {
                if (string.IsNullOrEmpty(driverModel) && !string.IsNullOrEmpty(trafficId) && TrafficProfile.City)
                    driverModel = TrafficProfile.City.Driver(trafficId);
                occupant = TrafficOccupant.Seat(transform, TryGetComponent<VehiclePaint>(out var paint) && paint.Lightbar, driverModel);
            }
        }
        void OnEnable()
        {
            initialized = false;
            committedAmber = null;
            bus = GetComponent<ArticulatedBus>();
            if (occupant) occupant.SetActive(true);
        }
        void OnDisable()
        {
            if (occupant) occupant.SetActive(false);
        }
        void FixedUpdate()
        {
#if UNITY_EDITOR
            using var measureTrafficAI = DriveMarkers.Measure(DrivePart.TrafficAI);
#endif
            if (!WorldAtmosphere.PhysicsOff) DriveStep();
        }
        public void DriveStep()
        {
            if(!enabled) return;
            if(!player) player=Object.FindFirstObjectByType<VehicleInput>();
            if(player&&player.TransitionVehicle==vehicle) { vehicle.ParkWithCurrentSteering(); return; }
            if(!vehicle) vehicle=GetComponent<VehicleController>();
            if (vehicle && vehicle.DriverDown) { vehicle.ParkWithCurrentSteering(); return; }
            if(!vehicle||waypoints==null||waypoints.Length<2) return;
            Vector3 goal;
            float lateralError = 0f;
            float routeDistance;
            float remaining = float.PositiveInfinity;
            if (StreetRoute)
                goal = StreetGoal(out routeDistance, out remaining);
            else if (FollowRingLane)
            {
                goal = RingGoal(out lateralError, out routeDistance);
            }
            else
            {
                if (!initialized)
                {
                    float closest = float.PositiveInfinity;
                    for (int i = 0; i < waypoints.Length; i++)
                    {
                        float distance = (waypoints[i] - transform.position).sqrMagnitude;
                        if (distance >= closest) continue;
                        closest = distance;
                        waypoint = (i + 1) % waypoints.Length;
                    }
                    initialized = true;
                }
                goal = waypoints[waypoint];
                goal.y = transform.position.y;
                if (Vector3.Distance(transform.position, goal) < 4.5f)
                {
                    waypoint = (waypoint + 1) % waypoints.Length;
                    if (waypoint == 0) CompletedLaps++;
                    goal = waypoints[waypoint];
                }
                routeDistance = Vector3.Distance(transform.position, goal);
            }
            goal.y = transform.position.y;
            var local=transform.InverseTransformPoint(goal);
            float target=local.z<0?8f:CornerSpeed(routeDistance);
            if (StreetRoute) target = Mathf.Min(target, Mathf.Sqrt(6f * Mathf.Max(0, remaining - 2.7f)) * 3.6f);
            if(lateralError>2f) target=Mathf.Min(target,Mathf.Lerp(28f,12f,Mathf.InverseLerp(2f,7f,lateralError)));
            float speed=vehicle.SpeedKph/3.6f;
            if(committedAmber)
            {
                float distance=Vector3.Dot(committedAmber.transform.position-transform.position,committedAmber.transform.forward);
                if(distance<-16||(distance>0&&speed<2)) committedAmber=null;
            }
            bool yielding = false;
            if(stopLines!=null) foreach(var line in stopLines)
            {
                if(!line||!line.AheadOf(transform.position,transform.forward,out float distance)||line==committedAmber) continue;
                if(line.Colour==SignalColour.Green) continue;
                // A car already too close to stop comfortably may clear on amber.
                if(line.Colour==SignalColour.Amber&&distance<speed*speed/8f+6&&speed>2)
                { committedAmber=line; continue; }
                yielding = true;
                target=Mathf.Min(target,Mathf.Sqrt(8f*Mathf.Max(0,distance-3f))*3.6f);
            }
            if (bus) target = Mathf.Min(target, StreetRoute ? 26f : 40f);
            float stopDistance=(bus ? 12f : 4f)+speed+speed*speed/8f;
            var world = gameObject.scene.GetPhysicsScene();
            bool canPlan = !bus && streetWidths != null && !yielding && closeRemaining <= 0 &&
                (passOffset == 0 || speed < .5f);
            var origin = transform.position + Vector3.up * Mathf.Max(.35f,vehicle.centerOfMass.y+.55f);
            // Keep piles of crates out of the limited hit buffer for mandatory braking.
            var sensor = transform.position + Vector3.up * .8f;
            var halfSize = new Vector3(.86f,.49f,.1f);
            int count = canPlan
                ? world.BoxCast(sensor, halfSize,
                    transform.forward, obstacles, transform.rotation, Mathf.Max(17f,stopDistance), ~CrateImpact.CrateMask, QueryTriggerInteraction.Ignore)
                : world.SphereCast(origin,.48f,transform.forward,obstacles,stopDistance,~CrateImpact.CrateMask,QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            Collider blocker = null;
            for (int i = 0; i < count; i++)
            {
                var hit = obstacles[i];
                var c = hit.collider;
                if (!c || hit.distance >= nearest || c.transform.IsChildOf(transform)) continue;
                // The curved preview handles stationary obstacles during a close pass.
                // Keep the immediate brake for pedestrians and approaching traffic.
                if (closeRemaining > 0 && !c.GetComponentInParent<WalkingPlayer>() &&
                    (!c.attachedRigidbody || Vector3.Dot(c.attachedRigidbody.linearVelocity,transform.forward) > -2f)) continue;
                if (!c.GetComponentInParent<VehicleController>() && !c.GetComponentInParent<WalkingPlayer>() &&
                    (hit.normal.y >= .6f || (!canPlan && c.attachedRigidbody))) continue;
                nearest = hit.distance;
                blocker = c;
            }
            float buffer = bus ? 11f : 3f;
            if (canPlan)
            {
                // Both drivers need room to steer when closing head-on.
                if (blocker && blocker.attachedRigidbody &&
                    Vector3.Dot(blocker.attachedRigidbody.linearVelocity,transform.forward) < -1f)
                    buffer = 6f;
                // Leave enough turning room even when we must wait for oncoming traffic.
                if (blocker && nearest <= 17f && !blocker.GetComponentInParent<WalkingPlayer>() &&
                    (!blocker.attachedRigidbody || blocker.attachedRigidbody.linearVelocity.sqrMagnitude < .36f))
                {
                    if (waitingFor != blocker) { waitingFor = blocker; waitingTime = retryDelay = 0; }
                    waitingTime += Time.fixedDeltaTime;
                    retryDelay -= Time.fixedDeltaTime;
                    buffer = 9f;
                    var leader = blocker.GetComponentInParent<TrafficDriver>();
                    bool facing = leader && Vector3.Dot(leader.transform.forward,transform.forward) < -.5f;
                    if (retryDelay <= 0 && waitingTime >= .25f)
                    {
                        retryDelay = .3f;
                        if (speed < 2.5f && nearest < 11f && BeginClosePass(world,nearest))
                        {
                            passOffset = 0;
                            waitingFor = null;
                        }
                        else if (passOffset == 0 && !facing && nearest >= 5.5f && (!leader || !leader.enabled || waitingTime >= 3f))
                            TryPass(world, blocker, nearest);
                    }
                    if (passOffset != 0) buffer = 3f;
                }
                else
                {
                    waitingFor = null;
                    if (passOffset == 0 && nearest > 17f)
                    {
                        retryDelay -= Time.fixedDeltaTime;
                        if (retryDelay <= 0 && world.BoxCast(sensor, halfSize, transform.forward,
                            out var crate, transform.rotation, 17f, CrateImpact.CrateMask, QueryTriggerInteraction.Ignore))
                        {
                            // A failed detour leaves the normal driving target intact.
                            retryDelay = .3f;
                            if (crate.distance >= 5.5f) TryPass(world, crate.collider, crate.distance);
                            if (passOffset == 0 && speed < 2.5f && crate.distance < 11f)
                                BeginClosePass(world, crate.distance, avoidCrates: true);
                        }
                    }
                }
            }
            if (closeRemaining > 0)
            {
                FollowClosePass(world,ref goal,ref target);
                if (!canPlan && nearest <= stopDistance) target = 0;
                local = transform.InverseTransformPoint(goal);
            }
            else if (nearest <= stopDistance || buffer > 3f)
                target = Mathf.Min(target, Mathf.Sqrt(8f * Mathf.Max(0, nearest - buffer)) * 3.6f);
            if (passOffset != 0)
            {
                target = Mathf.Min(target, 15f);
                float left = Vector3.Dot(passEnd - transform.position, passAxis);
                if (left <= 0) passOffset = 0;
                else goal += Vector3.Cross(Vector3.up, passAxis) * passOffset;
                local = transform.InverseTransformPoint(goal);
            }
            float wheelbase = bus ? ArticulatedBus.Wheelbase : 2.5f;
            if (bus) local.z -= ArticulatedBus.PivotOffset;
            float angle=Mathf.Atan2(2f*wheelbase*local.x,Mathf.Max(1f,local.x*local.x+local.z*local.z))*Mathf.Rad2Deg;
            float steerLimit=Mathf.Lerp(vehicle.lowSpeedSteer,vehicle.highSpeedSteer,vehicle.SpeedKph/90f);
            float steering=Mathf.Clamp(angle/steerLimit,-1,1);
            if(local.z<0) steering=local.x<0?-1f:1f;
            float demand=Mathf.Clamp((target-vehicle.SpeedKph)*0.15f,-1f,1f);
            // A negative pedal request applies reverse gear when the car is already rolling backward.
            // Traffic has no reverse maneuver here, so use the forward pedal to brake that roll.
            if (demand < 0f && vehicle.ForwardSpeed <= .5f)
                demand = vehicle.ForwardSpeed < -.5f ? -demand : 0f;
            vehicle.SetInput(demand,steering,target<0.1f&&vehicle.SpeedKph<1f);
        }
        float EdgeDistance(int i, int side)
        {
            float width = streetWidths[i];
            float offset = streetOffsets != null ? streetOffsets[i] : width >= 5.6f ? width * .25f : 0;
            return width * .5f - side * offset;
        }

        void TryPass(PhysicsScene world, Collider blocker, float distance)
        {
            var axis = (waypoints[waypoint] - waypoints[waypoint-1]).normalized;
            if (Vector3.Dot(axis, transform.forward) < .96f) return;
            var right = Vector3.Cross(Vector3.up, axis);
            var lane = transform.position + right * Vector3.Dot(waypoints[waypoint] - transform.position, right);
            var bounds = blocker.bounds;
            float far = Vector3.Dot(bounds.center - lane, axis) +
                Mathf.Abs(axis.x)*bounds.extents.x + Mathf.Abs(axis.z)*bounds.extents.z;
            float end = Mathf.Max(distance + 4f, far) + 3f;
            // A straight passing corridor must fit all the way through the merge.
            float leftRoom = EdgeDistance(waypoint-1, -1), rightRoom = EdgeDistance(waypoint-1, 1);
            for (int i = waypoint; i < waypoints.Length; i++)
            {
                leftRoom = Mathf.Min(leftRoom, EdgeDistance(i, -1));
                rightRoom = Mathf.Min(rightRoom, EdgeDistance(i, 1));
                var delta = waypoints[i] - lane;
                float along = Vector3.Dot(delta,axis);
                if (Mathf.Abs(Vector3.Dot(delta,right)) > .45f) return;
                if (along >= end + 6f) break;
                if (i == waypoints.Length - 1) return;
            }
            var rotation = Quaternion.LookRotation(axis);
            bool Clear(float offset, float from, float to, float halfWidth)
            {
                var point = lane + Vector3.up * .82f + right * offset + axis * ((from+to)*.5f);
                int hits = world.OverlapBox(point, new Vector3(halfWidth,.5f,(to-from)*.5f),
                    clearance, rotation, ~0, QueryTriggerInteraction.Ignore);
                if (hits == clearance.Length) return false;
                for (int i = 0; i < hits; i++)
                    if (!clearance[i].transform.IsChildOf(transform)) return false;
                return true;
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float room = (side < 0 ? leftRoom : rightRoom) - 1.05f;
                for (float shift = 1.6f; shift < room + .4f; shift += .4f)
                {
                    float offset = side * Mathf.Min(shift, room);
                    if (room < 1f || !Clear(offset, -4f, end + 7f, 1.28f)) continue;
                    // Check both diagonal transitions, including the space between lanes.
                    float half = Mathf.Abs(offset)*.5f + .95f;
                    if (!Clear(offset*.5f, -2f, distance-.25f, half) ||
                        !Clear(offset*.5f, end-2f, end+7f, half)) continue;
                    var ahead = lane + Vector3.up*.82f + right*offset + axis*(end+42f);
                    int n = world.OverlapBox(ahead, new Vector3(1.15f,.5f,35f), clearance,
                        rotation, ~0, QueryTriggerInteraction.Ignore);
                    bool oncoming = n == clearance.Length;
                    for (int j = 0; j < n; j++)
                    {
                        var body = clearance[j].attachedRigidbody;
                        if (!body) continue;
                        float approaching = -Vector3.Dot(body.linearVelocity, axis);
                        if (approaching > 0 && Vector3.Dot(body.position-lane,axis) < end+7f+approaching*(end/4f+2f))
                            oncoming = true;
                    }
                    if (oncoming) continue;
                    passAxis = axis;
                    passEnd = lane + axis*end;
                    passOffset = offset;
                    waitingFor = null;
                    return;
                }
            }
        }

        Vector3 RingGoal(out float lateralError, out float routeDistance)
        {
            var position = transform.position;
            position.y = 0f;
            float nearest = float.PositiveInfinity;
            int end = waypoint;
            Vector3 projection = default;
            for (int i = 0; i < waypoints.Length; i++)
            {
                int next = (i + 1) % waypoints.Length;
                var from = waypoints[i];
                var segment = waypoints[next] - from;
                float fraction = Mathf.Clamp01(Vector3.Dot(position - from, segment) / segment.sqrMagnitude);
                var point = from + segment * fraction;
                float distance = (position - point).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                projection = point;
                end = next;
            }
            if (initialized && waypoint == waypoints.Length - 1 && end <= 1) CompletedLaps++;
            initialized = true;
            waypoint = end;
            lateralError = Mathf.Sqrt(nearest);
            routeDistance = Vector3.Distance(projection, waypoints[end]);

            float lookAhead = Mathf.Lerp(5f, 8f, Mathf.Clamp01(vehicle.SpeedKph / 55f));
            if (bus) lookAhead += 5f;
            var goal = projection;
            for (int step = 0; step < waypoints.Length; step++)
            {
                var next = waypoints[(end + step) % waypoints.Length];
                float length = Vector3.Distance(goal, next);
                if (length >= lookAhead) return Vector3.MoveTowards(goal, next, lookAhead);
                goal = next;
                lookAhead -= length;
            }
            return goal;
        }

        float CornerSpeed(float distance)
        {
            float limit = streetSpeeds == null ? cruisingSpeed :
                Mathf.Min(streetSpeeds[waypoint - 1], streetSpeeds[waypoint]);
            // Preview braking distance along the route, including corners beyond the next target.
            for(int step=0;step<waypoints.Length&&distance<130f;step++)
            {
                int index=(waypoint+step)%waypoints.Length;
                if (StreetRoute && index == waypoints.Length - 1) break;
                var a=waypoints[index]-waypoints[(index+waypoints.Length-1)%waypoints.Length];
                var b=waypoints[(index+1)%waypoints.Length]-waypoints[index]; a.y=b.y=0;
                float denominator=a.magnitude*b.magnitude*(a+b).magnitude;
                float curvature=denominator>0.01f?2f*Vector3.Cross(a,b).magnitude/denominator:0f;
                if(curvature>0.001f)
                {
                    float cornerSpeed=Mathf.Sqrt((FollowRingLane ? 1.6f : 3.2f)/curvature);
                    // Four metres of margin lets the chassis settle before steering in.
                    float brakingSpace=Mathf.Max(0,distance-4f);
                    limit=Mathf.Min(limit,Mathf.Sqrt(cornerSpeed*cornerSpeed+8f*brakingSpace)*3.6f);
                }
                distance+=b.magnitude;
            }
            return limit;
        }

    }
}
