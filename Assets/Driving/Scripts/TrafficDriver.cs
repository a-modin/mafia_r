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
        int waypoint;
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
            if(!initialized)
            {
                float closest=float.MaxValue;
                for(int i=0;i<waypoints.Length;i++)
                {
                    float d=(waypoints[i]-transform.position).sqrMagnitude;
                    if(d<closest) { closest=d; waypoint=(i+1)%waypoints.Length; }
                }
                initialized=true;
            }
            var goal=waypoints[waypoint]; goal.y=transform.position.y;
            if(Vector3.Distance(transform.position,goal)<4.5f)
            {
                waypoint=(waypoint+1)%waypoints.Length; if(waypoint==0) CompletedLaps++;
                goal=waypoints[waypoint]; goal.y=transform.position.y;
            }
            var local=transform.InverseTransformPoint(goal);
            float wheelbase=2.5f;
            float angle=Mathf.Atan2(2f*wheelbase*local.x,Mathf.Max(1f,local.x*local.x+local.z*local.z))*Mathf.Rad2Deg;
            float steerLimit=Mathf.Lerp(vehicle.lowSpeedSteer,vehicle.highSpeedSteer,vehicle.SpeedKph/90f);
            float steering=Mathf.Clamp(angle/steerLimit,-1,1);
            if(local.z<0) steering=local.x<0?-1f:1f;
            float target=local.z<0?8f:CornerSpeed();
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
            vehicle.SetInput(demand,steering,target<0.1f&&vehicle.SpeedKph<1f);
        }
        float CornerSpeed()
        {
            float limit=cruisingSpeed;
            float distance=Vector3.Distance(transform.position,new Vector3(waypoints[waypoint].x,transform.position.y,waypoints[waypoint].z));
            // Preview braking distance along the route, including corners beyond the next target.
            for(int step=0;step<waypoints.Length&&distance<130f;step++)
            {
                int index=(waypoint+step)%waypoints.Length;
                var a=waypoints[index]-waypoints[(index+waypoints.Length-1)%waypoints.Length];
                var b=waypoints[(index+1)%waypoints.Length]-waypoints[index]; a.y=b.y=0;
                float denominator=a.magnitude*b.magnitude*(a+b).magnitude;
                float curvature=denominator>0.01f?2f*Vector3.Cross(a,b).magnitude/denominator:0f;
                if(curvature>0.001f)
                {
                    float cornerSpeed=Mathf.Sqrt(3.2f/curvature);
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
