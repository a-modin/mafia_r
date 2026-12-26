using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // Keep the existing arm animation and finish the grip after the idle / fighting pose.
    [DefaultExecutionOrder(105), DisallowMultipleComponent]
    internal sealed class OpponentPistol : MonoBehaviour
    {
        readonly Transform[] fingers = new Transform[12];
        Transform hand;
        Vector3 hinge;
        bool idleTarget;
        Rigidbody body;
        BoxCollider shape;
        float droppedAt;
        internal Transform Weapon { get; private set; }
        internal bool Dropped { get; private set; }

        internal static void Equip(GameObject owner, Animator rig, GameObject prefab)
        {
            if (!prefab || !rig || !rig.isHuman || owner.TryGetComponent<OpponentPistol>(out _)) return;
            var hand = rig.GetBoneTransform(RightHand);
            if (!hand || !rig.GetBoneTransform(RightIndexProximal) || !rig.GetBoneTransform(RightMiddleProximal)
                || !rig.GetBoneTransform(RightLittleProximal)) return;
            var pistol = owner.AddComponent<OpponentPistol>();
            pistol.hand = hand;
            pistol.idleTarget = !owner.TryGetComponent<WalkingPlayer>(out _);
            for (int i = 0; i < pistol.fingers.Length; i++)
                pistol.fingers[i] = rig.GetBoneTransform(RightIndexProximal + i);
            pistol.Weapon = PistolAim.CreateWeapon(prefab, owner.transform);
            pistol.Attach();
        }

        internal void Attach()
        {
            if (Dropped) ReleasePhysics();
            Dropped = false;
            enabled = true;
            Weapon.gameObject.layer = gameObject.layer;
            var rotation = Quaternion.LookRotation(fingers[3].position - hand.position,
                fingers[0].position - fingers[9].position);
            Weapon.SetPositionAndRotation(hand.position + rotation * PistolAim.GripOffset, rotation);
            Weapon.SetParent(hand, true);
            hinge = hand.InverseTransformDirection(rotation * Vector3.down);
        }

        void LateUpdate()
        {
            if (Dropped) return;
            if (idleTarget)
                hand.rotation = transform.rotation * Quaternion.Euler(54f, 15f, -10f) * Quaternion.Inverse(Weapon.localRotation);
            PistolAim.Grip(fingers, hinge, .1f);
        }

        internal void Drop()
        {
            if (Dropped) return;
            Dropped = true;
            droppedAt = Time.time;
            Weapon.SetParent(transform.parent, true);
            var gun = Weapon.gameObject;
            gun.layer = LayerMask.NameToLayer("Ignore Raycast");
            shape = gun.AddComponent<BoxCollider>();
            shape.center = new Vector3(0, -.053f, .058f);
            shape.size = new Vector3(.032f, .125f, .20f);
            body = gun.AddComponent<Rigidbody>();
            body.mass = .85f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            // The new ragdoll overlaps the grip at the instant of release.
            foreach (var part in GetComponentsInChildren<Collider>())
                if (part.enabled) Physics.IgnoreCollision(shape, part);
            body.linearVelocity = transform.right * 1.25f + transform.forward * .45f + Vector3.up * .32f;
            body.angularVelocity = transform.forward * 6f + transform.right * 3f;
        }

        void FixedUpdate()
        {
            if (!body) return;
            var snow = DeformableSnow.FireSurface(gameObject);
            var p = body.position;
            if (snow && snow.WithinSnowBounds(p.x, p.z))
            {
                float surface = snow.SnowSurfaceY(new Vector2(p.x, p.z));
                if (p.y <= surface + .02f && body.linearVelocity.y <= 0f)
                {
                    ReleasePhysics();
                    LayFlat(surface);
                    return;
                }
            }
            if (body.IsSleeping() || Time.time - droppedAt > 5f) ReleasePhysics();
        }

        // The visible snow sits above the physics floor. Keep the final pose on the
        // transform even when physics is removed before the next simulation step.
        void LayFlat(float surface)
        {
            var p = Weapon.position;
            p.y = surface + .02f;
            var up = Weapon.right.y < 0 ? Vector3.down : Vector3.up;
            Weapon.SetPositionAndRotation(p, Quaternion.FromToRotation(Weapon.right, up) * Weapon.rotation);
        }

        internal void AdjustSnow(float oldHeight, float height)
        {
            if (Dropped && !body && Weapon.position.y <= oldHeight + .05f) LayFlat(height);
        }

        void ReleasePhysics()
        {
            if (shape) { shape.enabled = false; Destroy(shape); }
            if (body)
            {
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.isKinematic = true;
                Destroy(body);
            }
            body = null;
            shape = null;
            enabled = false;
        }

        void OnDestroy()
        {
            if (Dropped && Weapon) Destroy(Weapon.gameObject);
        }
    }
}
