using UnityEngine;

namespace Driving
{
    public sealed class BusPlayground : MonoBehaviour
    {
        public ArticulatedBus bus;
        float yaw = 51f, pitch = 27f, distance = 20f;
        float pedal, turn, brake;
        bool parking;

        void Update()
        {
            var pad = GamepadControls.Current;
            (pedal, turn, parking, _, brake) = VehicleInput.DrivingControls(pad);
            if (Input.GetMouseButton(1))
            {
                yaw += Input.GetAxis("Mouse X") * 4f;
                pitch -= Input.GetAxis("Mouse Y") * 4f;
            }
            yaw += pad.Look.x * Time.unscaledDeltaTime * 110;
            pitch = Mathf.Clamp(pitch - pad.Look.y * Time.unscaledDeltaTime * 80, 5, 88);
            distance = Mathf.Clamp(distance * Mathf.Pow(.87f, Input.mouseScrollDelta.y), 4, 45);
        }

        void FixedUpdate() => bus.Drive(pedal, turn, parking, brake, Time.fixedDeltaTime);

        void LateUpdate()
        {
            var front = bus.tractor.transform;
            var back = bus.trailer.transform;
            float heading = Mathf.LerpAngle(front.eulerAngles.y, back.eulerAngles.y, .5f);
            var view = Quaternion.Euler(pitch, heading + yaw, 0);
            var centre = front.position + Vector3.up * .86f;
            var mid = (front.position + front.forward * 9.56f + back.position - back.forward * 6.94f) / 2;
            centre += (mid - front.position) * Mathf.InverseLerp(6, 18, distance);
            transform.SetPositionAndRotation(centre - view * Vector3.forward * distance, view);
        }

        void OnGUI()
        {
            if (!SceneModeSwitch.InterfaceVisible) return;
            GUI.Box(new Rect(12, Screen.height - 65, Mathf.Min(Screen.width - 170, 493), 54),
                $"Икарус-280   •   {bus.Speed * 3.6f:0} км/ч   •   Сочленение {Mathf.Abs(bus.Fold):0.0}°\n" +
                "WASD / стрелки — ехать    Пробел — ручник    ПКМ и колесо — камера");
        }
    }
}
