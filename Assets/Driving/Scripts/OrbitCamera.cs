using UnityEngine;

namespace Driving
{
    internal sealed class OrbitCamera
    {
        ViewportMotion viewportMotion;
        Vector3 target;
        float distance, baseDistance, yaw = 135f, pitch = 18f;

        float minHorizontalDistance;

        internal void SetTarget(Vector3 pivot, float initialDistance, float minHorizontalDistance = 0f)
        {
            target = pivot;
            this.minHorizontalDistance = minHorizontalDistance;
            baseDistance = distance = initialDistance;
        }

        internal void OffsetTarget(Vector3 offset) => target += offset;

        internal void SetAngles(float yaw, float pitch)
        {
            this.yaw = yaw;
            this.pitch = pitch;
        }

        internal void ReadInput(Camera camera, bool mouseDrag, bool mouseZoom, float floor = float.NegativeInfinity)
        {
            var drag = mouseDrag ? DesktopInput.LookDelta : Vector2.zero;
            var gesture = viewportMotion.Read(ViewportGestures.Current, mouseZoom);
            drag += gesture.Look / 4f;
            target += gesture.Pan(camera, distance);
            float wheel = mouseZoom ? gesture.Wheel(DesktopInput.Scroll) : 0f;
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
            float actualDistance = distance;
            if (minHorizontalDistance > 0)
                actualDistance = Mathf.Max(distance, minHorizontalDistance / Mathf.Cos(pitch * Mathf.Deg2Rad));
            camera.transform.SetPositionAndRotation(target - rotation * Vector3.forward * actualDistance, rotation);
        }
    }
}
