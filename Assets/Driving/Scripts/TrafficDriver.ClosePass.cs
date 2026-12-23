using UnityEngine;

namespace Driving
{
    public sealed partial class TrafficDriver
    {
        // At a junction the forward sensor can see a car beyond our turn.
        // Preview the same steering we will use at walking speed, including
        // the swing of the nose and the inside rear corner of the car.
        float closeRemaining, closeOffset, closeCheck;
        float closeBlocked;
        const float CloseSpeed = 7f;

        Vector3 CloseGoal(Vector3 position, ref int end, float offset)
        {
            var axis = (waypoints[end] - waypoints[end-1]).normalized;
            while (end < waypoints.Length-1 && Vector3.Dot(position-waypoints[end],axis) >= 0)
            {
                end++;
                axis = (waypoints[end] - waypoints[end-1]).normalized;
            }
            float look = 2.65f;
            float distance = Mathf.Max(0,Vector3.Dot(waypoints[end]-position,axis));
            int i = end;
            while (distance < look && i < waypoints.Length-1)
            {
                look -= distance;
                i++;
                var segment = waypoints[i]-waypoints[i-1];
                distance = segment.magnitude;
                axis = segment.normalized;
            }
            var goal = waypoints[i] - axis * Mathf.Max(0,distance-look);
            goal.y = position.y;
            return goal + Vector3.Cross(Vector3.up,axis)*offset;
        }

        float RightRoom(int end)
        {
            float width = Mathf.Min(streetWidths[end-1],streetWidths[end]);
            return width*(width >= 5.6f ? .25f : .5f) - 1f;
        }

        bool CanFollowClose(PhysicsScene world, float offset, float metres, bool avoidCrates = false)
        {
            var position = transform.position;
            var forward = Vector3.ProjectOnPlane(transform.forward,Vector3.up).normalized;
            int end = waypoint;
            const float step = .45f;
            float maxCurve = Mathf.Tan((vehicle.lowSpeedSteer-2f)*Mathf.Deg2Rad)/2.5f;
            for (float along = 0; along < metres; along += step)
            {
                var delta = CloseGoal(position,ref end,offset)-position;
                var right = Vector3.Cross(Vector3.up,forward);
                float curve = Mathf.Clamp(2f*Vector3.Dot(delta,right)/Mathf.Max(1f,delta.sqrMagnitude),-maxCurve,maxCurve);
                var next = (forward + right*(step*curve)).normalized;
                // The steering axle turns around the rear axle, 1.2 m behind the origin.
                position += (forward+next)*(.5f*step) + (next-forward)*1.2f;
                forward = next;
                if (offset > RightRoom(end)) return false;
                int hits = world.OverlapBox(position+Vector3.up*.8f,new Vector3(.98f,.5f,2.13f),
                    clearance,Quaternion.LookRotation(forward),avoidCrates ? ~0 : ~CrateImpact.CrateMask,QueryTriggerInteraction.Ignore);
                if (hits == clearance.Length) return false;
                for (int j = 0; j < hits; j++)
                    if (!clearance[j].transform.IsChildOf(transform)) return false;
            }
            return true;
        }

        void FollowClosePass(PhysicsScene world, ref Vector3 goal, ref float target)
        {
            closeCheck -= Time.fixedDeltaTime;
            if (closeCheck <= 0)
            {
                closeCheck = .15f;
                closeBlocked = CanFollowClose(world,closeOffset,4f) ? 0 : closeBlocked + closeCheck;
            }
            // Never drop a lateral offset just because the car has waited.
            // Resume on the same line or replace it with a checked alternative.
            if (closeBlocked > 1.5f)
            {
                if (!BeginClosePass(world,Mathf.Clamp(closeRemaining-6f,3f,11f)))
                    closeBlocked = closeCheck;
            }
            int end = waypoint;
            goal = CloseGoal(transform.position,ref end,closeOffset);
            target = Mathf.Min(target,closeBlocked > 0 ? 0 : CloseSpeed);
            closeRemaining -= Mathf.Max(0,vehicle.ForwardSpeed)*Time.fixedDeltaTime;
        }

        bool BeginClosePass(PhysicsScene world, float distance, bool avoidCrates = false)
        {
            float room = RightRoom(waypoint);
            // Keep the intended turn if possible. Only then try edging right.
            for (int i=0; i<=2; i++)
            {
                float offset = room*i*.5f;
                if (i>0 && room<.2f) break;
                if (!CanFollowClose(world,offset,distance+2f,avoidCrates)) continue;
                closeRemaining = distance+6f;
                closeOffset = offset;
                closeCheck = .15f;
                closeBlocked = 0;
                return true;
            }
            return false;
        }
    }
}
