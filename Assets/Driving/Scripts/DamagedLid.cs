using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving
{
    // The source panel retains its mesh and interaction bindings for repair.
    [System.Serializable]
    internal sealed class DamagedLid
    {
        [SerializeField] Transform source, attachment;
        [SerializeField] Rigidbody chassis;
        [SerializeField] Rigidbody lid;
        [SerializeField] BoxCollider shape;
        [SerializeField] HingeJoint hinge;
        [SerializeField] VehicleGrime finish;
        [SerializeField] bool canTearOff;
        [SerializeField] Vector3 edgeDirection;
        [SerializeField] float hingeDamage;
        internal BoxCollider Shape => shape;
        [field: SerializeField] internal bool Detached { get; private set; }

        internal DamagedLid(Transform source, Rigidbody chassis, Bounds bounds, bool canTearOff, Transform attachment = null)
        {
            this.canTearOff = canTearOff;
            this.source = source;
            this.chassis = chassis;
            this.attachment = attachment;
            if (attachment) attachment.SetParent(chassis.transform, false);
            var loose = Object.Instantiate(source.gameObject, source.position, source.rotation);
            finish = chassis.GetComponent<VehicleGrime>();
            if (finish && finish.isActiveAndEnabled) finish.BindPhysicalPanel(source, loose.transform);
            if (chassis.TryGetComponent<VehicleSnowCover>(out var snow)) snow.BindPhysicalSnow(source, loose.transform);
            loose.name = canTearOff ? "Damaged hood" : "Damaged trunk";
            SceneManager.MoveGameObjectToScene(loose, chassis.gameObject.scene);
            loose.transform.localScale = source.lossyScale;
            if (attachment) attachment.SetParent(loose.transform, false);
            source.gameObject.SetActive(false);
            loose.AddComponent<PhysicalLid>();
            shape = loose.AddComponent<BoxCollider>();
            shape.center = bounds.center;
            shape.size = bounds.size;
            lid = loose.AddComponent<Rigidbody>();
            lid.mass = 12f;
            lid.interpolation = RigidbodyInterpolation.Interpolate;
            lid.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            lid.angularDamping = canTearOff ? 1.8f : .42f;
            if (canTearOff)
            {
                lid.maxAngularVelocity = 2.5f;
                // The crumpled panel can already intersect the chassis or wall at release.
                lid.maxDepenetrationVelocity = 1.2f;
            }
            lid.linearVelocity = chassis.GetPointVelocity(lid.worldCenterOfMass);
            lid.angularVelocity = chassis.angularVelocity;

            hinge = loose.AddComponent<HingeJoint>();
            // The W140 hood opens from the grille, the 2107 hood opens from the cowl.
            var forward = chassis.transform.forward;
            float side = Vector3.Dot(source.TransformVector(bounds.center), forward) > 0f ? 1f : -1f;
            edgeDirection = source.InverseTransformDirection(forward * side);
            hinge.axis = source.InverseTransformDirection(-side * chassis.transform.right);
            hinge.anchor = Vector3.zero;
            hinge.connectedBody = chassis;
            hinge.autoConfigureConnectedAnchor = false;
            hinge.connectedAnchor = chassis.transform.InverseTransformPoint(source.position);
            hinge.limits = new JointLimits { min = -2f, max = canTearOff ? 48f : 77f, bounciness = canTearOff ? 0f : .22f };
            hinge.useLimits = true;

            // The folded panel is a separate body. Its box can cover a suspension
            // ray and mask the road, even while the hinge suppresses chassis contact.
            foreach (var wheel in chassis.GetComponentsInChildren<WheelCollider>())
                if (wheel.enabled && wheel.attachedRigidbody == chassis)
                    Physics.IgnoreCollision(wheel, shape);
        }

        internal void Strike(float speed, Bounds bounds)
        {
            if (Detached) return;
            shape.center = bounds.center;
            shape.size = bounds.size;
            hingeDamage += Mathf.Max(0f, speed - 8f);
            if (canTearOff && (speed >= 18f || hingeDamage >= 19f))
            {
                TearOff();
                return;
            }
            var freeEdge = bounds.center + Vector3.Scale(edgeDirection, bounds.extents);
            float edgeSpeed = canTearOff ? Mathf.Min(speed * .085f, 1.15f) : Mathf.Clamp(speed * .2f, 1.5f, 4f);
            float impulse = lid.mass * edgeSpeed;
            lid.AddForceAtPosition(chassis.transform.up * impulse, lid.transform.TransformPoint(freeEdge), ForceMode.Impulse);
        }

        internal void Blast(bool launch)
        {
            if (Detached) return;
            var bounds = source.GetComponent<MeshFilter>().sharedMesh.bounds;
            shape.center = bounds.center;
            shape.size = bounds.size;
            if (launch)
            {
                TearOff();
                var outward = chassis.transform.forward * (canTearOff ? 1f : -1f);
                lid.AddForce(Vector3.up * Random.Range(3.4f,4.2f) + outward * 1.6f,ForceMode.VelocityChange);
            }
            else
            {
                // Give the lid an opening speed about its actual hinge, in radians/second.
                lid.maxAngularVelocity = Mathf.Max(lid.maxAngularVelocity,6f);
                lid.angularVelocity = chassis.angularVelocity + lid.transform.TransformDirection(hinge.axis) * 5.5f;
            }
        }

        internal void TearOff()
        {
            if (Detached) return;
            Detached = true;
            if (finish) finish.UnbindPhysicalPanel(lid.transform);
            Object.Destroy(hinge);
            lid.gameObject.AddComponent<LooseHoodSheet>().Initialize(lid, shape, chassis);
            var carried = chassis.GetPointVelocity(lid.worldCenterOfMass);
            var relative = lid.linearVelocity - carried;
            float rising = Vector3.Dot(relative, Vector3.up);
            if (rising > .45f) lid.linearVelocity -= Vector3.up * (rising - .45f);
            lid.angularVelocity = Vector3.ClampMagnitude(lid.angularVelocity, 1.4f);
            lid.WakeUp();
        }

        internal void ApplyAirflow()
        {
            if (Detached || !lid) return;
            var flow = chassis.GetPointVelocity(lid.worldCenterOfMass);
            float forward = Mathf.Max(0f, Vector3.Dot(flow, chassis.transform.forward));
            float lift = Mathf.Min(65f, .16f * forward * forward);
            lid.AddForceAtPosition(lid.transform.up * lift, lid.worldCenterOfMass);
        }

        internal void Release(bool restore)
        {
            if (lid)
            {
                if (!Detached && finish) finish.UnbindPhysicalPanel(lid.transform);
                if (restore && attachment && attachment.parent == lid.transform)
                    attachment.SetParent(source, false);
                lid.gameObject.SetActive(false);
                Object.Destroy(lid.gameObject);
            }
            if (restore && source) source.gameObject.SetActive(true);
        }
    }
}
