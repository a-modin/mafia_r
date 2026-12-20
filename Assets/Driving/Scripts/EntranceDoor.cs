using UnityEngine;

namespace Driving
{
    public sealed class EntranceDoor : MonoBehaviour
    {
        [SerializeField] float targetAngle;
        Vector2 pressedAt;
        bool click;

        // This transform is the hinge. The opening stays fixed as the leaf swings.
        internal Vector3 Threshold => transform.position - transform.parent.right * .696f;

        internal void SetInitialAngle(float angle)
        {
            targetAngle = angle;
            transform.localRotation = Quaternion.Euler(0, -angle, 0);
        }

        public void SetOpen(bool open) => targetAngle = open ? 78f : 0f;

        void Update()
        {
            var target = Quaternion.Euler(0, -targetAngle, 0);
            if (transform.localRotation != target)
                transform.localRotation = Quaternion.RotateTowards(transform.localRotation, target, 110f * Time.deltaTime);
            if (DesktopInput.LeftPressed && DoorUnderPointer() == this) BeginClick();
            if (!click) return;
            if (Vector2.Distance(pressedAt, DesktopInput.Position) > 6f) click = false;
            else if (DesktopInput.LeftReleased)
            {
                if (DoorUnderPointer() == this) SetOpen(targetAngle < 45f);
                click = false;
            }
            else if (!DesktopInput.LeftHeld) click = false;
        }

        // Share one hit test across all entrances on the street.
        static int hitFrame = -1;
        static EntranceDoor hitDoor;

        static EntranceDoor DoorUnderPointer()
        {
            if (hitFrame == Time.frameCount) return hitDoor;
            hitFrame = Time.frameCount;
            hitDoor = null;
            var camera = Camera.main;
            var position = DesktopInput.Position;
            if (camera && camera.pixelRect.Contains(position) &&
                Physics.Raycast(camera.ScreenPointToRay(position), out var hit, camera.farClipPlane,
                    camera.cullingMask & camera.eventMask))
                hitDoor = hit.collider.GetComponent<EntranceDoor>();
            return hitDoor;
        }

        void BeginClick()
        {
            pressedAt = DesktopInput.Position;
            var pointer = new Vector2(pressedAt.x, Screen.height - pressedAt.y);
            var workshop = GetComponentInParent<KhrushchevkaWorkshop>();
            click = !SceneModeSwitch.InterfaceVisible || (!SceneModeSwitch.ToolbarArea.Contains(pointer) &&
                !(workshop && !workshop.placedInWorld && KhrushchevkaWorkshop.ControlsArea.Contains(pointer)));
        }
    }
}
