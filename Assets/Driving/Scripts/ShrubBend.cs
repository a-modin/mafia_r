using System.Collections;
using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class ShrubBend : MonoBehaviour
    {
        static readonly int Bend = Shader.PropertyToID("_ShrubBend");
        MeshRenderer[] parts;
        MaterialPropertyBlock properties;
        Vector3 push;
        float lastContact, bendTime;
        Rigidbody pressingCar;
        Coroutine motion;

        void OnTriggerEnter(Collider other) => Brush(other);
        void OnTriggerStay(Collider other) => Brush(other);

        void Brush(Collider other)
        {
            if (other.isTrigger || other is WheelCollider || !isActiveAndEnabled) return;
            var body = other.attachedRigidbody;
            if (!body || body.isKinematic || !body.TryGetComponent<VehicleController>(out var car)) return;
            var travel = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            float speed = travel.magnitude;
            if (speed < .1f)
            {
                if (pressingCar == body) lastContact = Time.time;
                return;
            }
            car.ApplyShrubDrag(travel);

            // A glancing pass combs the branches away from the side of the car.
            var forward = travel / speed;
            var right = Vector3.Cross(Vector3.up, forward);
            float side = Vector3.Dot(transform.position - body.position, right);
            var direction = (forward + right * Mathf.Clamp(side, -1f, 1f)).normalized;
            // Only fold the crown down if the chassis is passing over the stems.
            float fold = Mathf.InverseLerp(1.25f, .55f, Mathf.Abs(side));
            push = transform.InverseTransformDirection(direction) * Mathf.Max(fold, Mathf.Lerp(.35f, 1f, speed / 14f));
            push.y = fold;
            bendTime = Mathf.Clamp(.7f / speed, .025f, .3f);
            pressingCar = body;
            lastContact = Time.time;
            motion ??= StartCoroutine(Flex());
        }

        void OnTriggerExit(Collider other)
        {
            if (other.attachedRigidbody == pressingCar) pressingCar = null;
        }

        IEnumerator Flex()
        {
            // Snow is generated under each LOD at startup. Bend it in the same local space.
            parts ??= GetComponentsInChildren<MeshRenderer>(true);
            properties ??= new MaterialPropertyBlock();
            Vector3 bend = Vector3.zero, velocity = Vector3.zero;
            while (true)
            {
                bool pressing = Time.time - lastContact < .08f ||
                    pressingCar && pressingCar.gameObject.activeInHierarchy && pressingCar.IsSleeping();
                bend = Vector3.SmoothDamp(bend, pressing ? push : Vector3.zero, ref velocity, pressing ? bendTime : .23f);
                if (!pressing && bend.sqrMagnitude < .00001f) break;
                properties.SetVector(Bend, bend);
                foreach (var part in parts) part.SetPropertyBlock(properties);
                yield return null;
            }
            ResetBend();
        }

        void ResetBend()
        {
            if (parts != null)
                foreach (var part in parts)
                    if (part) part.SetPropertyBlock(null);
            motion = null;
            pressingCar = null;
        }

        void OnDisable()
        {
            if (motion == null) return;
            StopCoroutine(motion);
            ResetBend();
        }
    }
}
