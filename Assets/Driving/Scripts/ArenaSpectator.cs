using UnityEngine;

namespace Driving
{
    // Keep the capsule solid for people and picking. Cars use the same predictive
    // contact as street pedestrians, before the solver sees a static obstruction.
    [RequireComponent(typeof(CapsuleCollider), typeof(ShotReaction))]
    internal sealed class ArenaSpectator : MonoBehaviour
    {
        internal float KnockdownSpeed;
        CapsuleCollider capsule;
        ShotReaction target;
        Collider[] nearby = new Collider[16];

        void Awake()
        {
            capsule = GetComponent<CapsuleCollider>();
            target = GetComponent<ShotReaction>();
        }

        void OnEnable() => VehicleController.PedestrianContact(capsule, true, true);
        void OnDisable() => VehicleController.PedestrianContact(capsule, false, true);

        void FixedUpdate()
        {
            if (!capsule.enabled) { enabled = false; return; }
            if (WorldAtmosphere.PhysicsOff) return;
            if (!PedestrianImpact.TryFind(capsule.bounds, ref nearby, KnockdownSpeed, null, out var hit)) return;
            if (hit.YieldOnly) transform.position += hit.StepAside;
            else target.TakeVehicleHit(hit);
        }
    }
}
