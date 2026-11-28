using UnityEngine;

namespace Driving
{
    internal sealed class OrbitCamera
    {
        Vector3 target;
        float distance, baseDistance, yaw = 135f, pitch = 18f;

        internal void SetTarget(Vector3 pivot, float initialDistance)
        {
            target = pivot;
            baseDistance = distance = initialDistance;
        }

        internal void SetAngles(float yaw, float pitch)
        {
            this.yaw = yaw;
            this.pitch = pitch;
        }

        internal void ReadInput(Camera camera, bool mouseDrag, bool mouseZoom, float floor = float.NegativeInfinity)
        {
            var drag = mouseDrag ? new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) : Vector2.zero;
            float wheel = mouseZoom ? Input.mouseScrollDelta.y : 0f;
            Move(camera, drag, GamepadControls.Current.Look, wheel, Time.unscaledDeltaTime, floor);
        }

        internal void Move(Camera camera, Vector2 drag, Vector2 look, float wheel, float deltaTime, float floor)
        {
            yaw += drag.x * 4f;
            pitch = Mathf.Clamp(pitch - drag.y * 4f, -80f, 80f);
            if (look.sqrMagnitude > .01f)
            {
                yaw += look.x * 120f * deltaTime;
                pitch = Mathf.Clamp(pitch - look.y * 100f * deltaTime, -80f, 80f);
            }

            distance = Mathf.Clamp(distance * Mathf.Exp(-wheel * .12f), baseDistance * .15f, baseDistance * 4f);
            float minimumPitch = Mathf.Asin(Mathf.Clamp((floor - target.y) / distance, -1f, 1f)) * Mathf.Rad2Deg;
            pitch = Mathf.Max(pitch, minimumPitch);
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            camera.transform.SetPositionAndRotation(target - rotation * Vector3.forward * distance, rotation);
        }
    }
}
