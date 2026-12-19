using UnityEngine;
namespace Driving
{
    [RequireComponent(typeof(VehicleController))]
    public sealed class TrafficDriver : MonoBehaviour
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


        float[] streetSpeeds;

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

        internal void FollowStreet(Vector3[] route, float speed, float[] speeds = null)
        {
            waypoints = route;
            streetSpeeds = speeds;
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
            for (int i = waypoint; i <= last && remaining < 40f; i++)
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
        void OnEnable() { initialized=false; committedAmber=null; }
        void FixedUpdate() => DriveStep();
        public void DriveStep()
        {
            if(!enabled) return;
            if(!player) player=Object.FindFirstObjectByType<VehicleInput>();
            if(player&&player.TransitionVehicle==vehicle) { vehicle.ParkWithCurrentSteering(); return; }
            if(!vehicle) vehicle=GetComponent<VehicleController>();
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
            float wheelbase=2.5f;
            float angle=Mathf.Atan2(2f*wheelbase*local.x,Mathf.Max(1f,local.x*local.x+local.z*local.z))*Mathf.Rad2Deg;
            float steerLimit=Mathf.Lerp(vehicle.lowSpeedSteer,vehicle.highSpeedSteer,vehicle.SpeedKph/90f);
            float steering=Mathf.Clamp(angle/steerLimit,-1,1);
            if(local.z<0) steering=local.x<0?-1f:1f;
            float target=local.z<0?8f:CornerSpeed(routeDistance);
            if (StreetRoute) target = Mathf.Min(target, Mathf.Sqrt(6f * Mathf.Max(0, remaining - 2.7f)) * 3.6f);
            if(lateralError>2f) target=Mathf.Min(target,Mathf.Lerp(28f,12f,Mathf.InverseLerp(2f,7f,lateralError)));
            float speed=vehicle.SpeedKph/3.6f;
            if(committedAmber)
            {
                float distance=Vector3.Dot(committedAmber.transform.position-transform.position,committedAmber.transform.forward);
                if(distance<-16||(distance>0&&speed<2)) committedAmber=null;
            }
            if(stopLines!=null) foreach(var line in stopLines)
            {
                if(!line||!line.AheadOf(transform.position,transform.forward,out float distance)||line==committedAmber) continue;
                if(line.Colour==SignalColour.Green) continue;
                // A car already too close to stop comfortably may clear on amber.
                if(line.Colour==SignalColour.Amber&&distance<speed*speed/8f+6&&speed>2)
                { committedAmber=line; continue; }
                target=Mathf.Min(target,Mathf.Sqrt(8f*Mathf.Max(0,distance-3f))*3.6f);
            }
            float stopDistance=4f+speed+speed*speed/8f;
            int count=Physics.SphereCastNonAlloc(transform.position+Vector3.up*Mathf.Max(.35f,vehicle.centerOfMass.y+.55f),0.48f,transform.forward,obstacles,stopDistance,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var collider=obstacles[i].collider;
                if(!collider||collider.transform.IsChildOf(transform)) continue;
                if(collider.GetComponentInParent<VehicleController>()||collider.GetComponentInParent<WalkingPlayer>()||(!collider.attachedRigidbody&&obstacles[i].normal.y<0.6f))
                    target=Mathf.Min(target,Mathf.Sqrt(8f*Mathf.Max(0,obstacles[i].distance-3f))*3.6f);
            }
            float demand=Mathf.Clamp((target-vehicle.SpeedKph)*0.15f,-1f,1f);
            // A negative pedal request applies reverse gear when the car is already rolling backward.
            // Traffic has no reverse maneuver here, so use the forward pedal to brake that roll.
            if (demand < 0f && vehicle.ForwardSpeed <= .5f)
                demand = vehicle.ForwardSpeed < -.5f ? -demand : 0f;
            vehicle.SetInput(demand,steering,target<0.1f&&vehicle.SpeedKph<1f);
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
